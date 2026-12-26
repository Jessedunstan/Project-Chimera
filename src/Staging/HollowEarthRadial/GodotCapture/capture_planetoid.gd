extends Node

const CAPTURE_WIDTH := 1280
const CAPTURE_HEIGHT := 720
const TEST_SEED_HEX := "3249654f4f44954"

const PLANET_RADIUS := 50.0
const CORE_RADIUS := 8.5
const RELIEF_AMPLITUDE := 3.25
const RELIEF_FREQUENCY := 2.8
const SOIL_LAYER_THICKNESS := 3.0

# Tunnel & cutaway parameters for sprint7_planetoid_core_tunnel.png
const TUNNEL_AXIS := Vector3(0.0, 1.0, 0.0)
const TUNNEL_RADIUS := 7.0
const FRAMES_PER_STAGE := 4

var _viewport: SubViewport
var _camera: Camera3D
var _planet_root: Node3D
var _exterior_mesh_inst: MeshInstance3D
var _cutaway_mesh_inst: MeshInstance3D
var _tunnel_mesh_inst: MeshInstance3D
var _core_beacon: MeshInstance3D
var _core_light: OmniLight3D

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

	_build_planetoid_scene(_viewport)

	_captures = [
		{
			"name": "planetoid_poles",
			"path": screens_dir.path_join("sprint7_planetoid_poles.png"),
			"cutaway": false,
			"cam_pos": Vector3(92.0, 22.0, 78.0),
			"look_at": Vector3(0.0, -2.0, 0.0),
			"up": Vector3(0.16, 0.987, 0.0).normalized(),
		},
		{
			"name": "planetoid_core_tunnel",
			"path": screens_dir.path_join("sprint7_planetoid_core_tunnel.png"),
			"cutaway": true,
			"cam_pos": Vector3(72.0, 56.0, 44.0),
			"look_at": Vector3(0.0, 4.0, 0.0),
			"up": Vector3(0.0, 1.0, 0.0),
		}
	]

	_apply_stage(0)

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
		push_error("[PLANETOID_CAPTURE] SubViewport texture is null at stage %s." % stage["name"])
		get_tree().quit(2)
		return

	var img := tex.get_image()
	if img == null or img.is_empty():
		push_error("[PLANETOID_CAPTURE] SubViewport image is null or empty at stage %s." % stage["name"])
		get_tree().quit(3)
		return

	var dir_path := out_path.get_base_dir()
	var mk_err := DirAccess.make_dir_recursive_absolute(dir_path)
	if mk_err != OK:
		push_error("[PLANETOID_CAPTURE] Failed to create dir %s (err=%d)" % [dir_path, mk_err])
		get_tree().quit(4)
		return

	var save_err := img.save_png(out_path)
	if save_err != OK:
		push_error("[PLANETOID_CAPTURE] Failed to save PNG to %s (err=%d)" % [out_path, save_err])
		get_tree().quit(5)
		return

	print("[PLANETOID_CAPTURE] Saved %s (%dx%d) -> %s" % [stage["name"], img.get_width(), img.get_height(), out_path])

	_stage_index += 1
	_frames_in_stage = 0
	if _stage_index >= _captures.size():
		_done = true
		get_tree().quit(0)
		return

	_apply_stage(_stage_index)

func _apply_stage(idx: int) -> void:
	var stage: Dictionary = _captures[idx]
	var is_cutaway: bool = stage["cutaway"]

	_exterior_mesh_inst.visible = not is_cutaway
	_cutaway_mesh_inst.visible = is_cutaway
	_tunnel_mesh_inst.visible = is_cutaway
	_core_beacon.visible = is_cutaway
	_core_light.visible = is_cutaway

	_camera.position = stage["cam_pos"]
	_camera.look_at(stage["look_at"], stage["up"])

