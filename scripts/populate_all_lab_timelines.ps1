# UTF-8 with BOM
$filePath = "docs/dashboard/design_lab.html"
$content = [System.IO.File]::ReadAllText($filePath, [System.Text.Encoding]::UTF8)

# Define timelines to inject for each scenario

# 1. specimen_hub
$specimenHubTimeline = @'
        timeline: [
          {
            iteration: 'Iteration 4 (Latest)',
            date: '2026-11-11',
            badge: 'Real-World Procedural Stratigraphy & Multi-System Unification',
            badgeColor: '#ffd700',
            title: 'Cavern Layer 1 Geological Grounding (Seed: 1337UL)',
            desc: 'Excavated directly out of Dwarf Fortress Cavern Layer 1 at Y=12..25 using authentic GeologicalStratigraphyGenerator and CavernRegionCarver. Bounded by solid limestone ceiling and granite bedrock, completely eliminating artificial boundary walls while housing all staging biome terrariums in a unified facility.'
          },
          {
            iteration: 'Iteration 3',
            date: '2026-11-11',
            badge: '4 Tempered-Glass Observation Terrariums',
            badgeColor: '#00e5ff',
            title: 'Living Multi-Ecosystem Containment Chambers',
            desc: 'Engineered 4 independent glass terrariums: Tank 1 houses climbing troglodytes in a river canal with Tower Caps; Tank 2 features real-time humanoid morphs (Human, Elf, Dwarf, Goblin); Tank 3 cultivates bioluminescent Plump Helmet colonies; Tank 4 contains a pressurized boiling basalt magma geyser.'
          },
          {
            iteration: 'Iteration 2',
            date: '2026-11-10',
            badge: 'Law VIII Embodied Hero Hotbar & Tools',
            badgeColor: '#00e676',
            title: 'Bio-Scanner, Scalpel & Environmental Stimuli Triggers',
            desc: 'Implemented first-person avatar kinematics with standard controls (WASD, Space jump, [V] camera swap). Hotbar slots 1-4 equip interactive tools (Bio-Scanner, Scalpel, Miner Safety Torch, Nutrient Dispenser). Integrated [F1-F4] hotkeys to inject external stimuli into observation tanks.'
          },
          {
            iteration: 'Iteration 1',
            date: '2026-11-09',
            badge: 'Foundational Observation Catwalk Architecture',
            badgeColor: '#9d4edd',
            title: 'Central Gantry & Master Specimen Menagerie Concept',
            desc: 'Constructed the central elevated observation catwalk overlooking modular staging containment bays. Proved lock-free DoubleBufferedSnapshot isolation for rendering 4 concurrent simulation domains at 60 FPS.'
          }
        ],
'@

# 2. 01_dam
$damTimeline = @'
        timeline: [
          {
            iteration: 'Iteration 4 (Latest)',
            date: '2026-11-11',
            badge: 'Continuous Mountain Riverbed & Drainage Sink',
            badgeColor: '#00e676',
            title: 'Real-World River Channel & Downstream Spillway Outflow',
            desc: 'Carved a continuous riverbed trench through procedural terrain with 1-block freeboard and active southern drainage sink (Z = -15), eliminating artificial box edges and room-swamping bathtub effects.'
          },
          {
            iteration: 'Iteration 3',
            date: '2026-11-10',
            badge: 'DF Pressurized Hydrology & Bedrock Footers',
            badgeColor: '#00b4d8',
            title: 'Continuous 20Hz Hydro-Mechanical Coupling',
            desc: 'Anchored the limestone retaining dam to solid bedrock footers to eliminate hydrostatic uplift blowouts at rest. Integrated Left-Click pickaxe strikes and 3-second fuse TNT breaker blocks directly into the cell fluid grid.'
          },
          {
            iteration: 'Iteration 2',
            date: '2026-11-08',
            badge: 'In-World Dam Breaching Mechanics',
            badgeColor: '#ff9800',
            title: 'Pickaxe Mining & TNT Ignition Breaching',
            desc: 'Replaced temporary debug keys with authentic in-world player actions: walk up to the dam structure and pickaxe-mine blocks or ignite TNT blocks to initiate controlled hydrostatic breaches.'
          },
          {
            iteration: 'Iteration 1',
            date: '2026-11-06',
            badge: 'Hydrostatic Head Pressure Proving Ground',
            badgeColor: '#7b2cbf',
            title: 'Dirt Dam Shear Rupture vs Granite Containment',
            desc: 'Simulated 4.0m water column generating 39.24 kPa base pressure against retaining structures. Soft dirt dams (shear yield 25 kPa) undergo plastic collapse into debris, while Granite walls (4,800 kPa) hold firmly.'
          }
        ],
