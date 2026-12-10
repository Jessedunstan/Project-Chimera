using System;
using System.Globalization;

namespace Chimera.Core.MathEngine;

/// <summary>
/// Parses a command line slider override: <c>--slider=&lt;SliderIdName&gt;=&lt;value&gt;</c>, for example
/// <c>--slider=StreamingGenerationThreads=1</c>. The name is a <see cref="SliderId"/> name; the value must be inside the
/// registered range of the slider. The value uses a dot as the decimal mark.
/// </summary>
public static class SliderOverrideArgument
{
    public const string Prefix = "--slider=";

    /// <summary>True when the argument is a slider override (valid or not).</summary>
    public static bool IsSliderArgument(string argument) =>
        argument != null && argument.StartsWith(Prefix, StringComparison.Ordinal);

    /// <summary>
    /// Parses one slider override. Returns false with an error text that says what to fix when the format, the name or
    /// the value is wrong.
    /// </summary>
    public static bool TryParse(string argument, out SliderId id, out float value, out string error)
    {
        id = default;
        value = 0f;
        error = string.Empty;
        if (!IsSliderArgument(argument))
        {
            error = $"'{argument}' is not a slider override. Use {Prefix}<SliderIdName>=<value>.";
            return false;
        }

        string body = argument[Prefix.Length..];
        int equals = body.IndexOf('=');
        if (equals <= 0 || equals == body.Length - 1)
        {
            error = $"'{argument}' has no name or no value. Use {Prefix}<SliderIdName>=<value>, for example {Prefix}StreamingGenerationThreads=1.";
            return false;
        }

        string name = body[..equals];
        string valueText = body[(equals + 1)..];
        if (!char.IsLetter(name[0]) || !Enum.TryParse(name, ignoreCase: false, out id) || !Enum.IsDefined(id)
            || !ContinuousParameterBank.TryGetDefinition(id, out var definition))
        {
            error = $"'{name}' is not a registered slider name. Use a SliderId name, for example StreamingGenerationThreads.";
            return false;
        }

        if (!float.TryParse(valueText, NumberStyles.Float, CultureInfo.InvariantCulture, out value) || !float.IsFinite(value))
        {
            error = $"'{valueText}' is not a number. Use a dot as the decimal mark.";
            return false;
        }

        if (value < definition.MinValue || value > definition.MaxValue)
        {
            error = $"{name}={value.ToString(CultureInfo.InvariantCulture)} is outside the slider range {definition.MinValue.ToString(CultureInfo.InvariantCulture)} to {definition.MaxValue.ToString(CultureInfo.InvariantCulture)}.";
            return false;
        }

        return true;
    }
}
