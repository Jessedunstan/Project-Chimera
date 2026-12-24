using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace Chimera.Core.Ecology.Neuro;

/// <summary>
/// Normalized sensory &amp; internal-state observation vector fed both to the lightweight
/// Core neural net and external LLM/VLM / player imitation policy distillation.
/// Unmanaged 48-byte blittable struct (0-byte GC).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct NeuroObservation
{
    public float FoodDeficit;
    public float RestDeficit;
    public float BoredomDeficit;
    public float ComfortDeficit;
    public float PainSlider;
    public float HeatDamageSlider;
    public float TraumaProximity;
    public float JoyProximity;
    public float HedonicDelta1s;
    public float HedonicDelta1m;
    public float OffspringRisk;
    public float StrangerThreat;
}

/// <summary>
/// Continuous action intent output produced either by the Core policy or distilled from
/// a loaded local bot model / player demonstration.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct NeuroActionIntent
{
    public float MoveX;
    public float MoveZ;
    public float SeekFoodWeight;
    public float FleeHazardWeight;
    public float ManipulateObjectWeight;
    public float SocializeOrTeachWeight;
}

/// <summary>
/// Compact 6x12 linear+tanh policy matrix distilled from player control monitoring
/// or external LLM/VLM bot runs so NPCs execute learned traversal/hazard avoidance in-engine
/// at 60Hz with 0-byte steady-state GC allocation.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public unsafe struct DistilledPolicyWeights
{
    public const int InputCount = 12;
    public const int OutputCount = 6;
    public const int WeightCount = InputCount * OutputCount; // 72 floats

    public fixed float Weights[WeightCount];
    public fixed float Biases[OutputCount];
    public uint ObservedSamples;
    public float CumulativeLoss;

    public static DistilledPolicyWeights CreateDefault()
    {
        var p = new DistilledPolicyWeights();
        // Default mild survival priors (lightly weighted; adapted via ObserveDemonstration)
        // Row 2 = SeekFoodWeight driven by FoodDeficit (col 0)
        p.Weights[2 * InputCount + 0] = 0.65f;
        // Row 3 = FleeHazardWeight driven by Pain (col 4), Heat (col 5), TraumaProximity (col 6)
        p.Weights[3 * InputCount + 4] = 0.70f;
        p.Weights[3 * InputCount + 5] = 0.80f;
        p.Weights[3 * InputCount + 6] = 0.60f;
        // Row 5 = SocializeOrTeachWeight suppressed by StrangerThreat (col 11)
        p.Weights[5 * InputCount + 11] = -0.35f;
        return p;
    }

    public readonly NeuroActionIntent EvaluateAction(in NeuroObservation obs)
    {
        float* inputs = stackalloc float[InputCount];
        inputs[0] = obs.FoodDeficit;
        inputs[1] = obs.RestDeficit;
        inputs[2] = obs.BoredomDeficit;
        inputs[3] = obs.ComfortDeficit;
        inputs[4] = obs.PainSlider;
        inputs[5] = obs.HeatDamageSlider;
        inputs[6] = obs.TraumaProximity;
        inputs[7] = obs.JoyProximity;
        inputs[8] = obs.HedonicDelta1s;
        inputs[9] = obs.HedonicDelta1m;
        inputs[10] = obs.OffspringRisk;
        inputs[11] = obs.StrangerThreat;

        float* outputs = stackalloc float[OutputCount];
        for (int o = 0; o < OutputCount; o++)
        {
            float sum = Biases[o];
            int row = o * InputCount;
            for (int i = 0; i < InputCount; i++)
            {
                sum += Weights[row + i] * inputs[i];
            }
            outputs[o] = MathF.Tanh(sum);
        }

        return new NeuroActionIntent
        {
            MoveX = outputs[0],
            MoveZ = outputs[1],
            SeekFoodWeight = Math.Clamp((outputs[2] + 1.0f) * 0.5f, 0f, 1f),
            FleeHazardWeight = Math.Clamp((outputs[3] + 1.0f) * 0.5f, 0f, 1f),
            ManipulateObjectWeight = Math.Clamp((outputs[4] + 1.0f) * 0.5f, 0f, 1f),
            SocializeOrTeachWeight = Math.Clamp((outputs[5] + 1.0f) * 0.5f, 0f, 1f)
        };
    }

    /// <summary>
    /// Online supervised / DAgger policy distillation step (0-byte heap allocation).
    /// Trains the 6x12 Core weights from player controls or an external Vision/LLM bot run.
    /// </summary>
    public void ObserveDemonstration(in NeuroObservation obs, in NeuroActionIntent target, float learningRate = 0.04f)
    {
        float* inputs = stackalloc float[InputCount];
        inputs[0] = obs.FoodDeficit;
        inputs[1] = obs.RestDeficit;
        inputs[2] = obs.BoredomDeficit;
        inputs[3] = obs.ComfortDeficit;
        inputs[4] = obs.PainSlider;
        inputs[5] = obs.HeatDamageSlider;
        inputs[6] = obs.TraumaProximity;
        inputs[7] = obs.JoyProximity;
        inputs[8] = obs.HedonicDelta1s;
        inputs[9] = obs.HedonicDelta1m;
        inputs[10] = obs.OffspringRisk;
        inputs[11] = obs.StrangerThreat;

        float* targets = stackalloc float[OutputCount];
        targets[0] = Math.Clamp(target.MoveX, -1f, 1f);
        targets[1] = Math.Clamp(target.MoveZ, -1f, 1f);
        targets[2] = Math.Clamp(target.SeekFoodWeight * 2f - 1f, -1f, 1f);
        targets[3] = Math.Clamp(target.FleeHazardWeight * 2f - 1f, -1f, 1f);
        targets[4] = Math.Clamp(target.ManipulateObjectWeight * 2f - 1f, -1f, 1f);
        targets[5] = Math.Clamp(target.SocializeOrTeachWeight * 2f - 1f, -1f, 1f);

        float sqErrSum = 0f;
        float lr = Math.Clamp(learningRate, 0.001f, 0.25f);
        for (int o = 0; o < OutputCount; o++)
        {
            float sum = Biases[o];
            int row = o * InputCount;
            for (int i = 0; i < InputCount; i++)
            {
                sum += Weights[row + i] * inputs[i];
            }
            float pred = MathF.Tanh(sum);
            float err = targets[o] - pred;
            sqErrSum += err * err;

            float grad = err * (1.0f - pred * pred);
            Biases[o] = Math.Clamp(Biases[o] + lr * grad, -4.0f, 4.0f);
            for (int i = 0; i < InputCount; i++)
            {
                Weights[row + i] = Math.Clamp(Weights[row + i] + lr * grad * inputs[i], -4.0f, 4.0f);
            }
        }

        ObservedSamples++;
        CumulativeLoss += sqErrSum / OutputCount;
    }

    public readonly string ToJson(string sourceModelName)
    {
        var sb = new StringBuilder(1024);
        sb.Append("{\"sourceModel\":\"").Append(sourceModelName).Append("\",");
        sb.Append("\"observedSamples\":").Append(ObservedSamples).Append(',');
        sb.Append("\"biases\":[");
        for (int o = 0; o < OutputCount; o++)
        {
            if (o > 0) sb.Append(',');
            sb.Append(Biases[o].ToString("R", CultureInfo.InvariantCulture));
        }
        sb.Append("],\"weights\":[");
        for (int w = 0; w < WeightCount; w++)
        {
            if (w > 0) sb.Append(',');
            sb.Append(Weights[w].ToString("R", CultureInfo.InvariantCulture));
        }
        sb.Append("]}");
        return sb.ToString();
    }

    public static bool TryFromJson(string json, out DistilledPolicyWeights policy)
    {
        policy = CreateDefault();
        if (string.IsNullOrWhiteSpace(json)) return false;
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.TryGetProperty("observedSamples", out var samplesEl))
            {
                policy.ObservedSamples = samplesEl.GetUInt32();
            }
            if (root.TryGetProperty("biases", out var biasesEl) && biasesEl.ValueKind == System.Text.Json.JsonValueKind.Array)
            {
                int i = 0;
                foreach (var v in biasesEl.EnumerateArray())
                {
                    if (i >= OutputCount) break;
                    policy.Biases[i++] = v.GetSingle();
                }
            }
            if (root.TryGetProperty("weights", out var weightsEl) && weightsEl.ValueKind == System.Text.Json.JsonValueKind.Array)
            {
                int i = 0;
                foreach (var v in weightsEl.EnumerateArray())
                {
                    if (i >= WeightCount) break;
                    policy.Weights[i++] = v.GetSingle();
                }
            }
            return true;
        }
        catch
        {
            return false;
        }
    }
}