'@

# 3. 01_utube
$utubeTimeline = @'
        timeline: [
          {
            iteration: 'Iteration 3 (Latest)',
            date: '2026-11-11',
            badge: 'High-Velocity Torricelli Jet & Particle Plume',
            badgeColor: '#00e5ff',
            title: '8m Vertical Open-Air Fountain Geyser',
            desc: 'Coupled subterranean hydraulic conduit pressure to an 8m vertical fountain plume using dual fluid voxel columns and a 240-droplet GpuParticles3D emitter jetting upward at 8.5 to 12.0 m/s with gravity damping.'
          },
          {
            iteration: 'Iteration 2',
            date: '2026-11-08',
            badge: 'Subterranean Pressure Conduit Coupling',
            badgeColor: '#c77dff',
            title: 'P = rho * g * H Head Transmission',
            desc: 'Channelled pressurized water through an underground horizontal conduit from the elevated West water tower, verifying Torricelli exit velocity without numerical dissipation.'
          },
          {
            iteration: 'Iteration 1',
            date: '2026-11-06',
            badge: 'U-Tube Siphon Proof-of-Concept',
            badgeColor: '#52b788',
            title: 'Hydrostatic Equilibrium Across Inverted Siphons',
            desc: 'Validated discrete 0-7 fluid volume equilibrium across communicating vessels under discrete 60Hz ticks with zero steady-state heap allocation.'
          }
        ],
'@

# 4. 01_siltfarm
$siltfarmTimeline = @'
        timeline: [
          {
            iteration: 'Iteration 3 (Latest)',
            date: '2026-11-11',
            badge: 'Subterranean Farm Plot Fertilization',
            badgeColor: '#52b788',
            title: 'Plump Helmet Spore Planting on Alluvial Mud Silt',
            desc: 'Coupled calm water silt settling to subterranean agriculture: settling mud silt transforms bare cavern rock into fertile farm plots, allowing players to plant Plump Helmet spores via Right-Click hotbar.'
          },
          {
            iteration: 'Iteration 2',
            date: '2026-11-08',
            badge: 'Velocity Threshold Scour & Deposition Physics',
            badgeColor: '#00b4d8',
            title: 'High-Velocity Erosion vs Calm Water Settling',
            desc: 'Implemented physical velocity thresholds: torrential flow (>= 2.5 m/s) scours riverbed sediment into suspension, while deceleration below 0.5 m/s in calm basins causes silt to precipitate onto stone.'
          },
          {
            iteration: 'Iteration 1',
            date: '2026-11-06',
            badge: 'Flume Chute & Alluvial Silt Basin',
            badgeColor: '#ffb703',
            title: 'Sediment Transport Cellular Automaton',
            desc: 'Built initial high-velocity spillway chute feeding into a wide settling basin to track silt depth levels across 0..3 discrete mud layers.'
          }
        ],
'@

# 5. 02_debris
$debrisTimeline = @'
        timeline: [
          {
            iteration: 'Iteration 3 (Latest)',
            date: '2026-11-11',
            badge: 'Kinetic Rubble Piles & Particle Cascades',
            badgeColor: '#00e5ff',
            title: 'Dynamic Debris Settling & Impact Dust Puffs',
            desc: 'Collapsing overhangs spawn discrete kinetic debris bodies that undergo swept voxel collision, tumbling dynamically down talus slopes and settling into climbable rubble cones.'
          },
          {
            iteration: 'Iteration 2',
            date: '2026-11-09',
            badge: 'Cantilever Overhang Shear Stress Mechanics',
            badgeColor: '#ff9800',
            title: 'Shear Limit Enforcement on Unsupported Beams',
            desc: 'Calculated cantilever shear stress based on unsupported horizontal length and voxel material density. Exceeding shear limits triggers catastrophic brittle failure at the support anchor.'
          },
          {
            iteration: 'Iteration 1',
            date: '2026-11-07',
            badge: 'Multi-Source Bedrock BFS Grounding Engine',
            badgeColor: '#00e676',
            title: 'Structural Grounding Scanner Across 60Hz Ticks',
            desc: 'Engineered DfStructuralIntegrityScanner performing sub-2ms multi-source breadth-first search back to impenetrable bedrock, enforcing the No-Floating-Blocks invariant with 0 GC alloc.'
          }
        ],
