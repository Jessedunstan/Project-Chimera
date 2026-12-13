using System;
using Godot;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Possession;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using Chimera.Narrative;
using Chimera.Presentation.Godot.Voxel;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Flight of a possessed creature (<see cref="CreatureFlight"/>): <c>/adapt wings</c> (adaptation points), <c>/fly status</c>,
/// <c>/fly on|off</c> (debug: wings without points). The keys stay: WASD steers, Space flaps (climb), the crouch key folds
/// the wings. The wings are micro-voxels on the creature model; the HUD strip shows the flight state, the airspeed and
/// the height above the ground. The chunk streaming and the pawn draw range follow the possessed body; while its ground
/// is not loaded the idle Hero waits in place.
/// </summary>
public partial class MainWorld
{
    private const float FlightWingVoxelMeters = 0.04f;       // the micro-voxel unit of the creature models (CreatureMicroVoxelSculptor)
    private const float FlightWingTipChordFraction = 0.35f;  // model shape: the wing tip chord / the root chord
    private const float FlightWingLeadingShare = 0.3f;       // model shape: share of the chord in front of the shoulder
    private const float FlightWingStrokeAmplitudeRad = Mathf.Pi / 4f; // the flap stroke swings the wing 45 degrees up and down

    /// <summary>Worker to main thread: the last landing of an AI lizard body, its fall speed and the wing brake ticks of that fall.</summary>
    private readonly record struct AiLizardLanding(int AgentIndex, float FallSpeed, int WingBrakeTicks, ulong Tick);

    private double _possessionFlapJoules;  // simulation worker only: the flap work since /possess
    private int _aiWingBrakeTicks;         // simulation worker only: wing brake ticks of the current AI fall
    private readonly PublishedValue<AiLizardLanding> _aiLizardLanding = new();
    private bool _heroWaitsForPossessionGround; // main thread: the Hero waits until its ground chunk is loaded again

    // Main thread only: the wing model on the possessed creature's pawn node.
    private Node3D? _flightWingRoot;
    private MeshInstance3D? _flightWingLeft, _flightWingRight;
    private ulong _flightWingEntity;
    private float _flightWingPhase;

    private void HandleFlyCommand(string[] parts)
    {
        string mode = parts.Length > 1 ? parts[1].ToLowerInvariant() : "status";
        if (mode == "on") _possessionRequests.Enqueue(new PossessionRequest(PossessionRequestKind.WingsOn));
        else if (mode == "off") _possessionRequests.Enqueue(new PossessionRequest(PossessionRequestKind.WingsOff));
        else _commandChat?.AddLogMessage($"[color=#a5d6a7]🪽 Flight:[/color] {(_possessionView.Active ? FlyStatusText(in _possessionView) : "no creature is possessed. Type /possess first.")} {WingGenomeText()} Usage: /fly status, /fly on|off (debug: wings without points), /adapt wings.");
    }

    /// <summary>The possessable lizards with the wing trait in their genome (their AI brakes a fall with the wings).</summary>
    private string WingGenomeText()
    {
        var names = new System.Collections.Generic.List<string>(3);
        foreach (int slot in new[] { RedLizardSlot, WhiteLizardSlot, CyanLizardSlot })
        {
            if (slot < _creatureAgents.Length && _creatureAgents[slot].IsAlive && (_creatureAgents[slot].Traits & Chimera.Core.Ecology.Agents.CreatureGenomeTraits.Wings) != 0) names.Add(((CreatureSpeciesId)_creatureAgents[slot].SpeciesId).ToString());
        }
        return names.Count == 0 ? "No lizard has wings in its genome." : $"Wings in the genome: {string.Join(", ", names)} (under the AI the wings brake a fall).";
    }

    /// <summary>Wings as extra legs (HUD): the grip of the toe pads and of the folded wing hands against the weight with the wings.</summary>
    private string WingLegsHudText(in PossessionView v)
    {
        var s = _possession.Settings; // immutable after construction
        float pads = SurfaceCling.GripForce(v.Body.HalfExtents, s.ClingAdhesionPascals);
        float hands = SurfaceCling.GripForce(SVector3.Zero, s.ClingAdhesionPascals, v.Wings.GripAreaM2);
        return $"Wing legs: grip {pads:F0} + {hands:F0} N vs {v.Wings.Weight:F0} N (wings {v.Wings.WingMassKg:F1} kg){(v.CanCling ? "" : ", too heavy to climb")}";
    }

