using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Core.Combat;

/// <summary>
/// Elemental aspect attuned by the caster, summoned familiar, or enemy counter-ward.
/// </summary>
public enum ElementalAspect : byte
{
    None = 0,
    Fire = 1,
    Frost = 2,
    Lightning = 3,
    Earth = 4
}

/// <summary>
/// Deterministic enemy counter-play state when confronting elemental spellcraft.
/// </summary>
public enum CounterPlayState : byte
{
    Idle = 0,
    CastingWard = 1,
    RaisingAlarm = 2,
    CounterStrike = 3
}

/// <summary>
/// Unmanaged player-earned runic anchor coordinates for Mark and Recall travel.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct RunicAnchorState
{
    public byte IsBound;
    public Vector3 WorldPos;
    public ulong BoundMicroTick;
}

/// <summary>
/// Pre-allocated slot tracking a conjured glacial wall voxel and its restoration state.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct IceWallBlockEntry
{
    public int X;
    public int Y;
    public int Z;
    public ulong ExpireMicroTick;
    public byte PreviousMaterialId;
    public byte Active;
}

/// <summary>
/// Unmanaged state for a summoned elemental arcane familiar hovering beside the hero.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SummonedFamiliarState
{
    public byte Active;
    public ElementalAspect Aspect;
    public Vector3 Position;
    public Vector3 Velocity;
    public float Health;
    public float MaxHealth;
    public float ManaUpkeepPerSecond;
    public ulong SpawnMicroTick;
}

/// <summary>
/// Unmanaged enemy elemental ward and counter-play reaction state.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct EnemyWardReactionState
{
    public byte Active;
    public ElementalAspect WardElement;
    public float WardStrength;
    public CounterPlayState State;
    public ulong StateTicksRemaining;
    public byte AlarmRaised;
}

/// <summary>
/// Lock-free unmanaged snapshot emitted by <see cref="Phase10BElementalMagicEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ElementalMagicSnapshot
{
    public byte IsLevitating;
    public float LevitationVerticalVelocity;
    public float Mana;
    public float MaxMana;
    public RunicAnchorState Anchor;
    public SummonedFamiliarState Familiar;
    public EnemyWardReactionState NearestEnemyWard;
    public int ActiveIceWallCount;
    public ElementalAspect ActivePlayerElement;
    public ulong LastMicroTick;
}

/// <summary>
/// Pure C# 60 Hz elemental spellcraft engine governing aether levitation, runic Mark/Recall anchors,
/// transient solid-ice voxel walls, hovering elemental familiars, and deterministic enemy ward counter-play.
/// Guarantees zero heap allocations during steady-state <see cref="Step"/> execution.
/// </summary>
public sealed class Phase10BElementalMagicEngine
{
    public const float FixedDt = 1.0f / 60.0f;
    public const int MaxIceWallBlocks = 128;

    private const float MinLevitationStartMana = 5.0f;
    private const float LevitationManaDrainPerSecond = 8.0f;
    private const float LevitationAscentVelocity = 2.4f;
    private const float MarkAnchorManaCost = 15.0f;
    private const float RecallAnchorManaCost = 25.0f;
    private const float IceWallManaCost = 15.0f;
    private const float SummonFamiliarManaCost = 20.0f;
    private const float FamiliarDefaultHealth = 60.0f;
    private const float FamiliarDefaultUpkeepPerSecond = 2.0f;
    private const float PassiveManaRegenPerSecond = 6.0f;
    private const float MaxWardMitigation = 0.85f;
    private const ushort GlacialIceTemperatureK = 263;

    private readonly IceWallBlockEntry[] _iceWallEntries = new IceWallBlockEntry[MaxIceWallBlocks];
    private readonly Voxel[] _iceWallPreviousVoxels = new Voxel[MaxIceWallBlocks];
    private ElementalMagicSnapshot _snapshot;