'@

# 6. 03_hazard
$hazardTimeline = @'
        timeline: [
          {
            iteration: 'Iteration 4 (Latest)',
            date: '2026-11-11',
            badge: 'Continuous Ravine Watershed in Real Seed',
            badgeColor: '#00e676',
            title: 'Procedural Ravine Topography & Ridge Evacuation',
            desc: 'Replaced the boxed canyon with a continuous natural ravine cut through procedural geology. Floodwaters rush downstream toward a natural valley, and wildlife dynamically evacuates to real high ridges.'
          },
          {
            iteration: 'Iteration 3',
            date: '2026-11-10',
            badge: '48-Byte Diving-Bell U-Bend Siphon Burrows',
            badgeColor: '#00e5ff',
            title: 'Zero-Box Air Pockets via Hydrostatic Equilibrium',
            desc: 'Eliminated hardcoded air pocket exclusion boxes (IsInsideActiveAirPocket). Burrows remain dry purely through inverted U-bend siphon architecture and unvented solid rock roofs passing the DF TEST.'
          },
          {
            iteration: 'Iteration 2',
            date: '2026-11-09',
            badge: 'Anti-Den Natural Hazard Gradient Sensing',
            badgeColor: '#ffd700',
            title: 'Dynamic Flood & Seismic Tremor Evacuation',
            desc: 'Replaced artificial cyclic rain clocks and hibernation dens with dynamic hazard gradient sensing: rising water triggers immediate upward climbing; ground tremors trigger fleeing unstable rock overhangs.'
          },
          {
            iteration: 'Iteration 1',
            date: '2026-11-08',
            badge: 'Multi-Agent Subterranean Wildlife Locomotion',
            badgeColor: '#9d4edd',
            title: 'Swept Collision, Vertical Climbing & Buoyant Swimming',
            desc: 'Grounded creature agents in KinematicBodyState and AabbVoxelCollider. Implemented vertical wall grip traction and Archimedes buoyancy flotation.'
          }
        ],
'@

# 7. 04_flora
$floraTimeline = @'
        timeline: [
          {
            iteration: 'Iteration 3 (Latest)',
            date: '2026-11-11',
            badge: 'Bioluminescent Giant Tower Cap Forestry',
            badgeColor: '#ea80fc',
            title: '16m Canopy Lighting & Dynamic Stem Climbing',
            desc: 'Full bioluminescent giant Tower Cap trees rooted in cavern soil, illuminating dark grottos with 16m radial spore light and providing vertical climbing trunks for troglodytes.'
          },
          {
            iteration: 'Iteration 2',
            date: '2026-11-09',
            badge: '4-Stage Subterranean Plump Helmet Growth',
            badgeColor: '#c77dff',
            title: 'Spore Germination to Mature Harvestable Caps',
            desc: 'Modeled continuous crop lifecycle: Spore -> Button -> Young Cap -> Mature Colony. Growth rates dynamically scale with floor moisture and alluvial silt depth.'
          },
          {
            iteration: 'Iteration 1',
            date: '2026-11-08',
            badge: 'Subterranean Silt Patinas & Cavern Flora Proving Ground',
            badgeColor: '#52b788',
            title: 'Fertile Sediment Patinas & Spore Agriculture',
            desc: 'Developed cavern floor silt patina rendering and baseline cellular growth automaton running in pure C# with 0-byte steady-state GC alloc.'
          }
        ],
'@

