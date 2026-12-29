<#
.SYNOPSIS
  Builds docs/architecture/causal_lattice.json from live repo state (Core, Core-Orphaned, Staging)
  plus the Brain-Bubble closed loops, Sensory Membrane, External Groups, and DF/RimWorld missing parity catalog.
#>
$ErrorActionPreference = "Stop"
$repo = Split-Path -Parent $PSScriptRoot
Set-Location $repo

$nodes = [System.Collections.Generic.List[object]]::new()
$addedIds = [System.Collections.Generic.HashSet[string]]::new()

function Add-Node {
    param(
        [string]$Id,
        [string]$Label,
        [string]$Status,        # wired_running | wired_partial | core_unwired | staged_rd | df_missing | rimworld_missing
        [string]$Zone,          # internal_brain | sensory_membrane | external_world
        [string]$Group,         # brain_loop | genetics | sensory | voxel_physics | anatomy_medical | social_culture | economy_work | ecology_fauna | df_rimworld_missing
        [string[]]$Inputs = @(),
        [string[]]$Outputs = @(),
        [string[]]$Conflicts = @(),
        [string[]]$GeneDrivers = @(),
        [string]$SensoryGate = "",
        [string]$FilePath = "",
        [string]$Notes = ""
    )
    if ($addedIds.Contains($Id)) { return }
    $null = $addedIds.Add($Id)
    $nodes.Add([ordered]@{
        id          = $Id
        label       = $Label
        status      = $Status
        zone        = $Zone
        group       = $Group
        inputs      = @($Inputs)
        outputs     = @($Outputs)
        conflicts   = @($Conflicts)
        geneDrivers = @($GeneDrivers)
        sensoryGate = $SensoryGate
        filePath    = $FilePath
        notes       = $Notes
    })
}