    /// <summary>The wing numbers of the body: area, stroke force against the weight, stall speed, climb rate and top airspeed.</summary>
    private static string WingNumbersText(WingProfile w) =>
        $"wing area {w.AreaM2:F3} m², stroke force {w.StrokeForce:F0} N against weight {w.Weight:F0} N ({(w.CanTakeOff ? "it can take off" : "too heavy to take off")}), " +
        $"stall speed {w.StallSpeed:F1} m/s, climb {w.ClimbRate:F1} m/s, top airspeed {w.TopAirspeed:F1} m/s, glide ratio {w.LiftToDrag:F0}:1, flap power {w.StrokePower:F0} W, " +
        $"wing mass {w.WingMassKg:F2} kg, wing hand grip {w.GripAreaM2:F3} m² (wings as extra legs on a wall)";

    private static string FlyStatusText(in PossessionView v) =>
        !v.State.HasWings ? $"the {v.State.Species} has no wings. /adapt wings costs {CreaturePossessionSettings.Default.WingAdaptCostPoints:F1} points (you have {v.State.AdaptationPoints:F1}). With wings: {WingNumbersText(v.Wings)}."
            : $"wings on the {v.State.Species}: {WingNumbersText(v.Wings)}. Now {v.Flight.Mode}, airspeed {v.Flight.Airspeed:F1} m/s, energy {(1f - v.Hunger) * 100f:F0}%, flap work {v.FlapJoules / 1000.0:F1} kJ since /possess.";

    private void AdaptWingsOnWorker()
    {
        AdaptOutcome outcome = _possession.TryAdaptWings();
        WingProfile w = _possession.IsActive ? _possession.WingsFor(_creatureAgents[_possession.State.AgentIndex].MassKg) : default;
        PossessionReply(outcome switch
        {
            AdaptOutcome.Adapted => $"the forelimbs of the {_possession.State.Species} became wings: {WingNumbersText(w)}. Points left {_possession.State.AdaptationPoints:F1}. An offspring keeps the wings. Space flaps, the crouch key folds.",
            AdaptOutcome.AlreadyHasTrait => $"the {_possession.State.Species} has wings already: {WingNumbersText(w)}.",
            AdaptOutcome.NotEnoughPoints => $"not enough adaptation points for wings: {_possession.State.AdaptationPoints:F1} of {_possession.Settings.WingAdaptCostPoints:F1}. Eat prey and survive to earn points.",
            _ => "no creature is possessed. Type /possess first.",
        });
    }

    private void SetWingsOnWorker(bool on)
    {
        if (!_possession.IsActive) { PossessionReply("no creature is possessed. Type /possess first."); return; }
        _possession.SetWingsForDebug(on);
        WingProfile w = _possession.WingsFor(_creatureAgents[_possession.State.AgentIndex].MassKg);
        PossessionReply(on ? $"debug: wings on the {_possession.State.Species} without points: {WingNumbersText(w)}." : $"debug: the {_possession.State.Species} has no wings now.");
    }

    /// <summary>The flight part of the HUD strip (main thread voxel reads for the height above the ground).</summary>
    private string FlightHudText(in PossessionView v)
    {
        if (!v.Wings.CanTakeOff) return $"Wings too small: lift {v.Wings.StrokeForce:F0} N < weight {v.Wings.Weight:F0} N";
        if (v.Flight.Mode == FlightMode.None) return v.Body.InFluid ? "Wings folded (water)" : "Wings: Space to take off";
        float floor = FloorTopBelow(v.Body.Position);
        string height = float.IsNaN(floor) ? "> 64 m" : $"{v.Body.Position.Y - floor:F1} m";
        return $"Flying ({v.Flight.Mode}) | airspeed {v.Flight.Airspeed:F1} m/s (stall {v.Wings.StallSpeed:F1}) | height {height}";
    }

    /// <summary>The chunk streaming centre while a creature is possessed: the creature's body (it can fly far from the Hero).</summary>
    private bool TryGetPossessionStreamingAnchor(out Vector3 anchor)
    {
        anchor = Vector3.Zero;
        if (!_possessionFollowOn || !_possessionView.Active) return false;
        SVector3 p = _possessionView.Body.Position;
        anchor = new Vector3(p.X, p.Y, p.Z);
        return true;
    }