# 8. 05_magma
$magmaTimeline = @'
        timeline: [
          {
            iteration: 'Iteration 3 (Latest)',
            date: '2026-11-11',
            badge: 'Explosive Steam Eruption & Obsidian Phase Change',
            badgeColor: '#ff3d00',
            title: 'Lava-Water Contact Crystallization & High-Pressure Venting',
            desc: 'Water pouring into the magma pool instantly flashes into high-pressure steam plumes (12 m/s upward jet) while rapidly quenching the magma surface into solid black obsidian blocks.'
          },
          {
            iteration: 'Iteration 2',
            date: '2026-11-09',
            badge: 'High-Temperature Basalt Crust Containment',
            badgeColor: '#ff9800',
            title: 'Viscous Magma Fluid Mechanics & Radiative Heat Transfer',
            desc: 'Modeled molten rock fluid viscosity (4x slower than water) and ambient thermal emission that singes nearby wooden structures and heats surrounding rock strata.'
          },
          {
            iteration: 'Iteration 1',
            date: '2026-11-08',
            badge: 'Geothermal Magma Caldera Proving Ground',
            badgeColor: '#ffd700',
            title: 'Discrete 0-7 Thermal Fluid Automaton',
            desc: 'Built the geothermal magma caldera scenario with discrete thermal fluid propagation, heat diffusion arrays, and basalt bedrock containment.'
          }
        ],
'@

# 9. 09_anatomy
$anatomyTimeline = @'
        timeline: [
          {
            iteration: 'Iteration 3 (Latest)',
            date: '2026-11-11',
            badge: 'Discrete 5-Digit Hand Rigging & Authoritative Trouser Pockets',
            badgeColor: '#00e676',
            title: 'Physical Digit Articulation & Micro-Pocket Storage',
            desc: 'Sculpted authentic discrete micro-voxel 5-digit hands with articulated grasping joints. Bound trouser pockets directly to Core inventory entity tracking, enabling avatars to physically drop picked-up items into pockets.'
          },
          {
            iteration: 'Iteration 2',
            date: '2026-11-10',
            badge: 'Facial Sensory Organ Hierarchy & Bone Anchors',
            badgeColor: '#00e5ff',
            title: 'Eyes, Nose & Ears Pinned to Head Hierarchy',
            desc: 'Pinned facial sensory organs directly to simulation body parts. Severing an ear spawns an authoritative physical discrete voxel ear item in Core, ready to be picked up or pocketed.'
          },
          {
            iteration: 'Iteration 1',
            date: '2026-11-09',
            badge: 'Humanoid Phenotype Continuous Slider Morphing',
            badgeColor: '#9d4edd',
            title: 'Human, Elf, Dwarf & Goblin Phenotype Variations',
            desc: 'Demonstrated continuous continuous voxel slider deformation across 4 archetypes (Human, Elf, Dwarf, Goblin) with hue-shifted skin tones and proportion shifts without recreating base meshes.'
          }
        ],
'@

# 10. 06_fracture
$fractureTimeline = @'
        timeline: [
          {
            iteration: 'Iteration 3 (Latest)',
            date: '2026-11-11',
            badge: 'Embodied Kinetic Striker Integration (Law IX)',
            badgeColor: '#ffd700',
            title: 'Physical Striker Area, Velocity & Yield Calculation',
            desc: 'Damage calculations derive from UniversalKineticStrikerEngine evaluating pickaxe mass, contact area, and swing velocity against material shear yield. Bare knuckles striking granite deflects with zero fracture.'
          },
          {
            iteration: 'Iteration 2',
            date: '2026-11-10',
            badge: '4-Tier Progressive Cracking Decals & Exposed Face Masks',
            badgeColor: '#ff9800',
            title: 'Authentic Dynamic Micro-Fracture Overlay',
            desc: 'Projected 4-stage procedural fracture textures (25%, 50%, 75%, 100%) oriented via 6-bit exposed face bitmasks, eliminating uniform damage textures across adjacent blocks.'
          },
          {
            iteration: 'Iteration 1',
            date: '2026-11-08',
            badge: 'Stress Tensor Fracture Mechanics',
            badgeColor: '#ff4081',
            title: 'Elimination of Magical Instant Block Deletion',
            desc: 'Replaced arcade-style health bars with physical material yield and fracture stress thresholds, creating the foundation for progressive block mining.'
          }
        ],