# ============================================================================
# 1. INTERNAL BRAIN BUBBLE: GENETIC ROOT & TEMPERAMENTS
# ============================================================================
Add-Node -Id "gene_dwarf_genome" -Label "DwarfGenome & Meiosis Inheritance" -Status "wired_running" -Zone "internal_brain" -Group "genetics" `
    -Outputs @("brain_metabolism","brain_pain","brain_dopamine_sens","brain_empathy","brain_neuroticism","brain_curiosity","brain_conformity") `
    -FilePath "src/Chimera.Core/Micro/Psychology/DwarfGenome.cs" `
    -Notes "52-byte unmanaged genome; deterministic parent crossover + pleiotropic coupling."

Add-Node -Id "gene_personality_traits" -Label "TraitPsychologyProfile (Temperaments)" -Status "wired_running" -Zone "internal_brain" -Group "genetics" `
    -Inputs @("gene_dwarf_genome") `
    -Outputs @("brain_empathy","brain_neuroticism","brain_social_drive","brain_triadic_senate") `
    -FilePath "src/Chimera.Core/Micro/Thoughts/TraitPsychologyProfile.cs" `
    -Notes "Governs Big-5/trait flags, agreeableness, abrasiveness, and social biases."

# ============================================================================
# 2. SENSORY MEMBRANE (THE ONLY GATEWAY INTO THE BRAIN BUBBLE)
# ============================================================================
Add-Node -Id "sense_sight" -Label "Sight & Foveal Gaze Transducer" -Status "wired_partial" -Zone "sensory_membrane" -Group "sensory" `
    -Inputs @("ext_voxel_world","ext_spore_light","ext_social_web","ext_anatomical_combat") `
    -Outputs @("brain_fear","brain_curiosity","brain_empathy","brain_beauty_comfort") `
    -FilePath "src/Chimera.Core/Micro/Perception/PawnSensoryPerception.cs" `
    -Notes "Core PawnSensoryPerception is currently Core-Orphaned; needs full wiring to MainWorld snapshot."

Add-Node -Id "sense_sound" -Label "Acoustic & Seismic Sound Transducer" -Status "wired_running" -Zone "sensory_membrane" -Group "sensory" `
    -Inputs @("ext_acoustics","ext_structural_cavein","ext_social_web") `
    -Outputs @("brain_fear","brain_empathy","brain_curiosity") `
    -FilePath "src/Chimera.Core/Macro/Acoustics/MicroSeismicAcousticsEngine.cs" `
    -Notes "Cavern acoustics & shockwave arousal."

Add-Node -Id "sense_touch_pain" -Label "Nociception, Touch & Comfort Transducer" -Status "wired_running" -Zone "sensory_membrane" -Group "sensory" `
    -Inputs @("ext_df_anatomy","ext_aabb_physics","ext_fluid_immersion") `
    -Outputs @("brain_pain","brain_beauty_comfort","brain_fear") `
    -FilePath "src/Chimera.Core/Macro/Anatomy/DfAnatomicalDamageEvaluator.cs" `
    -Notes "Concentric tissue damage, kinetic hits, and surface contact."

Add-Node -Id "sense_taste_smell" -Label "Chemosensory (Taste, Miasma & Spores)" -Status "wired_partial" -Zone "sensory_membrane" -Group "sensory" `
    -Inputs @("ext_spore_inhalation","ext_brewing_food","ext_hydrology") `
    -Outputs @("brain_hunger","brain_want_eat","brain_pain","brain_fear") `
    -FilePath "src/Chimera.Core/Micro/Physiology/SubterraneanSporeInhalationEngine.cs" `
    -Notes "Spore inhalation live; miasma/palatability taste feedback partial."

Add-Node -Id "sense_thermo_atmo" -Label "Thermal & Atmospheric Transducer" -Status "wired_running" -Zone "sensory_membrane" -Group "sensory" `
    -Inputs @("ext_thermodynamics","ext_weather","ext_respiration") `
    -Outputs @("brain_beauty_comfort","brain_pain","brain_fear") `
    -FilePath "src/Chimera.Core/Macro/Atmosphere/AlpineSurfaceClimate.cs" `
    -Notes "Ambient temperature, wind chill, and atmospheric pressure."

Add-Node -Id "sense_interoception" -Label "Internal Interoception (Caloric/Fatigue/Tox)" -Status "wired_running" -Zone "sensory_membrane" -Group "sensory" `
    -Inputs @("ext_pharmacokinetics","ext_respiration") `
    -Outputs @("brain_metabolism","brain_hunger","brain_fatigue","brain_pain") `
    -FilePath "src/Chimera.Core/Micro/Physiology/ColonistPharmacokineticsRecord.cs" `
    -Notes "Tracks internal blood/toxin/metabolic state."

# ============================================================================
# 3. INTERNAL BRAIN BUBBLE: CLOSED LOOPS & REGULATORS
# ============================================================================
Add-Node -Id "brain_metabolism" -Label "Metabolism & Energy Expenditure" -Status "wired_running" -Zone "internal_brain" -Group "brain_loop" `
    -Inputs @("gene_dwarf_genome","sense_interoception","ext_job_driver") -Outputs @("brain_hunger","brain_fatigue") `
    -GeneDrivers @("MetabolicRate","CaloricEfficiency") -FilePath "src/Chimera.Core/Micro/Needs/PawnNeedTracker.cs"

Add-Node -Id "brain_hunger" -Label "Hunger Homeostatic Signal" -Status "wired_running" -Zone "internal_brain" -Group "brain_loop" `
    -Inputs @("brain_metabolism","sense_interoception","sense_taste_smell") -Outputs @("brain_want_eat","brain_mood") `
    -GeneDrivers @("MetabolicRate") -FilePath "src/Chimera.Core/Micro/Needs/ContinuousNeedCurves.cs"

Add-Node -Id "brain_want_eat" -Label "Want / Goal: Eat" -Status "wired_running" -Zone "internal_brain" -Group "brain_loop" `
    -Inputs @("brain_hunger") -Outputs @("ext_job_driver","brain_dopamine_reward") `
    -FilePath "src/Chimera.Core/Micro/Needs/PawnNeedTracker.cs"

Add-Node -Id "brain_fatigue" -Label "Fatigue & Rest Signal" -Status "wired_running" -Zone "internal_brain" -Group "brain_loop" `
    -Inputs @("brain_metabolism","sense_interoception") -Outputs @("brain_want_sleep","brain_mood") `
    -FilePath "src/Chimera.Core/Micro/Needs/NeedDef.cs"

Add-Node -Id "brain_want_sleep" -Label "Want / Goal: Sleep" -Status "wired_running" -Zone "internal_brain" -Group "brain_loop" `
    -Inputs @("brain_fatigue") -Outputs @("ext_job_driver","brain_dopamine_reward") `
    -FilePath "src/Chimera.Core/Micro/Needs/PawnNeedTracker.cs"

Add-Node -Id "brain_fear" -Label "Threat Appraisal & Fear" -Status "wired_running" -Zone "internal_brain" -Group "brain_loop" `
    -Inputs @("sense_sight","sense_sound","sense_touch_pain","sense_thermo_atmo","brain_neuroticism") -Outputs @("brain_want_safety","brain_mood") `
    -GeneDrivers @("PainSensitivity") -FilePath "src/Chimera.Core/Micro/Psychology/TraumaAndCatharsisSystem.cs"

Add-Node -Id "brain_want_safety" -Label "Want / Goal: Safety & Cover" -Status "wired_running" -Zone "internal_brain" -Group "brain_loop" `
    -Inputs @("brain_fear") -Outputs @("ext_job_driver","brain_dopamine_reward") `
    -FilePath "src/Chimera.Core/Micro/Combat/ColonistTacticalCombatEngine.cs"

Add-Node -Id "brain_empathy" -Label "Empathy & Peer Affect Mirroring" -Status "wired_partial" -Zone "internal_brain" -Group "brain_loop" `
    -Inputs @("gene_dwarf_genome","gene_personality_traits","sense_sight","sense_sound") -Outputs @("brain_want_bond_help","brain_mood") `
    -GeneDrivers @("SocialMimicryDrive","TeachingWillingness") -FilePath "src/Chimera.Core/Micro/Social/SocialAffinityEvaluator.cs" `
    -Notes "Social affinity exists; explicit mirror-empathy loop needs Phase 2 unification."

