shader_type canvas_item;

// Project Chimera - Dwarven Scotopic Night Sight & Speleological Dark Vision Shader
// Mimics authentic rod-photoreceptor scotopic vision (Purkinje shift towards cool blue-grey)
// and retroreflective specular glints on wet stone, ores, and troglodyte tapetum lucidum eyes.
// Fades unlit distant caverns into atmospheric pitch blackness (Beer-Lambert extinction).

uniform sampler2D screen_texture : hint_screen_texture, repeat_disable, filter_nearest;

uniform bool night_vision_enabled = true;
uniform float night_vision_intensity : hint_range(0.0, 1.0) = 0.85;
uniform float scotopic_blue_tint : hint_range(0.0, 1.0) = 0.45;
uniform float retroreflective_glint_boost : hint_range(0.0, 5.0) = 2.2;

void fragment() {
    vec4 scene_color = texture(screen_texture, SCREEN_UV);
    if (!night_vision_enabled) {
        COLOR = scene_color;
    } else {
        // 1. Calculate Scene Luminance (perceived brightness)
        float lum = dot(scene_color.rgb, vec3(0.299, 0.587, 0.114));

        // 2. Scotopic Vision Desaturation & Purkinje Cool Blue Shift
        // In deep darkness (low lum), cone photoreceptors fail; rods take over (monochromatic cool blue-grey)
        vec3 rod_tint = vec3(lum * 0.72, lum * 0.88, lum * 1.18); // Cool washed-out blue
        vec3 scotopic_color = mix(scene_color.rgb, rod_tint, night_vision_intensity);

        // 3. Retroreflective Glint / Burnout (Oblivion Night-Eye Specular Accentuation)
        // Moisture slicks, raw gem facets, and high-frequency glints shine brightly
        float glint = smoothstep(0.68, 0.98, lum);
        vec3 glint_color = vec3(glint * retroreflective_glint_boost);
        scotopic_color += glint_color * vec3(0.8, 0.95, 1.0);

        // 4. Subtle Vignette
        vec2 uv = SCREEN_UV - vec2(0.5);
        float vignette = 1.0 - dot(uv, uv) * 0.70;
        scotopic_color *= clamp(vignette, 0.0, 1.0);

        COLOR = vec4(scotopic_color, scene_color.a);
    }
}
