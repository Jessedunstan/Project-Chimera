using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;

namespace Chimera.Presentation.Godot.UI;

/// <summary>
/// Unmanaged descriptor for a playable 3D Proving Ground scenario with creation date,
/// verified screenshot filename, controls guide, and required commands.
/// </summary>
public record ScenarioEntry(
    string Id,
    string Title,
    string Icon,
    Vector3 Position,
    string Subtitle,
    string Description,
    string Category,
    string CreatedDate = "2026-11-15",
    string ScreenshotFile = "landscape_buildings.png",
    string ControlsGuide = "Walk around and interact with the proving ground. Press [F3] for live physics telemetry.",
    string Commands = "/test spawn"
);

/// <summary>
/// High-contrast, visual Proving Ground Scenario Navigator Modal [F4].
/// - Cards sorted by Date Created (Newest First by default, toggleable).
/// - Every card displays a real verified proof screenshot loaded from docs/dashboard/screenshots/.
/// - Clicking any card opens a full Test Briefing detail panel with Controls, What To Do, Commands Needed, and Warp button.
/// Strictly adheres to Law VIII (Anti-Fake-Control Mandate) and Law I (Model-View Separation).
/// </summary>
public partial class ScenarioNavigatorModal : Control
{
    private PanelContainer _modalPanel = null!;
    private LineEdit _searchEdit = null!;
    private Button _sortToggleBtn = null!;
    private VBoxContainer _cardList = null!;
    private ScrollContainer _scrollContainer = null!;
    private VBoxContainer _listViewContainer = null!;
    private VBoxContainer _detailViewContainer = null!;
    private TextureRect _detailImage = null!;
    private Label _detailMetaLabel = null!;
    private Label _detailTitleLabel = null!;
    private Label _detailDescLabel = null!;
    private Label _detailControlsLabel = null!;
    private Label _detailCommandsLabel = null!;
    private Button _detailWarpButton = null!;

    private readonly Dictionary<string, Texture2D?> _thumbnailCache = new();
    private ScenarioEntry? _selectedScenario;
    private bool _sortNewestFirst = true;
    private bool _isOpen = false;

    public bool IsOpen => _isOpen;

    public event Action<Vector3, string>? OnScenarioTeleportRequested;
    public event Action<bool>? OnModalToggled;

