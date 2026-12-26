extends Node

const CAPTURE_WIDTH := 1280
const CAPTURE_HEIGHT := 720
const TEST_SEED_HEX := "3249654f4f44954"

const INNER_RADIUS := 420.0
const RELIEF_AMPLITUDE := 18.0
const RELIEF_FREQUENCY := 4.5
const GRASS_THRESHOLD := 0.55

const EYE_HEIGHT := 24.0
const FRAMES_PER_STAGE := 4

var _viewport: SubViewport
var _camera: Camera3D
var _sun_light: OmniLight3D
var _frames: int = 0
var _done: bool = false
var _out_path: String = ""

func _ready() -> void:
	var project_dir := ProjectSettings.globalize_path("res://")
	var screens_dir := project_dir.path_join("../../../../scratch/hollow_earth_screens").simplify_path()
	_out_path = screens_dir.path_join("sprint8_floating_planetoids.png")

	_viewport = SubViewport.new()
	_viewport.size = Vector2i(CAPTURE_WIDTH, CAPTURE_HEIGHT)
	_viewport.own_world_3d = true
	_viewport.render_target_update_mode = SubViewport.UPDATE_ALWAYS
	_viewport.msaa_3d = Viewport.MSAA_4X
	add_child(_viewport)

	_build_scene(_viewport)

func _process(_delta: float) -> void:
	if _done:
		return

	_frames += 1
	if _frames < FRAMES_PER_STAGE:
		return

	var tex := _viewport.get_texture()
	if tex == null:
		push_error("[FLOATING_PLANETOIDS] SubViewport texture is null.")
		get_tree().quit(2)
		return

	var img := tex.get_image()
	if img == null or img.is_empty():
		push_error("[FLOATING_PLANETOIDS] SubViewport image is empty.")
		get_tree().quit(3)
		return

	var dir_path := _out_path.get_base_dir()
	var mk_err := DirAccess.make_dir_recursive_absolute(dir_path)
	if mk_err != OK:
		push_error("[FLOATING_PLANETOIDS] Failed to create dir %s (err=%d)" % [dir_path, mk_err])
		get_tree().quit(4)
		return

	var save_err := img.save_png(_out_path)
	if save_err != OK:
		push_error("[FLOATING_PLANETOIDS] Failed to save PNG to %s (err=%d)" % [_out_path, save_err])
		get_tree().quit(5)
		return

	print("[FLOATING_PLANETOIDS] Saved (%dx%d) -> %s" % [img.get_width(), img.get_height(), _out_path])
	_done = true
	get_tree().quit(0)

