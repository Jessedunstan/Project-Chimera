using Chimera.Core.Micro.AI;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Colonist haul and harvest results for the player (simulation worker). The job driver carries a hauled block or a
/// harvested crop to the colony stockpile; this file shows each delivery, each load that went down, and each refusal.
/// </summary>
public partial class MainWorld
{
    // Simulation worker only: the driver counters that the HUD has already shown.
    private int _colonistUnitsHauledShown;
    private int _colonistLoadsPutDownShown;
    private bool _colonistHaulRefusalShown;
    private long _colonistJobTraceShown;

    /// <summary>
    /// Simulation worker, proof captures only: prints the new job and path trace entries of the colonist driver
    /// (path requests with from, to, result and reason; job starts; dropped orders; job ends).
    /// </summary>
    private void LogColonistJobTrace()
    {
        var driver = _colonistJobDriver;
        long first = Math.Max(_colonistJobTraceShown, driver.TraceCount - 32); // the driver keeps the last 32 entries
        for (long i = first; i < driver.TraceCount; i++)
        {
            var e = driver.GetTraceEntry(i);
            global::Godot.GD.Print($"[MainWorld] Colonist trace: {e.Kind} job {e.Job} from {e.From} to {e.To} reason {e.Reason} tick {e.Tick}");
        }
        _colonistJobTraceShown = driver.TraceCount;
    }

    // Main thread -> worker: right-drag cancel boxes (the job driver belongs to the worker).
    private readonly System.Collections.Concurrent.ConcurrentQueue<(int MinX, int MinY, int MinZ, int MaxX, int MaxY, int MaxZ)> _pendingDesignationCancels = new();

    /// <summary>Simulation worker: cancels the queued and active designations in each box that the player dragged.</summary>
    private void ServicePendingDesignationCancels()
    {
        while (_pendingDesignationCancels.TryDequeue(out var box))
        {
            int cancelled = _colonistJobDriver.CancelDesignationsInBox(box.MinX, box.MinY, box.MinZ, box.MaxX, box.MaxY, box.MaxZ);
            ShowColonistHaulMessage($"Cancelled {cancelled} colonist designation(s) in box [{box.MinX}..{box.MaxX}, {box.MinZ}..{box.MaxZ}].");
        }
    }

    /// <summary>Simulation worker: shows the haul and harvest results of this tick (HUD line and chat).</summary>
    private void ReportColonistHaulResults()
    {
        var driver = _colonistJobDriver;
        if (_autoCaptureHaulHarvestProof) LogColonistJobTrace();
        if (driver.TotalUnitsHauled != _colonistUnitsHauledShown)
        {
            _colonistUnitsHauledShown = driver.TotalUnitsHauled;
            var (material, units) = driver.LastDelivery;
            ShowColonistHaulMessage($"Colonist delivered {units} {material} to the stockpile (stock: {_constructionStockpile.GetUnits(material)} {material}).");
        }

        if (driver.TotalLoadsPutDown != _colonistLoadsPutDownShown)
        {
            _colonistLoadsPutDownShown = driver.TotalLoadsPutDown;
            var (x, y, z) = driver.LastPutDownCell;
            _needsRemesh = true; // the load is a new voxel
            ShowColonistHaulMessage($"Colonist put the {driver.LastPutDownMaterial} down at ({x}, {y}, {z}): the delivery stopped (order cancelled or no path).");
        }

        if (driver.LastHaulRefusal == HaulRefusal.None)
        {
            _colonistHaulRefusalShown = false;
        }
        else if (!_colonistHaulRefusalShown)
        {
            _colonistHaulRefusalShown = true;
            string reason = driver.LastHaulRefusal switch
            {
                HaulRefusal.NoItem => "there is no loose block at the order cell",
                HaulRefusal.NoStockpile => "the colony has no stockpile",
                _ => "no path to the stockpile"
            };
            ShowColonistHaulMessage($"Colonist refused the haul or harvest order: {reason}.");
        }
    }

    private void ShowColonistHaulMessage(string text)
    {
        _lastMiningFeedback = text;
        _commandChat?.AddLogMessage($"[color=#ffb74d]📦 {text}[/color]");
        global::Godot.GD.Print($"[MainWorld] {text}");
    }
}