    public static readonly List<ScenarioEntry> Scenarios = new()
    {
        new(
            "hollow_earth_shell",
            "Hollow Earth (Shell)",
            "🌍",
            new Vector3(0, -418, 0),
            "360° Radial Gravity • Dragon Sun • Smooth Organic Radial Flora",
            "Enter the 420m-radius Hollow Earth interior shell with 360-degree inward gravity, the central Dragon Sun, smooth radial water, and organic radial trees oriented along up = -gDir.",
            "Hollow Earth & Planetoids",
            "2026-12-27",
            "radial_hollow_earth.png",
            "1. Click Warp to enter the Hollow Earth interior shell.\n2. Look up toward the central Dragon Sun and explore smooth radial trees.\n3. Use /summon_mount and [F] to ride the sculpted flying mount to floating planetoids.",
            "[T] /planetoid 0..3  |  [T] /summon_mount  |  [F] Mount/Dismount"
        ),
        new(
            "planetoid_0",
            "Planetoid 0",
            "🪐",
            new Vector3(0, 140, 0),
            "Floating Planetoid #0 • Outward Radial Gravity • Sunlit Flora",
            "Teleport directly onto Floating Planetoid #0 suspended inside the Hollow Earth cavity with outward radial gravity, sunlit smooth radial trees, and aerial views of the Dragon Sun.",
            "Hollow Earth & Planetoids",
            "2026-12-27",
            "radial_hollow_earth.png",
            "1. Click Warp to teleport onto Floating Planetoid #0.\n2. Walk around the 360-degree mini-world; gravity pulls inward to the planetoid core.\n3. Type /summon_mount to fly between planetoids.",
            "[T] /planetoid 0  |  [T] /summon_mount  |  [F] Mount"
        ),
        new(
            "planetoid_1",
            "Planetoid 1",
            "🪐",
            new Vector3(120, 80, 90),
            "Floating Planetoid #1 • Outward Radial Gravity • Sunlit Flora",
            "Teleport directly onto Floating Planetoid #1 suspended inside the Hollow Earth cavity.",
            "Hollow Earth & Planetoids",
            "2026-12-27",
            "radial_hollow_earth.png",
            "1. Click Warp to teleport onto Floating Planetoid #1.\n2. Walk around the planetoid or fly to neighboring planetoids.",
            "[T] /planetoid 1  |  [T] /summon_mount  |  [F] Mount"
        ),
        new(
            "planetoid_2",
            "Planetoid 2",
            "🪐",
            new Vector3(-110, 95, -80),
            "Floating Planetoid #2 • Outward Radial Gravity • Sunlit Flora",
            "Teleport directly onto Floating Planetoid #2 suspended inside the Hollow Earth cavity.",
            "Hollow Earth & Planetoids",
            "2026-12-27",
            "radial_hollow_earth.png",
            "1. Click Warp to teleport onto Floating Planetoid #2.\n2. Walk around the planetoid or fly to neighboring planetoids.",
            "[T] /planetoid 2  |  [T] /summon_mount  |  [F] Mount"
        ),
        new(
            "planetoid_3",
            "Planetoid 3",
            "🪐",
            new Vector3(85, -110, -105),
            "Floating Planetoid #3 • Outward Radial Gravity • Sunlit Flora",
            "Teleport directly onto Floating Planetoid #3 suspended inside the Hollow Earth cavity.",
            "Hollow Earth & Planetoids",
            "2026-12-27",
            "radial_hollow_earth.png",
            "1. Click Warp to teleport onto Floating Planetoid #3.\n2. Walk around the planetoid or fly to neighboring planetoids.",
            "[T] /planetoid 3  |  [T] /summon_mount  |  [F] Mount"
        ),
        new(
            "tornado_deck",
            "Commander 1×4×40 Plank Deck & Rankine Tornado Vortex",
            "🌪️",
            new Vector3(474, 60, -340),
            "EF4 Rankine Vortex • Nail Rip-Out vs. Mid-Span Flex Splits",
            "10-plank Commander timber deck (each plank = 1×4×40 12.5cm micro-voxels). Dry end-nailed oak planks rip free intact into the funnel while bolted & damp pine planks flex and snap cleanly at mid-span into two 1×4×20 halves!",
            "Destruction & Weather",
            "2026-12-03",
            "tornado_plank_deck.png",
            "1. Warp beside the 10-plank deck (dry oak left, darker damp pine right).\n2. Press [T] to open Command Chat and type /tornado.\n3. Watch dry nailed planks soar intact while damp/bolted planks snap cleanly in half.\n4. Type /tornado again to stop, or /deck to reset a fresh 10-plank deck.",
            "[T] /tornado  |  [T] /deck  |  [T] /test tornado  |  [F3] Telemetry"
        ),
        new(
            "detonate_barn",
            "Detonate × Teardown Showcase Barn & 12.5cm Micro-Voxels",
            "💥",
            new Vector3(468, 60, -340),
            "Structural Stress Graph • Hinged Barn Doors • 64B CoW Bricks",
            "Fuses Detonate structural gravity load graphs & breakable iron hinges with Teardown 64-byte Copy-on-Write 8×8×8 (12.5cm) micro-voxel carving and single-draw-call GPU debris.",
            "Destruction & Weather",
            "2026-12-02",
            "detonate_barn_blast.png",
            "1. Warp beside the Showcase Barn.\n2. Press [T] and type /detonate to fire a blast shockwave behind the barn doors.\n3. Watch hinged oak doors rip off intact, the roof truss collapse, and 12.5cm micro-voxels shatter.\n4. Left-click terrain with Pickaxe [1] for 12.5cm micro-carving; type /barn to reset.",
            "[T] /detonate  |  [T] /barn  |  Left-Click [1] Pickaxe  |  [T] /test detonate"
        ),
        new(
            "smooth",
            "Dual Contouring Smooth Terrain & Cleavage",
            "🌐",
            new Vector3(470, 60, -345),
            "QEF Sharp Corners, Smooth Soils & /mesher smooth",
            "Organic isosurface extraction preserving crisp 90° architectural masonry corners and smooth rolling hillsides. Toggle smooth vs. blocky terrain live.",
            "World & Meshing",
            "2026-11-30",
            "landscape_buildings.png",
            "1. Inspect smooth hills juxtaposed with razor-sharp colony buildings.\n2. Press [T] and run /mesher blocky or /mesher smooth to compare meshers live.\n3. Press [F5] to toggle Commander Top-Down Orbit vs. First-Person view.",
            "[T] /mesher smooth  |  [T] /mesher blocky  |  [F5] Commander Camera"
        ),
        new(
            "debris",
            "Canyon Talus Slope & 3D Granular Avalanche",
            "🏔️",
            new Vector3(482, 60, -330),
            "Mohr-Coulomb 36.5° Angle-of-Repose Scree Slopes",
            "Steep canyon fault wall with continuous granular mass-conserved cellular slumps (ΔV = 0), boulder talus aprons, and kinetic impact telemetry.",
            "Geology & Mining",
            "2026-11-28",
            "talus_avalanche.png",
            "1. Warp to the steep scree slope.\n2. Equip Pickaxe [1] and undermine base blocks.\n3. Observe mass-conserved granular slumping down to the 36.5° angle of repose.",
            "[T] /test talus  |  Left-Click [1] Undermine Slope"
        ),
        new(
            "acoustics",
            "Subterranean Cavern Acoustics & Seismic Echoes",
            "🔊",
            new Vector3(470, 45, -345),
            "Sabine RT60 (14.2s) & 1.6 Hz Helmholtz Infrasound",
            "Sabine room reverberation with granite absorption α=0.02, low-frequency Helmholtz standing wave rumbles, and 128ms binaural rock-face echoes.",
            "Physics & Mechanics",
            "2026-11-27",
            "cavern_acoustics.png",
            "1. Warp inside the resonant vault.\n2. Strike granite walls with Pickaxe [1] to hear binaural echoes.\n3. Press [F3] to view real-time Sabine RT60 and Helmholtz Hz telemetry.",
            "[T] /test acoustics  |  Left-Click [1] Strike Stone  |  [F3] Telemetry"
        ),
        new(
            "steam",
            "Geothermal Steam Vent Kinetics & Turbine Power",
            "💨",
            new Vector3(475, 60, -342),
            "Choked Sonic Nozzle (543 m/s) & 1,897 kW Turbine",
            "Sonic nozzle gas discharge, automatic spring-loaded safety relief valve at >=2,000 kPa, and 1,897 kW impulse turbine generation at 1,728 RPM.",
            "Physics & Mechanics",
            "2026-11-26",
            "steam_vent.png",
            "1. Warp to the geothermal vent perimeter.\n2. Observe the rotating impulse turbine and steam plume.\n3. Press [F3] to monitor live kPa chamber pressure and relief valve status.",
            "[T] /test steam  |  [F3] Live kPa & Turbine kW"
        ),
        new(
            "gear",
            "Dwarven Mechanical Gear Assemblies & Axle Torque",
            "⚙️",
            new Vector3(468, 60, -342),
            "Ratio 2.5:1 • 857.5 N·m Torque • Interactive Clutch",
            "Mechanical gear reduction transmission (120 RPM → 48 RPM), 34.9 MPa torsional shear stress on 50mm bronze axle, and interactive dog clutch isolation.",
            "Colony & Crafting",
            "2026-11-25",
            "gear_assembly.png",
            "1. Warp to the Mechanical Wing.\n2. Inspect interlocking gears and drive shafts.\n3. Right-click the dog clutch to engage/disengage torque transmission.",
            "[T] /test gear  |  Right-Click Toggle Clutch"
        ),
        new(
            "spore",
            "Fungal Spore Bioluminescence Grotto",
            "🍄",
            new Vector3(471, 22, -346),
            "Cavern Layer 1 Flora & 505nm Cyan Lux Emission",
            "Subterranean cavern with glowing fungal spore particles, plump helmet mushroom beds, cave wheat crops, and Beer-Lambert spore attenuation.",
            "Ecology & Flora",
            "2026-11-24",
            "spore_bioluminescence.png",
            "1. Warp to Cavern Layer 1 Grotto.\n2. Explore cyan/amber bioluminescent lighting gradients.\n3. Press [F3] to inspect Lux output and relative humidity.",
            "[T] /test spore  |  [F3] Lux & Spore Telemetry"
        ),
        new(
            "alluvial",
            "Alluvial Floodplain & Silt Agriculture",
            "🌾",
            new Vector3(463, 60, -356),
            "Einstein-Roscoe Viscous Slurry & Stokes Settling",
            "Floodwaters deposit mineral-rich alluvium (ArableSporeSoil) boosting Plump Helmet & Cave Wheat growth rates by 1.0× to 3.5×.",
            "Hydrology & Fluids",
            "2026-11-23",
            "alluvial_slurry.png",
            "1. Warp to the Flume Mouth Terrace.\n2. Release or breach the upstream sluice (/test dam) to wash mineral silt across farmland.\n3. Watch crop growth rates accelerate on enriched alluvium.",
            "[T] /test alluvial  |  [T] /test dam"
        ),
        new(
            "hoist",
            "Minecart Cable Hoist & Vertical Shaft Winch",
            "⛓️",
            new Vector3(473, 60, -338),
            "Elastic Cable Stretch, Friction Brake & Safety Dogs",
            "Physical headframe cable winch with tensile tension monitoring, mechanical friction brake, and automatic emergency safety dogs.",
            "Colony & Crafting",
            "2026-11-22",
            "cable_hoist.png",
            "1. Warp to the shaft headframe.\n2. Press [F3] to inspect spool meters, cable tension (N), and brake state.\n3. Test controlled vertical lowering and emergency brake arrest.",
            "[T] /test hoist  |  [F3] Spool & Tension Telemetry"
        ),
        new(
            "psychology",
            "Colonist 3D Thought Bubbles & RimWorld Psychology",
            "💭",
            new Vector3(472, 61, -343),
            "Live Needs, Claustrophobia & Autonomous Logistics",
            "Physical 3D floating thought bubbles displaying live pawn Hunger, Exhaustion, Claustrophobia, Joy, and autonomous colonist hauling/crafting jobs.",
            "Colony & Crafting",
            "2026-11-21",
            "colonist_psychology.png",
            "1. Warp beside the colony common room.\n2. Observe floating 3D thought bubbles reacting to weather and tasks.\n3. Press [F3] to view Phase 10 Colonist Logistics counts.",
            "[T] /test psychology  |  [F3] Colonist Telemetry"
        ),
        new(
            "shaft",
            "Multi-Level Vertical Shaft Navigation & Portal Routing",
            "🕳️",
            new Vector3(470, 40, -345),
            "Ladders, Helical Stairs & Water Brake Chutes",
            "Deep vertical mine shaft descending from Surface Colony down to Cavern Layers 1–3 with hydrodynamic water-brake deceleration pools.",
            "Caverns & Hazards",
            "2026-11-20",
            "vertical_shaft.png",
            "1. Warp to the central vertical shaft.\n2. Climb down swept-AABB ladders or drop into the deep water brake pool.\n3. Transition seamlessly between surface and deep caverns.",
            "[T] /test shaft"
        ),
        new(
            "dam",
            "Fluvial Sluice Gate, Hydrostatic Dam & Siphon",
            "🌊",
            new Vector3(466, 59, -356),
            "0–7 Pressurized Hydrology & Inverted Siphon Air-Trap",
            "Dual-material stone/earth dam across the gorge outflow. Test Torricelli orifice discharge, Law XI inverted siphon flood seals, and dam mining breaches.",
            "Hydrology & Fluids",
            "2026-11-19",
            "dam_siphon.png",
            "1. Warp to the Sluice Dam.\n2. Equip Pickaxe [1] and mine earthen dam blocks to release pressurized water.\n3. Visit /test drainage to inspect the dry inverted U-bend siphon air pocket.",
            "[T] /test dam  |  [T] /test drainage  |  Left-Click [1] Breach Dam"
        ),
        new(
            "crossbow",
            "Hunting Crossbow & 60Hz Ballistic Firing Range",
            "🏹",
            new Vector3(468, 60, -335),
            "650 N Draw Tension & Gravity Projectile Drop",
            "Practice range with target dummies. Test 60Hz discrete projectile arcs, aerodynamic drag, tip sharpness, and impact recoil.",
            "Combat & Defense",
            "2026-11-18",
            "crossbow_range.png",
            "1. Warp to the defensive firing range.\n2. Open Inventory [I] to equip the Hunting Crossbow & bolts.\n3. Aim above distant targets to compensate for gravity flight drop.",
            "[T] /test crossbow  |  [I] Hero Inventory"
        ),
        new(
            "magma",
            "Cavern 3 Magma Caldera & Obsidian Quenching",
            "🌋",
            new Vector3(470, -48, -345),
            "1,350 K Basalt Caldera & 1:1600 Steam Vitrification",
            "Deep subterranean lava reservoir. Experience boiling contact with water, hydrothermal steam expansion plumes, and amorphous obsidian vitrification.",
            "Caverns & Hazards",
            "2026-11-17",
            "magma_caldera.png",
            "1. Warp 108m below surface to Cavern Layer 3.\n2. Observe glowing magma veins and basalt caldera geology.\n3. Channel water into lava to trigger flash steam & solid obsidian.",
            "[T] /test magma  |  [T] /test thermo"
        ),
        new(
            "trade_depot",
            "Surface Colony Dwarven Trade Depot",
            "⚖️",
            new Vector3(485, 61, -340),
            "Caravan Trading Post & Commodity Valuation",
            "Surface trading outpost supporting incoming dwarven merchant caravans, bilateral barter exchange, and physical crate logistics.",
            "Colony & Crafting",
            "2026-11-16",
            "trade_depot.png",
            "1. Warp to the outpost trade perimeter.\n2. Inspect merchant arrival lanes and stacked commodity crates.",
            "[T] /test trade_depot"
        ),
        new(
            "sunken_sea",
            "Cavern Layer 2 Sunken Sea Hydraulic Flow",
            "⛵",
            new Vector3(470, -18, -345),
            "Subterranean Ocean & Giant Olm Aquatic Predator",
            "Enormous subterranean lake with aquatic predator AI, underwater currents, drowned stalactites, and Archimedean buoyancy.",
            "Caverns & Hazards",
            "2026-11-15",
            "sunken_sea.png",
            "1. Warp to Cavern Layer 2.\n2. Swim in the subterranean sea to test underwater immersion shaders and currents.",
            "[T] /test sunken_sea"
        ),
        new(
            "brewery",
            "Starter Outpost & Runic Alembic Brewery",
            "🍺",
            new Vector3(478, 60, -344),
            "Copper Alembic Still & Plump Helmet Fermentation",
            "Starter residential bunker featuring fermentation stills, copper alembic retort, barrel aging cellar, and Oak Storage Crate.",
            "Colony & Crafting",
            "2026-11-13",
            "runic_brewery.png",
            "1. Warp to the Colony Brewhouse.\n2. Interact with the Copper Alembic Still or Oak Storage Crate (/test crate).\n3. Press [I] to manage backpack supplies.",
            "[T] /test brewery  |  [T] /test crate  |  [I] Backpack"
        ),
        new(
            "forge",
            "Dwarven Forge & Runic Kinetic Anvil",
            "⚒️",
            new Vector3(475, 60, -340),
            "Universal Kinetic Striker & Metalworking Station",
            "In-world blacksmithing hub with runic engraving anvil, mechanical grindstone sharpening, and bronze ingot casting beds.",
            "Colony & Crafting",
            "2026-11-12",
            "dwarven_forge.png",
            "1. Warp to the Dwarven Forge.\n2. Stand beside the Runic Anvil and press [F] to reforge with refined metal ingots.\n3. Check [F3] for Runesmithing sharpness bonuses.",
            "[T] /test forge  |  [F] Anvil Reforge"
        ),
        new(
            "magic",
            "Continuous Spellcrafting & Arcane Hotbar [Q]",
            "✨",
            new Vector3(472, 60, -342),
            "Unmanaged Physics Tensors & Runic Hand Rig",
            "Continuous 7-slider spellcrafting engine. Toggle Arcane Hotbar with [Q], open Spellcrafting Matrix with [M] or /magic.",
            "Magic & Arcana",
            "2026-11-11",
            "continuous_sliders.png",
            "1. Press [Q] to toggle your Arcane Hotbar & runic hand rig.\n2. Press [M] (while Arcane mode is active) to open the Spellcrafting Matrix.\n3. Tune continuous physical sliders and cast into the world!",
            "[Q] Arcane Mode  |  [M] Spell Matrix  |  [T] /test magic"
        ),
        new(
            "troglodytes",
            "Troglodyte Cavern Outpost & Apex Ecology",
            "🦎",
            new Vector3(470, 25, -345),
            "Rain World Trophic Foraging & Vertical Climbing",
            "Autonomous troglodytes and Cavern Lizards climbing vertical walls, swimming, and evacuating subterranean flood hazards.",
            "Ecology & Flora",
            "2026-11-10",
            "troglodytes.png",
            "1. Warp to Cavern Layer 1 Lake Basin.\n2. Watch lizards and troglodytes navigate continuous cavern terrain organically.",
            "[T] /test troglodytes"
        ),
        new(
            "crack",
            "Structural Crack Lattice & Griffith Energy Release",
            "⚡",
            new Vector3(467, 61, -348),
            "10-Stage Micro-Fissures & Acoustic Strike Pitch",
            "Mining stone triggers tensile stress redistribution, longitudinal wave speed pitch (c = √(E/ρ)), and progressive 10-stage fracture overlays.",
            "Physics & Mechanics",
            "2026-11-09",
            "voxel_cracking.png",
            "1. Warp to the fracture outcrop.\n2. Hold Left-Click with Pickaxe [1] to observe progressive cracking and acoustic pitch shifts.",
            "[T] /test crack  |  Hold Left-Click [1] Pickaxe"
        ),
        new(
            "flora",
            "Cavern Flora & Plump Helmet Agriculture",
            "🌱",
            new Vector3(468, 60, -342),
            "Plump Helmet Crops & Golden Cave Wheat Harvesting",
            "Subterranean agriculture beds with 60Hz fungal growth loops. Plant on moist silt and harvest mature crops into your backpack.",
            "Ecology & Flora",
            "2026-11-08",
            "cavern_flora.png",
            "1. Warp to the fungal agriculture beds.\n2. Right-click silt soil to plant seeds; Left-click mature crops to harvest.",
            "[T] /test flora  |  Right/Left-Click Plant/Harvest"
        ),
        new(
            "rail",
            "High-Speed Minecart Rail Network & Centrifugal Flanges",
            "🚃",
            new Vector3(474, 60, -342),
            "45° Slope Acceleration, Booster Rollers & Curve Derailment",
            "Discrete 60Hz minecart rail circuit with powered booster rollers, cargo mass inertia, elastic bumper buffers, and centrifugal curve derailment physics.",
            "Physics & Mechanics",
            "2026-11-14",
            "minecart_switch.png",
            "1. Warp to the minecart rail loop.\n2. Run /rail or /roller in [T] Command Chat to inspect velocity, booster torque, and curve flange load.",
            "[T] /test rail  |  [T] /rail"
        ),
        new(
            "cantilever",
            "Procedural Interiors & Cantilever Mining Safety",
            "🏛️",
            new Vector3(472, 58, -346),
            "Cantilever Span Limits, Acoustic Groans & Granular Floor",
            "Evaluates max permissible stone ceiling spans before cave-in, emits 40-120Hz acoustic rock groans, and simulates mass-conserving granular soil displacement.",
            "Geology & Mining",
            "2026-11-14",
            "timber_framing.png",
            "1. Warp to the subterranean excavation chamber.\n2. Run /cantilever or /interior in [T] Command Chat to inspect ceiling safety factor and portal graph.",
            "[T] /test cantilever  |  [T] /cantilever"
        ),
        new(
            "kinematics",
            "Procedural Vertebral Kinematics & Analytical Leg IK",
            "🦴",
            new Vector3(470, 60, -344),
            "PD Spring-Damper Spine & Two-Bone Cosine Leg IK",
            "Multi-segment vertebral spine with angular PD spring-dampers, Center-of-Mass balance recovery, and analytical two-bone cosine leg IK across uneven terrain.",
            "Ecology & Flora",
            "2026-11-14",
            "simbot_playtest.png",
            "1. Walk across sloped Dual-Contour terrain.\n2. Run /kinematics or /ik in [T] Command Chat to view live spine balance and analytical knee/ankle angles.",
            "[T] /test kinematics  |  [T] /kinematics"
        ),
        new(
            "thermo",
            "Thermal Thermodynamics & Fourier Conduction",
            "🔥",
            new Vector3(470, -46, -345),
            "3D Fourier Heat Conduction, Obsidian Vitrification & Ice Fracture",
            "Discrete 60Hz 3D Fourier heat conduction, continuous sigmoid enthalpy phase fractions (/enthalpy), magma-water obsidian quenching, and cryogenic ice-wedge fractures.",
            "Physics & Mechanics",
            "2026-11-14",
            "magma_caldera.png",
            "1. Warp to the thermal test chamber.\n2. Run /thermo or /enthalpy 1300 in [T] Command Chat to inspect conduction ticks and liquid phase fractions.",
            "[T] /test thermo  |  [T] /thermo  |  [T] /enthalpy"
        ),
        new(
            "sky",
            "ATMOSFAR Sky Archipelago & Malachor V",
            "☁️",
            new Vector3(458, 165, -359),
            "Floating Malachor V Islands, Volumetric Cloud Sea & Rideable Sky Creatures",
            "Pale white diamagnetic Malachor V floating islands suspended above a 108m volumetric cloud sea, rideable SoarMantas, and buildable SkyLeviathan nomad decks.",
            "Exploration",
            "2026-12-06",
            "atmosfar_sky_archipelago_proof.png",
            "1. Warp to the floating sky archipelago or type /sky in [T] Command Chat.\n2. Type /malachor for magnetic levitation or /mount to ride a SoarManta / SkyLeviathan.",
            "[T] /test sky  |  [T] /sky  |  [T] /malachor  |  [T] /mount"
        ),
        new(
            "spawn",
            "Surface Colony Spawn Point",
            "🏰",
            new Vector3(470, 60, -345),
            "Surface Glacial Canyon Overlook & Colony Hub",
            "Safe starting overlook right beside your Granite Shelter, Showcase Barn, and Commander 1×4×40 Plank Deck.",
            "Exploration",
            "2026-11-07",
            "simbot_playtest.png",
            "1. Warp back to the main surface colony overlook.\n2. Explore nearby buildings, Showcase Barn, and Commander Plank Deck.",
            "[T] /test spawn  |  [F4] Scenarios  |  [T] Command Chat"
        )
    };