Add-Node -Id "brain_want_bond_help" -Label "Want / Goal: Social Bond / Teach / Help" -Status "wired_partial" -Zone "internal_brain" -Group "brain_loop" `
    -Inputs @("brain_empathy","brain_social_drive") -Outputs @("ext_social_web","brain_dopamine_reward") `
    -GeneDrivers @("TeachingJoyBonus","ConformityWeight") -FilePath "src/Chimera.Core/Micro/Social/ElderTeachingState.cs"

Add-Node -Id "brain_curiosity" -Label "Active Inference Curiosity" -Status "core_unwired" -Zone "internal_brain" -Group "brain_loop" `
    -Inputs @("gene_dwarf_genome","sense_sight","sense_sound") -Outputs @("brain_want_explore") `
    -FilePath "src/Chimera.Core/Micro/Psychology/ActiveInferenceCuriosityEngine.cs" `
    -Notes "Core-Orphaned: built in Core, not yet wired into MainWorld."

Add-Node -Id "brain_want_explore" -Label "Want / Goal: Explore & Learn" -Status "core_unwired" -Zone "internal_brain" -Group "brain_loop" `
    -Inputs @("brain_curiosity") -Outputs @("ext_job_driver","brain_dopamine_reward") `
    -FilePath "src/Chimera.Core/Micro/Psychology/ActiveInferenceCuriosityEngine.cs"

Add-Node -Id "brain_beauty_comfort" -Label "Spatial Comfort & Beauty Appraisal" -Status "wired_running" -Zone "internal_brain" -Group "brain_loop" `
    -Inputs @("sense_sight","sense_touch_pain","sense_thermo_atmo") -Outputs @("brain_want_comfort","brain_mood") `
    -GeneDrivers @("ThermalToleranceWidth") -FilePath "src/Chimera.Core/Micro/Psychology/SubterraneanPsychologyEngine.cs"

Add-Node -Id "brain_want_comfort" -Label "Want / Goal: Shelter & Comfort" -Status "wired_running" -Zone "internal_brain" -Group "brain_loop" `
    -Inputs @("brain_beauty_comfort") -Outputs @("ext_job_driver","brain_dopamine_reward") `
    -FilePath "src/Chimera.Core/Micro/Needs/PawnNeedTracker.cs"

Add-Node -Id "brain_pain" -Label "Pain & Nociceptive Distress" -Status "wired_running" -Zone "internal_brain" -Group "brain_loop" `
    -Inputs @("gene_dwarf_genome","sense_touch_pain","sense_taste_smell","sense_thermo_atmo","sense_interoception") -Outputs @("brain_want_heal","brain_mood") `
    -GeneDrivers @("PainSensitivity") -FilePath "src/Chimera.Core/Micro/Anatomy/PawnHealthSet.cs"

Add-Node -Id "brain_want_heal" -Label "Want / Goal: Treat Wounds / Rest" -Status "wired_partial" -Zone "internal_brain" -Group "brain_loop" `
    -Inputs @("brain_pain") -Outputs @("ext_job_driver","brain_dopamine_reward") `
    -FilePath "src/Chimera.Core/Micro/Fantasy/AlchemicalFlaskAndSurgeryEngine.cs"

Add-Node -Id "brain_neuroticism" -Label "Neuroticism & Stress Amplifier" -Status "wired_running" -Zone "internal_brain" -Group "brain_loop" `
    -Inputs @("gene_dwarf_genome","gene_personality_traits") -Outputs @("brain_fear","brain_mental_break") `
    -FilePath "src/Chimera.Core/Micro/Thoughts/TraitPsychologyProfile.cs"

Add-Node -Id "brain_conformity" -Label "Conformity & Norm Pressure" -Status "wired_running" -Zone "internal_brain" -Group "brain_loop" `
    -Inputs @("gene_dwarf_genome","ext_faith_ideoligion") -Outputs @("brain_want_ritual","brain_mood") `
    -GeneDrivers @("ConformityWeight") -FilePath "src/Chimera.Core/Micro/Fantasy/IdeoligionDogmaAndRituals.cs"

Add-Node -Id "brain_want_ritual" -Label "Want / Goal: Prayer & Ritual" -Status "wired_running" -Zone "internal_brain" -Group "brain_loop" `
    -Inputs @("brain_conformity") -Outputs @("ext_faith_ideoligion","brain_dopamine_reward") `
    -FilePath "src/Chimera.Core/Micro/Fantasy/FaithPowerReservoir.cs"

Add-Node -Id "brain_social_drive" -Label "Social Need & Companionship" -Status "wired_running" -Zone "internal_brain" -Group "brain_loop" `
    -Inputs @("gene_personality_traits") -Outputs @("brain_want_bond_help","brain_mood") `
    -FilePath "src/Chimera.Core/Micro/SocialWeb/SocialInteractionSimulator.cs"

Add-Node -Id "brain_dopamine_sens" -Label "Genetic Dopamine Sensitivity" -Status "wired_partial" -Zone "internal_brain" -Group "genetics" `
    -Inputs @("gene_dwarf_genome") -Outputs @("brain_dopamine_reward") `
    -GeneDrivers @("TeachingJoyBonus") -FilePath "src/Chimera.Core/Micro/Psychology/DwarfGenome.cs" `
    -Notes "Unifies satiation-gated dopamine reward scaling across all wants."

