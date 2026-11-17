using System;

namespace Chimera.Staging.HypergraphGenetics;

/// <summary>
/// Bitmask flags representing discrete morphological phase transitions and bifurcation states.
/// Triggered dynamically when continuous underlying sliders cross non-linear Hox gene bifurcations.
/// </summary>
[Flags]
public enum MorphologicalFlags : uint
{
    None = 0,

    // Limb & Joint Topologies (Bits 0..3)
    SupernumeraryJointSegments = 1 << 0, // Extra knuckle/wrist articulate joints (high agility + grip)
    PrehensileClimbingDigits   = 1 << 1, // Opposable hallux / recurved talons
    DigitigradeSpragLimb       = 1 << 2, // Digitigrade sprint extension
    SyndactylyWebbing          = 1 << 3, // Interdigital membrane (aquatic/mud paddle)

    // Sensory & Cephalic Bifurcations (Bits 4..7)
    AtrophiedBlindOcularPits   = 1 << 4, // Eyes sealed behind opaque dermal tissue
    HypertrophicAuditoryConchs = 1 << 5, // Enlarged sound-gathering pinnas (subterranean echo)
    VibrissalCrustaceanSensors = 1 << 6, // Micro-seismic vibration whisker array
    InfraredPitReceptors       = 1 << 7, // Thermal pit organs detecting thermal plumes / warm bodies

    // Integument & Epidermal Phase States (Bits 8..11)
    SubterraneanChitinousCarapace = 1 << 8, // Chitinous/keratinized plating from heavy mineral exposure
    BioluminescentDermalGland     = 1 << 9, // Symbiotic luciferin glow pores
    MucousHydrophobicCuticle      = 1 << 10, // Slime sheath reducing viscous drag in mud
    InsulativeSubcutaneousLipid   = 1 << 11, // Extreme thermal cold buffer

    // Internal Visceral Specializations (Bits 12..15)
    DoubleBarreledThorax       = 1 << 12, // Expanded lung/oxygen capacity for high-gravity or low-O2 caverns
    RadioresistantGuanineGlands = 1 << 13, // Melanin/guanine lattice absorbing ionizing radiation
    GizzardLithicMill           = 1 << 14, // Mineral digestive gizzard grinding granite/silt
    AnoxicMetabolicDepression   = 1 << 15  // Ability to enter reversible torpor when CO2 rises
}
