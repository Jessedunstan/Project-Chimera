using System;

namespace Chimera.Core.Macro.Items;

/// <summary>Kind of a Hero inventory command.</summary>
public enum HeroInventoryCommandKind : byte { Insert = 0, TakeFirstOf = 1, Transfer = 2 }

/// <summary>Why a Hero inventory command was refused.</summary>
public enum HeroInventoryRefusal : byte { None = 0, NoRoom = 1, NotFound = 2 }

/// <summary>
/// The result of one command, back to the main thread. <see cref="Tag"/> is the caller's value (what to do with the
/// result). <see cref="Item"/> is the inserted, taken or moved item.
/// </summary>
public readonly record struct HeroInventoryResult(int Tag, HeroInventoryCommandKind Kind, bool Done, HeroInventoryRefusal Reason, SimItemInstanceRecord Item);

/// <summary>
/// The one way for a thread that does not own the Hero backpack (the main thread) to change it. The owner thread
/// (the simulation worker, which also puts mined drops and harvests in) applies the commands in arrival order in
/// <see cref="Service"/>, so two threads never search for the same free slot. Fixed-size rings, a short lock,
/// no allocation in the steady state.
/// </summary>
public sealed class HeroInventoryCommandQueue
{
    public const int Capacity = 64; // commands (and results) that can wait between two services (one each tick)

    private readonly struct Command
    {
        public readonly HeroInventoryCommandKind Kind;
        public readonly int Tag;
        public readonly SimItemInstanceRecord Item;
        public readonly SimItemArchetypeId First;
        public readonly SimItemArchetypeId Second;
        public readonly SimItemContainer? Source;
        public readonly SimItemContainer? Target;
        public readonly int Slot;
        public readonly ulong ExpectedInstanceId;

        public Command(HeroInventoryCommandKind kind, int tag, in SimItemInstanceRecord item, SimItemArchetypeId first,
            SimItemArchetypeId second, SimItemContainer? source, SimItemContainer? target, int slot, ulong expectedInstanceId = 0)
        {
            Kind = kind; Tag = tag; Item = item; First = first; Second = second; Source = source; Target = target; Slot = slot;
            ExpectedInstanceId = expectedInstanceId;
        }
    }

    private readonly object _gate = new();
    private readonly Command[] _commands = new Command[Capacity];
    private readonly HeroInventoryResult[] _results = new HeroInventoryResult[Capacity];
    private int _commandHead, _commandCount, _resultHead, _resultCount;

    /// <summary>Any thread: puts <paramref name="item"/> into the backpack. False if the queue is full (try again later).</summary>
    public bool EnqueueInsert(int tag, in SimItemInstanceRecord item) =>
        Enqueue(new Command(HeroInventoryCommandKind.Insert, tag, item, SimItemArchetypeId.None, SimItemArchetypeId.None, null, null, -1));

    /// <summary>Any thread: takes the first backpack item of archetype <paramref name="first"/> or <paramref name="second"/>.</summary>
    public bool EnqueueTakeFirstOf(int tag, SimItemArchetypeId first, SimItemArchetypeId second = SimItemArchetypeId.None) =>
        Enqueue(new Command(HeroInventoryCommandKind.TakeFirstOf, tag, default, first, second, null, null, -1));

