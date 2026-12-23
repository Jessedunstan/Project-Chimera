extends Node

const CAPTURE_WIDTH := 1280
const CAPTURE_HEIGHT := 720
const TEST_SEED_HEX := "3249654f4f44954"
const INNER_RADIUS := 28.0
const RELIEF_AMPLITUDE := 4.4
const RELIEF_FREQUENCY := 4.2
const GRASS_THRESHOLD := 0.55
const EYE_HEIGHT := 2.6
const FRAMES_PER_STAGE := 4

var _viewport: SubViewport
var _camera: Camera3D
var _sun_light: OmniLight3D
var _stage_index: int = 0
var _frames_in_stage: int = 0
var _captures: Array[Dictionary] = []
var _done: bool = false

func _ready() -> void:
	var project_dir := ProjectSettings.globalize_path("res://")
	var screens_dir := project_dir.path_join("../../../../scratch/hollow_earth_screens").simplify_path()

	_viewport = SubViewport.new()
	_viewport.size = Vector2i(CAPTURE_WIDTH, CAPTURE_HEIGHT)
	_viewport.own_world_3d = true
	_viewport.render_target_update_mode = SubViewport.UPDATE_ALWAYS
	_viewport.msaa_3d = Viewport.MSAA_4X
	add_child(_viewport)

	_build_hollow_sphere_scene(_viewport)

	var floor_dir := Vector3(0.0, -1.0, 0.0)
	var wall_dir := Vector3(1.0, 0.0, 0.0)
	var ceil_dir := Vector3(0.0, 1.0, 0.0)

	_captures = [
		{
			"name": "floor",
			"path": screens_dir.path_join("sprint5_floor.png"),
			"radial_dir": floor_dir,
			"tangent_fwd": Vector3(1.0, 0.0, 0.0),
			"local_up": -floor_dir,
		},
		{
			"name": "wall",
			"path": screens_dir.path_join("sprint5_wall.png"),
			"radial_dir": wall_dir,
			"tangent_fwd": Vector3(0.0, 1.0, 0.0),
			"local_up": -wall_dir,
		},
		{
			"name": "ceiling",
			"path": screens_dir.path_join("sprint5_ceiling.png"),
			"radial_dir": ceil_dir,
			"tangent_fwd": Vector3(0.0, 0.0, 1.0),
			"local_up": -ceil_dir,
		},
	]

	_apply_camera_stage(0)

func _process(_delta: float) -> void:
	if _done:
		return

	_frames_in_stage += 1
	if _frames_in_stage < FRAMES_PER_STAGE:
		return

	var stage: Dictionary = _captures[_stage_index]
	var out_path: String = stage["path"]

	var tex := _viewport.get_texture()
	if tex == null:
		push_error("[HOLLOW_EARTH_CAPTURE] SubViewport texture is null at stage %s." % stage["name"])
		get_tree().quit(2)
		return

	var img := tex.get_image()
	if img == null or img.is_empty():
		push_error("[HOLLOW_EARTH_CAPTURE] SubViewport image is null or empty at stage %s." % stage["name"])
		get_tree().quit(3)
		return

	var dir_path := out_path.get_base_dir()
	var mk_err := DirAccess.make_dir_recursive_absolute(dir_path)
	if mk_err != OK:
		push_error("[HOLLOW_EARTH_CAPTURE] Failed to create dir %s (err=%d)" % [dir_path, mk_err])
		get_tree().quit(4)
		return

	var save_err := img.save_png(out_path)
	if save_err != OK:
		push_error("[HOLLOW_EARTH_CAPTURE] Failed to save PNG to %s (err=%d)" % [out_path, save_err])
		get_tree().quit(5)
		return

	print("[HOLLOW_EARTH_CAPTURE] Saved %s (%dx%d) -> %s" % [stage["name"], img.get_width(), img.get_height(), out_path])

	_stage_index += 1
	_frames_in_stage = 0
	if _stage_index >= _captures.size():
		_done = true
		get_tree().quit(0)
		return

	_apply_camera_stage(_stage_index)

func _apply_camera_stage(idx: int) -> void:
	var stage: Dictionary = _captures[idx]
	var radial_dir: Vector3 = (stage["radial_dir"] as Vector3).normalized()
	var local_up: Vector3 = (stage["local_up"] as Vector3).normalized()
	var tangent_fwd: Vector3 = (stage["tangent_fwd"] as Vector3).normalized()

	var local_r := _eval_local_inner_radius(radial_dir)
	var cam_pos := radial_dir * (local_r - EYE_HEIGHT)
	# Pitch ~51 deg above tangent so foreground floor/wall/ceiling AND central Dragon Sun both frame cleanly
	var look_target := cam_pos + tangent_fwd * 17.5 + local_up * 21.5

	_camera.position = cam_pos
	_camera.look_at(look_target, local_up)

