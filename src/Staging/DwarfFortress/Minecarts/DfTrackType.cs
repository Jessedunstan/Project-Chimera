namespace Chimera.Staging.DwarfFortress.Minecarts;

public enum DfTrackType : byte
{
    None = 0,
    FlatEastWest = 1,
    FlatNorthSouth = 2,
    SlopeDownNorth = 3,
    SlopeDownSouth = 4,
    SlopeDownEast = 5,
    SlopeDownWest = 6,
    TurnNorthEast = 7,
    TurnNorthWest = 8,
    TurnSouthEast = 9,
    TurnSouthWest = 10,
    PoweredRollerEast = 11,
    PoweredRollerNorth = 12,
    FrictionStopLowest = 13,
    FrictionStopMedium = 14,
    FrictionStopHighest = 15
}
