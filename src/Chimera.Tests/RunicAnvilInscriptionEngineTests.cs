using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;
using Xunit;

namespace Chimera.Tests;

public class RunicAnvilInscriptionEngineTests
{
    [Fact]
    public void StructPacking_RunicInscriptionState_MustBeBlittableAndExpectedSize()
    {
        int size = Marshal.SizeOf<RunicInscriptionState>();
        Assert.Equal(44, size);
    }

    [Fact]
    public void ZeroAllocation_Across1000Strikes_MustHaveZeroGcDelta()
    {
        var inscription = RunicAnvilInscriptionEngine.CreateInscription(1001, DwarvenRuneKind.RuneOfEndurance, new Vector3(5, 1, 5));

        // Warm up JIT
        for (int i = 0; i < 5; i++)
        {
            var temp = RunicAnvilInscriptionEngine.CreateInscription(1001, DwarvenRuneKind.RuneOfEndurance, new Vector3(5, 1, 5));
            _ = RunicAnvilInscriptionEngine.DeliverKineticStrike(ref temp, 150.0f);
        }

        GC.WaitForPendingFinalizers();
        GC.Collect();

        long beforeBytes = GC.GetAllocatedBytesForCurrentThread();

        var state = RunicAnvilInscriptionEngine.CreateInscription(1001, DwarvenRuneKind.RuneOfCleaving, Vector3.Zero);
        for (int i = 0; i < 1000; i++)
        {
            if (state.IsCompleted == 1)
            {
                state = RunicAnvilInscriptionEngine.CreateInscription((ulong)i, DwarvenRuneKind.RuneOfCleaving, Vector3.Zero);
            }
            RunicAnvilInscriptionEngine.DeliverKineticStrike(ref state, 160.0f);
        }

        long afterBytes = GC.GetAllocatedBytesForCurrentThread();
        long delta = afterBytes - beforeBytes;

        Assert.Equal(0L, delta);
    }

    [Fact]
    public void StrikeEnergyThreshold_Below120Joules_MustBeRejected()
    {
        var inscription = RunicAnvilInscriptionEngine.CreateInscription(2001, DwarvenRuneKind.RuneOfCleaving, Vector3.Zero);

        bool weakStrike = RunicAnvilInscriptionEngine.DeliverKineticStrike(ref inscription, 85.0f);
        Assert.False(weakStrike);
        Assert.Equal(0, inscription.InscriptionProgressPct);
        Assert.Equal(0, inscription.StrikeCount);

        bool strongStrike = RunicAnvilInscriptionEngine.DeliverKineticStrike(ref inscription, 140.0f);
        Assert.True(strongStrike);
        Assert.Equal(25, inscription.InscriptionProgressPct);
        Assert.Equal(1, inscription.StrikeCount);
    }

    [Fact]
    public void FourStrikes_CompletesInscription_AndSetsFlag()
    {
        var inscription = RunicAnvilInscriptionEngine.CreateInscription(3001, DwarvenRuneKind.RuneOfEndurance, Vector3.Zero);

        Assert.True(RunicAnvilInscriptionEngine.DeliverKineticStrike(ref inscription, 150.0f));
        Assert.Equal(25, inscription.InscriptionProgressPct);

        Assert.True(RunicAnvilInscriptionEngine.DeliverKineticStrike(ref inscription, 150.0f));
        Assert.Equal(50, inscription.InscriptionProgressPct);

        Assert.True(RunicAnvilInscriptionEngine.DeliverKineticStrike(ref inscription, 150.0f));
        Assert.Equal(75, inscription.InscriptionProgressPct);

        Assert.True(RunicAnvilInscriptionEngine.DeliverKineticStrike(ref inscription, 150.0f));
        Assert.Equal(100, inscription.InscriptionProgressPct);
        Assert.Equal(1, inscription.IsCompleted);
        Assert.Equal(1.60f, inscription.DurabilityMultiplier, 2);

        // Fifth strike on completed rune is rejected
        Assert.False(RunicAnvilInscriptionEngine.DeliverKineticStrike(ref inscription, 150.0f));
    }

    [Fact]
    public void RunicModifiers_CleavingAndWeightlessness_CorrectlyModifyWorkpiece()
    {
        var cleaveInscription = RunicAnvilInscriptionEngine.CreateInscription(4001, DwarvenRuneKind.RuneOfCleaving, Vector3.Zero);
        for (int i = 0; i < 4; i++) RunicAnvilInscriptionEngine.DeliverKineticStrike(ref cleaveInscription, 150.0f);

        var workpiece = DwarvenAnvilForgingEngine.CreateCastIngot(MaterialId.MetalSteel, massKg: 3.0f);
        float initialSharpness = workpiece.SharpnessRatio;
        float initialArea = workpiece.ContactAreaMm2;

        RunicAnvilInscriptionEngine.ApplyRuneToWorkpiece(in cleaveInscription, ref workpiece);

        Assert.True(workpiece.SharpnessRatio > initialSharpness);
        Assert.True(workpiece.ContactAreaMm2 < initialArea);

        var lightInscription = RunicAnvilInscriptionEngine.CreateInscription(4002, DwarvenRuneKind.RuneOfWeightlessness, Vector3.Zero);
        for (int i = 0; i < 4; i++) RunicAnvilInscriptionEngine.DeliverKineticStrike(ref lightInscription, 150.0f);

        float initialMass = workpiece.MassKg;
        RunicAnvilInscriptionEngine.ApplyRuneToWorkpiece(in lightInscription, ref workpiece);

        Assert.Equal(initialMass * 0.85f, workpiece.MassKg, 3);
    }
}
