using System;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.History;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.UI;
using Chimera.Presentation.Godot.Voxel;
using Godot;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Wires the interactive Post-Seed Giant Timeline (Synoptic Histomap) and Character Entry into MainWorld.
/// Accessible automatically after interactive worldgen, via [H], or via /histomap in Command Chat.
/// </summary>
public partial class MainWorld
{
    private HistomapOverlay? _histomapOverlay;
    private HumanoidMorphWeights _activePlayerMorphWeights;
    private HistoricalEraSnapshot _activeHistoricalEra;

    private void InitializeHistomapOverlay()
    {
        _histomapOverlay = new HistomapOverlay();
        AddChild(_histomapOverlay);
        _histomapOverlay.Populate(_chronicleGenerator, _config.Seed, _chronicleGenerator.SpanYears);

        _histomapOverlay.PossessHistoricalFigureRequested += candidate =>
        {
            var race = candidate.SpeciesId switch
            {
                0 => HumanoidRace.Dwarf,
                1 => HumanoidRace.Elf,
                2 => HumanoidRace.Goblin,
                3 => HumanoidRace.Human,
                _ => HumanoidRace.Giant
            };
            var sex = (candidate.GenomeSeed & 1UL) == 0 ? BiologicalSex.Male : BiologicalSex.Female;
            _activePlayerMorphWeights = HumanoidAppearanceProjector.ProjectFromSeed(_config.Seed, candidate.GenomeSeed, race, sex);
            ApplyPlayerMorphWeights();

            _activeHistoricalEra = SynopticHistomapProjector.ReconstructEraAtYear(_chronicleGenerator, _config.Seed, candidate.ActiveYear);

            var feet = SpawnPointResolver.FindNearestDryStandable(
                _stratigraphy,
                candidate.LocationX,
                candidate.LocationZ,
                SpawnPointResolver.TeleportDryLandSearchRadiusMeters);
            TeleportHero(new Vector3(feet.X, feet.Y + 2.0f, feet.Z));
            ReleaseHistomapModalLock();
            _commandChat?.AddLogMessage(
                $"[color=#ffd54f]Timeline Travel ({_activeHistoricalEra.EraAgeLabel}):[/color] Possessed [b]{candidate.Name}[/b] ({race} {sex}, {candidate.RoleTitle}) in [b]Year {_activeHistoricalEra.TargetYear}[/b] — " +
                $"Dominant: {_activeHistoricalEra.DominantCivName} ({_activeHistoricalEra.ActiveCivilizations} Civs, {_activeHistoricalEra.LivingSpires} Spires, {_activeHistoricalEra.ForgedArtifacts} Artifacts) at ({feet.X:F0}, {feet.Y:F0}, {feet.Z:F0}).");
        };

        _histomapOverlay.CreateCustomCharacterRequested += profile =>
        {
            var race = HumanoidAppearanceProjector.ParseRace(profile.Race);
            var sex = HumanoidAppearanceProjector.ParseSex(profile.Sex);
            var baseWeights = HumanoidAppearanceProjector.ProjectFromSeed(_config.Seed, (ulong)profile.Name.GetHashCode(), race, sex);
            _activePlayerMorphWeights = new HumanoidMorphWeights(
                race,
                sex,
                browRidge: profile.BrowRidge,
                noseBridge: profile.NoseBridge,
                jawWidth: profile.JawWidth,
                cheekbones: profile.Cheekbones,
                earPoint: profile.EarPoint,
                stature: profile.Stature,
                muscularity: profile.Muscularity,
                age: profile.Age,
                heightMeters: baseWeights.HeightMeters + profile.Stature * 0.25f,
                shoulderScale: baseWeights.ShoulderScale,
                hipScale: baseWeights.HipScale);
            ApplyPlayerMorphWeights();
            ReleaseHistomapModalLock();

            _commandChat?.AddLogMessage($"[color=#80e5ff]Character Created:[/color] [b]{profile.Name}[/b] ({race} {sex}) — Height {_activePlayerMorphWeights.HeightMeters:F2}m, EarPoint {profile.EarPoint:F2}, Brow {profile.BrowRidge:F2}.");
        };

        _histomapOverlay.QuickJumpTestSeedRequested += () =>
        {
            ReleaseHistomapModalLock();
        };

        if (!_isRadialHollowEarthMode && !_isAutomatedCaptureRun && DisplayServer.GetName() != "headless" && !ShouldSuppressBirthChronicleIntro())
        {
            OpenHistomapModalLock();
        }
    }

    public void ToggleHistomapOverlay()
    {
        if (_histomapOverlay == null) return;
        if (_isRadialHollowEarthMode)
        {
            _histomapOverlay.HideOverlay();
            ReleaseHistomapModalLock();
            return;
        }
        if (_histomapOverlay.IsOpen)
        {
            _histomapOverlay.HideOverlay();
            ReleaseHistomapModalLock();
        }
        else
        {
            OpenHistomapModalLock();
        }
    }

    private void OpenHistomapModalLock()
    {
        _histomapOverlay?.ShowOverlay();
        _isPaused = true;
        if (_cameraController != null)
        {
            _cameraController.IsUiModalOpen = true;
        }
        Input.MouseMode = Input.MouseModeEnum.Visible;
    }

    private void ReleaseHistomapModalLock()
    {
        _isPaused = false;
        SyncPreSpawnGateInputLock();
    }

    private void ApplyPlayerMorphWeights()
    {
        _renderedSlideIndex = byte.MaxValue;
        _cameraController?.ApplyHeroMorphWeights(in _activePlayerMorphWeights);

        var heroRig = GetNodeOrNull<Node3D>("HeroVisualRig");
        if (heroRig == null)
        {
            heroRig = new Node3D { Name = "HeroVisualRig" };
            AddChild(heroRig);
        }
        var heroMesh = heroRig.GetNodeOrNull<MeshInstance3D>("MeshInstance3D");
        if (heroMesh != null)
        {
            HumanoidMorphPresenter.ApplyToMesh(heroMesh, heroRig, in _activePlayerMorphWeights);
        }
        else
        {
            HumanoidMorphPresenter.ApplyToMesh(null!, heroRig, in _activePlayerMorphWeights);
        }
    }
}
