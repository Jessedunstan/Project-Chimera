using System;
using System.Collections.Generic;
using Godot;
using Chimera.Core.Macro.Economy;
using Chimera.Core.Presentation;
using Chimera.Presentation.Godot.Voxel;
using SVector3 = System.Numerics.Vector3;
using SVector4 = System.Numerics.Vector4;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Bodies of the market model: each frame the main thread reads under <see cref="_economyLock"/> where the model puts its
/// merchants (<see cref="MarketBodies.Collect"/>) and draws each with the humanoid voxel rig of the other pawns
/// (<see cref="HumanoidVoxelRigNode"/>, the same <see cref="PawnRenderState"/> path). A storekeeper stands behind the counter
/// of its store while it is at home; on a trip the store is empty. A wandering mage stands at the market where it stays and
/// walks the straight road to the next one. The clothing tint shows the trade (the goods of the store) or the mage robe. A
/// trade near a storekeeper is a trade inside its store (the store's market); near a standing mage, a trade at its market.
/// </summary>
public partial class MainWorld
{
    private const int MarketBodyCapacity = 32;          // buffer capacity: bodies drawn at the same time
    private const float MarketBodyDrawRangeM = 65f;     // the pawn draw range of VoxelWorldPresentation.SyncPawns
    private const float MarketBodyDrawHeightM = 35f;
    private const float MarketBodyStrideM = 1.3f;       // rig stride for the walk swing (legs 0.65 m)
    private const int MarketBodyClimbLimit = 48;        // voxels: the highest climb from the terrain noise to a free standing gap
    private const ulong MarketBodyEntityBase = 0x4D42_0000_0000UL; // pawn entity ids of market bodies (not simulation ids)

    private static readonly SVector4 MageRobeRgba = new(0.36f, 0.20f, 0.62f, 1f);

    private readonly MarketBody[] _marketBodies = new MarketBody[MarketBodyCapacity];
    private readonly List<HumanoidVoxelRigNode> _marketBodyRigs = new();
    private readonly int[] _marketBodyLabelKeys = new int[MarketBodyCapacity];
    private readonly float[] _marketBodyWalkPhase = new float[MarketBodyCapacity];
    private readonly Vector3[] _marketBodyLastPos = new Vector3[MarketBodyCapacity];
    private readonly string[] _marketBodyLabels = new string[MarketBodyCapacity];
    private readonly SVector4[] _marketBodyTints = new SVector4[MarketBodyCapacity];
    private Func<int, int, int>? _marketBodyFeet;
    private int _marketBodyCount;                       // main thread: bodies of the last frame
    private double _marketBodyMsSum;                    // main thread: cost of the updates (mean for the proof)
    private long _marketBodyFrames;