    public Phase10BElementalMagicEngine(float maxMana = 100f)
    {
        float safeMaxMana = float.IsFinite(maxMana) && maxMana > 0f
            ? Math.Clamp(maxMana, 1.0f, 1_000_000.0f)
            : 100.0f;

        _snapshot = new ElementalMagicSnapshot
        {
            MaxMana = safeMaxMana,
            Mana = safeMaxMana,
            ActivePlayerElement = ElementalAspect.None
        };
    }

    public ElementalMagicSnapshot Snapshot => _snapshot;

    /// <summary>
    /// Enables or disables aether levitation. Requires minimum mana to engage and auto-disengages at zero mana.
    /// </summary>
    public bool TryToggleLevitation(bool enable)
    {
        if (!enable)
        {
            _snapshot.IsLevitating = 0;
            _snapshot.LevitationVerticalVelocity = 0.0f;
            return true;
        }

        if (!float.IsFinite(_snapshot.Mana) || _snapshot.Mana < MinLevitationStartMana)
        {
            _snapshot.IsLevitating = 0;
            _snapshot.LevitationVerticalVelocity = 0.0f;
            return false;
        }

        _snapshot.IsLevitating = 1;
        _snapshot.LevitationVerticalVelocity = LevitationAscentVelocity;
        return true;
    }

    /// <summary>
    /// Binds a runic recall anchor at <paramref name="heroPos"/> if coordinates are finite and mana is sufficient.
    /// </summary>
    public bool TryBindMarkAnchor(Vector3 heroPos, VoxelWorld world, ulong microTickIndex)
    {
        if (world is null || !IsFinite(heroPos))
        {
            return false;
        }

        if (!float.IsFinite(_snapshot.Mana) || _snapshot.Mana < MarkAnchorManaCost)
        {
            return false;
        }

        _snapshot.Mana -= MarkAnchorManaCost;
        _snapshot.Anchor = new RunicAnchorState
        {
            IsBound = 1,
            WorldPos = heroPos,
            BoundMicroTick = microTickIndex
        };
        _snapshot.LastMicroTick = microTickIndex;
        return true;
    }

    /// <summary>
    /// Consumes mana and returns the bound runic anchor world position for player-earned recall travel.
    /// </summary>
    public bool TryRecallToAnchor(out Vector3 recalledPos, ulong microTickIndex)
    {
        if (_snapshot.Anchor.IsBound == 0 ||
            !IsFinite(_snapshot.Anchor.WorldPos) ||
            !float.IsFinite(_snapshot.Mana) ||
            _snapshot.Mana < RecallAnchorManaCost)
        {
            recalledPos = default;
            return false;
        }

        _snapshot.Mana -= RecallAnchorManaCost;
        recalledPos = _snapshot.Anchor.WorldPos;
        _snapshot.LastMicroTick = microTickIndex;
        return true;
    }