func _build_hollow_sphere_scene(vp: SubViewport) -> void:
	var env := Environment.new()
	env.background_mode = Environment.BG_COLOR
	env.background_color = Color(0.03, 0.05, 0.09, 1.0)
	env.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
	env.ambient_light_color = Color(0.18, 0.23, 0.34, 1.0)
	env.ambient_light_energy = 0.38
	env.fog_enabled = true
	env.fog_mode = Environment.FOG_MODE_EXPONENTIAL
	env.fog_light_color = Color(0.24, 0.31, 0.44, 1.0)
	env.fog_light_energy = 0.65
	env.fog_density = 0.0085

	var world_env := WorldEnvironment.new()
	world_env.environment = env
	vp.add_child(world_env)

	# Central Dragon Sun at sphere center (0, 0, 0)
	_sun_light = OmniLight3D.new()
	_sun_light.position = Vector3.ZERO
	_sun_light.light_color = Color(1.0, 0.90, 0.68, 1.0)
	_sun_light.light_energy = 4.2
	_sun_light.omni_range = 120.0
	_sun_light.omni_attenuation = 0.45
	_sun_light.shadow_enabled = true
	vp.add_child(_sun_light)

	var sun_mesh_inst := MeshInstance3D.new()
	var sun_sphere := SphereMesh.new()
	sun_sphere.radius = 1.65
	sun_sphere.height = 3.3
	sun_sphere.radial_segments = 32
	sun_sphere.rings = 16
	var sun_mat := StandardMaterial3D.new()
	sun_mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	sun_mat.disable_fog = true
	sun_mat.albedo_color = Color(1.0, 0.94, 0.72, 1.0)
	sun_mesh_inst.mesh = sun_sphere
	sun_mesh_inst.material_override = sun_mat
	sun_mesh_inst.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	sun_mesh_inst.position = Vector3.ZERO
	vp.add_child(sun_mesh_inst)

	var corona_inst := MeshInstance3D.new()
	var corona_sphere := SphereMesh.new()
	corona_sphere.radius = 2.75
	corona_sphere.height = 5.5
	var corona_mat := StandardMaterial3D.new()
	corona_mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	corona_mat.disable_fog = true
	corona_mat.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	corona_mat.albedo_color = Color(1.0, 0.68, 0.22, 0.30)
	corona_inst.mesh = corona_sphere
	corona_inst.material_override = corona_mat
	corona_inst.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	corona_inst.position = Vector3.ZERO
	vp.add_child(corona_inst)

	# Carved 360-degree hollow sphere interior shell mesh lit by dot(N, L) toward Dragon Sun
	var sphere_mesh := _generate_carved_hollow_sphere_mesh()
	var sphere_inst := MeshInstance3D.new()
	sphere_inst.mesh = sphere_mesh
	var sphere_mat := StandardMaterial3D.new()
	sphere_mat.vertex_color_use_as_albedo = true
	sphere_mat.roughness = 0.94
	sphere_mat.specular_mode = BaseMaterial3D.SPECULAR_DISABLED
	sphere_mat.cull_mode = BaseMaterial3D.CULL_BACK
	sphere_inst.material_override = sphere_mat
	vp.add_child(sphere_inst)

	_camera = Camera3D.new()
	_camera.fov = 96.0
	_camera.near = 0.1
	_camera.far = 200.0
	vp.add_child(_camera)

func _generate_carved_hollow_sphere_mesh() -> ArrayMesh:
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)

	var segs := 60
	var cube_faces := [
		{"n": Vector3(1, 0, 0),  "u": Vector3(0, 0, -1), "v": Vector3(0, 1, 0)},
		{"n": Vector3(-1, 0, 0), "u": Vector3(0, 0, 1),  "v": Vector3(0, 1, 0)},
		{"n": Vector3(0, 1, 0),  "u": Vector3(1, 0, 0),  "v": Vector3(0, 0, 1)},
		{"n": Vector3(0, -1, 0), "u": Vector3(1, 0, 0),  "v": Vector3(0, 0, -1)},
		{"n": Vector3(0, 0, 1),  "u": Vector3(1, 0, 0),  "v": Vector3(0, 1, 0)},
		{"n": Vector3(0, 0, -1), "u": Vector3(-1, 0, 0), "v": Vector3(0, 1, 0)},
	]

	for face in cube_faces:
		var fn: Vector3 = face["n"]
		var fu: Vector3 = face["u"]
		var fv: Vector3 = face["v"]

		for iy in range(segs):
			var v0 := -1.0 + 2.0 * float(iy) / float(segs)
			var v1 := -1.0 + 2.0 * float(iy + 1) / float(segs)
			for ix in range(segs):
				var u0 := -1.0 + 2.0 * float(ix) / float(segs)
				var u1 := -1.0 + 2.0 * float(ix + 1) / float(segs)

				var p00 := _eval_sphere_surface_point((fn + fu * u0 + fv * v0).normalized())
				var p10 := _eval_sphere_surface_point((fn + fu * u1 + fv * v0).normalized())
				var p01 := _eval_sphere_surface_point((fn + fu * u0 + fv * v1).normalized())
				var p11 := _eval_sphere_surface_point((fn + fu * u1 + fv * v1).normalized())

				_emit_inward_tri(st, p00, p10, p11)
				_emit_inward_tri(st, p00, p11, p01)

	st.generate_normals()
	return st.commit()

