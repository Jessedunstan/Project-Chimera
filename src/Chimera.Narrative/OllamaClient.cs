using System;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Chimera.Narrative;

/// <summary>
/// Lightweight asynchronous HTTP client connecting to local Ollama instance (default http://localhost:11434).
/// Completely decoupled from game simulation thread, running on background tasks.
/// </summary>
public sealed class OllamaClient : IDisposable
{
    private readonly HttpClient _httpClient;
    private readonly bool _disposeClient;
    private readonly string _modelName;
    private readonly Uri _baseEndpoint;

    public string ModelName => _modelName;
    public Uri BaseEndpoint => _baseEndpoint;

    public OllamaClient(
        string baseUri = "http://localhost:11434",
        string modelName = "llama3:latest",
        HttpClient? customHttpClient = null)
    {
        _baseEndpoint = new Uri(baseUri.TrimEnd('/') + "/");
        _modelName = modelName;

        if (customHttpClient != null)
        {
            _httpClient = customHttpClient;
            _disposeClient = false;
        }
        else
        {
            _httpClient = new HttpClient
            {
                BaseAddress = _baseEndpoint,
                Timeout = TimeSpan.FromSeconds(15)
            };
            _disposeClient = true;
        }
    }

    /// <summary>
    /// Checks whether local Ollama daemon is active and responding.
    /// </summary>
    public async Task<bool> CheckHealthAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await _httpClient.GetAsync("api/version", cancellationToken).ConfigureAwait(false);
            return response.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Sends a prompt request to Ollama `/api/generate` and awaits complete JSON completion.
    /// </summary>
    public async Task<string?> GenerateAsync(
        string prompt,
        string systemPrompt = PromptTemplates.DefaultSystemPrompt,
        CancellationToken cancellationToken = default)
    {
        var requestDto = new OllamaGenerateRequest
        {
            Model = _modelName,
            Prompt = prompt,
            System = systemPrompt,
            Stream = false,
            Format = "json"
        };

        string jsonPayload = JsonSerializer.Serialize(requestDto);
        using var content = new StringContent(jsonPayload, Encoding.UTF8, "application/json");

        try
        {
            using var response = await _httpClient.PostAsync("api/generate", content, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            string responseJson = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            var parsed = JsonSerializer.Deserialize<OllamaGenerateResponse>(responseJson);
            return parsed?.Response;
        }
        catch
        {
            return null;
        }
    }

    public void Dispose()
    {
        if (_disposeClient)
        {
            _httpClient.Dispose();
        }
    }
}