Add-Node -Id "brain_dopamine_reward" -Label "Satiation-Gated Dopamine Reward" -Status "wired_running" -Zone "internal_brain" -Group "brain_loop" `
    -Inputs @("brain_dopamine_sens","brain_want_eat","brain_want_sleep","brain_want_safety","brain_want_bond_help","brain_want_explore","brain_want_comfort","brain_want_heal","brain_want_ritual") `
    -Outputs @("brain_mood","brain_want_eat","brain_want_sleep","brain_want_safety","brain_want_bond_help","brain_want_explore","brain_want_comfort","brain_want_heal","brain_want_ritual") `
    -FilePath "src/Chimera.Core/Micro/Psychology/BrainBubbleClosedLoopEngine.cs" `
    -Notes "dDopamine = sensitivity * Want * Satisfaction * (1 - Tolerance). Drops Want on completion."

Add-Node -Id "brain_triadic_senate" -Label "Triadic Inner Senate (Impulse/Reason/Conscience)" -Status "core_unwired" -Zone "internal_brain" -Group "brain_loop" `
    -Inputs @("gene_personality_traits","brain_mood") -Outputs @("brain_mental_break","ext_job_driver") `
    -FilePath "src/Chimera.Core/Micro/Psychology/TriadicInnerSenate.cs" `
    -Notes "Core-Orphaned: built in Core, not yet wired into live pawn decision loop."

Add-Node -Id "brain_mood" -Label "Continuous Mood & Thought Memory" -Status "wired_running" -Zone "internal_brain" -Group "brain_loop" `
    -Inputs @("brain_hunger","brain_fatigue","brain_fear","brain_empathy","brain_beauty_comfort","brain_pain","brain_conformity","brain_social_drive","brain_dopamine_reward") `
    -Outputs @("brain_mental_break","brain_triadic_senate") `
    -FilePath "src/Chimera.Core/Micro/Psychology/ContinuousMoodModel.cs"

