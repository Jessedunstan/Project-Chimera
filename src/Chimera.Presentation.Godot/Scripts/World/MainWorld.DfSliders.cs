using System;
using System.Globalization;
using Chimera.Core.Macro.Sliders;
using Chimera.Core.MathEngine;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Wires <see cref="DfUniversalSliderAdapter"/> into MainWorld's continuous parameter bank
/// and <see cref="Chimera.Core.Macro.Hydrology.DfSubterraneanHydrologyEngine"/>, with
/// Command Chat inspection and runtime tuning via <c>/dfslider</c>.
/// </summary>
public partial class MainWorld
{
    private readonly DfUniversalSliderAdapter _dfSliderAdapter = new();

    private static readonly (string Name, ushort Id)[] DfSliderBindings =
    {
        ("age", DfSliderDefinitions.GeologicalAgeSliderId),
        ("tectonic", DfSliderDefinitions.TectonicActivitySliderId),
        ("permeability", DfSliderDefinitions.AquiferPermeabilitySliderId),
        ("geothermal", DfSliderDefinitions.GeothermalGradientSliderId),
        ("tensile", DfSliderDefinitions.MetalTensileMultiplierSliderId),
        ("veins", DfSliderDefinitions.MineralVeinAbundanceSliderId),
        ("cavern", DfSliderDefinitions.CavernFrequencySliderId),
        ("flow", DfSliderDefinitions.HydrologyFlowRateSliderId),
        ("conduction", DfSliderDefinitions.AtmosphericConductionSliderId),
    };

    private void InitializeDfSliders()
    {
        for (int i = 0; i < DfSliderBindings.Length; i++)
        {
            ushort id = DfSliderBindings[i].Id;
            float val = _commandLineSliderBank.GetSliderValue((SliderId)id);
            _dfSliderAdapter.SetSlider(id, val);
        }

        if (_hydrologyEngine != null)
        {
            _dfSliderAdapter.SynchronizeHydrology(_hydrologyEngine);
        }
    }

    private bool TryHandleDfSlidersCommand(string[] parts)
    {
        if (parts.Length >= 4 && parts[1].Equals("set", StringComparison.OrdinalIgnoreCase))
        {
            string key = parts[2].ToLowerInvariant();
            if (!float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float rawVal))
            {
                _commandChat?.AddLogMessage("[color=#ff8a65]Usage: /dfslider set <age|tectonic|permeability|geothermal|tensile|veins|cavern|flow|conduction> <0..1>[/color]");
                return true;
            }

            ushort? matchedId = null;
            for (int i = 0; i < DfSliderBindings.Length; i++)
            {
                if (DfSliderBindings[i].Name == key || DfSliderBindings[i].Id.ToString(CultureInfo.InvariantCulture) == key)
                {
                    matchedId = DfSliderBindings[i].Id;
                    break;
                }
            }

            if (matchedId == null || !_dfSliderAdapter.SetSlider(matchedId.Value, rawVal))
            {
                _commandChat?.AddLogMessage($"[color=#ff8a65]Unknown DF slider '{parts[2]}'. Valid: age, tectonic, permeability, geothermal, tensile, veins, cavern, flow, conduction.[/color]");
                return true;
            }

            float clamped = Math.Clamp(rawVal, 0.0f, 1.0f);
            _commandLineSliderBank.SetSliderValue((SliderId)matchedId.Value, clamped);
            if (_hydrologyEngine != null)
            {
                _dfSliderAdapter.SynchronizeHydrology(_hydrologyEngine);
            }

            _commandChat?.AddLogMessage(
                $"[color=#80cbc4]🎚️ DF Slider {key} (#{matchedId.Value}) = {clamped:F2}[/color] | " +
                $"Hydrology Perm={_hydrologyEngine?.PermeabilityMultiplier ?? 0f:F2}x Flow={_hydrologyEngine?.FlowRateMultiplier ?? 0f:F2}x | " +
                $"Geothermal={_dfSliderAdapter.GetEffectiveGeothermalGradient():F1} K/m | Tensile={_dfSliderAdapter.GetEffectiveTensileMultiplier():F2}x");
            return true;
        }

        _commandChat?.AddLogMessage(
            $"[color=#80cbc4]🎚️ DF Universal Sliders:[/color] " +
            $"Age={_dfSliderAdapter.GeologicalAge:F2} Tectonic={_dfSliderAdapter.TectonicActivity:F2} " +
            $"Perm={_dfSliderAdapter.AquiferPermeability:F2} Flow={_dfSliderAdapter.HydrologyFlowRate:F2} " +
            $"Geothermal={_dfSliderAdapter.GetEffectiveGeothermalGradient():F1} K/m " +
            $"Tensile={_dfSliderAdapter.GetEffectiveTensileMultiplier():F2}x " +
            $"Veins={_dfSliderAdapter.MineralVeinAbundance:F2} Cavern={_dfSliderAdapter.CavernFrequency:F2} " +
            $"Conduction={_dfSliderAdapter.AtmosphericConduction:F2}. " +
            $"Use [color=#b2dfdb]/dfslider set <name> <0..1>[/color].");
        return true;
    }
}
