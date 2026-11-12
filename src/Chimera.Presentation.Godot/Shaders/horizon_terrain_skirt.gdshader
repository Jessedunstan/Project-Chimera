shader_type spatial;
// Cull disabled: the skirt is a thin far-LOD heightfield; winding mistakes must never open see-through gaps.
render_mode blend_mix, depth_draw_opaque, cull_disabled, diffuse_burley, specular_disabled;

// Project Chimera - Horizon Terrain Skirt. Vertex colours carry biome-height tint.
// Godot scene fog blends it into the horizon haze automatically.

void fragment() {
    ALBEDO = COLOR.rgb;
    ROUGHNESS = 1.0;
    METALLIC = 0.0;
}