func _eval_sphere_surface_point(radial_dir: Vector3) -> Vector3:
	return radial_dir * _eval_local_inner_radius(radial_dir)

func _eval_local_inner_radius(radial_dir: Vector3) -> float:
	var f := RELIEF_FREQUENCY
	var x := radial_dir.x * f
	var y := radial_dir.y * f
	var z := radial_dir.z * f

	var n := 0.0
	var ridge := 0.0
	var amp := 0.5
	var freq := 1.0
	for _oct in range(4):
		var s := _noise3d(x * freq, y * freq, z * freq)
		n += amp * s
		ridge += amp * (1.0 - absf(s))
		freq *= 2.05
		amp *= 0.5

	var combined := n * 0.55 + (ridge - 0.55) * 0.95
	var local_r := INNER_RADIUS + combined * RELIEF_AMPLITUDE
	return clampf(local_r, INNER_RADIUS - RELIEF_AMPLITUDE * 1.1, INNER_RADIUS + RELIEF_AMPLITUDE * 1.1)

func _noise3d(x: float, y: float, z: float) -> float:
	var p := float(TEST_SEED_HEX.hash() & 0xFFFF) * 0.0013
	var v1 := sin(x * 1.57 + p) * cos(y * 1.43 - p * 0.7) * sin(z * 1.63 + p * 0.4)
	var v2 := cos((x + y) * 1.11 - p * 1.2) * sin((y - z) * 1.27 + p * 0.8)
	var v3 := sin((z * 1.91 - x * 1.03) + p * 1.9) * 0.55
	return clampf((v1 + v2 + v3) * 0.58, -1.0, 1.0)

func _emit_inward_tri(st: SurfaceTool, a: Vector3, b: Vector3, c: Vector3) -> void:
	var centroid := (a + b + c) / 3.0
	var dir_to_sun := (-centroid).normalized()
	# Godot CW front-face normal is (c - a).cross(b - a)
	var normal_cw := (c - a).cross(b - a)
	if normal_cw.dot(dir_to_sun) < 0.0:
		var tmp := b
		b = c
		c = tmp
		normal_cw = (c - a).cross(b - a)

	var n := normal_cw.normalized()
	var sun_dot := clampf(n.dot(dir_to_sun), -1.0, 1.0)

	st.set_color(_eval_vertex_color(a, sun_dot))
	st.add_vertex(a)
	st.set_color(_eval_vertex_color(b, sun_dot))
	st.add_vertex(b)
	st.set_color(_eval_vertex_color(c, sun_dot))
	st.add_vertex(c)

func _eval_vertex_color(pos: Vector3, sun_dot: float) -> Color:
	var radius := pos.length()
	var base_col: Color

	if sun_dot >= GRASS_THRESHOLD:
		var t := clampf((sun_dot - GRASS_THRESHOLD) / (1.0 - GRASS_THRESHOLD), 0.0, 1.0)
		base_col = Color(0.22, 0.46, 0.20, 1.0).lerp(Color(0.34, 0.68, 0.26, 1.0), t)
	elif sun_dot > 0.0:
		var g := sun_dot / GRASS_THRESHOLD
		base_col = Color(0.34, 0.30, 0.28, 1.0).lerp(Color(0.58, 0.48, 0.36, 1.0), g)
	else:
		base_col = Color(0.14, 0.15, 0.18, 1.0)

	# Smoothly blend radial water pools into deep basins beyond INNER_RADIUS + 2.0
	var water_blend := clampf((radius - (INNER_RADIUS + 1.95)) / 0.55, 0.0, 1.0)
	if water_blend > 0.0:
		var water_col := Color(0.14, 0.38, 0.58, 1.0)
		base_col = base_col.lerp(water_col, water_blend)

	# Subtle geological strata band modulation by radial depth; OmniLight3D provides physical dot(N, L) shading & shadows
	var strata := 0.88 + 0.12 * sin(radius * 4.0)
	return Color(
		clampf(base_col.r * strata, 0.0, 1.0),
		clampf(base_col.g * strata, 0.0, 1.0),
		clampf(base_col.b * strata, 0.0, 1.0),
		1.0
	)
