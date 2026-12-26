extends Node

const CAPTURE_WIDTH := 1280
const CAPTURE_HEIGHT := 720
const TEST_SEED_HEX := "3249654f4f44954"

# Matches HollowSphereConfig.CreateFullScale()
const INNER_RADIUS := 420.0
const OUTER_RADIUS := 500.0
const MANA_SEA_OUTER_RADIUS := 540.0
const RELIEF_AMPLITUDE := 18.0
const RELIEF_FREQUENCY := 4.5
const SOIL_LAYER_THICKNESS := 6.0
const BEDROCK_LAYER_THICKNESS := 8.0
const GRASS_THRESHOLD := 0.55

# Crust breach / cutaway aperture revealing the 80m stratified crust and outer Blue Sea of Mana Lake
const BREACH_DIR := Vector3(0.20, -0.78, -0.59)
const BREACH_HALF_ANGLE_RAD := 0.295
const EYE_HEIGHT := 28.0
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

	# Place camera ~68 degrees from BREACH_DIR so BOTH Dragon Sun (0,0,0) and the 80m crust breach frame cleanly together
	var cam_dir := Vector3(-0.34, -0.76, 0.55).normalized()
	var local_up := -cam_dir

	_captures = [
		{
			"name": "fullscale_manasea",
			"path": screens_dir.path_join("sprint6_fullscale_manasea.png"),
			"cam_dir": cam_dir,
			"local_up": local_up,
		}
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
	var cam_dir: Vector3 = (stage["cam_dir"] as Vector3).normalized()
	var local_up: Vector3 = (stage["local_up"] as Vector3).normalized()

	var local_r := _eval_local_inner_radius(cam_dir)
	var cam_pos := cam_dir * (local_r - EYE_HEIGHT)

	var breach_norm := BREACH_DIR.normalized()
	var breach_center := breach_norm * ((INNER_RADIUS + OUTER_RADIUS) * 0.50)
	var dir_to_breach := (breach_center - cam_pos).normalized()
	var dir_to_sun := (-cam_pos).normalized()

	# Frame the foreground curved interior shell, 80m stratified crust breach + glowing Mana Sea, and central Dragon Sun
	var aim_dir := (dir_to_breach * 0.54 + dir_to_sun * 0.46).normalized()
	var look_target := cam_pos + aim_dir * 300.0

	_camera.position = cam_pos
	_camera.look_at(look_target, local_up)

func _build_hollow_sphere_scene(vp: SubViewport) -> void:
	var env := Environment.new()
	env.background_mode = Environment.BG_COLOR
	env.background_color = Color(0.02, 0.04, 0.09, 1.0)
	env.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
	env.ambient_light_color = Color(0.16, 0.22, 0.34, 1.0)
	env.ambient_light_energy = 0.35
	env.fog_enabled = true
	env.fog_mode = Environment.FOG_MODE_EXPONENTIAL
	env.fog_light_color = Color(0.18, 0.28, 0.45, 1.0)
	env.fog_light_energy = 0.55
	env.fog_density = 0.00095

	var world_env := WorldEnvironment.new()
	world_env.environment = env
	vp.add_child(world_env)

	# Central Dragon Sun at sphere center (0, 0, 0) illuminating 840m interior cavity
	_sun_light = OmniLight3D.new()
	_sun_light.position = Vector3.ZERO
	_sun_light.light_color = Color(1.0, 0.90, 0.68, 1.0)
	_sun_light.light_energy = 4.6
	_sun_light.omni_range = 1400.0
	_sun_light.omni_attenuation = 0.22
	_sun_light.shadow_enabled = false
	vp.add_child(_sun_light)

	var sun_mesh_inst := MeshInstance3D.new()
	var sun_sphere := SphereMesh.new()
	sun_sphere.radius = 18.0
	sun_sphere.height = 36.0
	sun_sphere.radial_segments = 40
	sun_sphere.rings = 20
	var sun_mat := StandardMaterial3D.new()
	sun_mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	sun_mat.disable_fog = true
	sun_mat.albedo_color = Color(1.0, 0.95, 0.74, 1.0)
	sun_mesh_inst.mesh = sun_sphere
	sun_mesh_inst.material_override = sun_mat
	sun_mesh_inst.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	sun_mesh_inst.position = Vector3.ZERO
	vp.add_child(sun_mesh_inst)

	var corona_inst := MeshInstance3D.new()
	var corona_sphere := SphereMesh.new()
	corona_sphere.radius = 30.0
	corona_sphere.height = 60.0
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

	# 1) Full-scale smooth hollow sphere interior shell (420m radius) with crust breach cutout
	var breach_norm := BREACH_DIR.normalized()
	var sphere_inst := MeshInstance3D.new()
	sphere_inst.mesh = _generate_carved_hollow_sphere_mesh(breach_norm)
	var sphere_mat := StandardMaterial3D.new()
	sphere_mat.vertex_color_use_as_albedo = true
	sphere_mat.roughness = 0.92
	sphere_mat.specular_mode = BaseMaterial3D.SPECULAR_DISABLED
	sphere_mat.cull_mode = BaseMaterial3D.CULL_BACK
	sphere_inst.material_override = sphere_mat
	vp.add_child(sphere_inst)

	# 2) 80m deep stratified crust wall lining the breach (420m -> 500m RockSlade barrier)
	var crust_inst := MeshInstance3D.new()
	crust_inst.mesh = _generate_breach_crust_wall_mesh(breach_norm)
	var crust_mat := StandardMaterial3D.new()
	crust_mat.vertex_color_use_as_albedo = true
	crust_mat.roughness = 0.88
	crust_mat.cull_mode = BaseMaterial3D.CULL_BACK
	crust_inst.material_override = crust_mat
	vp.add_child(crust_inst)

	# 3) Outer bioluminescent Blue Sea of Mana Lake (500m..540m, bioluminescence=220) visible through breach
	var mana_inst := MeshInstance3D.new()
	mana_inst.mesh = _generate_outer_mana_sea_mesh(breach_norm)
	var mana_mat := StandardMaterial3D.new()
	mana_mat.vertex_color_use_as_albedo = true
	mana_mat.roughness = 0.16
	mana_mat.metallic = 0.10
	mana_mat.emission_enabled = true
	mana_mat.emission = Color(0.10, 0.60, 1.0, 1.0)
	mana_mat.emission_energy_multiplier = 1.9
	mana_mat.cull_mode = BaseMaterial3D.CULL_BACK
	mana_inst.material_override = mana_mat
	vp.add_child(mana_inst)

	# Blue Sea of Mana bounce light illuminating the breach RockSlade & Basalt strata
	var mana_light := OmniLight3D.new()
	mana_light.position = breach_norm * 508.0
	mana_light.light_color = Color(0.16, 0.68, 1.0, 1.0)
	mana_light.light_energy = 6.5
	mana_light.omni_range = 260.0
	mana_light.omni_attenuation = 0.35
	vp.add_child(mana_light)

	_camera = Camera3D.new()
	_camera.fov = 96.0
	_camera.near = 0.5
	_camera.far = 1600.0
	vp.add_child(_camera)

func _breach_rim_angle(azimuth_dir: Vector3) -> float:
	var n := _noise3d(azimuth_dir.x * 5.0, azimuth_dir.y * 5.0, azimuth_dir.z * 5.0)
	return BREACH_HALF_ANGLE_RAD + n * 0.022

func _is_inside_breach(dir: Vector3, breach_norm: Vector3) -> bool:
	var cos_ang := clampf(dir.dot(breach_norm), -1.0, 1.0)
	if cos_ang < 0.85:
		return false
	var ang := acos(cos_ang)
	var tangent := (dir - breach_norm * cos_ang)
	var az := tangent.normalized() if tangent.length_squared() > 1e-8 else Vector3.RIGHT
	return ang < _breach_rim_angle(az)

func _clamp_dir_to_breach_rim(dir: Vector3, breach_norm: Vector3) -> Vector3:
	var cos_ang := clampf(dir.dot(breach_norm), -1.0, 1.0)
	if cos_ang < 0.85:
		return dir
	var ang := acos(cos_ang)
	var tangent := dir - breach_norm * cos_ang
	var az := tangent.normalized() if tangent.length_squared() > 1e-8 else Vector3.RIGHT
	var rim_ang := _breach_rim_angle(az)
	if ang < rim_ang:
		return (breach_norm * cos(rim_ang) + az * sin(rim_ang)).normalized()
	return dir

func _generate_carved_hollow_sphere_mesh(breach_norm: Vector3) -> ArrayMesh:
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)

	var segs := 84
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

				if (_is_inside_breach(d00, breach_norm) and
					_is_inside_breach(d10, breach_norm) and
					_is_inside_breach(d01, breach_norm) and
					_is_inside_breach(d11, breach_norm)):
					continue

				var p00 := _eval_sphere_surface_point(_clamp_dir_to_breach_rim(d00, breach_norm))
				var p10 := _eval_sphere_surface_point(_clamp_dir_to_breach_rim(d10, breach_norm))
				var p01 := _eval_sphere_surface_point(_clamp_dir_to_breach_rim(d01, breach_norm))
				var p11 := _eval_sphere_surface_point(_clamp_dir_to_breach_rim(d11, breach_norm))

				_emit_inward_tri(st, p00, p10, p11)
				_emit_inward_tri(st, p00, p11, p01)

	st.generate_normals()
	return st.commit()