func _build_planetoid_scene(vp: SubViewport) -> void:
	var env := Environment.new()
	env.background_mode = Environment.BG_COLOR
	env.background_color = Color(0.012, 0.018, 0.042, 1.0)
	env.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
	env.ambient_light_color = Color(0.20, 0.26, 0.38, 1.0)
	env.ambient_light_energy = 0.24

	var world_env := WorldEnvironment.new()
	world_env.environment = env
	vp.add_child(world_env)

	# Primary starlight illuminating biomes and curved planet horizon
	var sun_dir := DirectionalLight3D.new()
	sun_dir.light_color = Color(1.0, 0.95, 0.86, 1.0)
	sun_dir.light_energy = 1.25
	sun_dir.shadow_enabled = true
	sun_dir.look_at_from_position(Vector3(140.0, 85.0, 95.0), Vector3.ZERO, Vector3.UP)
	vp.add_child(sun_dir)

	# Subtle rim light from opposite side so south pole & shadow curvature remain readable
	var rim_light := DirectionalLight3D.new()
	rim_light.light_color = Color(0.38, 0.60, 0.95, 1.0)
	rim_light.light_energy = 0.42
	rim_light.shadow_enabled = false
	rim_light.look_at_from_position(Vector3(-120.0, -90.0, -80.0), Vector3.ZERO, Vector3.UP)
	vp.add_child(rim_light)

	_planet_root = Node3D.new()
	vp.add_child(_planet_root)

	# Starfield backdrop markers in deep space
	var stars_inst := MeshInstance3D.new()
	stars_inst.mesh = _generate_starfield_mesh()
	var stars_mat := StandardMaterial3D.new()
	stars_mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	stars_mat.vertex_color_use_as_albedo = true
	stars_mat.cull_mode = BaseMaterial3D.CULL_BACK
	stars_inst.material_override = stars_mat
	stars_inst.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	_planet_root.add_child(stars_inst)

	# 1) Full intact spherical planetoid mesh (used for sprint7_planetoid_poles.png)
	_exterior_mesh_inst = MeshInstance3D.new()
	_exterior_mesh_inst.mesh = _generate_planetoid_surface_mesh(false)
	var surf_mat := StandardMaterial3D.new()
	surf_mat.vertex_color_use_as_albedo = true
	surf_mat.roughness = 0.86
	surf_mat.cull_mode = BaseMaterial3D.CULL_BACK
	_exterior_mesh_inst.material_override = surf_mat
	_planet_root.add_child(_exterior_mesh_inst)

	# 2) Cutaway planetoid surface (front-right octant sliced open to expose core tunnel)
	_cutaway_mesh_inst = MeshInstance3D.new()
	_cutaway_mesh_inst.mesh = _generate_planetoid_surface_mesh(true)
	_cutaway_mesh_inst.material_override = surf_mat
	_planet_root.add_child(_cutaway_mesh_inst)

	# 3) Stratified cutaway walls + dug tunnel shaft straight into the (0,0,0) core
	_tunnel_mesh_inst = MeshInstance3D.new()
	_tunnel_mesh_inst.mesh = _generate_cutaway_and_tunnel_walls_mesh()
	var wall_mat := StandardMaterial3D.new()
	wall_mat.vertex_color_use_as_albedo = true
	wall_mat.roughness = 0.90
	wall_mat.cull_mode = BaseMaterial3D.CULL_BACK
	_tunnel_mesh_inst.material_override = wall_mat
	_planet_root.add_child(_tunnel_mesh_inst)

	# Glowing crystal/mineral core marker at (0,0,0) inside the excavated core cavity
	_core_beacon = MeshInstance3D.new()
	var core_sphere := SphereMesh.new()
	core_sphere.radius = 2.8
	core_sphere.height = 5.6
	var core_mat := StandardMaterial3D.new()
	core_mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	core_mat.albedo_color = Color(0.28, 0.88, 1.0, 1.0)
	_core_beacon.mesh = core_sphere
	_core_beacon.material_override = core_mat
	_core_beacon.position = Vector3.ZERO
	_planet_root.add_child(_core_beacon)

	_core_light = OmniLight3D.new()
	_core_light.position = Vector3.ZERO
	_core_light.light_color = Color(0.32, 0.84, 1.0, 1.0)
	_core_light.light_energy = 5.5
	_core_light.omni_range = 65.0
	_core_light.omni_attenuation = 0.55
	_planet_root.add_child(_core_light)

	_camera = Camera3D.new()
	_camera.fov = 58.0
	_camera.near = 0.5
	_camera.far = 900.0
	vp.add_child(_camera)

