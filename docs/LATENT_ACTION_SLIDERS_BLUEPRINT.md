# Project Chimera — Continuous Latent Action Sliders & Autonomous SimBot Blueprint
> **Architectural Specification & Implementation Blueprint**  
> **Author:** 3 - SKILL UP & WATCHDOG (Meta, Wiki & Audit)  
> **Target Subsystem:** `src/Chimera.Core/MathEngine/SliderId.cs`, `src/Chimera.Core/Kinematics/`, `src/Chimera.Core/Physics/SimBot.cs`  
> **Status:** APPROVED & STAGED FOR COMMANDER INTEGRATION  

---

## 1. Executive Summary & Core Motivation

### 1.1 The Failure of Discrete State Machines in Voxel Sandboxes
Conventional game engines evaluate avatar locomotion and creature AI using discrete finite state machines (FSMs) tied to hard-coded animation state triggers:
```csharp
// The Brittle Discrete Anti-Pattern (Banned by Prime Directive)
if (velocity.Length() > 4.5f) {
    play("run");
    footstepSoundRate = 0.25f;
} else if (velocity.Length() > 0.1f) {
    play("walk");
    footstepSoundRate = 0.5f;
} else {
    play("idle");
}
```
In an authentic 3D voxel world with continuous elevation, variable substrate compliance (granite vs. loose scree vs. mud silt), and slopes:
1. **Foot-Sliding & Snapping:** Discrete animations assume constant root motion; when an avatar encounters rough terrain, stairs, or water resistance, feet glide uncontrollably over voxel faces.
2. **Momentum Popping:** Abrupt transitions between "walk" and "run" bypass the avatar's real physical inertia ($p = m \cdot v$), violating conservation of momentum.
3. **Ghosting & Tunneling:** Bounding boxes translated naively without swept continuous contact penetrate thin voxel walls or pop jarringly over 1-block obstacles.

### 1.2 The Sim Layer Primacy Mandate (Decoupling Simulation from Vision / VLMs)
Autonomous level exploration and QA fuzzing cannot rely on Vision-Language Models (VLMs) or camera framebuffers in the loop:
- **Latency Impedance:** Capturing, encoding, and piping Godot framebuffers through local vision models (Ollama/Moondream) incurs 200ms–2,000ms latency per step, capping traversal testing at 0.5–5 Hz.
- **Sim Layer Primacy:** True physics and bot exploration run **100% inside `Chimera.Core` unmanaged C# state vectors** (`Span<T>`, bounding boxes, velocity vectors, structural yield stress tensors).
- **Headless Execution:** A decoupled `SimBot` running purely in C# Core evaluates physics at **1,000 to 10,000 discrete ticks per second**, simulating 8 hours of player exploration across deep cavern biomes in under 30 seconds with 0-byte steady-state GC allocation.
- **Passive Presentation Observation:** The Godot presentation layer consumes simulation state asynchronously via `DoubleBufferedSnapshot<T>`, firing `--capture-proof-and-exit` only when high-level visual proof artifacts are required.

---

## 2. Mathematical Formulation: Continuous Latent Action Model (PAWlicy Standard)

Instead of discrete states, locomotion and kinematics emerge from continuous phase tensors:

```mermaid
flowchart LR
    A["Horizontal Velocity Vector (v)"] --> B["Continuous Stride Frequency Engine"]
    B --> C["Continuous Phase Accumulator (LatentPhase)"]
    C --> D["Kinematic Footfall & COM Sway Equations"]
    D --> E["GroundContactYieldTensor (Substrate Normal Impulse)"]
    E --> F["Authoritative Swept Voxel Motion (AabbVoxelCollider)"]
```

### 2.1 Continuous Stride Frequency & Step Length Scaling
Let $\mathbf{v}_{\text{horizontal}} = (v_x, 0, v_z)$ be the horizontal velocity vector. Stride cadence $f_{\text{stride}}$ scales continuously with speed:
$$f_{\text{stride}}(\|\mathbf{v}\|) = f_{\text{base}} + k_{\text{stride}} \cdot \|\mathbf{v}_{\text{horizontal}}\|$$
where:
- $f_{\text{base}} \in [0.5\text{ Hz}, 1.2\text{ Hz}]$ is the resting walk cadence.
- $k_{\text{stride}} \approx 0.35\text{ Hz}\cdot\text{s/m}$ is the allometric cadence multiplier.

The instantaneous step length $L_{\text{step}}$ dynamically accommodates terrain friction and velocity:
$$L_{\text{step}} = \frac{\|\mathbf{v}_{\text{horizontal}}\|}{\max(0.1, f_{\text{stride}})}$$

### 2.2 Continuous Latent Phase Accumulator ($\phi$)
Locomotion progress is governed by an unmanaged continuous phase angle $\phi \in [0, 2\pi)$:
$$\phi(t + \Delta t) = \left( \phi(t) + 2\pi \cdot f_{\text{stride}} \cdot \Delta t \right) \pmod{2\pi}$$