    /// <summary>
    /// Main thread, in the Hero step (under the Hero lock): true while a collision chunk of the idle Hero is not loaded during
    /// a possession (the streaming follows the creature), and after it until that chunk is loaded again. Then the Hero waits.
    /// The rule is the one of every body (<see cref="BodyChunkResidency"/>).
    /// </summary>
    private bool HeroWaitsForPossessionGround()
    {
        if (!_possessionFollowOn && !_heroWaitsForPossessionGround) return false;
        _heroWaitsForPossessionGround = BodyChunkResidency.MustWait(_voxelWorld, in _heroKinematicBody);
        return _heroWaitsForPossessionGround;
    }

    /// <summary>
    /// Simulation worker: the collider step of an AI lizard body (the caller skips it while the body waits for its chunks,
    /// <see cref="BodyChunkResidency"/>). A body with the wing trait in its genome brakes a fall with its wings
    /// (<see cref="CreatureWingAi"/>); else the collider step with the AI input. The last landing is published.
    /// </summary>
    private void StepAiLizardBody(int agentIndex, ref KinematicBodyState body, in KinematicInput input, float bodyDryMassKg)
    {
        bool airborne = !body.IsGrounded;
        float fallSpeed = -body.Velocity.Y;
        bool braked = agentIndex >= 0 && agentIndex < _creatureAgents.Length &&
            CreatureWingAi.TryBrakeFall(_voxelWorld, ref body, ref _creatureAgents[agentIndex], input.MoveDirection, _possession.Settings, _stratigraphy, out _);
        if (!braked) AabbVoxelCollider.Step(_voxelWorld, ref body, in input, _stratigraphy, bodyDryMassKg: bodyDryMassKg);
        if (braked) _aiWingBrakeTicks++;
        if (airborne && body.IsGrounded)
        {
            _aiLizardLanding.Publish(new AiLizardLanding(agentIndex, fallSpeed, _aiWingBrakeTicks, _currentSimMicroTick));
            _aiWingBrakeTicks = 0;
        }
    }

    /// <summary>
    /// The wings of the possessed body as micro-voxels on its creature model: folded on the ground, spread in a glide,
    /// beating while it flaps. Model size: the span and chord sliders x the species stature (the pawn node scale is the
    /// body size, so the wings have the span and chord of <see cref="WingProfile"/> in the world). Main thread only.
    /// </summary>
    private void UpdatePossessedWingModel(in PossessionView v)
    {
        // The pawns are drawn around the viewer: the possessed body when it is far from the Hero.
        if (_voxelPresentation != null) _voxelPresentation.PawnViewCentre = v.Active ? v.Body.Position : null;
        bool show = v.Active && v.State.HasWings;
        Node3D? pawn = null;
        if (show && _voxelPresentation != null && _voxelPresentation.TryGetPawnNode(v.State.EntityId, out Node3D? node) && node != null && IsInstanceValid(node)) pawn = node;
        if (pawn == null || _flightWingRoot == null || !IsInstanceValid(_flightWingRoot) || _flightWingRoot.GetParent() != pawn || _flightWingEntity != v.State.EntityId)
        {
            if (_flightWingRoot != null && IsInstanceValid(_flightWingRoot)) _flightWingRoot.QueueFree();
            _flightWingRoot = null;
            if (pawn == null) return;
            BuildWingModel(pawn, v.State.Species, v.State.TrueColorRgb);
            _flightWingEntity = v.State.EntityId;
        }

        float halfSpan = 0.5f * _possession.Settings.WingSpanPerBodyHeight * v.Profile.BodyHeight; // m in the world
        float flap = 0f;
        if (v.Flight.Mode == FlightMode.Flapping && halfSpan > 0f)
        {
            // The wing tip moves at the stroke air speed: frequency = V_s / (4 x amplitude x half span).
            float hz = v.Wings.StrokeAirspeed / (4f * FlightWingStrokeAmplitudeRad * halfSpan);
            _flightWingPhase = Mathf.PosMod(_flightWingPhase + (Mathf.Tau * hz * (float)GetProcessDeltaTime()), Mathf.Tau);
            flap = FlightWingStrokeAmplitudeRad * Mathf.Sin(_flightWingPhase);
        }
        bool spread = v.Flight.Mode is FlightMode.Flapping or FlightMode.Gliding or FlightMode.Stalled;
        PoseWing(_flightWingRight!, 1f, spread, flap);
        PoseWing(_flightWingLeft!, -1f, spread, flap);
    }