func _is_in_cutaway(dir: Vector3) -> bool:
	# Cut out the +X/+Z/+Y-down-to-core viewing wedge (x > 0, z > 0, y > -CORE_RADIUS)
	return dir.x > 0.0 and dir.z > 0.0 and dir.y > -0.25

func _generate_planetoid_surface_mesh(use_cutaway: bool) -> ArrayMesh:
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)

	var segs := 64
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

				if use_cutaway:
					var c_dir := (d00 + d10 + d01 + d11).normalized()
					if _is_in_cutaway(c_dir):
						continue
					# Also carve circular shaft mouth at north pole (+Y)
					if c_dir.y > 0.0 and Vector2(c_dir.x, c_dir.z).length() * PLANET_RADIUS < TUNNEL_RADIUS:
						continue

				var p00 := _eval_planet_surface_point(d00)
				var p10 := _eval_planet_surface_point(d10)
				var p01 := _eval_planet_surface_point(d01)
				var p11 := _eval_planet_surface_point(d11)

				_emit_outward_tri(st, p00, p10, p11)
				_emit_outward_tri(st, p00, p11, p01)

	st.generate_normals()
	return st.commit()

func _generate_cutaway_and_tunnel_walls_mesh() -> ArrayMesh:
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)

	# 1. Cutaway vertical planar face along X = 0 (z >= 0, y from floor up to surface), facing +X
	_emit_cutaway_wedge_plane(st, Vector3(0.0, 0.0, 1.0), Vector3(1.0, 0.0, 0.0))
	# 2. Cutaway vertical planar face along Z = 0 (x >= 0, y from floor up to surface), facing +Z
	_emit_cutaway_wedge_plane(st, Vector3(1.0, 0.0, 0.0), Vector3(0.0, 0.0, 1.0))
	# 3. Cutaway horizontal floor shelf at y = -0.25 * R (x >= 0, z >= 0), facing +Y
	_emit_cutaway_floor_shelf(st)
	# 4. Cylindrical dug core tunnel shaft descending from +Y north pole straight into (0,0,0)
	_emit_core_tunnel_cylinder(st)

	st.generate_normals()
	return st.commit()

func _emit_cutaway_wedge_plane(st: SurfaceTool, horiz_axis: Vector3, face_normal: Vector3) -> void:
	var radial_segs := 32
	var theta_segs := 36
	var min_theta := -0.252 # matches dir.y > -0.25 (~ -14.5 deg)
	var max_theta := PI * 0.5

	for it in range(theta_segs):
		var th0 := lerpf(min_theta, max_theta, float(it) / float(theta_segs))
		var th1 := lerpf(min_theta, max_theta, float(it + 1) / float(theta_segs))

		var d0 := (horiz_axis * cos(th0) + Vector3.UP * sin(th0)).normalized()
		var d1 := (horiz_axis * cos(th1) + Vector3.UP * sin(th1)).normalized()

		var surf_r0 := _eval_local_surface_radius(d0)
		var surf_r1 := _eval_local_surface_radius(d1)

		for ir in range(radial_segs):
			var f0 := float(ir) / float(radial_segs)
			var f1 := float(ir + 1) / float(radial_segs)

			var r00 := lerpf(TUNNEL_RADIUS, surf_r0, f0)
			var r10 := lerpf(TUNNEL_RADIUS, surf_r1, f0)
			var r01 := lerpf(TUNNEL_RADIUS, surf_r0, f1)
			var r11 := lerpf(TUNNEL_RADIUS, surf_r1, f1)

			var p00 := d0 * r00
			var p10 := d1 * r10
			var p01 := d0 * r01
			var p11 := d1 * r11

			_emit_oriented_strata_tri(st, p00, p10, p11, face_normal, surf_r0, surf_r1, surf_r1)
			_emit_oriented_strata_tri(st, p00, p11, p01, face_normal, surf_r0, surf_r1, surf_r0)