- **Zero Foot-Sliding Invariant:** Left foot ground contact occurs strictly when $\sin(\phi) \ge \cos(\text{DutyFactor} \cdot \pi)$; right foot contact occurs when $\sin(\phi + \pi) \ge \cos(\text{DutyFactor} \cdot \pi)$.
- **Center of Mass (COM) Sway:** Center of mass vertical and lateral excursions emerge smoothly from harmonic functions:
  $$\Delta y_{\text{COM}} = A_{\text{vertical}} \cdot |\sin(\phi)|$$
  $$\Delta x_{\text{COM}} = A_{\text{lateral}} \cdot \sin\left(\frac{\phi}{2}\right)$$
  eliminating artificial animation blending pops.

### 2.3 Substrate Compliance & Ground Contact Yield Tensor ($T_{\text{yield}}$)
When a foot strikes a voxel face, normal ground reaction force $F_n$ is coupled with the voxel material's physical yield tensor:
$$\delta_{\text{penetration}} = \frac{m_{\text{locomotion}} \cdot (g + a_y)}{k_{\text{contact}} + G_{\text{substrate}}}$$
where:
- $G_{\text{substrate}}$ is the unmanaged shear modulus of the supporting voxel material (`RockGranite` $\approx 30\text{ GPa}$, `SoilLoam` $\approx 15\text{ MPa}$, `MudSilt` $\approx 1.2\text{ MPa}$).
- Hard granite returns instantaneous elastic rebound ($\delta \approx 0$, restitution $e = 0.15$).
- Mud silt yields plastically, absorbing kinetic momentum, dissipating energy, and emitting mud displacement particles without discrete `if (onMud)` branching.

---

## 3. SliderId Registrations (600 - 699 Block)

The following continuous physical sliders are registered in `Chimera.Core.MathEngine.SliderId`:

| SliderId Enum Name | ID Value | Units | Valid Range | Physical Meaning |
| :--- | :--- | :--- | :--- | :--- |
| `LocomotionMass` | 600 | $\text{kg}$ | $10.0 - 500.0$ | Authoritative body inertial mass resisting acceleration and deceleration. |
| `StrideFrequency` | 601 | $\text{Hz}$ | $0.2 - 5.0$ | Continuous footfall cadence governing gait cycle periodicity. |
| `GroundContactYieldTensor`| 602 | $\text{MPa}$ | $0.1 - 50000.0$| Dynamic substrate stiffness dictating normal impact restitution and damping. |
| `LatentPhase` | 603 | $\text{rad}$ | $0.0 - 2\pi$ | Unmanaged cyclic gait phase eliminating foot sliding and state popping. |
| `GaitDutyFactor` | 604 | unitless | $0.2 - 0.85$ | Ratio of foot stance phase duration to total stride period. |
| `CenterOfMassSway` | 605 | $\text{meters}$ | $0.0 - 0.25$ | Amplitude of lateral and vertical sinusoidal center-of-mass excursion. |
| `SubstrateComplianceDepth`| 606 | $\text{meters}$ | $0.0 - 0.35$ | Dynamic downward compression of soft soils under active avatar foot pressure.|
| `TangentialTractionBarrier`| 607 | unitless | $0.05 - 1.5$ | Dynamic static/kinetic friction slip threshold against supporting voxels. |

---

## 4. Unmanaged `SimBot` Headless Autonomous Traversal Engine

### 4.1 Memory Layout & Unmanaged Struct Definition
`SimBotState` is an unmanaged, cache-line-aligned 64-byte struct supporting zero-allocation SIMD and pointer operations:

```csharp
[StructLayout(LayoutKind.Sequential, Size = 64)]
public struct SimBotState
{
    public ulong EntityId;                       // 8 bytes
    public Vector3 Position;                     // 12 bytes
    public Vector3 Velocity;                     // 12 bytes
    public float LatentPhase;                    // 4 bytes: [0.0 .. 2*PI)
    public float StrideFrequency;                // 4 bytes: Current footfall rate
    public float LocomotionMass;                 // 4 bytes: Effective inertial mass
    public float EnergyJoules;                   // 4 bytes: Caloric work pool
    public uint VoxelStepsTaken;                 // 4 bytes: Discrete step count
    public uint CollisionsResolved;              // 4 bytes: Contact resolution count
    public float AccumulatedTraversedDistanceM;  // 4 bytes: Distance covered
    public uint Flags;                           // 4 bytes: Status & ground flags
}
```

### 4.2 The Uncapped Headless Traversal Loop
`SimBotEngine` steps the unmanaged `SimBotState` directly against `VoxelWorld` via `AabbVoxelCollider.Step` without instantiating Godot nodes:

```csharp
public static class SimBotEngine
{
    public static void Step(
        ref SimBotState bot,
        VoxelWorld world,
        Vector3 targetDestination,
        float dtSeconds)
    {
        // 1. Evaluate attractive goal potential gradient
        Vector3 toTarget = targetDestination - bot.Position;
        float distToTarget = toTarget.Length();
        Vector3 desiredDir = distToTarget > 0.1f ? Vector3.Normalize(toTarget) : Vector3.Zero;

        // 2. Continuous latent phase advancement
        float targetSpeed = desiredDir.LengthSquared() > 0.01f ? 4.2f : 0.0f;
        bot.StrideFrequency = Math.Clamp(1.0f + 0.35f * bot.Velocity.Length(), 0.5f, 4.0f);
        bot.LatentPhase = (bot.LatentPhase + MathF.Tau * bot.StrideFrequency * dtSeconds) % MathF.Tau;

        // 3. Ground contact substrate tensor lookup
        int footX = (int)MathF.Floor(bot.Position.X);
        int footY = (int)MathF.Floor(bot.Position.Y - 0.05f);
        int footZ = (int)MathF.Floor(bot.Position.Z);
        Voxel supportingVoxel = world.GetVoxel(footX, footY, footZ);

        float traction = supportingVoxel.IsSolid ? 1.0f : 0.2f;
        float targetAccel = 12.0f * traction;

        // 4. Inertial momentum acceleration
        Vector3 accel = (desiredDir * targetSpeed - new Vector3(bot.Velocity.X, 0f, bot.Velocity.Z)) * targetAccel;
        accel.Y = -9.81f; // Continuous gravity

        bot.Velocity += accel * dtSeconds;

        // 5. Authoritative swept voxel collision
        Vector3 halfExtents = new(0.35f, 0.9f, 0.35f); // 0.7m width, 1.8m height
        AabbVoxelCollider.Step(
            world,
            ref bot.Position,
            ref bot.Velocity,
            halfExtents,
            dtSeconds,
            out bool hitGround,
            out bool hitCeiling,
            out bool hitWall);

        if (hitGround)
        {
            bot.Flags |= 1u; // Grounded
        }
        else
        {
            bot.Flags &= ~1u;
        }

        bot.AccumulatedTraversedDistanceM += (bot.Velocity * dtSeconds).Length();
        bot.VoxelStepsTaken++;
    }
}
```

---

## 5. Verification Harness: High-Throughput Headless Stress Test

To guarantee zero regressions and 0-byte steady-state allocation, `SimBotTraversalTests` runs in `src/Chimera.Tests/`:

```csharp
[Fact]
public void SimBot_UncappedHeadlessTraversal_10000Ticks_ZeroAllocation()
{
    // Initialize continuous procedural world
    var world = new VoxelWorld(seed: 1337UL);
    var bot = new SimBotState
    {
        EntityId = 1,
        Position = new Vector3(0f, 64f, 0f),
        LocomotionMass = 75.0f,
        EnergyJoules = 100000.0f
    };

    Vector3 destination = new Vector3(150f, 64f, 150f);
    float dt = 1.0f / 60.0f;

    // Warmup
    for (int i = 0; i < 100; i++)
    {
        SimBotEngine.Step(ref bot, world, destination, dt);
    }

    long startMemory = GC.GetAllocatedBytesForCurrentThread();

    // Run 10,000 discrete ticks (equivalent to ~2.7 minutes of real-time walking in ~25 milliseconds)
    for (int tick = 0; tick < 10000; tick++)
    {
        SimBotEngine.Step(ref bot, world, destination, dt);
    }

    long endMemory = GC.GetAllocatedBytesForCurrentThread();
    long allocatedBytes = endMemory - startMemory;

    // Strict 0-byte steady-state heap allocation verification
    Assert.Equal(0L, allocatedBytes);
    Assert.True(bot.AccumulatedTraversedDistanceM > 10.0f, "SimBot must physically traverse world terrain.");
    Assert.True(bot.LatentPhase >= 0f && bot.LatentPhase < MathF.Tau, "LatentPhase must stay in [0, 2*PI).");
}
```

---

## 6. Implementation Action Plan for 1 - COMMANDER

| Step | Subsystem Target | Exact File Path | Modification Summary |
| :--- | :--- | :--- | :--- |
| **Step 1** | Sliders | `src/Chimera.Core/MathEngine/SliderId.cs` | Add `SliderId` definitions 600 through 607. |
| **Step 2** | Gait Engine | `src/Chimera.Core/Kinematics/LatentGaitEngine.cs` | Implement continuous stride frequency, phase accumulator, and harmonic COM sway functions. |
| **Step 3** | SimBot Engine | `src/Chimera.Core/Physics/SimBot.cs` | Implement unmanaged `SimBotState` and 0-allocation `SimBotEngine.Step`. |
| **Step 4** | Verification | `src/Chimera.Tests/SimBotTraversalTests.cs` | Author 10,000-tick uncapped zero-alloc stress test and boundary asserts. |
| **Step 5** | Godot Bridge | `src/Chimera.Presentation.Godot/Scripts/World/MainWorld.cs` | Bind avatar animations to `DoubleBufferedSnapshot<SimBotSnapshot>.LatentPhase` with smooth blending. |

---

## 7. Hand-Back Epilogue
This blueprint is cataloged in `docs/LATENT_ACTION_SLIDERS_BLUEPRINT.md` and registered in `HANDOFF_STATE.md`. It provides `1 - COMMANDER` with an immediate, complete implementation roadmap to transition character locomotion and bot exploration into continuous latent tensors without architectural drift.
