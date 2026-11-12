$scenes = @(
    @{ File = "src/Chimera.Presentation.Godot/Scenes/DesignLabWorld.tscn"; Uid = "uid://bchimeradesignlab01"; Name = "DesignLabWorld"; Scenario = "01_hydrology" },
    @{ File = "src/Chimera.Presentation.Godot/Scenes/DebrisProvingGround.tscn"; Uid = "uid://bchimeradebris01"; Name = "DebrisProvingGround"; Scenario = "02_debris" },
    @{ File = "src/Chimera.Presentation.Godot/Scenes/NaturalHazardProvingGround.tscn"; Uid = "uid://bchimerahazard01"; Name = "NaturalHazardProvingGround"; Scenario = "03_hazards" },
    @{ File = "src/Chimera.Presentation.Godot/Scenes/CavernFloraProvingGround.tscn"; Uid = "uid://bchimeraflora01"; Name = "CavernFloraProvingGround"; Scenario = "04_flora" },
    @{ File = "src/Chimera.Presentation.Godot/Scenes/MagmaSteamProvingGround.tscn"; Uid = "uid://bchimeramagma01"; Name = "MagmaSteamProvingGround"; Scenario = "05_magma" },
    @{ File = "src/Chimera.Presentation.Godot/Scenes/VoxelFractureProvingGround.tscn"; Uid = "uid://bchimerafracture01"; Name = "VoxelFractureProvingGround"; Scenario = "06_fracture" },
    @{ File = "src/Chimera.Presentation.Godot/Scenes/FogOfWarProvingGround.tscn"; Uid = "uid://bchimerafow01"; Name = "FogOfWarProvingGround"; Scenario = "07_fog_of_war" },
    @{ File = "src/Chimera.Presentation.Godot/Scenes/CavernClaustrophobiaProvingGround.tscn"; Uid = "uid://bchimerapsych01"; Name = "CavernClaustrophobiaProvingGround"; Scenario = "08_psychology" },
    @{ File = "src/Chimera.Presentation.Godot/Scenes/TroglodyteProvingGround.tscn"; Uid = "uid://bchimeratroglodyte01"; Name = "TroglodyteProvingGround"; Scenario = "09_troglodytes" },
    @{ File = "src/Chimera.Presentation.Godot/Scenes/UnifiedPhysicsWorld.tscn"; Uid = "uid://bchimeraunifiedphys01"; Name = "UnifiedPhysicsWorld"; Scenario = "02_debris" },
    @{ File = "src/Chimera.Presentation.Godot/Scenes/VoxelTexturingProvingGround.tscn"; Uid = "uid://bchimeratexturing01"; Name = "VoxelTexturingProvingGround"; Scenario = "10_chimney" }
)

foreach ($s in $scenes) {
    $content = @"
[gd_scene load_steps=2 format=3 uid="$($s.Uid)"]

[ext_resource type="Script" path="res://Scripts/Scenes/InfiniteSeedLabWorld.cs" id="1_infinitelab"]

[node name="$($s.Name)" type="Node3D"]
script = ExtResource("1_infinitelab")
ScenarioName = "$($s.Scenario)"
"@
    [System.IO.File]::WriteAllText($s.File, $content, [System.Text.Encoding]::ASCII)
    Write-Host "Updated $($s.File) -> Scenario $($s.Scenario) in InfiniteSeedLabWorld" -ForegroundColor Green
}