Add-Node -Id "brain_mental_break" -Label "Mental Break State Machine" -Status "core_unwired" -Zone "internal_brain" -Group "brain_loop" `
    -Inputs @("brain_mood","brain_neuroticism","brain_triadic_senate") -Outputs @("ext_job_driver","ext_social_web") `
    -FilePath "src/Chimera.Core/Micro/Mental/MentalBreakStateMachine.cs" `
    -Notes "Core-Orphaned: built in Core, not yet wired into MainWorld."

# ============================================================================
# 4. EXTERNAL WORLD SYSTEMS (LIVE & PARTIAL)
# ============================================================================
Add-Node -Id "ext_voxel_world" -Label "VoxelWorld & 3D Caverns" -Status "wired_running" -Zone "external_world" -Group "voxel_physics" `
    -Outputs @("sense_sight","ext_structural_cavein","ext_hydrology") -FilePath "src/Chimera.Core/Voxels/VoxelWorld.cs"

Add-Node -Id "ext_aabb_physics" -Label "Swept AABB & Kinetic Physics" -Status "wired_running" -Zone "external_world" -Group "voxel_physics" `
    -Inputs @("ext_voxel_world") -Outputs @("sense_touch_pain") -FilePath "src/Chimera.Core/Physics/AabbVoxelCollider.cs"

Add-Node -Id "ext_structural_cavein" -Label "DF Structural Integrity & Cave-Ins" -Status "wired_running" -Zone "external_world" -Group "voxel_physics" `
    -Inputs @("ext_voxel_world") -Outputs @("sense_sound","sense_touch_pain") -FilePath "src/Chimera.Core/Macro/Structural/StonewrightIntegrityCheck.cs"

Add-Node -Id "ext_hydrology" -Label "DF Subterranean Hydrology & Silt" -Status "wired_running" -Zone "external_world" -Group "voxel_physics" `
    -Inputs @("ext_voxel_world") -Outputs @("sense_taste_smell","ext_fluid_immersion") -FilePath "src/Chimera.Core/Macro/Hydrology/DfSubterraneanHydrologyEngine.cs"

Add-Node -Id "ext_fluid_immersion" -Label "Fluid Submersion & Buoyancy" -Status "wired_running" -Zone "external_world" -Group "voxel_physics" `
    -Inputs @("ext_hydrology") -Outputs @("sense_touch_pain","ext_respiration") -FilePath "src/Chimera.Core/Physics/FluidSubmersionState.cs"

Add-Node -Id "ext_thermodynamics" -Label "DF Thermodynamics & Heat Diffusion" -Status "wired_running" -Zone "external_world" -Group "voxel_physics" `
    -Outputs @("sense_thermo_atmo") -FilePath "src/Chimera.Core/Macro/Thermodynamics/DfThermodynamicsEngine.cs"

Add-Node -Id "ext_weather" -Label "Atmospheric Weather & Precipitation" -Status "wired_running" -Zone "external_world" -Group "voxel_physics" `
    -Outputs @("sense_thermo_atmo") -FilePath "src/Chimera.Core/Macro/Atmosphere/DfAtmosphericWeatherEngine.cs"

Add-Node -Id "ext_acoustics" -Label "Micro-Seismic & Cavern Acoustics" -Status "wired_running" -Zone "external_world" -Group "voxel_physics" `
    -Outputs @("sense_sound") -FilePath "src/Chimera.Core/Macro/Acoustics/MicroSeismicAcousticsEngine.cs"

Add-Node -Id "ext_spore_light" -Label "Spore Bioluminescence" -Status "wired_running" -Zone "external_world" -Group "ecology_fauna" `
    -Outputs @("sense_sight") -FilePath "src/Chimera.Core/Macro/Flora/SporeBioluminescenceEngine.cs"

Add-Node -Id "ext_df_anatomy" -Label "DF Tissue Anatomy & Severed Gibs" -Status "wired_running" -Zone "external_world" -Group "anatomy_medical" `
    -Outputs @("sense_touch_pain") -FilePath "src/Chimera.Core/Macro/Anatomy/DfBodyPartAnatomy.cs"

Add-Node -Id "ext_anatomical_combat" -Label "Anatomical Combat Resolver" -Status "wired_running" -Zone "external_world" -Group "anatomy_medical" `
    -Outputs @("sense_sight","ext_df_anatomy") -FilePath "src/Chimera.Core/Macro/Anatomy/AnatomicalCombatResolver.cs"