    /// <summary>
    /// Conjures a temporary wall of real <see cref="MaterialId.SolidIce"/> voxels perpendicular to
    /// <paramref name="heroForward"/>, replacing only air or non-solid cells and recording prior state for expiry.
    /// </summary>
    public int TryConjureIceWall(
        VoxelWorld world,
        Vector3 heroPos,
        Vector3 heroForward,
        int width,
        int height,
        ulong durationTicks,
        ulong microTickIndex)
    {
        if (world is null || !IsFinite(heroPos) || !IsFinite(heroForward))
        {
            return 0;
        }

        if (width <= 0 || height <= 0 || durationTicks == 0)
        {
            return 0;
        }

        if (!float.IsFinite(_snapshot.Mana) || _snapshot.Mana < IceWallManaCost)
        {
            return 0;
        }

        Vector3 forwardXZ = new(heroForward.X, 0.0f, heroForward.Z);
        if (forwardXZ.LengthSquared() < 1e-6f)
        {
            forwardXZ = new Vector3(0.0f, 0.0f, -1.0f);
        }
        else
        {
            forwardXZ = Vector3.Normalize(forwardXZ);
        }

        Vector3 rightXZ = Vector3.Normalize(new Vector3(-forwardXZ.Z, 0.0f, forwardXZ.X));
        Vector3 wallCenter = heroPos + (forwardXZ * 2.5f);

        int clampedWidth = Math.Min(width, 32);
        int clampedHeight = Math.Min(height, 16);
        int startW = -(clampedWidth / 2);
        int baseY = (int)MathF.Floor(heroPos.Y);
        ulong expireTick = microTickIndex <= ulong.MaxValue - durationTicks
            ? microTickIndex + durationTicks
            : ulong.MaxValue;

        int placed = 0;
        Voxel iceVoxel = Voxel.CreateSolid(MaterialId.SolidIce, temperatureK: GlacialIceTemperatureK);

        for (int h = 0; h < clampedHeight; h++)
        {
            int vy = baseY + h;
            for (int wi = 0; wi < clampedWidth; wi++)
            {
                int wOffset = startW + wi;
                Vector3 samplePos = wallCenter + (rightXZ * wOffset);
                int vx = (int)MathF.Floor(samplePos.X);
                int vz = (int)MathF.Floor(samplePos.Z);

                if (HasActiveIceWallEntryAt(vx, vy, vz))
                {
                    continue;
                }

                Voxel existing = world.GetVoxel(vx, vy, vz);
                if (existing.IsSolid)
                {
                    continue;
                }

                int slot = FindFreeIceWallSlot();
                if (slot < 0)
                {
                    break;
                }

                if (!world.SetVoxel(vx, vy, vz, iceVoxel))
                {
                    continue;
                }

                _iceWallEntries[slot] = new IceWallBlockEntry
                {
                    X = vx,
                    Y = vy,
                    Z = vz,
                    ExpireMicroTick = expireTick,
                    PreviousMaterialId = (byte)existing.Material,
                    Active = 1
                };
                _iceWallPreviousVoxels[slot] = existing;
                placed++;
            }
        }

        if (placed > 0)
        {
            _snapshot.Mana = Math.Max(0.0f, _snapshot.Mana - IceWallManaCost);
            _snapshot.ActiveIceWallCount = CountActiveIceWallEntries();
            _snapshot.LastMicroTick = microTickIndex;
        }

        return placed;
    }

    /// <summary>
    /// Summons a hovering elemental familiar construct with bounded health and continuous mana upkeep.
    /// </summary>
    public bool TrySummonFamiliar(ElementalAspect aspect, Vector3 spawnPos, ulong microTickIndex)
    {
        ElementalAspect safeAspect = SanitizeAspect(aspect);
        if (safeAspect == ElementalAspect.None || !IsFinite(spawnPos))
        {
            return false;
        }

        if (!float.IsFinite(_snapshot.Mana) || _snapshot.Mana < SummonFamiliarManaCost)
        {
            return false;
        }

        _snapshot.Mana -= SummonFamiliarManaCost;
        _snapshot.Familiar = new SummonedFamiliarState
        {
            Active = 1,
            Aspect = safeAspect,
            Position = spawnPos,
            Velocity = Vector3.Zero,
            Health = FamiliarDefaultHealth,
            MaxHealth = FamiliarDefaultHealth,
            ManaUpkeepPerSecond = FamiliarDefaultUpkeepPerSecond,
            SpawnMicroTick = microTickIndex
        };
        _snapshot.LastMicroTick = microTickIndex;
        return true;
    }

    /// <summary>
    /// Updates the player's currently attuned elemental aspect.
    /// </summary>
    public void SetPlayerActiveElement(ElementalAspect element)
    {
        _snapshot.ActivePlayerElement = SanitizeAspect(element);
    }