func _generate_breach_crust_wall_mesh(breach_norm: Vector3) -> ArrayMesh:
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)

	# Build orthonormal basis around breach_norm
	var seed_axis := Vector3(1, 0, 0) if absf(breach_norm.x) < 0.8 else Vector3(0, 1, 0)
	var b_u := breach_norm.cross(seed_axis).normalized()
	var b_v := breach_norm.cross(b_u).normalized()

	var az_segs := 96
	var depth_segs := 16

	for ia in range(az_segs):
		var a0 := TAU * float(ia) / float(az_segs)
		var a1 := TAU * float(ia + 1) / float(az_segs)

		var t0 := b_u * cos(a0) + b_v * sin(a0)
		var t1 := b_u * cos(a1) + b_v * sin(a1)

		var ang0 := _breach_rim_angle(t0)
		var ang1 := _breach_rim_angle(t1)

		# Extend slightly inward/outward to overlap cube-sphere quad rim cleanly with zero seams
		var dir0 := (breach_norm * cos(ang0) + t0 * sin(ang0)).normalized()
		var dir1 := (breach_norm * cos(ang1) + t1 * sin(ang1)).normalized()

		var inner_r0 := _eval_local_inner_radius(dir0)
		var inner_r1 := _eval_local_inner_radius(dir1)
		var outer_r := OUTER_RADIUS

		for id in range(depth_segs):
			var f0 := float(id) / float(depth_segs)
			var f1 := float(id + 1) / float(depth_segs)

			var r00 := lerpf(inner_r0, outer_r, f0)
			var r10 := lerpf(inner_r1, outer_r, f0)
			var r01 := lerpf(inner_r0, outer_r, f1)
			var r11 := lerpf(inner_r1, outer_r, f1)

			var p00 := dir0 * r00
			var p10 := dir1 * r10
			var p01 := dir0 * r01
			var p11 := dir1 * r11

			# Outward-from-crust = pointing inward toward breach axis
			var axis_pt := breach_norm * ((r00 + r01) * 0.5)
			_emit_crust_tri(st, p00, p10, p11, axis_pt, f0, f0, f1)
			_emit_crust_tri(st, p00, p11, p01, axis_pt, f0, f1, f1)

	st.generate_normals()
	return st.commit()

