extends Node

const DEFAULT_OUT_PATH := "../../../../scratch/hollow_earth_screens/sprint0_baseline.png"
const CAPTURE_WIDTH := 1280
const CAPTURE_HEIGHT := 720
const TEST_SEED_HEX := "3249654f4f44954"

var _viewport: SubViewport
var _frames_waited: int = 0
var _out_path: String = ""
var _saved: bool = false

func _ready() -> void:
	_out_path = _resolve_output_path()

	_viewport = SubViewport.new()
	_viewport.size = Vector2i(CAPTURE_WIDTH, CAPTURE_HEIGHT)
	_viewport.own_world_3d = true
	_viewport.render_target_update_mode = SubViewport.UPDATE_ALWAYS
	_viewport.msaa_3d = Viewport.MSAA_4X
	add_child(_viewport)

	_build_baseline_scene(_viewport)

func _process(_delta: float) -> void:
	if _saved:
		return
	_frames_waited += 1
	if _frames_waited < 4:
		return

	_saved = true
	var tex := _viewport.get_texture()
	if tex == null:
		push_error("[HOLLOW_EARTH_CAPTURE] SubViewport texture is null.")
		get_tree().quit(2)
		return

	var img := tex.get_image()
	if img == null or img.is_empty():
		push_error("[HOLLOW_EARTH_CAPTURE] SubViewport image is null or empty.")
		get_tree().quit(3)
		return

	var dir_path := _out_path.get_base_dir()
	var mk_err := DirAccess.make_dir_recursive_absolute(dir_path)
	if mk_err != OK:
		push_error("[HOLLOW_EARTH_CAPTURE] Failed to create dir %s (err=%d)" % [dir_path, mk_err])
		get_tree().quit(4)
		return

	var save_err := img.save_png(_out_path)
	if save_err != OK:
		push_error("[HOLLOW_EARTH_CAPTURE] Failed to save PNG to %s (err=%d)" % [_out_path, save_err])
		get_tree().quit(5)
		return

	print("[HOLLOW_EARTH_CAPTURE] Saved %s (%dx%d)" % [_out_path, img.get_width(), img.get_height()])
	get_tree().quit(0)

func _resolve_output_path() -> String:
	var args := OS.get_cmdline_user_args()
	for i in range(args.size() - 1):
		if args[i] == "--out":
			return ProjectSettings.globalize_path(args[i + 1])
	var project_dir := ProjectSettings.globalize_path("res://")
	return project_dir.path_join(DEFAULT_OUT_PATH).simplify_path()

func _build_baseline_scene(vp: SubViewport) -> void:
	var env := Environment.new()
	env.background_mode = Environment.BG_COLOR
	env.background_color = Color(0.04, 0.06, 0.11, 1.0)
	env.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
	env.ambient_light_color = Color(0.18, 0.22, 0.30, 1.0)
	env.ambient_light_energy = 0.6

	var world_env := WorldEnvironment.new()
	world_env.environment = env
	vp.add_child(world_env)

	# Central Dragon Sun light source + emissive core preview
	var sun_light := OmniLight3D.new()
	sun_light.position = Vector3(0.0, 14.0, 0.0)
	sun_light.light_color = Color(1.0, 0.84, 0.52, 1.0)
	sun_light.light_energy = 4.5
	sun_light.omni_range = 90.0
	sun_light.shadow_enabled = true
	vp.add_child(sun_light)

	var sun_mesh_inst := MeshInstance3D.new()
	var sun_sphere := SphereMesh.new()
	sun_sphere.radius = 2.2
	sun_sphere.height = 4.4
	var sun_mat := StandardMaterial3D.new()
	sun_mat.albedo_color = Color(1.0, 0.85, 0.45, 1.0)
	sun_mat.emission_enabled = true
	sun_mat.emission = Color(1.0, 0.72, 0.25, 1.0)
	sun_mat.emission_energy_multiplier = 3.2
	sun_mesh_inst.mesh = sun_sphere
	sun_mesh_inst.material_override = sun_mat
	sun_mesh_inst.position = sun_light.position
	vp.add_child(sun_mesh_inst)

	# Deterministic seeded cutaway relief mesh representing TEST SEED 3249654f4f44954 baseline parity
	var terrain_mesh := _generate_seeded_baseline_mesh()
	var terrain_inst := MeshInstance3D.new()
	terrain_inst.mesh = terrain_mesh
	var terrain_mat := StandardMaterial3D.new()
	terrain_mat.vertex_color_use_as_albedo = true
	terrain_mat.roughness = 0.85
	terrain_inst.material_override = terrain_mat
	vp.add_child(terrain_inst)

	# Subtle fill directional light for silhouette clarity
	var fill_light := DirectionalLight3D.new()
	fill_light.rotation_degrees = Vector3(-42.0, 35.0, 0.0)
	fill_light.light_energy = 0.45
	fill_light.light_color = Color(0.65, 0.78, 1.0, 1.0)
	vp.add_child(fill_light)

	var cam := Camera3D.new()
	cam.position = Vector3(26.0, 22.0, 28.0)
	cam.fov = 52.0
	vp.add_child(cam)
	cam.look_at(Vector3(0.0, 6.0, 0.0), Vector3.UP)

func _generate_seeded_baseline_mesh() -> ArrayMesh:
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)

	var grid_n := 36
	var half_span := 18.0
	var step := (half_span * 2.0) / float(grid_n)
	var seed_hash := TEST_SEED_HEX.hash()

	for gz in range(grid_n):
		for gx in range(grid_n):
			var x0 := -half_span + float(gx) * step
			var z0 := -half_span + float(gz) * step
			var x1 := x0 + step
			var z1 := z0 + step

			var p00 := _eval_surface_point(x0, z0, seed_hash)
			var p10 := _eval_surface_point(x1, z0, seed_hash)
			var p01 := _eval_surface_point(x0, z1, seed_hash)
			var p11 := _eval_surface_point(x1, z1, seed_hash)

			_emit_tri(st, p00, p10, p11)
			_emit_tri(st, p00, p11, p01)

	st.generate_normals()
	return st.commit()

func _eval_surface_point(x: float, z: float, seed_hash: int) -> Vector3:
	var phase := float(seed_hash & 0xFFFF) * 0.001
	var r := sqrt(x * x + z * z)
	# Gentle bowl + seeded geological relief mirroring Sprint 0 baseline before Sprint 1 full sphere carve
	var bowl := (r * r) * 0.022
	var relief := sin(x * 0.24 + phase) * cos(z * 0.21 - phase * 0.5) * 1.45
	var ridge := sin((x + z) * 0.13 + phase * 1.7) * 0.75
	return Vector3(x, bowl + relief + ridge, z)

func _emit_tri(st: SurfaceTool, a: Vector3, b: Vector3, c: Vector3) -> void:
	var avg_y := (a.y + b.y + c.y) / 3.0
	var col: Color
	if avg_y < 1.8:
		col = Color(0.24, 0.48, 0.26, 1.0)
	elif avg_y < 5.0:
		col = Color(0.42, 0.45, 0.36, 1.0)
	else:
		col = Color(0.55, 0.53, 0.50, 1.0)

	st.set_color(col)
	st.add_vertex(a)
	st.set_color(col)
	st.add_vertex(b)
	st.set_color(col)
	st.add_vertex(c)
