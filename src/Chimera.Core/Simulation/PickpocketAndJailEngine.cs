using System;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Chimera.Core.Simulation;

public enum CriminalCaptureState : byte
{
    Free = 0,
    Hogtied = 1,
    Carried = 2,
    Jailed = 3
}

[StructLayout(LayoutKind.Sequential)]
public struct ThiefBountyRecord
{
    public ulong EntityId;
    public Vector3 Position;
    public float StolenGoldValue;
    public float RopeIntegrity01;
    public float EscapeDigProgress01;
    public CriminalCaptureState State;
    public byte Active;
}

/// <summary>
/// Pure C# Core CD-5 / CD-6 system: dynamic city pickpockets, physical rope hogtying,
/// shoulder-carry encumbrance, and voxel jail cell containment with escape/dig-out tracking.
/// Zero Godot references. Zero steady-state heap allocations.
/// </summary>
public sealed class PickpocketAndJailEngine
{
    public const int MaxCriminals = 16;
    private readonly ThiefBountyRecord[] _criminals = new ThiefBountyRecord[MaxCriminals];

    public ReadOnlySpan<ThiefBountyRecord> Criminals => _criminals;

    public int RegisterPickpocketTheft(ulong entityId, Vector3 pos, float stolenGoldValue)
    {
        for (int i = 0; i < MaxCriminals; i++)
        {
            if (_criminals[i].Active != 0) continue;
            _criminals[i] = new ThiefBountyRecord
            {
                EntityId = entityId,
                Position = pos,
                StolenGoldValue = MathF.Max(1.0f, stolenGoldValue),
                RopeIntegrity01 = 0.0f,
                EscapeDigProgress01 = 0.0f,
                State = CriminalCaptureState.Free,
                Active = 1
            };
            return i;
        }
        return -1;
    }

    public bool TryHogtie(int index, float heroProximityM)
    {
        if ((uint)index >= MaxCriminals || _criminals[index].Active == 0) return false;
        if (heroProximityM > 2.5f || _criminals[index].State != CriminalCaptureState.Free) return false;

        _criminals[index].State = CriminalCaptureState.Hogtied;
        _criminals[index].RopeIntegrity01 = 1.0f;
        return true;
    }

    public bool TryLiftToShoulder(int index, out float carryBurdenKg)
    {
        carryBurdenKg = 0.0f;
        if ((uint)index >= MaxCriminals || _criminals[index].Active == 0) return false;
        if (_criminals[index].State != CriminalCaptureState.Hogtied) return false;

        _criminals[index].State = CriminalCaptureState.Carried;
        carryBurdenKg = 72.0f;
        return true;
    }

    public bool TryLockInVoxelJail(int index, Vector3 jailCenter, float cellRadiusM, out float bountyPaid)
    {
        bountyPaid = 0.0f;
        if ((uint)index >= MaxCriminals || _criminals[index].Active == 0) return false;
        if (_criminals[index].State != CriminalCaptureState.Carried && _criminals[index].State != CriminalCaptureState.Hogtied) return false;

        _criminals[index].Position = jailCenter;
        _criminals[index].State = CriminalCaptureState.Jailed;
        _criminals[index].EscapeDigProgress01 = 0.0f;
        bountyPaid = _criminals[index].StolenGoldValue * 2.5f + 25.0f;
        return true;
    }

    public void Step(float dt, bool jailWallsIntact)
    {
        float safeDt = Math.Clamp(dt, 0.001f, 0.05f);
        for (int i = 0; i < MaxCriminals; i++)
        {
            ref var c = ref _criminals[i];
            if (c.Active == 0) continue;

            if (c.State == CriminalCaptureState.Hogtied)
            {
                c.RopeIntegrity01 = MathF.Max(0.0f, c.RopeIntegrity01 - 0.015f * safeDt);
                if (c.RopeIntegrity01 <= 0.0f) c.State = CriminalCaptureState.Free;
            }
            else if (c.State == CriminalCaptureState.Jailed)
            {
                if (!jailWallsIntact)
                {
                    c.State = CriminalCaptureState.Free;
                }
                else
                {
                    c.EscapeDigProgress01 = Math.Clamp(c.EscapeDigProgress01 + 0.008f * safeDt, 0.0f, 1.0f);
                    if (c.EscapeDigProgress01 >= 1.0f) c.State = CriminalCaptureState.Free;
                }
            }
        }
    }
}