'@

# 11. 07_fogofwar
$fogofwarTimeline = @'
        timeline: [
          {
            iteration: 'Iteration 3 (Latest)',
            date: '2026-11-11',
            badge: 'Anti-Cheat Underground Cavern Hiding & Quad Discard',
            badgeColor: '#b388ff',
            title: 'Multi-Benefit Occlusion & GPU Render Culling',
            desc: 'Compounded fog of war benefits: unrevealed caverns are occluded from players and completely discarded in the GPU vertex shader, reducing memory and draw calls by up to 65%.'
          },
          {
            iteration: 'Iteration 2',
            date: '2026-11-10',
            badge: '3D Bresenham Line-of-Sight Raycasting',
            badgeColor: '#00e5ff',
            title: 'Discrete 60Hz 3D Exploration Masking',
            desc: 'Engineered 3D raycasted line-of-sight tracking through cavern geometry with persistent exploration memory buffers and 0-byte steady-state GC alloc.'
          },
          {
            iteration: 'Iteration 1',
            date: '2026-11-09',
            badge: 'Subterranean Fog of War Proving Ground',
            badgeColor: '#4dd0e1',
            title: 'Cavern Exploration Shading & Visibility Grids',
            desc: 'Created the initial fog of war demonstration scene evaluating scout agent vision cones across subterranean cavern corridors.'
          }
        ],
'@

# 12. 08_psychology
$psychologyTimeline = @'
        timeline: [
          {
            iteration: 'Iteration 3 (Latest)',
            date: '2026-11-11',
            badge: 'Dwarf Subterranean Acclimation Invariant',
            badgeColor: '#ff4081',
            title: 'Vaulted Cavern Hall Exemption for Dwarfs',
            desc: 'Codified the permanent rule: dwarfs do NOT experience claustrophobia in vaulted stone caverns (only in <= 2-block tight crawlways). Humans and elves suffer confinement mood penalties underground without sky visibility.'
          },
          {
            iteration: 'Iteration 2',
            date: '2026-11-10',
            badge: 'Dynamic Spatial Raycasting & Ceiling Height Sensing',
            badgeColor: '#ffd700',
            title: 'Spatial Confinement Stress Evaluation',
            desc: 'Cast 6-direction spatial distance rays around creature heads to calculate open-air volume and ceiling clearance, driving continuous psychological comfort indices.'
          },
          {
            iteration: 'Iteration 1',
            date: '2026-11-08',
            badge: 'RimWorld-Style Subterranean Psychology Proving Ground',
            badgeColor: '#9d4edd',
            title: 'Mental Break Thresholds & Claustrophobia Automaton',
            desc: 'Implemented pure C# psychological state machine tracking Cabin Fever, Subterranean Terror, and Cathedral Euphoria across 60Hz discrete ticks.'
          }
        ],
'@

# 13. 10_texturing
$texturingTimeline = @'
        timeline: [
          {
            iteration: 'Iteration 3 (Latest)',
            date: '2026-11-11',
            badge: 'Real Geological Stratigraphy Integration',
            badgeColor: '#4dd0e1',
            title: 'Continuous Depth Strata from GeologicalStratigraphyGenerator',
            desc: 'Grounded texturing quarry in authentic geological generation: soil mantle, sedimentary limestone layers, and deep igneous basalt/granite strata based on world seed 1337UL.'
          },
          {
            iteration: 'Iteration 2',
            date: '2026-11-10',
            badge: 'Hydrological Moisture Darkening & Moss Patinas',
            badgeColor: '#00e676',
            title: 'Dynamic Surface Weathering Near Water Voxels',
            desc: 'Shaders dynamically query local voxel fluid proximity, darkening stone surfaces with dampness gradients and generating emerald moss patinas on humid cavern walls.'
          },
          {
            iteration: 'Iteration 1',
            date: '2026-11-08',
            badge: 'Tri-Planar Noise & Voronoi Ore Fleck Parallax',
            badgeColor: '#00e5ff',
            title: 'Tactile Voxel Surface Texturing Engine',
            desc: 'Developed tri-planar procedural noise displacement and Voronoi mineral flecks to eliminate repetitive tiled texture patterns across vast voxel cliff faces.'
          }
        ],