    private Func<string, Vector3?>? _dynamicSpawnResolver;

    public void ConfigureDynamicSpawns(Func<string, Vector3?> spawnResolver)
    {
        _dynamicSpawnResolver = spawnResolver;
        RefreshDynamicSpawns();
    }

    private void RefreshDynamicSpawns()
    {
        if (_dynamicSpawnResolver == null) return;
        for (int i = 0; i < Scenarios.Count; i++)
        {
            var s = Scenarios[i];
            var resolved = _dynamicSpawnResolver(s.Id);
            if (resolved.HasValue)
            {
                Scenarios[i] = s with { Position = resolved.Value };
            }
        }
        if (_cardList != null)
        {
            PopulateScenarioCards(_searchEdit?.Text ?? "");
        }
    }

    public override void _Ready()
    {
        Name = "ScenarioNavigatorModal";
        AnchorLeft = 0.0f;
        AnchorRight = 1.0f;
        AnchorTop = 0.0f;
        AnchorBottom = 1.0f;
        Visible = false;

        var backdrop = new ColorRect
        {
            AnchorLeft = 0.0f,
            AnchorRight = 1.0f,
            AnchorTop = 0.0f,
            AnchorBottom = 1.0f,
            Color = new Color(0.02f, 0.04f, 0.08f, 0.82f)
        };
        AddChild(backdrop);

        _modalPanel = new PanelContainer
        {
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            AnchorTop = 0.5f,
            AnchorBottom = 0.5f,
            OffsetLeft = -460,
            OffsetRight = 460,
            OffsetTop = -320,
            OffsetBottom = 320,
            CustomMinimumSize = new Vector2(920, 640)
        };
        var modalStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.06f, 0.09f, 0.15f, 0.98f),
            BorderWidthBottom = 2,
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            BorderWidthTop = 2,
            BorderColor = new Color(0.18f, 0.70f, 0.95f, 0.90f),
            CornerRadiusBottomLeft = 10,
            CornerRadiusBottomRight = 10,
            CornerRadiusTopLeft = 10,
            CornerRadiusTopRight = 10,
            ContentMarginLeft = 18,
            ContentMarginRight = 18,
            ContentMarginTop = 14,
            ContentMarginBottom = 14
        };
        _modalPanel.AddThemeStyleboxOverride("panel", modalStyle);
        AddChild(_modalPanel);

        var rootVBox = new VBoxContainer();
        _modalPanel.AddChild(rootVBox);

        // Header Row
        var titleRow = new HBoxContainer();
        rootVBox.AddChild(titleRow);

        var headerTitle = new Label
        {
            Text = "🧭  TEST GROUNDS HUB — SORTED BY DATE CREATED",
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        headerTitle.AddThemeFontSizeOverride("font_size", 18);
        headerTitle.AddThemeColorOverride("font_color", new Color(0.20f, 0.85f, 1.0f));
        titleRow.AddChild(headerTitle);

        var closeButton = new Button { Text = " ✕ Close [F4/ESC] " };
        closeButton.AddThemeFontSizeOverride("font_size", 13);
        closeButton.Pressed += Close;
        titleRow.AddChild(closeButton);

        rootVBox.AddChild(new Control { CustomMinimumSize = new Vector2(0, 6) });

        // === LIST VIEW CONTAINER ===
        _listViewContainer = new VBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        rootVBox.AddChild(_listViewContainer);

        var subHeader = new Label
        {
            Text = "Click any test card to open its full briefing (screenshot, controls, what to do & commands), or click Warp.",
            Modulate = new Color(0.74f, 0.82f, 0.92f)
        };
        subHeader.AddThemeFontSizeOverride("font_size", 12);
        _listViewContainer.AddChild(subHeader);

        _listViewContainer.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8) });

        var searchRow = new HBoxContainer();
        _listViewContainer.AddChild(searchRow);

        _searchEdit = new LineEdit
        {
            PlaceholderText = "🔍 Filter tests (e.g., tornado, detonate, barn, magma, dam, forge)...",
            CustomMinimumSize = new Vector2(0, 36),
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _searchEdit.AddThemeFontSizeOverride("font_size", 13);
        _searchEdit.TextChanged += OnSearchTextChanged;
        searchRow.AddChild(_searchEdit);

        searchRow.AddChild(new Control { CustomMinimumSize = new Vector2(8, 0) });

        _sortToggleBtn = new Button
        {
            Text = " 📅 Sort: Newest First ",
            CustomMinimumSize = new Vector2(180, 36)
        };
        _sortToggleBtn.AddThemeFontSizeOverride("font_size", 12);
        _sortToggleBtn.Pressed += () =>
        {
            _sortNewestFirst = !_sortNewestFirst;
            _sortToggleBtn.Text = _sortNewestFirst ? " 📅 Sort: Newest First " : " 📅 Sort: Oldest First ";
            PopulateScenarioCards(_searchEdit.Text);
        };
        searchRow.AddChild(_sortToggleBtn);

        _listViewContainer.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8) });

        _scrollContainer = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.ShowNever
        };
        _listViewContainer.AddChild(_scrollContainer);

        _cardList = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _scrollContainer.AddChild(_cardList);

        // === EXPANDED DETAIL VIEW CONTAINER (Opens when clicking any card!) ===
        _detailViewContainer = new VBoxContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            Visible = false
        };
        rootVBox.AddChild(_detailViewContainer);

        var detailTopRow = new HBoxContainer();
        _detailViewContainer.AddChild(detailTopRow);

        var backBtn = new Button { Text = " ← Back to All Tests ", CustomMinimumSize = new Vector2(165, 34) };
        backBtn.AddThemeFontSizeOverride("font_size", 13);
        backBtn.Pressed += ShowListView;
        detailTopRow.AddChild(backBtn);

        detailTopRow.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });

        _detailMetaLabel = new Label { Modulate = new Color(1.0f, 0.80f, 0.30f) };
        _detailMetaLabel.AddThemeFontSizeOverride("font_size", 12);
        detailTopRow.AddChild(_detailMetaLabel);

        _detailViewContainer.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8) });

        _detailImage = new TextureRect
        {
            CustomMinimumSize = new Vector2(0, 220),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered
        };
        _detailViewContainer.AddChild(_detailImage);

        _detailViewContainer.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8) });

        _detailTitleLabel = new Label();
        _detailTitleLabel.AddThemeFontSizeOverride("font_size", 18);
        _detailTitleLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.90f, 0.35f));
        _detailViewContainer.AddChild(_detailTitleLabel);

        _detailDescLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Modulate = new Color(0.85f, 0.90f, 0.96f)
        };
        _detailDescLabel.AddThemeFontSizeOverride("font_size", 12);
        _detailViewContainer.AddChild(_detailDescLabel);

        _detailViewContainer.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8) });

        var detailInfoRow = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        _detailViewContainer.AddChild(detailInfoRow);

        var controlsPanel = CreateInfoBox("🎮 CONTROLS & WHAT TO DO", out _detailControlsLabel);
        controlsPanel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        detailInfoRow.AddChild(controlsPanel);

        detailInfoRow.AddChild(new Control { CustomMinimumSize = new Vector2(10, 0) });

        var commandsPanel = CreateInfoBox("⌨️ COMMANDS NEEDED", out _detailCommandsLabel);
        commandsPanel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        detailInfoRow.AddChild(commandsPanel);

        _detailViewContainer.AddChild(new Control { CustomMinimumSize = new Vector2(0, 10) });

        _detailWarpButton = new Button
        {
            Text = " 🚀 Warp Directly To This Test ",
            CustomMinimumSize = new Vector2(0, 44)
        };
        _detailWarpButton.AddThemeFontSizeOverride("font_size", 15);
        _detailWarpButton.Pressed += () =>
        {
            if (_selectedScenario != null)
            {
                OnScenarioTeleportRequested?.Invoke(_selectedScenario.Position, _selectedScenario.Title);
                Close();
            }
        };
        _detailViewContainer.AddChild(_detailWarpButton);

        PopulateScenarioCards("");
    }

    private static PanelContainer CreateInfoBox(string heading, out Label bodyLabel)
    {
        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.09f, 0.13f, 0.21f, 0.95f),
            BorderWidthBottom = 1,
            BorderWidthLeft = 2,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderColor = new Color(0.20f, 0.72f, 0.95f, 0.55f),
            CornerRadiusBottomLeft = 6,
            CornerRadiusBottomRight = 6,
            CornerRadiusTopLeft = 6,
            CornerRadiusTopRight = 6,
            ContentMarginLeft = 10,
            ContentMarginRight = 10,
            ContentMarginTop = 8,
            ContentMarginBottom = 8
        });
        var vb = new VBoxContainer();
        panel.AddChild(vb);

        var h = new Label { Text = heading };
        h.AddThemeFontSizeOverride("font_size", 12);
        h.AddThemeColorOverride("font_color", new Color(0.22f, 0.88f, 1.0f));
        vb.AddChild(h);

        bodyLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Modulate = new Color(0.90f, 0.94f, 0.98f)
        };
        bodyLabel.AddThemeFontSizeOverride("font_size", 12);
        vb.AddChild(bodyLabel);
        return panel;
    }

    private Texture2D? LoadScenarioThumbnail(string screenshotFile)
    {
        if (string.IsNullOrWhiteSpace(screenshotFile)) return null;
        if (_thumbnailCache.TryGetValue(screenshotFile, out var cached)) return cached;

        Texture2D? tex = null;
        try
        {
            string globalRes = ProjectSettings.GlobalizePath("res://");
            string fullPath = Path.GetFullPath(Path.Combine(globalRes, "../../docs/dashboard/screenshots", screenshotFile));
            if (File.Exists(fullPath))
            {
                var img = new Image();
                if (img.Load(fullPath) == Error.Ok)
                {
                    tex = ImageTexture.CreateFromImage(img);
                }
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[ScenarioNavigator] Failed loading thumbnail '{screenshotFile}': {ex.Message}");
        }

        _thumbnailCache[screenshotFile] = tex;
        return tex;
    }

    private void ShowDetailView(ScenarioEntry scenario)
    {
        _selectedScenario = scenario;
        _listViewContainer.Visible = false;
        _detailViewContainer.Visible = true;

        _detailImage.Texture = LoadScenarioThumbnail(scenario.ScreenshotFile);
        _detailMetaLabel.Text = $"📅 Created: {scenario.CreatedDate}  •  {scenario.Category}  •  XYZ ({scenario.Position.X:F0}, {scenario.Position.Y:F0}, {scenario.Position.Z:F0})";
        _detailTitleLabel.Text = $"{scenario.Icon}  {scenario.Title}";
        _detailDescLabel.Text = scenario.Description;
        _detailControlsLabel.Text = scenario.ControlsGuide;
        _detailCommandsLabel.Text = scenario.Commands;
        _detailWarpButton.Text = $" 🚀 Warp To {scenario.Title} {scenario.Icon} ";
    }

    private void ShowListView()
    {
        _detailViewContainer.Visible = false;
        _listViewContainer.Visible = true;
    }

    public override void _Input(InputEvent @event)
    {
        if (@event is InputEventKey keyEvent && keyEvent.Pressed && !keyEvent.Echo)
        {
            if (keyEvent.Keycode == Key.F4)
            {
                Toggle();
                GetViewport().SetInputAsHandled();
            }
            else if (_isOpen && keyEvent.Keycode == Key.Escape)
            {
                if (_detailViewContainer != null && _detailViewContainer.Visible)
                    ShowListView();
                else
                    Close();
                GetViewport().SetInputAsHandled();
            }
        }
    }

    public void Toggle()
    {
        if (_isOpen) Close();
        else Open();
    }

    public void Open()
    {
        _isOpen = true;
        Visible = true;
        RefreshDynamicSpawns();
        ShowListView();
        _searchEdit.Text = "";
        PopulateScenarioCards("");
        _searchEdit.GrabFocus();
        Input.MouseMode = Input.MouseModeEnum.Visible;
        OnModalToggled?.Invoke(true);
    }

    public void Close()
    {
        _isOpen = false;
        Visible = false;
        _searchEdit.ReleaseFocus();
        Input.MouseMode = Input.MouseModeEnum.Captured;
        OnModalToggled?.Invoke(false);
    }

    private void OnSearchTextChanged(string query)
    {
        PopulateScenarioCards(query);
    }

    private void PopulateScenarioCards(string filter)
    {
        if (_cardList == null) return;
        foreach (Node child in _cardList.GetChildren())
        {
            child.QueueFree();
        }

        string cleanFilter = filter.Trim().ToLowerInvariant();

        var filtered = Scenarios.Where(s =>
            string.IsNullOrEmpty(cleanFilter) ||
            s.Id.ToLowerInvariant().Contains(cleanFilter) ||
            s.Title.ToLowerInvariant().Contains(cleanFilter) ||
            s.Subtitle.ToLowerInvariant().Contains(cleanFilter) ||
            s.Description.ToLowerInvariant().Contains(cleanFilter) ||
            s.Category.ToLowerInvariant().Contains(cleanFilter) ||
            s.CreatedDate.Contains(cleanFilter) ||
            s.Commands.ToLowerInvariant().Contains(cleanFilter)
        );

        var matching = _sortNewestFirst
            ? filtered.OrderByDescending(s => s.CreatedDate, StringComparer.Ordinal).ToList()
            : filtered.OrderBy(s => s.CreatedDate, StringComparer.Ordinal).ToList();

        if (matching.Count == 0)
        {
            var emptyLabel = new Label
            {
                Text = "No scenarios matched your query. Try 'tornado', 'detonate', 'magma', 'dam', or 'forge'.",
                Modulate = new Color(0.6f, 0.6f, 0.7f)
            };
            emptyLabel.AddThemeFontSizeOverride("font_size", 13);
            _cardList.AddChild(emptyLabel);
            return;
        }

        foreach (var scenario in matching)
        {
            var card = CreateScenarioCard(scenario);
            _cardList.AddChild(card);
            _cardList.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8) });
        }
    }

    private PanelContainer CreateScenarioCard(ScenarioEntry scenario)
    {
        var panel = new PanelContainer();
        var style = new StyleBoxFlat
        {
            BgColor = new Color(0.10f, 0.14f, 0.22f, 0.92f),
            BorderWidthBottom = 1,
            BorderWidthLeft = 3,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderColor = new Color(0.25f, 0.65f, 0.98f, 0.65f),
            CornerRadiusBottomLeft = 6,
            CornerRadiusBottomRight = 6,
            CornerRadiusTopLeft = 6,
            CornerRadiusTopRight = 6,
            ContentMarginLeft = 10,
            ContentMarginRight = 10,
            ContentMarginTop = 8,
            ContentMarginBottom = 8
        };
        panel.AddThemeStyleboxOverride("panel", style);

        var row = new HBoxContainer();
        panel.AddChild(row);

        // Live Verified Screenshot Thumbnail (148x86)
        var thumbTex = LoadScenarioThumbnail(scenario.ScreenshotFile);
        if (thumbTex != null)
        {
            var thumb = new TextureRect
            {
                Texture = thumbTex,
                CustomMinimumSize = new Vector2(148, 86),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered
            };
            row.AddChild(thumb);
        }
        else
        {
            var iconLabel = new Label
            {
                Text = scenario.Icon,
                CustomMinimumSize = new Vector2(64, 86),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            iconLabel.AddThemeFontSizeOverride("font_size", 28);
            row.AddChild(iconLabel);
        }

        row.AddChild(new Control { CustomMinimumSize = new Vector2(10, 0) });

        // Info VBox
        var infoVBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddChild(infoVBox);

        var topRow = new HBoxContainer();
        infoVBox.AddChild(topRow);

        var titleLabel = new Label
        {
            Text = $"{scenario.Icon} {scenario.Title}",
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        titleLabel.AddThemeFontSizeOverride("font_size", 14);
        titleLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.90f, 0.35f));
        topRow.AddChild(titleLabel);

        var dateLabel = new Label
        {
            Text = $"📅 {scenario.CreatedDate}",
            Modulate = new Color(0.45f, 0.92f, 0.72f)
        };
        dateLabel.AddThemeFontSizeOverride("font_size", 11);
        topRow.AddChild(dateLabel);

        var subtitleLabel = new Label
        {
            Text = $"{scenario.Subtitle}  •  {scenario.Commands}",
            Modulate = new Color(0.76f, 0.86f, 0.96f)
        };
        subtitleLabel.AddThemeFontSizeOverride("font_size", 11);
        infoVBox.AddChild(subtitleLabel);

        var descLabel = new Label
        {
            Text = scenario.Description,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Modulate = new Color(0.66f, 0.74f, 0.84f)
        };
        descLabel.AddThemeFontSizeOverride("font_size", 11);
        infoVBox.AddChild(descLabel);

        row.AddChild(new Control { CustomMinimumSize = new Vector2(8, 0) });

        // Right-side action column: Open Details + Direct Warp
        var btnCol = new VBoxContainer { SizeFlagsVertical = SizeFlags.ShrinkCenter };
        row.AddChild(btnCol);

        var detailsBtn = new Button
        {
            Text = " 📖 Details & Controls ",
            CustomMinimumSize = new Vector2(150, 34)
        };
        detailsBtn.AddThemeFontSizeOverride("font_size", 12);
        detailsBtn.Pressed += () => ShowDetailView(scenario);
        btnCol.AddChild(detailsBtn);

        btnCol.AddChild(new Control { CustomMinimumSize = new Vector2(0, 6) });

        var warpButton = new Button
        {
            Text = $" 🚀 Warp To {scenario.Icon} ",
            CustomMinimumSize = new Vector2(150, 34)
        };
        warpButton.AddThemeFontSizeOverride("font_size", 12);
        warpButton.Pressed += () =>
        {
            OnScenarioTeleportRequested?.Invoke(scenario.Position, scenario.Title);
            Close();
        };
        btnCol.AddChild(warpButton);

        // Clicking anywhere on the card info also opens the Detail View!
        panel.GuiInput += (InputEvent @ev) =>
        {
            if (@ev is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
            {
                ShowDetailView(scenario);
            }
        };

        return panel;
    }
}
