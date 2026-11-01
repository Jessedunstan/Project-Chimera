using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Chimera.Core.Director;

namespace Chimera.Narrative;

/// <summary>
/// Execution mode for the Narrative Director.
/// </summary>
public enum DirectorMode : byte
{
    OllamaWithProceduralFallback = 0,
    PureProceduralFallback = 1
}

/// <summary>
/// High-level asynchronous orchestrator bridging Chimera.Core telemetry digests with
/// local Ollama neural generation, automatic schema validation, and instant procedural fallback.
/// </summary>
public sealed class DirectorOrchestrator : IDisposable
{
    private readonly OllamaClient? _ollamaClient;
    private readonly NarrativeEventSink _eventSink;
    private DirectorMode _mode;
    private int _consecutiveOllamaFailures = 0;
    private const int MaxFailuresBeforeCircuitBreaker = 3;

    public DirectorMode Mode
    {
        get => _mode;
        set => _mode = value;
    }

    public int ConsecutiveFailures => _consecutiveOllamaFailures;

    /// <summary>
    /// Event invoked whenever a performance script (narration or pawn dialogue) is produced.
    /// Handled by the presentation layer for HUD typewriter subtitles and TTS voice streaming.
    /// </summary>
    public event Action<PerformanceScriptRecord>? OnPerformanceScriptProduced;

    public DirectorOrchestrator(
        NarrativeEventSink eventSink,
        OllamaClient? ollamaClient = null,
        DirectorMode initialMode = DirectorMode.OllamaWithProceduralFallback)
    {
        _eventSink = eventSink ?? throw new ArgumentNullException(nameof(eventSink));
        _ollamaClient = ollamaClient;
        _mode = initialMode;
    }

    /// <summary>
    /// Processes a telemetry snapshot asynchronously without blocking the 60Hz simulation.
    /// Returns true if an incident or narration directive was successfully scheduled.
    /// </summary>
    public async Task<bool> ProcessTelemetryAsync(
        SimTelemetrySnapshot snapshot,
        CancellationToken cancellationToken = default)
    {
        if (snapshot == null) return false;

        // 1. Try Ollama if mode permits and client is configured
        if (_mode == DirectorMode.OllamaWithProceduralFallback && _ollamaClient != null && _consecutiveOllamaFailures < MaxFailuresBeforeCircuitBreaker)
        {
            try
            {
                string prompt = PromptTemplates.BuildTelemetryPrompt(snapshot);
                string? rawJson = await _ollamaClient.GenerateAsync(
                    prompt: prompt,
                    systemPrompt: PromptTemplates.DefaultSystemPrompt,
                    cancellationToken: cancellationToken
                ).ConfigureAwait(false);

                if (!string.IsNullOrWhiteSpace(rawJson) &&
                    DirectorContractParser.TryParse(rawJson, snapshot.MicroTickIndex, out var directives, out var performances))
                {
                    _consecutiveOllamaFailures = 0; // Reset circuit breaker

                    // Enqueue sim directives to Core
                    for (int i = 0; i < directives.Count; i++)
                    {
                        var d = directives[i];
                        _eventSink.EnqueueDirective(in d);
                    }

                    // Dispatch spoken narration / dialogue to presentation/audio
                    for (int i = 0; i < performances.Count; i++)
                    {
                        OnPerformanceScriptProduced?.Invoke(performances[i]);
                    }

                    return directives.Count > 0 || performances.Count > 0;
                }
                else
                {
                    _consecutiveOllamaFailures++;
                }
            }
            catch
            {
                _consecutiveOllamaFailures++;
            }
        }

        // 2. Procedural Fallback Execution (Zero-latency deterministic guarantee)
        var fallbackDirective = ProceduralIncidentGenerator.GenerateFallbackIncident(snapshot);
        _eventSink.EnqueueDirective(in fallbackDirective);

        if (!string.IsNullOrEmpty(fallbackDirective.Performance.DialogueText))
        {
            OnPerformanceScriptProduced?.Invoke(fallbackDirective.Performance);
        }

        return true;
    }

    public void ResetCircuitBreaker()
    {
        _consecutiveOllamaFailures = 0;
    }

    public void Dispose()
    {
        _ollamaClient?.Dispose();
    }
}