func _emit_cutaway_floor_shelf(st: SurfaceTool) -> void:
	var radial_segs := 28
	var az_segs := 28
	var tilt := -0.252

	for ia in range(az_segs):
		var a0 := (PI * 0.5) * float(ia) / float(az_segs)
		var a1 := (PI * 0.5) * float(ia + 1) / float(az_segs)

		var d0 := Vector3(cos(a0) * cos(tilt), sin(tilt), sin(a0) * cos(tilt)).normalized()
		var d1 := Vector3(cos(a1) * cos(tilt), sin(tilt), sin(a1) * cos(tilt)).normalized()

		var sr0 := _eval_local_surface_radius(d0)
		var sr1 := _eval_local_surface_radius(d1)

		for ir in range(radial_segs):
			var f0 := float(ir) / float(radial_segs)
			var f1 := float(ir + 1) / float(radial_segs)

			var r00 := lerpf(TUNNEL_RADIUS, sr0, f0)
			var r10 := lerpf(TUNNEL_RADIUS, sr1, f0)
			var r01 := lerpf(TUNNEL_RADIUS, sr0, f1)
			var r11 := lerpf(TUNNEL_RADIUS, sr1, f1)

			var p00 := d0 * r00
			var p10 := d1 * r10
			var p01 := d0 * r01
			var p11 := d1 * r11

			_emit_oriented_strata_tri(st, p00, p10, p11, Vector3.UP, sr0, sr1, sr1)
			_emit_oriented_strata_tri(st, p00, p11, p01, Vector3.UP, sr0, sr1, sr0)

func _emit_core_tunnel_cylinder(st: SurfaceTool) -> void:
	# 270-degree dug vertical tunnel shaft from +Y surface down to -6m core floor (front 90-deg open to cutaway)
	var az_segs := 36
	var y_segs := 24
	var start_ang := PI * 0.5
	var end_ang := TAU

	for ia in range(az_segs):
		var a0 := lerpf(start_ang, end_ang, float(ia) / float(az_segs))
		var a1 := lerpf(start_ang, end_ang, float(ia + 1) / float(az_segs))

		var rx0 := cos(a0) * TUNNEL_RADIUS
		var rz0 := sin(a0) * TUNNEL_RADIUS
		var rx1 := cos(a1) * TUNNEL_RADIUS
		var rz1 := sin(a1) * TUNNEL_RADIUS

		var top_dir0 := Vector3(rx0, PLANET_RADIUS, rz0).normalized()
		var top_dir1 := Vector3(rx1, PLANET_RADIUS, rz1).normalized()
		var top_y0 := sqrt(maxf(1.0, pow(_eval_local_surface_radius(top_dir0), 2.0) - rx0 * rx0 - rz0 * rz0))
		var top_y1 := sqrt(maxf(1.0, pow(_eval_local_surface_radius(top_dir1), 2.0) - rx1 * rx1 - rz1 * rz1))

		for iy in range(y_segs):
			var fy0 := float(iy) / float(y_segs)
			var fy1 := float(iy + 1) / float(y_segs)

			var y00 := lerpf(-4.0, top_y0, fy0)
			var y10 := lerpf(-4.0, top_y1, fy0)
			var y01 := lerpf(-4.0, top_y0, fy1)
			var y11 := lerpf(-4.0, top_y1, fy1)

			var p00 := Vector3(rx0, y00, rz0)
			var p10 := Vector3(rx1, y10, rz1)
			var p01 := Vector3(rx0, y01, rz0)
			var p11 := Vector3(rx1, y11, rz1)

			var inward_n := Vector3(-cos((a0 + a1) * 0.5), 0.0, -sin((a0 + a1) * 0.5)).normalized()
			_emit_oriented_strata_tri(st, p00, p10, p11, inward_n, PLANET_RADIUS, PLANET_RADIUS, PLANET_RADIUS)
			_emit_oriented_strata_tri(st, p00, p11, p01, inward_n, PLANET_RADIUS, PLANET_RADIUS, PLANET_RADIUS)

	# Bottom circular core chamber floor at y = -4.0
	var floor_segs := 24
	var center_pt := Vector3(0.0, -4.0, 0.0)
	for ia in range(floor_segs):
		var a0 := TAU * float(ia) / float(floor_segs)
		var a1 := TAU * float(ia + 1) / float(floor_segs)
		var p1 := Vector3(cos(a0) * TUNNEL_RADIUS, -4.0, sin(a0) * TUNNEL_RADIUS)
		var p2 := Vector3(cos(a1) * TUNNEL_RADIUS, -4.0, sin(a1) * TUNNEL_RADIUS)
		_emit_oriented_strata_tri(st, center_pt, p1, p2, Vector3.UP, PLANET_RADIUS, PLANET_RADIUS, PLANET_RADIUS)

