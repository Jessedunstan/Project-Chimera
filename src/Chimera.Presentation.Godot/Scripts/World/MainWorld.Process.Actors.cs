using Godot;
using Chimera.Core.Presentation;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Frame hooks for creatures, colonists, SimBots, the spore light, pawn rigs and speech bubbles.
/// </summary>
public partial class MainWorld
{
    /// <summary>Updates the sky creature and colonist presenters from the snapshot.</summary>
    private void UpdateSnapshotPresenters()
    {
        if (_snapshotBuffer.Current.SkyCreatures.Count > 0)
        {
            _skyCreaturePresenter?.UpdateFromSnapshot(_snapshotBuffer.Current.SkyCreatures, _snapshotBuffer.Current.MicroTickIndex);
        }

        if (_snapshotBuffer.Current.Colonists.Count > 0)
        {
            _colonistLogisticsPresenter?.UpdateFromSnapshot(_snapshotBuffer.Current.Colonists);
        }
    }

    /// <summary>
    /// Main thread: the lead colonist from the last snapshot. The simulation worker owns the logistics engine,
    /// so the main thread must not read its colonist records.
    /// </summary>
    private bool TryGetLeadColonistSnapshot(out ColonistRenderState lead)
    {
        var colonists = _snapshotBuffer.Current.Colonists;
        lead = colonists.Count > 0 ? colonists[0] : default;
        return colonists.Count > 0;
    }

    /// <summary>Updates the SimBot explorer rig and the SimBot squad rigs.</summary>
    private void UpdateSimBotRigs()
    {
        // Live Embodied SimBot Explorer Visual Projection (Phase 11 Sprint 2)
        if (_simBotHarness != null && _simBotRig != null)
        {
            SVector3 botPos = _simBotHarness.Position;
            float legSwing = MathF.Sin(_simBotHarness.WalkCyclePhase) * 0.65f;
            float armSwing = -legSwing * 0.85f;
            var botRenderState = new PawnRenderState(
                EntityId: 11001UL,
                Position: botPos,
                RotationEuler: new SVector3(0f, _simBotHarness.FacingYawRadians, 0f),
                Scale: new SVector3(1.0f, 1.0f, 1.0f),
                BaseColor: new System.Numerics.Vector4(0.15f, 0.82f, 0.96f, 1.0f),
                BioluminescenceIntensity: 0.35f,
                StressLevel: 0.0f,
                IsInMentalBreak: false,
                LegSwingAngleRad: legSwing,
                ArmSwingAngleRad: armSwing,
                IsHumanoid: true,
                SpeciesId: 1);
            _simBotRig.UpdateFromRenderState(in botRenderState);

            if ((_currentSimMicroTick % 30UL) == 0UL)
            {
                var rep = _simBotHarness.BuildReport();
                _simBotRig.UpdateThoughtBubble("🤖", $"SimBot: {rep.TotalDistanceMeters:F0}m | {rep.Telemetry.SeamCrackViolations} Seams", 0.95f, false);
            }
        }

        for (int sb = 0; sb < _simBotSquadHarnesses.Count && sb < _simBotSquadRigs.Count; sb++)
        {
            var sh = _simBotSquadHarnesses[sb];
            var sr = _simBotSquadRigs[sb];
            float legS = MathF.Sin(sh.WalkCyclePhase) * 0.65f;
            float armS = -legS * 0.85f;
            var squadRenderState = new PawnRenderState(
                EntityId: 11100UL + (ulong)sb,
                Position: sh.Position,
                RotationEuler: new SVector3(0f, sh.FacingYawRadians, 0f),
                Scale: new SVector3(1.0f, 1.0f, 1.0f),
                BaseColor: new System.Numerics.Vector4(0.18f + sb * 0.14f, 0.86f - sb * 0.08f, 0.92f, 1.0f),
                BioluminescenceIntensity: 0.35f,
                StressLevel: 0.0f,
                IsInMentalBreak: false,
                LegSwingAngleRad: legS,
                ArmSwingAngleRad: armS,
                IsHumanoid: true,
                SpeciesId: 1);
            sr.UpdateFromRenderState(in squadRenderState);
            if ((_currentSimMicroTick % 45UL) == 0UL)
            {
                var rep = sh.BuildReport();
                sr.UpdateThoughtBubble("🤖", $"Bot #{sb + 1}: {rep.TotalDistanceMeters:F0}m", 0.95f, false);
            }
        }
    }

    /// <summary>Applies the pending spore bioluminescent light values.</summary>
    private void UpdateSporeLight()
    {
        if (_sporeBioluminescentLight != null)
        {
            _sporeBioluminescentLight.Position = new Vector3(_sporeLightAnchorPos.X, _sporeLightAnchorPos.Y, _sporeLightAnchorPos.Z);
            _sporeBioluminescentLight.OmniRange = _pendingSporeLightRange;
            _sporeBioluminescentLight.LightEnergy = _pendingSporeLightEnergy;
            _sporeBioluminescentLight.LightColor = _pendingSporeLightColor;
        }
    }

    /// <summary>Updates the pawn renders and shows the pending speech bubbles.</summary>
    private void UpdatePawnRendersAndSpeechBubbles()
    {
        // Update 3D Pawn & Creature Render Projector in VoxelWorldPresentation (Law III & Law VIII)
        if (_voxelPresentation != null && _snapshotBuffer != null)
        {
            _voxelPresentation.UpdateFromSnapshot(_snapshotBuffer.Current);
            if (_voxelPresentation.TryGetPawnRig(201, out var rig) && rig != null)
            {
                float colMood = _creatureAgents != null && _creatureAgents.Length > 4 ? _creatureAgents[4].Mood : 0.75f;
                bool colBreak = _colonistMental != null && _colonistMental.IsInMentalBreak;
                string jobStr = _colonistJobDriver?.CurrentJob.ToString() ?? "Resting";
                rig.UpdateThoughtBubble(_colonistVisualThought.ActiveIcon.ToString(), jobStr, colMood, colBreak);
            }
        }

        // Drain pending in-world 3D speech bubbles into VoxelWorldPresentation
        if (_voxelPresentation != null)
        {
            while (_pendingSpeechBubbles.TryDequeue(out var bubble))
            {
                _voxelPresentation.DisplaySpeechBubble(bubble.EntityId, bubble.Text, bubble.Tone, bubble.Duration);
                if (bubble.SpeakTts)
                {
                    PlaySpeechAudioForBubble(bubble.Text, bubble.Tone);
                }
            }
        }
    }
}