    /// <summary>
    /// Advances deterministic enemy counter-play reaction based on observed player element, distance, and threat state.
    /// </summary>
    public void RegisterOrUpdateEnemyReaction(ElementalAspect observedPlayerElement, float distanceToHero, bool threatDetected)
    {
        ElementalAspect safeElement = SanitizeAspect(observedPlayerElement);
        float safeDistance = float.IsFinite(distanceToHero) ? Math.Max(0.0f, distanceToHero) : 100.0f;

        if (!threatDetected)
        {
            _snapshot.NearestEnemyWard = new EnemyWardReactionState
            {
                Active = 0,
                WardElement = ElementalAspect.None,
                WardStrength = 0.0f,
                State = CounterPlayState.Idle,
                StateTicksRemaining = 0,
                AlarmRaised = 0
            };
            return;
        }

        ref EnemyWardReactionState ward = ref _snapshot.NearestEnemyWard;
        ward.Active = 1;

        if (safeElement != ElementalAspect.None)
        {
            ward.WardElement = safeElement;
        }

        switch (ward.State)
        {
            case CounterPlayState.Idle:
                ward.State = CounterPlayState.CastingWard;
                ward.WardStrength = safeElement != ElementalAspect.None ? 0.50f : 0.25f;
                ward.StateTicksRemaining = 30;
                ward.AlarmRaised = 0;
                break;

            case CounterPlayState.CastingWard:
                ward.WardStrength = Math.Clamp(Math.Max(ward.WardStrength, 0.55f), 0.0f, MaxWardMitigation);
                if (safeDistance <= 12.0f)
                {
                    ward.State = CounterPlayState.RaisingAlarm;
                    ward.AlarmRaised = 1;
                    ward.StateTicksRemaining = 30;
                }
                break;

            case CounterPlayState.RaisingAlarm:
                ward.AlarmRaised = 1;
                ward.WardStrength = Math.Clamp(Math.Max(ward.WardStrength, 0.65f), 0.0f, MaxWardMitigation);
                if (safeDistance <= 10.0f || ward.StateTicksRemaining == 0)
                {
                    ward.State = CounterPlayState.CounterStrike;
                    ward.StateTicksRemaining = 45;
                }
                break;

            case CounterPlayState.CounterStrike:
                ward.AlarmRaised = 1;
                ward.WardStrength = Math.Clamp(Math.Max(ward.WardStrength, 0.70f), 0.0f, MaxWardMitigation);
                if (ward.StateTicksRemaining == 0)
                {
                    ward.State = safeDistance <= 10.0f ? CounterPlayState.CounterStrike : CounterPlayState.CastingWard;
                    ward.StateTicksRemaining = 30;
                }
                break;

            default:
                ward.State = CounterPlayState.CastingWard;
                ward.WardStrength = 0.50f;
                ward.StateTicksRemaining = 30;
                break;
        }
    }

    /// <summary>
    /// Computes finite mitigated damage against an active enemy ward matching <paramref name="damageElement"/>.
    /// </summary>
    public float ComputeMitigatedDamage(float incomingDamage, ElementalAspect damageElement)
    {
        if (!float.IsFinite(incomingDamage) || incomingDamage <= 0.0f)
        {
            return 0.0f;
        }

        ElementalAspect safeElement = SanitizeAspect(damageElement);
        if (_snapshot.NearestEnemyWard.Active != 0 &&
            safeElement != ElementalAspect.None &&
            _snapshot.NearestEnemyWard.WardElement == safeElement)
        {
            float strength = float.IsFinite(_snapshot.NearestEnemyWard.WardStrength)
                ? Math.Clamp(_snapshot.NearestEnemyWard.WardStrength, 0.0f, MaxWardMitigation)
                : 0.0f;
            float mitigated = incomingDamage * (1.0f - strength);
            return float.IsFinite(mitigated) && mitigated > 0.0f ? mitigated : 0.0f;
        }

        return incomingDamage;
    }

