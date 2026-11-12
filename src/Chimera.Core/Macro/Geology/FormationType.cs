using System;

namespace Chimera.Core.Macro.Geology;

/// <summary>
/// Bitmask flags identifying geological formation categories.
/// Conforms to Law I (Pure C# Core) and Law V (Zero hardcoding).
/// </summary>
[Flags]
public enum FormationType
{
    None = 0,
    Lake = 1 << 0,
    Canyon = 1 << 1,
    Spire = 1 << 2,
    Aquifer = 1 << 3,
    Cave = 1 << 4,
    All = Lake | Canyon | Spire | Aquifer | Cave
}