func _build_scene(vp: SubViewport) -> void:
	var env := Environment.new()
	env.background_mode = Environment.BG_COLOR
	env.background_color = Color(0.03, 0.06, 0.12, 1.0)
	env.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
	env.ambient_light_color = Color(0.18, 0.25, 0.38, 1.0)
	env.ambient_light_energy = 0.42
	env.fog_enabled = true
	env.fog_mode = Environment.FOG_MODE_EXPONENTIAL
	env.fog_light_color = Color(0.24, 0.38, 0.62, 1.0)
	env.fog_light_energy = 0.72
	env.fog_density = 0.00145

	var world_env := WorldEnvironment.new()
	world_env.environment = env
	vp.add_child(world_env)

	# Central Dragon Sun at (0, 0, 0) illuminating Hollow Earth shell & Sun-facing hemispheres of floating planetoids
	_sun_light = OmniLight3D.new()
	_sun_light.position = Vector3.ZERO
	_sun_light.light_color = Color(1.0, 0.91, 0.70, 1.0)
	_sun_light.light_energy = 5.8
	_sun_light.omni_range = 1400.0
	_sun_light.omni_attenuation = 0.18
	_sun_light.shadow_enabled = false
	vp.add_child(_sun_light)

	var sun_mesh_inst := MeshInstance3D.new()
	var sun_sphere := SphereMesh.new()
	sun_sphere.radius = 20.0
	sun_sphere.height = 40.0
	sun_sphere.radial_segments = 40
	sun_sphere.rings = 20
	var sun_mat := StandardMaterial3D.new()
	sun_mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	sun_mat.disable_fog = true
	sun_mat.albedo_color = Color(1.0, 0.96, 0.78, 1.0)
	sun_mesh_inst.mesh = sun_sphere
	sun_mesh_inst.material_override = sun_mat
	sun_mesh_inst.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	sun_mesh_inst.position = Vector3.ZERO
	vp.add_child(sun_mesh_inst)

	var corona_inst := MeshInstance3D.new()
	var corona_sphere := SphereMesh.new()
	corona_sphere.radius = 34.0
	corona_sphere.height = 68.0
	var corona_mat := StandardMaterial3D.new()
	corona_mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	corona_mat.disable_fog = true
	corona_mat.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	corona_mat.albedo_color = Color(1.0, 0.68, 0.22, 0.32)
	corona_inst.mesh = corona_sphere
	corona_inst.material_override = corona_mat
	corona_inst.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	corona_inst.position = Vector3.ZERO
	vp.add_child(corona_inst)

	# 1) 420m Hollow Earth interior shell
	var shell_inst := MeshInstance3D.new()
	shell_inst.mesh = _generate_hollow_sphere_mesh()
	var shell_mat := StandardMaterial3D.new()
	shell_mat.vertex_color_use_as_albedo = true
	shell_mat.roughness = 0.92
	shell_mat.specular_mode = BaseMaterial3D.SPECULAR_DISABLED
	shell_mat.cull_mode = BaseMaterial3D.CULL_BACK
	shell_inst.material_override = shell_mat
	vp.add_child(shell_inst)

	# 2) 4 destructible floating spherical planetoids (radii 26m-42m, 172m-248m from Dragon Sun)
	var planet_mat := StandardMaterial3D.new()
	planet_mat.vertex_color_use_as_albedo = true
	planet_mat.roughness = 0.86
	planet_mat.cull_mode = BaseMaterial3D.CULL_BACK

	var planetoids := [
		{"center": Vector3(115.0, -135.0, 95.0), "radius": 36.0, "seed": 1.7},
		{"center": Vector3(-120.0, -90.0, 120.0), "radius": 32.0, "seed": 3.1},
		{"center": Vector3(-165.0, 28.0, 95.0), "radius": 40.0, "seed": 5.3},
		{"center": Vector3(125.0, 92.0, -105.0), "radius": 28.0, "seed": 7.9},
	]

	for p in planetoids:
		var p_center: Vector3 = p["center"]
		var p_radius: float = p["radius"]
		var p_seed: float = p["seed"]

		var p_inst := MeshInstance3D.new()
		p_inst.mesh = _generate_planetoid_mesh(p_radius, p_seed)
		p_inst.material_override = planet_mat
		p_inst.position = p_center
		vp.add_child(p_inst)

		# Subtle bioluminescent gravity-well halo ring around each floating planetoid
		var halo_inst := MeshInstance3D.new()
		var halo_sphere := SphereMesh.new()
		halo_sphere.radius = p_radius + 6.5
		halo_sphere.height = (p_radius + 6.5) * 2.0
		halo_sphere.radial_segments = 32
		halo_sphere.rings = 16
		var halo_mat := StandardMaterial3D.new()
		halo_mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
		halo_mat.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
		halo_mat.cull_mode = BaseMaterial3D.CULL_FRONT
		halo_mat.albedo_color = Color(0.24, 0.72, 1.0, 0.14)
		halo_inst.mesh = halo_sphere
		halo_inst.material_override = halo_mat
		halo_inst.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		halo_inst.position = p_center
		vp.add_child(halo_inst)

	# Camera standing on the curved Hollow Earth floor looking across the curved landscape toward Dragon Sun & floating planetoids
	var cam_dir := Vector3(0.0, -0.96, -0.28).normalized()
	var local_r := _eval_hollow_inner_radius(cam_dir)
	var cam_pos := cam_dir * (local_r - 18.0)
	var local_up := -cam_dir
	var raw_fwd := Vector3(0.08, 0.0, 1.0).normalized()
	var fwd_tangent := (raw_fwd - local_up * raw_fwd.dot(local_up)).normalized()
	var aim_dir := (fwd_tangent * 0.56 + local_up * 0.83).normalized()

	_camera = Camera3D.new()
	_camera.fov = 96.0
	_camera.near = 0.5
	_camera.far = 1600.0
	vp.add_child(_camera)
	_camera.position = cam_pos
	_camera.look_at(cam_pos + aim_dir * 300.0, local_up)

