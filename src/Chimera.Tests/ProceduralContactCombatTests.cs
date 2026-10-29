using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Presentation;
using Xunit;

namespace Chimera.Tests;

/// <summary>
/// Unit tests for the procedural contact combat presentation architecture,
/// dismemberment dynamic unparenting bridge, and DoubleBufferedSnapshot decoupling.
/// </summary>
public sealed class ProceduralContactCombatTests
{
    [Fact]
    public void CombatBridge_SeveredLimbEvent_IsUnmanagedStructAndDecoupled()
    {
        // Must be unmanaged value type with zero heap references for cache-friendly DoD transport
        Assert.True(RuntimeHelpers.IsReferenceOrContainsReferences<SeveredLimbRenderEvent>() == false,
            "SeveredLimbRenderEvent must be an unmanaged struct without heap object references.");

        Assert.True(RuntimeHelpers.IsReferenceOrContainsReferences<ProceduralIkTarget>() == false,
            "ProceduralIkTarget must be an unmanaged struct without heap object references.");

        Assert.True(Unsafe.SizeOf<SeveredLimbRenderEvent>() > 0);
        Assert.True(Unsafe.SizeOf<ProceduralIkTarget>() > 0);
    }

    [Fact]
    public void CombatBridge_DoubleBufferedSnapshot_PublishesAndTransfersCombatEvents()
    {
        var severedEvents = new List<SeveredLimbRenderEvent>
        {
            new(
                VictimEntityId: 101UL,
                PartId: 2, // LeftArm
                WorldPosition: new Vector3(12.5f, 2.0f, 15.0f),
                LinearVelocity: new Vector3(-3.0f, 4.5f, 1.2f),
                AngularVelocity: new Vector3(0.5f, 8.0f, -2.0f),
                Dimensions: new Vector3(0.20f, 0.70f, 0.25f),
                BaseColor: new Vector4(0.92f, 0.76f, 0.62f, 1.0f)
            )
        };

        var ikTargets = new List<ProceduralIkTarget>
        {
            new(
                AttackerEntityId: 202UL,
                Effector: ProceduralIkEffectorType.Jaw,
                TargetEntityId: 101UL,
                TargetSocket: AnatomicalSocketId.LeftEar,
                Weight: 0.85f
            ),
            new(
                AttackerEntityId: 202UL,
                Effector: ProceduralIkEffectorType.LeftHand,
                TargetEntityId: 101UL,
                TargetSocket: AnatomicalSocketId.Throat,
                Weight: 1.0f
            )
        };

        var snapshot = new WorldRenderSnapshot(
            microTickIndex: 120,
            simulationTickIndex: 2,
            severedLimbs: severedEvents,
            combatIkTargets: ikTargets
        );

        var buffer = new DoubleBufferedSnapshot<WorldRenderSnapshot>(snapshot);
        var read = buffer.Current;

        Assert.NotNull(read);
        Assert.Equal(120UL, read.MicroTickIndex);
        Assert.Single(read.SeveredLimbs);
        Assert.Equal(2, read.CombatIkTargets.Count);

        var severed = read.SeveredLimbs[0];
        Assert.Equal(101UL, severed.VictimEntityId);
        Assert.Equal((byte)2, severed.PartId);
        Assert.Equal(12.5f, severed.WorldPosition.X);

        var jawTarget = read.CombatIkTargets[0];
        Assert.Equal(202UL, jawTarget.AttackerEntityId);
        Assert.Equal(ProceduralIkEffectorType.Jaw, jawTarget.Effector);
        Assert.Equal(AnatomicalSocketId.LeftEar, jawTarget.TargetSocket);
        Assert.Equal(0.85f, jawTarget.Weight);
    }

    [Fact]
    public void CombatSimulation_DfStrikeOutcome_ToSeveredLimbEvent_DeterministicTranslation()
    {
        // 1. Setup standard Dwarf Fortress humanoid limb (Skin, Fat, Muscle, Bone)
        var limb = DfBodyPartAnatomy.CreateStandardHumanoidLimb(partId: 2, parentPartId: 0);
        var steel = DfMaterialManifest.Get(DfMaterialManifest.MatSteel);

        // 2. High-momentum edged strike shears cleanly through bone
        var outcome = DfAnatomicalDamageEvaluator.EvaluateStrike(
            ref limb,
            weaponMaterial: steel,
            weaponMassKg: 3.5f,
            velocityMs: 48.0f,
            contactAreaMm2: 8.0f,
            isEdged: true
        );

        Assert.True(outcome.SeveredLimb);
        Assert.True(limb.IsAmputated);

        // 3. Translate outcome into presentation SeveredLimbRenderEvent with strike momentum
        Vector3 strikeDirection = Vector3.Normalize(new Vector3(1.0f, 0.3f, 0.5f));
        float severedMassKg = 4.0f;
        Vector3 severedVelocity = strikeDirection * (outcome.RemainingMomentum / severedMassKg);

        var severedEvent = new SeveredLimbRenderEvent(
            VictimEntityId: 50UL,
            PartId: limb.PartId,
            WorldPosition: new Vector3(8.0f, 1.35f, 8.0f),
            LinearVelocity: severedVelocity,
            AngularVelocity: new Vector3(1.0f, 12.0f, 0.5f),
            Dimensions: new Vector3(0.20f, 0.70f, 0.25f),
            BaseColor: new Vector4(0.92f, 0.76f, 0.62f, 1.0f)
        );

        Assert.Equal((byte)2, severedEvent.PartId);
        Assert.True(severedEvent.LinearVelocity.Length() > 0.1f);
    }

    [Fact]
    public void AnatomicalSocketId_EnumDefinesStandardCombatSockets()
    {
        Assert.Equal((byte)0, (byte)AnatomicalSocketId.Head);
        Assert.Equal((byte)1, (byte)AnatomicalSocketId.Jaw);
        Assert.Equal((byte)2, (byte)AnatomicalSocketId.LeftEar);
        Assert.Equal((byte)3, (byte)AnatomicalSocketId.RightEar);
        Assert.Equal((byte)4, (byte)AnatomicalSocketId.Throat);
        Assert.Equal((byte)5, (byte)AnatomicalSocketId.Torso);
        Assert.Equal((byte)6, (byte)AnatomicalSocketId.Heart);
        Assert.Equal((byte)7, (byte)AnatomicalSocketId.LeftShoulder);
        Assert.Equal((byte)8, (byte)AnatomicalSocketId.RightShoulder);
        Assert.Equal((byte)9, (byte)AnatomicalSocketId.LeftHand);
        Assert.Equal((byte)10, (byte)AnatomicalSocketId.RightHand);
    }
}
