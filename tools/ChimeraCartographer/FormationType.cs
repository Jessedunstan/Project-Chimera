using System;

namespace Chimera.Cartographer;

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
