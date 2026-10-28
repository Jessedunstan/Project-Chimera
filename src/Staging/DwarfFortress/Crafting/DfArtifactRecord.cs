using System.Runtime.InteropServices;
using Chimera.Staging.DwarfFortress.History;

namespace Chimera.Staging.DwarfFortress.Crafting;

/// <summary>
/// Unmanaged record of an artifact crafted during a strange mood.
/// Receives massive masterwork multiplier and can be stored in unmanaged buffers or chronicle ledgers.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct DfArtifactRecord
{
    public uint ArtifactId;
    public DfFixedString64 Name;
    public uint CreatorEntityId;
    public ushort PrimaryMaterialId;
    public float BaseMaterialValue;
    public float QualityMultiplier;
    public float TotalValue => BaseMaterialValue * QualityMultiplier;
    public ulong CreationMicroTick;

    public DfArtifactRecord(
        uint artifactId,
        DfFixedString64 name,
        uint creatorEntityId,
        ushort primaryMaterialId,
        float baseMaterialValue,
        float qualityMultiplier,
        ulong creationMicroTick)
    {
        ArtifactId = artifactId;
        Name = name;
        CreatorEntityId = creatorEntityId;
        PrimaryMaterialId = primaryMaterialId;
        BaseMaterialValue = baseMaterialValue;
        QualityMultiplier = qualityMultiplier;
        CreationMicroTick = creationMicroTick;
    }
}