    /// <summary>
    /// Advances all elemental spellcraft systems by one deterministic 60 Hz micro-tick with zero heap allocations.
    /// </summary>
    public void Step(VoxelWorld world, Vector3 heroPos, ulong microTickIndex)
    {
        Vector3 safeHeroPos = IsFinite(heroPos) ? heroPos : Vector3.Zero;

        _snapshot.LastMicroTick = microTickIndex;
        _snapshot.MaxMana = float.IsFinite(_snapshot.MaxMana) && _snapshot.MaxMana >= 1.0f
            ? _snapshot.MaxMana
            : 100.0f;
        _snapshot.Mana = float.IsFinite(_snapshot.Mana)
            ? Math.Clamp(_snapshot.Mana, 0.0f, _snapshot.MaxMana)
            : 0.0f;

        StepLevitation();
        StepFamiliar(safeHeroPos);
        StepManaRegeneration();
        StepIceWalls(world, microTickIndex);
        StepEnemyWardReaction();
        ClampSnapshotFiniteValues();
    }

    private void StepLevitation()
    {
        if (_snapshot.IsLevitating == 0)
        {
            _snapshot.LevitationVerticalVelocity = 0.0f;
            return;
        }

        _snapshot.Mana -= LevitationManaDrainPerSecond * FixedDt;
        if (_snapshot.Mana <= 0.0f)
        {
            _snapshot.Mana = 0.0f;
            _snapshot.IsLevitating = 0;
            _snapshot.LevitationVerticalVelocity = 0.0f;
            return;
        }

        float currentVy = float.IsFinite(_snapshot.LevitationVerticalVelocity)
            ? _snapshot.LevitationVerticalVelocity
            : 0.0f;
        _snapshot.LevitationVerticalVelocity = currentVy + ((LevitationAscentVelocity - currentVy) * 0.25f);
    }

    private void StepFamiliar(Vector3 safeHeroPos)
    {
        if (_snapshot.Familiar.Active == 0)
        {
            return;
        }

        float upkeep = float.IsFinite(_snapshot.Familiar.ManaUpkeepPerSecond)
            ? Math.Max(0.0f, _snapshot.Familiar.ManaUpkeepPerSecond)
            : FamiliarDefaultUpkeepPerSecond;

        _snapshot.Mana -= upkeep * FixedDt;
        if (_snapshot.Mana <= 0.0f)
        {
            _snapshot.Mana = 0.0f;
            _snapshot.Familiar = default;
            return;
        }

        if (!IsFinite(_snapshot.Familiar.Position))
        {
            _snapshot.Familiar.Position = safeHeroPos;
        }

        if (!IsFinite(_snapshot.Familiar.Velocity))
        {
            _snapshot.Familiar.Velocity = Vector3.Zero;
        }

        Vector3 hoverTarget = safeHeroPos + new Vector3(1.25f, 1.65f, -1.0f);
        Vector3 toTarget = hoverTarget - _snapshot.Familiar.Position;
        Vector3 desiredVel = toTarget * 3.5f;

        const float MaxHoverSpeed = 12.0f;
        float speedSq = desiredVel.LengthSquared();
        if (speedSq > MaxHoverSpeed * MaxHoverSpeed)
        {
            desiredVel *= MaxHoverSpeed / MathF.Sqrt(speedSq);
        }

        _snapshot.Familiar.Velocity = Vector3.Lerp(_snapshot.Familiar.Velocity, desiredVel, 0.25f);
        _snapshot.Familiar.Position += _snapshot.Familiar.Velocity * FixedDt;
    }

    private void StepManaRegeneration()
    {
        if (_snapshot.IsLevitating == 0 && _snapshot.Familiar.Active == 0)
        {
            _snapshot.Mana = Math.Min(_snapshot.MaxMana, _snapshot.Mana + (PassiveManaRegenPerSecond * FixedDt));
        }
    }

    private void StepIceWalls(VoxelWorld world, ulong microTickIndex)
    {
        int activeCount = 0;

        for (int i = 0; i < _iceWallEntries.Length; i++)
        {
            if (_iceWallEntries[i].Active == 0)
            {
                continue;
            }

            if (microTickIndex >= _iceWallEntries[i].ExpireMicroTick)
            {
                if (world is not null)
                {
                    world.SetVoxel(
                        _iceWallEntries[i].X,
                        _iceWallEntries[i].Y,
                        _iceWallEntries[i].Z,
                        _iceWallPreviousVoxels[i]);
                }

                _iceWallEntries[i] = default;
                _iceWallPreviousVoxels[i] = default;
            }
            else
            {
                activeCount++;
            }
        }

        _snapshot.ActiveIceWallCount = activeCount;
    }