func _generate_hollow_sphere_mesh() -> ArrayMesh:
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)

	var segs := 72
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

				var d00 := (fn + fu * u0 + fv * v0).normalized()
				var d10 := (fn + fu * u1 + fv * v0).normalized()
				var d01 := (fn + fu * u0 + fv * v1).normalized()
				var d11 := (fn + fu * u1 + fv * v1).normalized()

				var p00 := d00 * _eval_hollow_inner_radius(d00)
				var p10 := d10 * _eval_hollow_inner_radius(d10)
				var p01 := d01 * _eval_hollow_inner_radius(d01)
				var p11 := d11 * _eval_hollow_inner_radius(d11)

				_emit_inward_tri(st, p00, p10, p11)
				_emit_inward_tri(st, p00, p11, p01)

	st.generate_normals()
	return st.commit()

func _generate_planetoid_mesh(base_radius: float, seed_off: float) -> ArrayMesh:
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)

	var segs := 36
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

				var d00 := (fn + fu * u0 + fv * v0).normalized()
				var d10 := (fn + fu * u1 + fv * v0).normalized()
				var d01 := (fn + fu * u0 + fv * v1).normalized()
				var d11 := (fn + fu * u1 + fv * v1).normalized()

				var p00 := d00 * _eval_planet_radius(d00, base_radius, seed_off)
				var p10 := d10 * _eval_planet_radius(d10, base_radius, seed_off)
				var p01 := d01 * _eval_planet_radius(d01, base_radius, seed_off)
				var p11 := d11 * _eval_planet_radius(d11, base_radius, seed_off)

				_emit_planet_tri(st, p00, p10, p11, base_radius, seed_off)
				_emit_planet_tri(st, p00, p11, p01, base_radius, seed_off)

	st.generate_normals()
	return st.commit()

func _eval_hollow_inner_radius(radial_dir: Vector3) -> float:
	var f := RELIEF_FREQUENCY
	var n := 0.0
	var ridge := 0.0
	var amp := 0.5
	var freq := 1.0
	for _oct in range(4):
		var s := _noise3d(radial_dir.x * f * freq, radial_dir.y * f * freq, radial_dir.z * f * freq)
		n += amp * s
		ridge += amp * (1.0 - absf(s))
		freq *= 2.05
		amp *= 0.5
	var combined := n * 0.55 + (ridge - 0.55) * 0.95
	return clampf(INNER_RADIUS + combined * RELIEF_AMPLITUDE, INNER_RADIUS - RELIEF_AMPLITUDE, INNER_RADIUS + RELIEF_AMPLITUDE)

func _eval_planet_radius(radial_dir: Vector3, base_r: float, seed_off: float) -> float:
	var f := 2.8
	var n := 0.0
	var amp := 0.55
	var freq := 1.0
	for _oct in range(3):
		n += amp * _noise3d(radial_dir.x * f * freq + seed_off, radial_dir.y * f * freq - seed_off, radial_dir.z * f * freq + seed_off * 0.5)
		freq *= 2.05
		amp *= 0.5
	return clampf(base_r + n * 2.4, base_r - 2.4, base_r + 2.4)

func _emit_inward_tri(st: SurfaceTool, a: Vector3, b: Vector3, c: Vector3) -> void:
	var centroid := (a + b + c) / 3.0
	var dir_to_sun := (-centroid).normalized()
	var normal_cw := (c - a).cross(b - a)
	if normal_cw.dot(dir_to_sun) < 0.0:
		var tmp := b
		b = c
		c = tmp
		normal_cw = (c - a).cross(b - a)

	var n := normal_cw.normalized()
	var sun_dot := clampf(n.dot(dir_to_sun), -1.0, 1.0)
	st.set_color(_eval_hollow_color(a, sun_dot)); st.add_vertex(a)
	st.set_color(_eval_hollow_color(b, sun_dot)); st.add_vertex(b)
	st.set_color(_eval_hollow_color(c, sun_dot)); st.add_vertex(c)