func _emit_oriented_strata_tri(st: SurfaceTool, a: Vector3, b: Vector3, c: Vector3, expected_dir: Vector3, sr_a: float, sr_b: float, sr_c: float) -> void:
	var normal_cw := (c - a).cross(b - a)
	if normal_cw.dot(expected_dir) < 0.0:
		var tmp := b
		b = c
		c = tmp
		var tmpsr := sr_b
		sr_b = sr_c
		sr_c = tmpsr

	st.set_color(_eval_strata_color(a, sr_a))
	st.add_vertex(a)
	st.set_color(_eval_strata_color(b, sr_b))
	st.add_vertex(b)
	st.set_color(_eval_strata_color(c, sr_c))
	st.add_vertex(c)

func _eval_strata_color(pos: Vector3, surface_r: float) -> Color:
	var r := pos.length()
	var depth := surface_r - r
	var vein := _noise3d(pos.x * 0.16, pos.y * 0.16, pos.z * 0.16)
	var cave_hint := _noise3d(pos.x * 0.09, pos.y * 0.09, pos.z * 0.09)

	var col: Color
	if r <= CORE_RADIUS:
		# Glowing RockBasalt / Crystal core zone
		col = Color(0.16, 0.22, 0.30, 1.0)
		if vein > 0.35:
			col = col.lerp(Color(0.24, 0.82, 1.0, 1.0), 0.75)
	elif depth < SOIL_LAYER_THICKNESS:
		col = _eval_surface_biome_color(pos)
	else:
		var mantle_t := clampf((depth - SOIL_LAYER_THICKNESS) / maxf(1.0, surface_r - CORE_RADIUS - SOIL_LAYER_THICKNESS), 0.0, 1.0)
		if mantle_t < 0.34:
			col = Color(0.70, 0.65, 0.54, 1.0) # RockLimestone
		elif mantle_t < 0.72:
			col = Color(0.48, 0.46, 0.50, 1.0) # RockGranite
		else:
			col = Color(0.24, 0.25, 0.29, 1.0) # RockBasalt

		if vein > 0.58:
			col = col.lerp(Color(0.32, 0.85, 1.0, 1.0), 0.72)
		elif vein < -0.58:
			col = col.lerp(Color(0.62, 0.25, 0.18, 1.0), 0.72)

		if absf(cave_hint) < 0.12 and depth > 4.0 and r > CORE_RADIUS + 2.0:
			col = col.darkened(0.48)

	var strata := 0.90 + 0.10 * sin(r * 0.85)
	return Color(clampf(col.r * strata, 0.0, 1.0), clampf(col.g * strata, 0.0, 1.0), clampf(col.b * strata, 0.0, 1.0), 1.0)

func _emit_outward_tri(st: SurfaceTool, a: Vector3, b: Vector3, c: Vector3) -> void:
	var centroid := (a + b + c) / 3.0
	var dir_out := centroid.normalized()
	var normal_cw := (c - a).cross(b - a)
	if normal_cw.dot(dir_out) < 0.0:
		var tmp := b
		b = c
		c = tmp

	st.set_color(_eval_surface_biome_color(a))
	st.add_vertex(a)
	st.set_color(_eval_surface_biome_color(b))
	st.add_vertex(b)
	st.set_color(_eval_surface_biome_color(c))
	st.add_vertex(c)