Add-Node -Id "ext_pharmacokinetics" -Label "Colonist Pharmacokinetics" -Status "wired_running" -Zone "external_world" -Group "anatomy_medical" `
    -Outputs @("sense_interoception") -FilePath "src/Chimera.Core/Micro/Physiology/ColonistPharmacokineticsRecord.cs"

Add-Node -Id "ext_respiration" -Label "Colonist Respiratory State" -Status "wired_running" -Zone "external_world" -Group "anatomy_medical" `
    -Inputs @("ext_fluid_immersion") -Outputs @("sense_interoception","sense_thermo_atmo") -FilePath "src/Chimera.Core/Micro/Physiology/ColonistRespiratoryState.cs"

Add-Node -Id "ext_spore_inhalation" -Label "Subterranean Spore Inhalation" -Status "wired_running" -Zone "external_world" -Group "anatomy_medical" `
    -Outputs @("sense_taste_smell") -FilePath "src/Chimera.Core/Micro/Physiology/SubterraneanSporeInhalationEngine.cs"

Add-Node -Id "ext_social_web" -Label "Unmanaged Social Matrix & Romance" -Status "wired_running" -Zone "external_world" -Group "social_culture" `
    -Inputs @("brain_want_bond_help","brain_mental_break") -Outputs @("sense_sight","sense_sound") -FilePath "src/Chimera.Core/Micro/SocialWeb/SocialInteractionSimulator.cs"

Add-Node -Id "ext_faith_ideoligion" -Label "Ideoligion Dogma & Faith Power" -Status "wired_running" -Zone "external_world" -Group "social_culture" `
    -Inputs @("brain_want_ritual") -Outputs @("sense_sight","sense_sound") -FilePath "src/Chimera.Core/Micro/Fantasy/FaithPowerReservoir.cs"

Add-Node -Id "ext_job_driver" -Label "PawnJobDriver3D & Blueprint Crew" -Status "wired_running" -Zone "external_world" -Group "economy_work" `
    -Inputs @("brain_want_eat","brain_want_sleep","brain_want_safety","brain_want_explore","brain_want_comfort","brain_want_heal","brain_triadic_senate","brain_mental_break") `
    -Outputs @("brain_metabolism","ext_brewing_food") -FilePath "src/Chimera.Core/Micro/AI/PawnJobDriver3D.cs"

Add-Node -Id "ext_brewing_food" -Label "Brewing, Crops & Hearth Cooking" -Status "wired_running" -Zone "external_world" -Group "economy_work" `
    -Inputs @("ext_job_driver") -Outputs @("sense_taste_smell") -FilePath "src/Chimera.Core/Macro/Brewing/DfBrewingEngine.cs"