    /// <summary>Main thread, each frame: the bodies where the model puts the merchants.</summary>
    private void UpdateMarketBodies()
    {
        if (_marketWorld == null || _cameraController == null) return;
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        _marketBodyFeet ??= MarketBodyFeet;
        int n;
        lock (_economyLock)
        {
            n = MarketBodies.Collect(_marketWorld.Economy, _merchantStores, _marketWorld.Economy.LastTick, _marketBodyFeet, _marketBodies);
            for (int i = 0; i < n; i++) RefreshMarketBodyLabel(i);
        }
        _marketBodyCount = n;
        var hero = _cameraController.HeroPosition;
        for (int i = 0; i < n; i++)
        {
            var b = _marketBodies[i];
            var rig = MarketBodyRig(i);
            var pos = new Vector3(b.X, b.Y, b.Z);
            float dx = pos.X - hero.X, dz = pos.Z - hero.Z;
            rig.Visible = (dx * dx) + (dz * dz) <= MarketBodyDrawRangeM * MarketBodyDrawRangeM && MathF.Abs(pos.Y - hero.Y) <= MarketBodyDrawHeightM;
            if (!rig.Visible) continue;
            float moved = pos.DistanceTo(_marketBodyLastPos[i]);
            _marketBodyLastPos[i] = pos;
            if (b.Walking && moved < MarketBodyStrideM) _marketBodyWalkPhase[i] = (_marketBodyWalkPhase[i] + (moved / MarketBodyStrideM * MathF.Tau)) % MathF.Tau;
            float swing = b.Walking ? MathF.Sin(_marketBodyWalkPhase[i]) * (MathF.PI / 6f) : 0f;
            // A standing mage turns to the Hero; a storekeeper looks over its counter; a walking mage looks along the road.
            float yaw = b.Kind == MarketBodyKind.Mage && !b.Walking ? MathF.Atan2(-(hero.X - pos.X), -(hero.Z - pos.Z)) : b.YawRad;
            var state = new PawnRenderState(
                EntityId: MarketBodyEntityBase + (ulong)b.Merchant,
                Position: new SVector3(b.X, b.Y, b.Z),
                RotationEuler: new SVector3(0f, yaw, 0f),
                Scale: SVector3.One,
                BaseColor: _marketBodyTints[i],
                BioluminescenceIntensity: 0f,
                StressLevel: 0f,
                IsInMentalBreak: false,
                LegSwingAngleRad: swing,
                ArmSwingAngleRad: -swing,
                IsHumanoid: true);
            rig.UpdateFromRenderState(in state);
        }
        for (int i = n; i < _marketBodyRigs.Count; i++) _marketBodyRigs[i].Visible = false;
        _marketBodyMsSum += (System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        _marketBodyFrames++;
    }

    /// <summary>
    /// Feet height of a body on column (x, z): the first gap of two non-solid voxels at or above the terrain surface. The
    /// voxel world can stand higher than the terrain noise (a depot, a shelter, raised ground); a column not loaded yet gives the noise height.
    /// </summary>
    private int MarketBodyFeet(int x, int z)
    {
        int y = Math.Max(_stratigraphy.GetSurfaceElevation(x, z), (int)_config.WaterSeaLevelY) + 1;
        for (int up = 0; up < MarketBodyClimbLimit && (_voxelWorld.GetVoxel(x, y, z).IsSolid || _voxelWorld.GetVoxel(x, y + 1, z).IsSolid); up++) y++;
        return y;
    }

    private HumanoidVoxelRigNode MarketBodyRig(int i)
    {
        while (_marketBodyRigs.Count <= i)
        {
            var rig = new HumanoidVoxelRigNode { Name = $"MarketBody_{_marketBodyRigs.Count}" };
            AddChild(rig);
            _marketBodyRigs.Add(rig);
            _marketBodyLabelKeys[_marketBodyRigs.Count - 1] = -1;
        }
        return _marketBodyRigs[i];
    }

    /// <summary>Under the economy lock: a new label when the body slot shows another merchant or state (no string each frame).</summary>
    private void RefreshMarketBodyLabel(int i)
    {
        var b = _marketBodies[i];
        int key = (b.Merchant * 4) + (b.Walking ? 2 : 0) + (int)b.Kind;
        var rig = MarketBodyRig(i);
        if (_marketBodyLabelKeys[i] == key) return;
        _marketBodyLabelKeys[i] = key;
        var e = _marketWorld!.Economy;
        if (b.Kind == MarketBodyKind.Storekeeper)
        {
            var t = _merchantStores!.Plan(b.Store).Traits;
            _marketBodyTints[i] = TradeTint(t.Trade);
            _marketBodyLabels[i] = $"Merchant #{b.Merchant}: {t.Trade}{(t.HasSecondGood ? " + " + t.SecondGood : "")}";
            rig.UpdateThoughtBubble("🏪", _marketBodyLabels[i], 0.8f, false);
        }
        else
        {
            _marketBodyTints[i] = MageRobeRgba;
            _marketBodyLabels[i] = b.Walking ? $"Mage #{b.Merchant}, on the road to {e.Markets[b.Market].Name}" : $"Mage #{b.Merchant}: rune stones";
            rig.UpdateThoughtBubble("🔮", _marketBodyLabels[i], 0.8f, false);
        }
        _marketBodyLastPos[i] = new Vector3(b.X, b.Y, b.Z);
    }

    /// <summary>The clothing tint of a storekeeper: the colour of its trade good.</summary>
    private static SVector4 TradeTint(MarketGood good) => good switch
    {
        MarketGood.Grain => new SVector4(0.85f, 0.70f, 0.25f, 1f),
        MarketGood.Timber => new SVector4(0.50f, 0.32f, 0.16f, 1f),
        MarketGood.Stone => new SVector4(0.55f, 0.55f, 0.58f, 1f),
        MarketGood.Metal => new SVector4(0.35f, 0.40f, 0.48f, 1f),
        MarketGood.Gems => new SVector4(0.15f, 0.60f, 0.55f, 1f),
        MarketGood.Fish => new SVector4(0.20f, 0.45f, 0.70f, 1f),
        MarketGood.WaterGear => new SVector4(0.15f, 0.55f, 0.45f, 1f),
        _ => MageRobeRgba
    };

    /// <summary>Main thread (proof): the body of a merchant in the last frame, and its rig.</summary>
    private bool TryGetMarketBody(int merchant, out MarketBody body, out HumanoidVoxelRigNode? rig)
    {
        for (int i = 0; i < _marketBodyCount; i++)
        {
            if (_marketBodies[i].Merchant != merchant) continue;
            body = _marketBodies[i];
            rig = i < _marketBodyRigs.Count ? _marketBodyRigs[i] : null;
            return true;
        }
        body = default;
        rig = null;
        return false;
    }
}
