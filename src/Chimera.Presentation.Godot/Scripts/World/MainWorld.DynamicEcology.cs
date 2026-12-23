using System;
using Chimera.Core.Ecology.Behavior;
using Chimera.Core.Ecology.Cycle;
using Chimera.Core.Ecology.Shelter;
using Chimera.Core.Ecology.Territory;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Wires <see cref="DynamicCreatureStateMachine"/> and <see cref="SliderDrivenCreatureAI"/>
/// (alongside <see cref="ShelterDenRefugeController"/>, <see cref="UnmanagedRelationshipMatrix"/>,
/// and <see cref="TerritoryGrid"/>) into MainWorld's 60Hz simulation worker and <c>/dyneco</c>.
/// </summary>
public partial class MainWorld
{
    private readonly ShelterDenRefugeController _denRefugeController = new();
    private readonly UnmanagedRelationshipMatrix _dynamicRelationshipMatrix = new();
    private readonly TerritoryGrid _dynamicTerritoryGrid = new(64, 32, 64);
    private DynamicCreatureStateMachine[] _dynamicStateMachines = Array.Empty<DynamicCreatureStateMachine>();
    private SliderDrivenCreatureAI[] _sliderCreatureAis = Array.Empty<SliderDrivenCreatureAI>();

    private void InitializeDynamicEcology(int playerBaseX, int playerBaseZ)
    {
        if (_surfaceDen != null)
        {
            _denRefugeController.RegisterDen(1, _surfaceDen.Position, capacity: 4);
        }

        // Species 1 = Cave Prey, Species 2 = Apex Lizard Predator
        _dynamicRelationshipMatrix.SetRelationship(2, 1, RelationshipType.Eats, 0.9f, 0.05f, 0.85f);
        _dynamicRelationshipMatrix.SetRelationship(1, 2, RelationshipType.Afraid, 0.9f, 0.90f, 0.05f);

        int px1 = playerBaseX + 12;
        int pz1 = playerBaseZ - 8;
        int py1 = (_stratigraphy?.GetSurfaceElevation(px1, pz1) ?? 64) + 1;

        int px2 = playerBaseX + 18;
        int pz2 = playerBaseZ - 12;
        int py2 = (_stratigraphy?.GetSurfaceElevation(px2, pz2) ?? 64) + 1;

        _dynamicStateMachines = new[]
        {
            new DynamicCreatureStateMachine(9101, speciesId: 1, massKg: 14.0f, new SVector3(px1, py1, pz1)),
            new DynamicCreatureStateMachine(9102, speciesId: 2, massKg: 65.0f, new SVector3(px2, py2, pz2)),
        };

        _sliderCreatureAis = new[]
        {
            new SliderDrivenCreatureAI(9201, speciesId: 1, new SVector3(px1 + 3, py1, pz1 + 2), segmentCount: 4, bodyScale: 0.8f)
            {
                BaseFear = 0.7f,
                BaseAggression = 0.15f,
                GripFactor = 0.6f,
            },
            new SliderDrivenCreatureAI(9202, speciesId: 2, new SVector3(px2 - 3, py2, pz2 - 2), segmentCount: 5, bodyScale: 1.4f)
            {
                BaseFear = 0.1f,
                BaseAggression = 0.85f,
                GripFactor = 0.8f,
            },
        };
    }

    private void StepDynamicEcology(ulong microTick)
    {
        if (_diluvianHazardEngine == null || _voxelWorld == null || _pathfinder == null)
        {
            return;
        }

        bool lockdown = _diluvianHazardEngine.CurrentPhase != RainHazardPhase.Clear;
        _denRefugeController.StepDoors(lockdown);

        for (int i = 0; i < _dynamicStateMachines.Length; i++)
        {
            _dynamicStateMachines[i].StepMicroTick(
                microTick,
                _diluvianHazardEngine,
                _denRefugeController,
                _dynamicRelationshipMatrix,
                _dynamicTerritoryGrid,
                _voxelWorld,
                _pathfinder,
                _dynamicStateMachines.AsSpan());
        }

        for (int i = 0; i < _sliderCreatureAis.Length; i++)
        {
            _sliderCreatureAis[i].StepMicroTick(
                microTick,
                _voxelWorld,
                _pathfinder,
                _sliderCreatureAis.AsSpan());
        }
    }

    private bool TryHandleDynamicEcologyCommand(string[] parts)
    {
        _commandChat?.AddLogMessage(
            $"[color=#a5d6a7]🦎 Dynamic Ecology (/dyneco):[/color] " +
            $"StateMachines={_dynamicStateMachines.Length}, SliderAIs={_sliderCreatureAis.Length}, " +
            $"RefugeDens={_denRefugeController.Dens.Count}, TerritoryGrid={_dynamicTerritoryGrid.SizeX}x{_dynamicTerritoryGrid.SizeY}x{_dynamicTerritoryGrid.SizeZ}");

        for (int i = 0; i < _dynamicStateMachines.Length; i++)
        {
            var sm = _dynamicStateMachines[i];
            _commandChat?.AddLogMessage(
                $"  [color=#c8e6c9]SM#{sm.EntityId}[/color] (sp={sm.SpeciesId}, {sm.MassKg:F1}kg): State={sm.State} Hunger={sm.HungerRatio:F2} Pos=({sm.Position.X:F1}, {sm.Position.Y:F1}, {sm.Position.Z:F1})");
        }

        for (int i = 0; i < _sliderCreatureAis.Length; i++)
        {
            var ai = _sliderCreatureAis[i];
            _commandChat?.AddLogMessage(
                $"  [color=#c8e6c9]SliderAI#{ai.EntityId}[/color] (sp={ai.SpeciesId}, {ai.BaseMassKg:F1}kg): State={ai.State} Hunger={ai.HungerRatio:F2} Pos=({ai.Position.X:F1}, {ai.Position.Y:F1}, {ai.Position.Z:F1})");
        }

        return true;
    }
}