# ============================================================================
# 5. AUTO-INGEST CORE-ORPHANED (UNWIRED) & STAGING FILES FROM LIVE REPO
# ============================================================================
$trackerPath = Join-Path $repo "docs\UNFINISHED_WORK_TRACKER.md"
if (Test-Path $trackerPath) {
    $section = ""
    foreach ($line in Get-Content $trackerPath) {
        if ($line -match '^## 2\. Core-Orphaned') { $section = "core_unwired"; continue }
        if ($line -match '^## 3\. Tool') { $section = "skip"; continue }
        if ($line -match '^## 4\. Staging') { $section = "staged_rd"; continue }
        if ($line -match '^## 5\. Staging-Only') { $section = "staged_rd"; continue }
        if (($section -eq "core_unwired" -or $section -eq "staged_rd") -and $line -match '^\-\s+`([^`]+\.cs)`') {
            $rel = $Matches[1]
            $base = [System.IO.Path]::GetFileNameWithoutExtension($rel)
            $id = ($section + "_" + $base).ToLowerInvariant() -replace '[^a-z0-9_]+','_'
            $grp = "voxel_physics"
            if ($rel -match 'Ecology|FoodWeb|Lizard|Rain|Trophic|Territory|Shelter') { $grp = "ecology_fauna" }
            elseif ($rel -match 'Anatomy|Physiology|Vitals|Facial|Hand|Toxico|Bite') { $grp = "anatomy_medical" }
            elseif ($rel -match 'Social|Mental|Psychology|Diplomacy|Wisdom|Triadic|History') { $grp = "social_culture" }
            elseif ($rel -match 'Metallurgy|Smelting|Workstation|Minecart|Apparel|Armament') { $grp = "economy_work" }
            Add-Node -Id $id -Label $base -Status $section -Zone "external_world" -Group $grp `
                -FilePath $rel -Notes "Auto-ingested from UNFINISHED_WORK_TRACKER ($section)."
        }
    }
}

# ============================================================================
# 6. MISSING DWARF FORTRESS & RIMWORLD PARITY CATALOG
# ============================================================================
$missing = @(
    @{ id="df_miss_work_orders"; label="DF Conditional Work Orders (Manager q/j/o)"; status="df_missing"; outputs=@("ext_job_driver"); notes="Rule-based production quotas: 'Make X if count < Y' with material/quality filters." },
    @{ id="df_miss_nested_stockpiles"; label="DF Nested Stockpiles, Bins & Barrels"; status="df_missing"; outputs=@("ext_job_driver"); notes="Hierarchical container hauling, stockpile links, and quantum stockpile prevention." },
    @{ id="df_miss_nobles_mandates"; label="DF Noble Mandates, Demands & Room Tiers"; status="df_missing"; outputs=@("sense_sight","sense_sound","ext_job_driver"); notes="Barons/Mayor mandates, export bans, royal bedroom/dining/tomb value requirements." },
    @{ id="df_miss_hospital_surgery"; label="DF Hospital Diagnosis, Splints, Sutures & Crutches"; status="df_missing"; inputs=@("ext_df_anatomy"); outputs=@("sense_interoception","sense_touch_pain"); notes="Full triage: diagnosis -> traction -> setting bones -> sutures -> crutches." },
    @{ id="df_miss_traps_levers"; label="DF Mechanical Traps, Drawbridges & Lever Links"; status="df_missing"; outputs=@("ext_structural_cavein","ext_anatomical_combat"); notes="Pressure plates, weapon traps, cage traps, and lever-linked floodgates/bridges." },
    @{ id="df_miss_books_arts"; label="DF Procedural Books, Poetry, Music & Dance"; status="df_missing"; outputs=@("sense_sight","sense_sound"); notes="Written codices, libraries, taverns, and cultural performance forms." },
    @{ id="df_miss_curses_vampires"; label="DF Syndromes, Vampires, Werebeasts & Investigations"; status="df_missing"; outputs=@("sense_sight","ext_social_web"); notes="Covert curses, witness interrogation, and justice/accusing loops." },
    @{ id="df_miss_eyelid_blink"; label="DF/Core Eyelid Protection & Blink Reflex"; status="df_missing"; inputs=@("sense_thermo_atmo"); outputs=@("sense_sight"); notes="Corneal moisture, dust/smoke irritant blink reflex, and eyelid injury exposure." },
    @{ id="df_miss_aquifers_wells"; label="DF Aquifers, Wells, Cisterns & Water Filtration"; status="df_missing"; inputs=@("ext_hydrology"); outputs=@("sense_taste_smell","ext_job_driver"); notes="Heavy/light aquifers, bucket-chain wells, and clean vs. stagnant/muddy drinking water." },
    @{ id="df_miss_strange_moods"; label="DF Strange Moods, Artifact Claiming & Insanity"; status="df_missing"; inputs=@("ext_job_driver"); outputs=@("sense_sight","sense_sound"); notes="Fey/secretive/possessed workshop claims, legendary artifact crafting, or melancholy." },
    @{ id="df_miss_taverns_temples"; label="DF Taverns, Temples, Libraries & Guildhalls"; status="df_missing"; outputs=@("sense_sight","sense_sound","ext_social_web"); notes="Dedicated cultural zones driving socialization, prayer, scholarly study, and demonstrations." },

    @{ id="rw_miss_work_priorities"; label="RimWorld 1-4 Work Priorities & 24h Schedule"; status="rimworld_missing"; outputs=@("ext_job_driver"); notes="Per-pawn 1..4 priority grid and hourly Work/Rec/Sleep/Anything timetable." },
    @{ id="rw_miss_zones_areas"; label="RimWorld Allowed Areas & Home/Stockpile Zones"; status="rimworld_missing"; outputs=@("ext_job_driver"); notes="Zone masks restricting colonists/pets during raids or toxic fallout." },
    @{ id="rw_miss_hediff_infection"; label="RimWorld Infection vs. Immunity Race & Diseases"; status="rimworld_missing"; inputs=@("ext_df_anatomy"); outputs=@("sense_interoception"); notes="Wound infection progression vs. immunity %, tending quality, plague/malaria/flu." },
    @{ id="rw_miss_power_spoilage"; label="RimWorld Power Grid, Freezers & Food Spoilage"; status="rimworld_missing"; inputs=@("ext_thermodynamics"); outputs=@("ext_brewing_food","sense_taste_smell"); notes="Aether-spark generation/vessels, room cooling, and temperature-dependent rot." },
    @{ id="rw_miss_world_caravans"; label="RimWorld World-Map Caravans & Ambushes"; status="rimworld_missing"; outputs=@("ext_social_web","ext_job_driver"); notes="Multi-day overland trade/raid travel, pack animals, and dynamic ambushes." },
    @{ id="rw_miss_pregnancy_childcare"; label="RimWorld Pregnancy, Birth & Childcare"; status="rimworld_missing"; inputs=@("ext_social_web","gene_dwarf_genome"); outputs=@("sense_sight","sense_touch_pain"); notes="Gestation, infant feeding/learning, and generational colony growth." },
    @{ id="rw_miss_raid_archetypes"; label="RimWorld Wealth-Scaled Raid Archetypes (Sappers/Siege/Drop)"; status="rimworld_missing"; outputs=@("sense_sight","ext_anatomical_combat"); notes="Breachers, sappers, mortar sieges, and drop-pod assaults." },
    @{ id="rw_miss_runic_prosthetics_surgery"; label="RimWorld Runic Prosthetics, Organ Transplants & Surgical Failure"; status="rimworld_missing"; inputs=@("ext_df_anatomy"); outputs=@("sense_interoception","sense_touch_pain"); notes="Medical bill operations, anesthesia, surgeon skill failure risk, and runic prosthetic part swaps." },
    @{ id="rw_miss_chamber_climate"; label="RimWorld Chamber Climate (Frost-Runes, Vents & Braziers)"; status="rimworld_missing"; inputs=@("ext_thermodynamics"); outputs=@("sense_thermo_atmo"); notes="Active room climate control, heat-wave/cold-snap insulation, and exhaust vents." },
    @{ id="rw_miss_drug_policies"; label="RimWorld Drug Policies, Tolerance & Withdrawal Schedules"; status="rimworld_missing"; inputs=@("ext_pharmacokinetics"); outputs=@("sense_interoception","ext_job_driver"); notes="Scheduled social/mood/addiction dosing policies and chemical withdrawal cascades." },
    @{ id="rw_miss_bill_filters"; label="RimWorld Workbench Bills (Do Until X, Skill & Radius)"; status="rimworld_missing"; outputs=@("ext_job_driver"); notes="Fine-grained workbench bill quotas, ingredient radius limits, and crafter skill bounds." }
)

foreach ($m in $missing) {
    Add-Node -Id $m.id -Label $m.label -Status $m.status -Zone "external_world" -Group "df_rimworld_missing" `
        -Inputs $(if ($m.inputs) { $m.inputs } else { @() }) `
        -Outputs $(if ($m.outputs) { $m.outputs } else { @() }) `
        -Notes $m.notes
}

$outDir = Join-Path $repo "docs\architecture"
New-Item -ItemType Directory -Force $outDir | Out-Null
$outPath = Join-Path $outDir "causal_lattice.json"

$payload = [ordered]@{
    schemaVersion = "1.0.0"
    generatedAt   = (Get-Date -Format "o")
    summary       = [ordered]@{
        totalNodes      = $nodes.Count
        wiredRunning    = @($nodes | Where-Object { $_.status -eq "wired_running" }).Count
        wiredPartial    = @($nodes | Where-Object { $_.status -eq "wired_partial" }).Count
        coreUnwired     = @($nodes | Where-Object { $_.status -eq "core_unwired" }).Count
        stagedRd        = @($nodes | Where-Object { $_.status -eq "staged_rd" }).Count
        dfMissing       = @($nodes | Where-Object { $_.status -eq "df_missing" }).Count
        rimworldMissing = @($nodes | Where-Object { $_.status -eq "rimworld_missing" }).Count
    }
    nodes = $nodes
}

$json = $payload | ConvertTo-Json -Depth 6
[System.IO.File]::WriteAllText($outPath, $json, [System.Text.UTF8Encoding]::new($true))
Write-Output "[LATTICE] Wrote $($nodes.Count) nodes to docs/architecture/causal_lattice.json"
$payload.summary | Format-Table -AutoSize
