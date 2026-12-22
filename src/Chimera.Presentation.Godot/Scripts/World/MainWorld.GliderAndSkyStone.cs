using Chimera.Core.Physics;
using Chimera.Core.Physics.Traversal;
using Godot;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation-layer bridge for Pillar 7A.R2/R3/CD-2:
/// - Thermal gliding &amp; shuttered Magnetic Sky-Stone Lift Harnesses (<c>/test glide_skystone</c>).
/// - Lattice elemental injection (<see cref="BallisticElementalCoupler"/>).
/// </summary>
public partial class MainWorld
{
    private ThermalGliderHarnessState _heroGliderState = new()
    {
        BodyMassKg = 75.0f,
        SkyStoneBallastKg = 14.0f,
        ShutterOpen01 = 0.0f,
        WingAreaM2 = 6.5f,
        IsGliderDeployed = 0,
        HasSkyStoneHarnessUnlocked = 0,
    };

    public ThermalGliderHarnessState HeroGliderState => _heroGliderState;

    public void ConfigureHeroSkyStoneHarness(bool unlocked, float skyStoneBallastKg, float shutterOpen01)
    {
        _heroGliderState.HasSkyStoneHarnessUnlocked = unlocked ? (byte)1 : (byte)0;
        _heroGliderState.SkyStoneBallastKg = Mathf.Max(0.0f, skyStoneBallastKg);
        _heroGliderState.ShutterOpen01 = Mathf.Clamp(shutterOpen01, 0.0f, 1.0f);
    }

    public void StepHeroThermalGliderTick(global::Godot.Vector3 position, global::Godot.Vector3 velocity, bool gliderDeployed, float dt)
    {
        _heroGliderState.Position = new System.Numerics.Vector3(position.X, position.Y, position.Z);
        _heroGliderState.Velocity = new System.Numerics.Vector3(velocity.X, velocity.Y, velocity.Z);
        _heroGliderState.IsGliderDeployed = gliderDeployed ? (byte)1 : (byte)0;

        var env = _snapshotBuffer?.Current?.Environment ?? default;
        var windAndThermal = AtmosphericThermalColumnSampler.SampleWindAndThermalVelocity(_voxelWorld, in env, _heroGliderState.Position);
        ThermalGliderAndSkyStoneEngine.StepGliderTick(ref _heroGliderState, windAndThermal, dt);
    }
}
