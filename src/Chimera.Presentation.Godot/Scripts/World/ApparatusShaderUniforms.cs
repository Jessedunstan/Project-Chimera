using System.Collections.Generic;
using Godot;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Main-thread <see cref="StringName"/> interning table for apparatus shader uniforms.
/// Eliminates per-frame <see cref="StringName"/> allocations from <c>SetShaderParameter("u_...", ...)</c>
/// calls across all apparatus presenters (0-byte steady-state GC).
/// </summary>
internal static class ApparatusUniforms
{
    private static readonly Dictionary<string, StringName> s_cache = new(128, System.StringComparer.Ordinal);

    public static StringName Get(string uniformName)
    {
        if (!s_cache.TryGetValue(uniformName, out StringName? sn))
        {
            sn = new StringName(uniformName);
            s_cache[uniformName] = sn;
        }
        return sn;
    }
}