    private void StepEnemyWardReaction()
    {
        if (_snapshot.NearestEnemyWard.Active == 0)
        {
            return;
        }

        ref EnemyWardReactionState ward = ref _snapshot.NearestEnemyWard;
        ward.WardStrength = float.IsFinite(ward.WardStrength)
            ? Math.Clamp(ward.WardStrength, 0.0f, MaxWardMitigation)
            : 0.0f;

        if (ward.StateTicksRemaining == 0)
        {
            return;
        }

        ward.StateTicksRemaining--;
        if (ward.StateTicksRemaining > 0)
        {
            return;
        }

        switch (ward.State)
        {
            case CounterPlayState.CastingWard:
                ward.State = CounterPlayState.RaisingAlarm;
                ward.AlarmRaised = 1;
                ward.StateTicksRemaining = 30;
                break;

            case CounterPlayState.RaisingAlarm:
                ward.State = CounterPlayState.CounterStrike;
                ward.AlarmRaised = 1;
                ward.StateTicksRemaining = 45;
                break;

            case CounterPlayState.CounterStrike:
                ward.State = CounterPlayState.CastingWard;
                ward.StateTicksRemaining = 30;
                break;
        }
    }

    private void ClampSnapshotFiniteValues()
    {
        _snapshot.Mana = float.IsFinite(_snapshot.Mana)
            ? Math.Clamp(_snapshot.Mana, 0.0f, _snapshot.MaxMana)
            : 0.0f;

        if (!float.IsFinite(_snapshot.LevitationVerticalVelocity))
        {
            _snapshot.LevitationVerticalVelocity = 0.0f;
        }

        if (_snapshot.Anchor.IsBound != 0 && !IsFinite(_snapshot.Anchor.WorldPos))
        {
            _snapshot.Anchor = default;
        }

        if (_snapshot.Familiar.Active != 0)
        {
            if (!float.IsFinite(_snapshot.Familiar.MaxHealth) || _snapshot.Familiar.MaxHealth <= 0.0f)
            {
                _snapshot.Familiar.MaxHealth = FamiliarDefaultHealth;
            }

            _snapshot.Familiar.Health = float.IsFinite(_snapshot.Familiar.Health)
                ? Math.Clamp(_snapshot.Familiar.Health, 0.0f, _snapshot.Familiar.MaxHealth)
                : 0.0f;

            if (!float.IsFinite(_snapshot.Familiar.ManaUpkeepPerSecond) || _snapshot.Familiar.ManaUpkeepPerSecond < 0.0f)
            {
                _snapshot.Familiar.ManaUpkeepPerSecond = FamiliarDefaultUpkeepPerSecond;
            }
        }
    }

    private bool HasActiveIceWallEntryAt(int x, int y, int z)
    {
        for (int i = 0; i < _iceWallEntries.Length; i++)
        {
            if (_iceWallEntries[i].Active != 0 &&
                _iceWallEntries[i].X == x &&
                _iceWallEntries[i].Y == y &&
                _iceWallEntries[i].Z == z)
            {
                return true;
            }
        }

        return false;
    }

    private int FindFreeIceWallSlot()
    {
        for (int i = 0; i < _iceWallEntries.Length; i++)
        {
            if (_iceWallEntries[i].Active == 0)
            {
                return i;
            }
        }

        return -1;
    }

    private int CountActiveIceWallEntries()
    {
        int count = 0;
        for (int i = 0; i < _iceWallEntries.Length; i++)
        {
            if (_iceWallEntries[i].Active != 0)
            {
                count++;
            }
        }

        return count;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsFinite(Vector3 v) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ElementalAspect SanitizeAspect(ElementalAspect aspect) =>
        (byte)aspect <= (byte)ElementalAspect.Earth ? aspect : ElementalAspect.None;
}
