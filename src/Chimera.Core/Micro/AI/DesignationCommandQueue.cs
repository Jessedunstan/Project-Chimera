using System;
using System.Collections.Concurrent;

namespace Chimera.Core.Micro.AI;

/// <summary>
/// One first-in-first-out queue for the player's designation orders and cancel boxes, from the main thread to the
/// simulation worker. The worker applies them in arrival order: a cancel removes the orders that came before it and
/// never an order that came after it.
/// </summary>
public sealed class DesignationCommandQueue
{
    private readonly record struct Command(bool IsCancel, ArchitectDesignationOrder Order, int MinX, int MinY, int MinZ, int MaxX, int MaxY, int MaxZ);

    private readonly ConcurrentQueue<Command> _commands = new();

    /// <summary>Main thread: queues a new order.</summary>
    public void Enqueue(in ArchitectDesignationOrder order) => _commands.Enqueue(new Command(false, order, 0, 0, 0, 0, 0, 0));

    /// <summary>Main thread: queues a cancel of all orders in the box (inclusive bounds).</summary>
    public void EnqueueCancel(int minX, int minY, int minZ, int maxX, int maxY, int maxZ) =>
        _commands.Enqueue(new Command(true, default, minX, minY, minZ, maxX, maxY, maxZ));

    /// <summary>
    /// Simulation worker: applies all queued commands to <paramref name="driver"/> in arrival order.
    /// Returns the number of cancel boxes; <paramref name="cancelledDesignations"/> is the number of orders they removed.
    /// </summary>
    public int ApplyTo(PawnJobDriver3D driver, out int cancelledDesignations)
    {
        ArgumentNullException.ThrowIfNull(driver);
        cancelledDesignations = 0;
        int cancelBoxes = 0;
        while (_commands.TryDequeue(out var command))
        {
            if (command.IsCancel)
            {
                cancelBoxes++;
                cancelledDesignations += driver.CancelDesignationsInBox(command.MinX, command.MinY, command.MinZ, command.MaxX, command.MaxY, command.MaxZ);
            }
            else
            {
                ArchitectDesignationOrder order = command.Order;
                driver.EnqueueDesignation(in order);
            }
        }
        return cancelBoxes;
    }
}