'@

# 14. 10_chimney
$chimneyTimeline = @'
        timeline: [
          {
            iteration: 'Iteration 3 (Latest)',
            date: '2026-11-11',
            badge: 'Flue Collapse & Choke Damp (CO2) Purging',
            badgeColor: '#ff5722',
            title: 'Mine Gas Flushing & Toxic Sump Airway Aerodynamics',
            desc: 'Subterranean drafts purge dense toxic CO2 gas from low sump pits. Pickaxe breaching the thermal flue causes draft velocity to drop instantly to 0 m/s, causing toxic gas to pool and extinguishing safety torches.'
          },
          {
            iteration: 'Iteration 2',
            date: '2026-11-10',
            badge: 'Hydrostatic Stack Effect Pressure Differentials',
            badgeColor: '#ff9800',
            title: 'Delta-P = Delta-rho * g * H Airway Aerodynamics',
            desc: 'Simulated thermal density differentials between hot hearth flues and cold mine shafts, generating 395.5 Pa chimney suction that drives 3.28 m/s natural draft through deep drifts.'
          },
          {
            iteration: 'Iteration 1',
            date: '2026-11-08',
            badge: 'Dwarf Fortress Thermal Stack Ventilation Proving Ground',
            badgeColor: '#ffd700',
            title: 'Atmospheric Draft Cellular Automaton',
            desc: 'Built the thermal chimney proving ground with discrete airway nodes, hearth heat injectors, and Law VIII 4-slot hotbar (Pickaxe, Basalt, Safety Torch, Caged Canary).'
          }
        ],
'@

# 15. 11_sliders
$slidersTimeline = @'
        timeline: [
          {
            iteration: 'Iteration 3 (Latest)',
            date: '2026-11-11',
            badge: 'Real-Time Interactive UI Sliders & Proof Screenshots',
            badgeColor: '#00e5ff',
            title: 'Runtime Continuous Attribute Modification',
            desc: 'Added interactive sliders for Moisture, Turf Growth, Gravel Bed, and Silt Strain directly into the proving ground GUI, enabling immediate visual inspection of sub-voxel blending.'
          },
          {
            iteration: 'Iteration 2',
            date: '2026-11-10',
            badge: '0..255 Smooth Fluid Depth (3.9mm Resolution)',
            badgeColor: '#00e676',
            title: 'Continuous Fluid Elevation Transitions',
            desc: 'Upgraded fluid presentation from discrete 1/7 steps to continuous 256-level depth mapping, eliminating visible jagged waterline steps on sloping shores.'
          },
          {
            iteration: 'Iteration 1',
            date: '2026-11-09',
            badge: 'Option A 12-Byte Packed Continuous Voxel Attributes',
            badgeColor: '#7b2cbf',
            title: 'Sub-Voxel Continuous Sliders Architecture',
            desc: 'Engineered Option A 12-byte unmanaged packed attribute struct in Chimera.Core with 0 GC alloc, supporting continuous moisture, vegetative growth, and geological weathering.'
          }
        ],
'@

# 16. 12_geothermal
$geothermalTimeline = @'
        timeline: [
          {
            iteration: 'Iteration 3 (Latest)',
            date: '2026-11-11',
            badge: 'Travertine Mineral Terraces & Hot Spring Pools',
            badgeColor: '#ff9800',
            title: 'Dynamic Mineral Precipitation Around Boiling Vents',
            desc: 'Mineral-rich boiling water depositing limestone travertine rings around vent rims over time, creating authentic terraced geothermal hot springs.'
          },
          {
            iteration: 'Iteration 2',
            date: '2026-11-10',
            badge: 'High-Pressure Boiling Chamber Phase Change',
            badgeColor: '#ff5722',
            title: 'Periodic Explosive Steam Venting Cycles',
            desc: 'Coupled geothermal heat inflow to a subterranean boiling chamber: water boils, pressure climbs to 450 kPa, triggering violent intermittent steam geysers erupting 14m into the air.'
          },
          {
            iteration: 'Iteration 1',
            date: '2026-11-08',
            badge: 'Geothermal Geyser Proving Ground Scaffold',
            badgeColor: '#ffd700',
            title: 'Deep Thermal Convection & Pressure Vessel Automaton',
            desc: 'Created isolated geothermal testbed verifying thermodynamic phase changes and steam venting across discrete 60Hz ticks with 0-byte steady-state GC alloc.'
          }
        ],