func _generate_outer_mana_sea_mesh(breach_norm: Vector3) -> ArrayMesh:
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)

	var seed_axis := Vector3(1, 0, 0) if absf(breach_norm.x) < 0.8 else Vector3(0, 1, 0)
	var b_u := breach_norm.cross(seed_axis).normalized()
	var b_v := breach_norm.cross(b_u).normalized()

	var ring_segs := 28
	var az_segs := 64
	var max_cone_ang := BREACH_HALF_ANGLE_RAD + 0.14

	# Build glowing outer Mana Sea dome at r = OUTER_RADIUS + 4.0 (504m) and outer depth layer (535m)
	for layer in range(2):
		var base_r := (OUTER_RADIUS + 4.5) if layer == 0 else (MANA_SEA_OUTER_RADIUS - 3.0)
		var wave_amp := 1.8 if layer == 0 else 0.8
		var brightness := 1.0 if layer == 0 else 0.65

		for ir in range(ring_segs):
			var th0 := max_cone_ang * float(ir) / float(ring_segs)
			var th1 := max_cone_ang * float(ir + 1) / float(ring_segs)

			for ia in range(az_segs):
				var a0 := TAU * float(ia) / float(az_segs)
				var a1 := TAU * float(ia + 1) / float(az_segs)

				var d00 := _cone_dir(breach_norm, b_u, b_v, th0, a0)
				var d10 := _cone_dir(breach_norm, b_u, b_v, th1, a0)
				var d01 := _cone_dir(breach_norm, b_u, b_v, th0, a1)
				var d11 := _cone_dir(breach_norm, b_u, b_v, th1, a1)

				var p00 := _mana_sea_point(d00, base_r, wave_amp)
				var p10 := _mana_sea_point(d10, base_r, wave_amp)
				var p01 := _mana_sea_point(d01, base_r, wave_amp)
				var p11 := _mana_sea_point(d11, base_r, wave_amp)

				_emit_mana_tri(st, p00, p10, p11, brightness)
				_emit_mana_tri(st, p00, p11, p01, brightness)

	st.generate_normals()
	return st.commit()