    /// <summary>
    /// Any thread: moves the item in <paramref name="slot"/> of <paramref name="source"/> into <paramref name="target"/>,
    /// only if that slot still holds the item <paramref name="expectedInstanceId"/> (the one the player saw and clicked).
    /// Otherwise the result is <see cref="HeroInventoryRefusal.NotFound"/>.
    /// </summary>
    public bool EnqueueTransfer(int tag, SimItemContainer source, int slot, SimItemContainer target, ulong expectedInstanceId)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(target);
        return Enqueue(new Command(HeroInventoryCommandKind.Transfer, tag, default, SimItemArchetypeId.None, SimItemArchetypeId.None, source, target, slot, expectedInstanceId));
    }

    /// <summary>True if <paramref name="commands"/> more commands fit now. With one sending thread they still fit when sent.</summary>
    public bool HasRoomFor(int commands)
    {
        lock (_gate) return Capacity - _commandCount >= commands;
    }

    private bool Enqueue(in Command command)
    {
        lock (_gate)
        {
            if (_commandCount == Capacity) return false;
            _commands[(_commandHead + _commandCount) % Capacity] = command;
            _commandCount++;
            return true;
        }
    }

    /// <summary>
    /// Owner thread of the backpack: applies the waiting commands in arrival order and stores one result for each.
    /// It stops early while <see cref="Capacity"/> results wait unread. Returns the number of commands applied.
    /// </summary>
    public int Service(SimItemContainer backpack)
    {
        ArgumentNullException.ThrowIfNull(backpack);
        int applied = 0;
        while (TryDequeueCommand(out Command command))
        {
            HeroInventoryResult result = command.Kind switch
            {
                HeroInventoryCommandKind.Insert => ApplyInsert(backpack, in command),
                HeroInventoryCommandKind.TakeFirstOf => ApplyTake(backpack, in command),
                _ => ApplyTransfer(in command),
            };
            PushResult(in result);
            applied++;
        }
        return applied;
    }

    private static HeroInventoryResult ApplyInsert(SimItemContainer backpack, in Command command)
    {
        SimItemInstanceRecord item = command.Item;
        bool done = backpack.TryInsertItem(ref item, out _);
        return new HeroInventoryResult(command.Tag, command.Kind, done, done ? HeroInventoryRefusal.None : HeroInventoryRefusal.NoRoom, item);
    }

    private static HeroInventoryResult ApplyTake(SimItemContainer backpack, in Command command)
    {
        for (int i = 0; i < backpack.Capacity; i++)
        {
            if (!backpack.IsSlotOccupied(i)) continue;
            SimItemArchetypeId archetype = backpack.GetSlot(i).Archetype;
            if ((archetype == command.First || (command.Second != SimItemArchetypeId.None && archetype == command.Second)) &&
                backpack.TryExtractItem(i, out SimItemInstanceRecord taken))
            {
                return new HeroInventoryResult(command.Tag, command.Kind, true, HeroInventoryRefusal.None, taken);
            }
        }
        return new HeroInventoryResult(command.Tag, command.Kind, false, HeroInventoryRefusal.NotFound, default);
    }

    private static HeroInventoryResult ApplyTransfer(in Command command)
    {
        SimItemContainer source = command.Source!;
        if (command.Slot < 0 || command.Slot >= source.Capacity || !source.IsSlotOccupied(command.Slot) ||
            source.GetSlot(command.Slot).InstanceId != command.ExpectedInstanceId)
        {
            return new HeroInventoryResult(command.Tag, command.Kind, false, HeroInventoryRefusal.NotFound, default);
        }
        SimItemInstanceRecord moved = source.GetSlot(command.Slot);
        bool done = source.TryTransferItem(command.Slot, command.Target!);
        return new HeroInventoryResult(command.Tag, command.Kind, done, done ? HeroInventoryRefusal.None : HeroInventoryRefusal.NoRoom, moved);
    }

    private bool TryDequeueCommand(out Command command)
    {
        lock (_gate)
        {
            // A command waits while the result ring is full, so no result (and no continuation) is ever lost.
            if (_commandCount == 0 || _resultCount == Capacity)
            {
                command = default;
                return false;
            }
            command = _commands[_commandHead];
            _commands[_commandHead] = default; // drop the container references
            _commandHead = (_commandHead + 1) % Capacity;
            _commandCount--;
            return true;
        }
    }

    private void PushResult(in HeroInventoryResult result)
    {
        lock (_gate)
        {
            _results[(_resultHead + _resultCount) % Capacity] = result;
            _resultCount++;
        }
    }

    /// <summary>Main thread: the next result, in command order.</summary>
    public bool TryDequeueResult(out HeroInventoryResult result)
    {
        lock (_gate)
        {
            if (_resultCount == 0)
            {
                result = default;
                return false;
            }
            result = _results[_resultHead];
            _resultHead = (_resultHead + 1) % Capacity;
            _resultCount--;
            return true;
        }
    }
}
