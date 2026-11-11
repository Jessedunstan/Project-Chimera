using System;
using System.IO;
using Godot;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.LabSandbox.Scenes;

/// <summary>
/// Dedicated 3D Interactive Proving Ground for Design Lab Scenario 15:
/// Procedural Macro-Geometry, Continental Geomorphology & Fluvial Incision.
///
/// Inherits from InfiniteSeedLabWorld:
/// - True infinite procedural world streaming (zero artificial bounding box walls, Seed 1337UL).
/// - Instantaneous sub-second bootup via radial spawn ring pre-warming.
/// - Dynamic chunk distance streaming & memory node recycling (0 steady-state GC alloc).
/// - Full 60Hz hero avatar locomotion & categorized Command Chat [T] / [/] with down-arrow command menu.
/// </summary>
public partial class MacroGeometryProvingGround : InfiniteSeedLabWorld
{
    private MeshInstance3D _drainageVectorsMesh = null!;
    private bool _showDrainageVectors = true;
    private bool _showLithologyTint = false;

    public override void _Ready()
    {
        base._Ready();

        _drainageVectorsMesh = new MeshInstance3D();
        AddChild(_drainageVectorsMesh);

        BuildDrainageVectorLines();
    }

    private void BuildDrainageVectorLines()
    {
        if (!_showDrainageVectors)
        {
            _drainageVectorsMesh.Mesh = null;
            return;
        }

        var im = new ImmediateMesh();
        var mat = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };

        im.SurfaceBegin(Mesh.PrimitiveType.Lines, mat);

        // Render drainage vector arrows across spawn neighborhood
        int originX = (int)_heroPos.X - 32;
        int originZ = (int)_heroPos.Z - 32;
        var graph = _generator.CreateAndSolveDrainageGraph(originX, originZ, 64, 64);

        for (int lz = 1; lz < 63; lz += 2)
        {
            for (int lx = 1; lx < 63; lx += 2)
            {
                ref var cell = ref graph.GetCell(lx, lz);
                if (cell.DownhillIndex < 0) continue;

                (int tx, int tz) = graph.FromIndex(cell.DownhillIndex);

                Vector3 start = new(originX + lx, cell.IncisedElevation + 0.4f, originZ + lz);
                Vector3 end = new(originX + tx, graph.GetCell(tx, tz).IncisedElevation + 0.4f, originZ + tz);

                Color lineCol = (cell.AccumulatedFlow > graph.RiverFlowThreshold)
                    ? new Color(1.0f, 0.85f, 0.2f)
                    : new Color(0.2f, 0.85f, 1.0f, 0.65f);

                im.SurfaceSetColor(lineCol);
                im.SurfaceAddVertex(start);
                im.SurfaceSetColor(lineCol);
                im.SurfaceAddVertex(end);
            }
        }

        im.SurfaceEnd();
        _drainageVectorsMesh.Mesh = im;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        base._UnhandledInput(@event);

        if (_commandChat != null && _commandChat.IsOpen) return;

        if (@event is InputEventKey key && key.Pressed && !key.Echo)
        {
            if (key.Keycode == Key.F2)
            {
                _showDrainageVectors = !_showDrainageVectors;
                BuildDrainageVectorLines();
                _commandChat.AddLogMessage($"Drainage vectors: {_showDrainageVectors}");
            }
            else if (key.Keycode == Key.F3)
            {
                _showLithologyTint = !_showLithologyTint;
                _commandChat.AddLogMessage($"Lithology tint: {_showLithologyTint}");
            }
        }
    }

    protected override void HandleChatCommand(string cmd)
    {
        string[] parts = cmd.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return;

        string action = parts[0].ToLowerInvariant();
        switch (action)
        {
            case "/vectors":
                _showDrainageVectors = !_showDrainageVectors;
                BuildDrainageVectorLines();
                _commandChat.AddLogMessage($"Drainage vectors toggled: {_showDrainageVectors}");
                break;
            case "/drain":
                BuildDrainageVectorLines();
                _commandChat.AddLogMessage("Hydrological steepest-descent graph recalculated across active horizon.");
                break;
            default:
                base.HandleChatCommand(cmd);
                break;
        }
    }
}