func _eval_surface_biome_color(pos: Vector3) -> Color:
	var dir := pos.normalized()
	var abs_lat := absf(dir.y)
	var r := pos.length()
	var relief_norm := (r - PLANET_RADIUS) / maxf(0.1, RELIEF_AMPLITUDE)
	var moisture := 0.50 + 0.42 * _noise3d(dir.x * 3.5, dir.y * 3.5, dir.z * 3.5)
	var crag := _noise3d(pos.x * 0.16, pos.y * 0.16, pos.z * 0.16)

	var col: Color
	if abs_lat > 0.72 or (abs_lat > 0.56 and relief_norm > 0.32):
		# Polar snow & glacial ice cap
		col = Color(0.88, 0.93, 0.98, 1.0).lerp(Color(0.68, 0.82, 0.94, 1.0), clampf((0.85 - abs_lat) * 2.0, 0.0, 0.45))
	elif crag > 0.58:
		# Limestone ridge
		col = Color(0.66, 0.63, 0.56, 1.0)
	elif abs_lat < 0.32 and moisture < 0.42:
		# Equatorial arid sand dunes
		col = Color(0.80, 0.68, 0.44, 1.0)
	else:
		# Temperate grass/humus/loam biome
		var lush := clampf(moisture, 0.25, 1.0)
		col = Color(0.24, 0.48, 0.22, 1.0).lerp(Color(0.36, 0.70, 0.28, 1.0), lush)

	var shading := 0.92 + 0.08 * sin(r * 1.1)
	return Color(clampf(col.r * shading, 0.0, 1.0), clampf(col.g * shading, 0.0, 1.0), clampf(col.b * shading, 0.0, 1.0), 1.0)

func _eval_planet_surface_point(radial_dir: Vector3) -> Vector3:
	return radial_dir * _eval_local_surface_radius(radial_dir)

func _eval_local_surface_radius(radial_dir: Vector3) -> float:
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
	return clampf(PLANET_RADIUS + combined * RELIEF_AMPLITUDE, PLANET_RADIUS - RELIEF_AMPLITUDE, PLANET_RADIUS + RELIEF_AMPLITUDE)

func _noise3d(x: float, y: float, z: float) -> float:
	var p := float(TEST_SEED_HEX.hash() & 0xFFFF) * 0.0013
	var v1 := sin(x * 1.57 + p) * cos(y * 1.43 - p * 0.7) * sin(z * 1.63 + p * 0.4)
	var v2 := cos((x + y) * 1.11 - p * 1.2) * sin((y - z) * 1.27 + p * 0.8)
	var v3 := sin((z * 1.91 - x * 1.03) + p * 1.9) * 0.55
	return clampf((v1 + v2 + v3) * 0.58, -1.0, 1.0)

func _generate_starfield_mesh() -> ArrayMesh:
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)
	for i in range(180):
		var theta := fmod(float(i) * 2.39996323, TAU)
		var y := 1.0 - 2.0 * (float(i) + 0.5) / 180.0
		var r_xy := sqrt(maxf(0.0, 1.0 - y * y))
		var dir := Vector3(cos(theta) * r_xy, y, sin(theta) * r_xy)
		var pos := dir * 380.0
		var sz := 1.45 if (i % 5 == 0) else 0.85
		var t_u := dir.cross(Vector3.UP if absf(dir.y) < 0.9 else Vector3.RIGHT).normalized() * sz
		var t_v := dir.cross(t_u).normalized() * sz
		var c := Color(0.85, 0.90, 1.0, 1.0) if (i % 3 != 0) else Color(1.0, 0.88, 0.72, 1.0)
		var p0 := pos - t_u - t_v
		var p1 := pos + t_u - t_v
		var p2 := pos + t_u + t_v
		var p3 := pos - t_u + t_v
		# Face inward toward origin
		st.set_color(c); st.add_vertex(p0)
		st.set_color(c); st.add_vertex(p2)
		st.set_color(c); st.add_vertex(p1)
		st.set_color(c); st.add_vertex(p0)
		st.set_color(c); st.add_vertex(p3)
		st.set_color(c); st.add_vertex(p2)
	return st.commit()