'@

# 17. 14_splatting_studio
$splattingStudioTimeline = @'
        timeline: [
          {
            iteration: 'Iteration 3 (Latest)',
            date: '2026-11-11',
            badge: '300+ FPS Gaussian Splat Radiance Cloud',
            badgeColor: '#00e5ff',
            title: 'Unmanaged Splat Anchor Tables Across 53 Items',
            desc: 'Bound 3D Gaussian splat radiance points directly to micro-voxel surface anchors, producing movie-quality lighting, smooth contours, and soft highlights at over 300 FPS.'
          },
          {
            iteration: 'Iteration 2',
            date: '2026-11-10',
            badge: 'Deterministic Blockbench 4.8 .bbmodel Exporter',
            badgeColor: '#00e676',
            title: 'Grip, Sheath & Pocket Bone Sockets',
            desc: 'Automated procedural export of all 53 item archetypes to standard Blockbench .bbmodel format with pre-configured bone sockets for avatar rigging and inventory attachment.'
          },
          {
            iteration: 'Iteration 1',
            date: '2026-11-09',
            badge: '2D-to-3D Micro-Voxel Extruder & 3:1 Contrast Beveling',
            badgeColor: '#9d4edd',
            title: 'High-Fidelity Pixel-Theory Asset Studio',
            desc: 'Built the micro-voxel asset pipeline enforcing 3:1 edge-to-plane contrast, warm highlight hue-shifts, cool ambient shadows, and zero pillow-shading.'
          }
        ],
'@

# Helper function to inject timeline into scenario block if not already present
function Inject-Timeline($key, $timelineText) {
    $searchStr = "'$key': {"
    $idx = $script:content.IndexOf($searchStr)
    if ($idx -gt 0) {
        # Check if timeline already exists in this block
        $endIdx = $script:content.IndexOf("gallery:", $idx)
        if ($endIdx -gt $idx) {
            $sub = $script:content.Substring($idx, $endIdx - $idx)
            if ($sub -notmatch "timeline:\s*\[") {
                # Insert timeline right before gallery:
                $script:content = $script:content.Substring(0, $endIdx) + $timelineText + "`r`n        " + $script:content.Substring($endIdx)
                Write-Host "Injected timeline for scenario: $key"
            } else {
                Write-Host "Timeline already exists for scenario: $key"
            }
        }
    } else {
        Write-Host "Key not found: $key"
    }
}

Inject-Timeline "specimen_hub" $specimenHubTimeline
Inject-Timeline "01_dam" $damTimeline
Inject-Timeline "01_utube" $utubeTimeline
Inject-Timeline "01_siltfarm" $siltfarmTimeline
Inject-Timeline "02_debris" $debrisTimeline
Inject-Timeline "03_hazard" $hazardTimeline
Inject-Timeline "04_flora" $floraTimeline
Inject-Timeline "05_magma" $magmaTimeline
Inject-Timeline "09_anatomy" $anatomyTimeline
Inject-Timeline "06_fracture" $fractureTimeline
Inject-Timeline "07_fogofwar" $fogofwarTimeline
Inject-Timeline "08_psychology" $psychologyTimeline
Inject-Timeline "10_texturing" $texturingTimeline
Inject-Timeline "10_chimney" $chimneyTimeline
Inject-Timeline "11_sliders" $slidersTimeline
Inject-Timeline "12_geothermal" $geothermalTimeline
Inject-Timeline "14_splatting_studio" $splattingStudioTimeline

[System.IO.File]::WriteAllText($filePath, $content, [System.Text.Encoding]::UTF8)
Write-Host "Saved updated design_lab.html with all individual lab timelines!"