func _cone_dir(bn: Vector3, bu: Vector3, bv: Vector3, theta: float, az: float) -> Vector3:
	var tang := bu * cos(az) + bv * sin(az)
	return (bn * cos(theta) + tang * sin(theta)).normalized()

func _mana_sea_point(dir: Vector3, base_r: float, wave_amp: float) -> Vector3:
	var swell := _noise3d(dir.x * 16.0, dir.y * 16.0, dir.z * 16.0)
	return dir * (base_r + swell * wave_amp)

func _emit_mana_tri(st: SurfaceTool, a: Vector3, b: Vector3, c: Vector3, brightness: float) -> void:
	var centroid := (a + b + c) / 3.0
	var dir_to_sun := (-centroid).normalized()
	var normal_cw := (c - a).cross(b - a)
	if normal_cw.dot(dir_to_sun) < 0.0:
		var tmp := b
		b = c
		c = tmp

	for p in [a, b, c]:
		var ripple := 0.78 + 0.22 * _noise3d(p.x * 0.14, p.y * 0.14, p.z * 0.14)
		var col := Color(
			clampf(0.08 * ripple * brightness, 0.0, 1.0),
			clampf(0.54 * ripple * brightness, 0.0, 1.0),
			clampf(0.98 * ripple * brightness, 0.0, 1.0),
			1.0)
		st.set_color(col)
		st.add_vertex(p)

func _emit_crust_tri(st: SurfaceTool, a: Vector3, b: Vector3, c: Vector3, axis_pt: Vector3, fa: float, fb: float, fc: float) -> void:
	var centroid := (a + b + c) / 3.0
	var dir_to_axis := (axis_pt - centroid).normalized()
	var normal_cw := (c - a).cross(b - a)
	if normal_cw.dot(dir_to_axis) < 0.0:
		var tmp := b
		b = c
		c = tmp
		var tmpf := fb
		fb = fc
		fc = tmpf

	st.set_color(_eval_crust_color(a, fa))
	st.add_vertex(a)
	st.set_color(_eval_crust_color(b, fb))
	st.add_vertex(b)
	st.set_color(_eval_crust_color(c, fc))
	st.add_vertex(c)

func _eval_crust_color(pos: Vector3, depth_progress: float) -> Color:
	var vein := _noise3d(pos.x * 0.08, pos.y * 0.08, pos.z * 0.08)
	var col: Color
	if depth_progress < 0.08:
		col = Color(0.36, 0.28, 0.19, 1.0) # SoilHumus / SoilLoam
	elif depth_progress < 0.35:
		col = Color(0.68, 0.63, 0.52, 1.0) # RockLimestone
	elif depth_progress < 0.72:
		col = Color(0.46, 0.45, 0.48, 1.0) # RockGranite
	elif depth_progress < 0.90:
		col = Color(0.22, 0.24, 0.28, 1.0) # RockBasalt
	else:
		col = Color(0.11, 0.13, 0.17, 1.0) # RockSlade outer bedrock barrier

	# Occasional glowing crystal / hematite vein accents along the 80m breach wall
	if depth_progress > 0.15 and depth_progress < 0.88 and vein > 0.62:
		col = col.lerp(Color(0.24, 0.82, 1.0, 1.0), 0.75)

	var strata_band := 0.88 + 0.12 * sin(pos.length() * 0.85)
	return Color(
		clampf(col.r * strata_band, 0.0, 1.0),
		clampf(col.g * strata_band, 0.0, 1.0),
		clampf(col.b * strata_band, 0.0, 1.0),
		1.0)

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
	return clampf(local_r, INNER_RADIUS - RELIEF_AMPLITUDE, INNER_RADIUS + RELIEF_AMPLITUDE)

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
		base_col = Color(0.22, 0.46, 0.20, 1.0).lerp(Color(0.36, 0.70, 0.27, 1.0), t)
	elif sun_dot > 0.0:
		var g := sun_dot / GRASS_THRESHOLD
		base_col = Color(0.34, 0.30, 0.28, 1.0).lerp(Color(0.58, 0.48, 0.36, 1.0), g)
	else:
		base_col = Color(0.14, 0.15, 0.18, 1.0)

	# Subtle geological strata band modulation by radial depth
	var strata := 0.90 + 0.10 * sin(radius * 0.9)
	return Color(
		clampf(base_col.r * strata, 0.0, 1.0),
		clampf(base_col.g * strata, 0.0, 1.0),
		clampf(base_col.b * strata, 0.0, 1.0),
		1.0
	)