func _emit_planet_tri(st: SurfaceTool, a: Vector3, b: Vector3, c: Vector3, base_r: float, seed_off: float) -> void:
	var centroid := (a + b + c) / 3.0
	var dir_out := centroid.normalized()
	var normal_cw := (c - a).cross(b - a)
	if normal_cw.dot(dir_out) < 0.0:
		var tmp := b
		b = c
		c = tmp
	st.set_color(_eval_planet_color(a, base_r, seed_off)); st.add_vertex(a)
	st.set_color(_eval_planet_color(b, base_r, seed_off)); st.add_vertex(b)
	st.set_color(_eval_planet_color(c, base_r, seed_off)); st.add_vertex(c)

func _eval_hollow_color(pos: Vector3, sun_dot: float) -> Color:
	var base_col: Color
	if sun_dot >= GRASS_THRESHOLD:
		var t := clampf((sun_dot - GRASS_THRESHOLD) / (1.0 - GRASS_THRESHOLD), 0.0, 1.0)
		base_col = Color(0.22, 0.46, 0.20, 1.0).lerp(Color(0.36, 0.70, 0.27, 1.0), t)
	elif sun_dot > 0.0:
		var g := sun_dot / GRASS_THRESHOLD
		base_col = Color(0.34, 0.30, 0.28, 1.0).lerp(Color(0.58, 0.48, 0.36, 1.0), g)
	else:
		base_col = Color(0.14, 0.15, 0.18, 1.0)

	var strata := 0.90 + 0.10 * sin(pos.length() * 0.9)
	return Color(clampf(base_col.r * strata, 0.0, 1.0), clampf(base_col.g * strata, 0.0, 1.0), clampf(base_col.b * strata, 0.0, 1.0), 1.0)

func _eval_planet_color(pos: Vector3, base_r: float, seed_off: float) -> Color:
	var dir := pos.normalized()
	var abs_lat := absf(dir.y)
	var r := pos.length()
	var relief_norm := (r - base_r) / 2.4
	var moisture := 0.50 + 0.42 * _noise3d(dir.x * 3.5 + seed_off, dir.y * 3.5, dir.z * 3.5)
	var crag := _noise3d(pos.x * 0.16 + seed_off, pos.y * 0.16, pos.z * 0.16)

	var col: Color
	if abs_lat > 0.72 or (abs_lat > 0.56 and relief_norm > 0.32):
		col = Color(0.88, 0.93, 0.98, 1.0)
	elif crag > 0.58:
		col = Color(0.66, 0.63, 0.56, 1.0)
	elif abs_lat < 0.32 and moisture < 0.42:
		col = Color(0.80, 0.68, 0.44, 1.0)
	else:
		col = Color(0.24, 0.48, 0.22, 1.0).lerp(Color(0.36, 0.70, 0.28, 1.0), clampf(moisture, 0.25, 1.0))

	var strata := 0.92 + 0.08 * sin(r * 1.1)
	return Color(clampf(col.r * strata, 0.0, 1.0), clampf(col.g * strata, 0.0, 1.0), clampf(col.b * strata, 0.0, 1.0), 1.0)

func _noise3d(x: float, y: float, z: float) -> float:
	var p := float(TEST_SEED_HEX.hash() & 0xFFFF) * 0.0013
	var v1 := sin(x * 1.57 + p) * cos(y * 1.43 - p * 0.7) * sin(z * 1.63 + p * 0.4)
	var v2 := cos((x + y) * 1.11 - p * 1.2) * sin((y - z) * 1.27 + p * 0.8)
	var v3 := sin((z * 1.91 - x * 1.03) + p * 1.9) * 0.55
	return clampf((v1 + v2 + v3) * 0.58, -1.0, 1.0)
