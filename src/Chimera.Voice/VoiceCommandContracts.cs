namespace Chimera.Voice;

/// <summary>
/// Domain-specific simulation actions parsed from natural speech commands.
/// </summary>
public enum VoiceCommandAction : byte
{
    Unknown = 0,
    
    // Fortress & Mining Actions
    MineVoxelArea = 1,
    ConstructWall = 2,
    PlantCrops = 3,
    HoneTool = 4,
    ReforgeAnvil = 5,

    // Pawn & Defense Actions
    DraftColonist = 10,
    ReleaseDraft = 11,
    OrderRetreatToShelter = 12,
    AttackTarget = 13,

    // Environmental & Storyteller
    TriggerSoundtrackNext = 20,
    ToggleMuteSoundtrack = 21,
    SetStorytellerPacing = 22,
    RequestTacticalReport = 23
}

/// <summary>
/// Parsed voice command containing intent, target entity or voxel coordinates, confidence score, and raw transcript.
/// Zero heap allocations in inner dispatch loops.
/// </summary>
public readonly record struct ParsedVoiceCommand(
    VoiceCommandAction Action,
    string IntentKey,
    uint TargetEntityId = 0,
    int TargetX = 0,
    int TargetY = 0,
    int TargetZ = 0,
    float Confidence = 1.0f,
    string RawTranscript = "")
{
    public bool IsRecognized => Action != VoiceCommandAction.Unknown && Confidence >= 0.35f;
}