    /// <summary>Spread: the wing out to the side, the flap angle about the body axis. Folded: the wing back along the flank, half its span.</summary>
    private static void PoseWing(MeshInstance3D wing, float side, bool spread, float flap)
    {
        wing.Basis = spread
            ? new Basis(Vector3.Back, side * flap)
            : new Basis(Vector3.Up, side * Mathf.Pi * 0.5f) * new Basis(Vector3.Back, side * FlightWingStrokeAmplitudeRad * 0.5f);
        wing.Scale = spread ? Vector3.One : new Vector3(0.5f, 1f, 1f);
    }

    private void BuildWingModel(Node3D pawn, CreatureSpeciesId species, SVector3 trueColor)
    {
        var s = _possession.Settings;
        float stature = CreatureSpeciesCatalog.GetRecord(species).AdultStatureMeters;
        float halfSpan = 0.5f * s.WingSpanPerBodyHeight * stature; // model units (the node scale is the body size)
        float chord = s.WingChordPerBodyHeight * stature;
        _flightWingRoot = new Node3D { Name = "PossessionWings" };
        pawn.AddChild(_flightWingRoot);
        // The shoulders: on the top of the lizard torso (x ±3.5, y 5.5 micro-voxels), over the front legs (z 3).
        const float shoulderX = 3.5f * FlightWingVoxelMeters, shoulderY = 5.5f * FlightWingVoxelMeters, shoulderZ = 3f * FlightWingVoxelMeters;
        _flightWingRight = new MeshInstance3D { Name = "WingRight", Mesh = VoxelToolMeshBuilder.BuildMesh(WingVoxels(1f, halfSpan, chord, trueColor)), Position = new Vector3(shoulderX, shoulderY, shoulderZ) };
        _flightWingLeft = new MeshInstance3D { Name = "WingLeft", Mesh = VoxelToolMeshBuilder.BuildMesh(WingVoxels(-1f, halfSpan, chord, trueColor)), Position = new Vector3(-shoulderX, shoulderY, shoulderZ) };
        _flightWingRoot.AddChild(_flightWingRight);
        _flightWingRoot.AddChild(_flightWingLeft);
    }

    /// <summary>One wing membrane of micro-voxels from the shoulder (x = 0) out to the tip, the chord tapering; a bone along the leading edge.</summary>
    private static ToolMicroVoxel[] WingVoxels(float side, float halfSpan, float chord, SVector3 trueColor)
    {
        const float u = FlightWingVoxelMeters;
        int spanCells = Mathf.Max(1, Mathf.RoundToInt(halfSpan / u));
        uint membrane = PackRgb(trueColor * 0.55f, 255);
        uint bone = PackRgb(trueColor * 0.9f, 255);
        var voxels = new System.Collections.Generic.List<ToolMicroVoxel>(spanCells * 16);
        for (int i = 0; i < spanCells; i++)
        {
            float t = (i + 0.5f) / spanCells;
            float c = chord * (1f - ((1f - FlightWingTipChordFraction) * t));
            int chordCells = Mathf.Max(1, Mathf.RoundToInt(c / u));
            float lead = FlightWingLeadingShare * c;
            for (int j = 0; j < chordCells; j++)
            {
                bool edge = j == 0;
                voxels.Add(new ToolMicroVoxel(
                    new System.Numerics.Vector3(side * (i + 0.5f) * u, 0f, lead - ((j + 0.5f) * u)),
                    new System.Numerics.Vector3(u, u * (edge ? 0.8f : 0.3f), u),
                    edge ? bone : membrane,
                    edge ? Chimera.Core.Macro.Materials.MaterialId.Bone : Chimera.Core.Macro.Materials.MaterialId.FloraSporeCap));
            }
        }
        return voxels.ToArray();
    }

    private static uint PackRgb(SVector3 rgb, byte alpha) =>
        ((uint)alpha << 24) | ((uint)(Mathf.Clamp(rgb.X, 0f, 1f) * 255f) << 16) | ((uint)(Mathf.Clamp(rgb.Y, 0f, 1f) * 255f) << 8) | (uint)(Mathf.Clamp(rgb.Z, 0f, 1f) * 255f);
}
