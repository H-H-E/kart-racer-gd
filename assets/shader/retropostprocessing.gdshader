shader_type spatial;
render_mode unshaded, fog_disabled, depth_draw_never, cull_disabled;

uniform int pixel_size : hint_range(1, 16) = 2;
uniform int grid_scale = 1;
uniform int treatment = 0;
uniform float color_steps : hint_range(4.0, 48.0) = 28.0;
uniform float dither_strength : hint_range(0.0, 1.0) = 0.18;
uniform float contrast : hint_range(0.75, 1.5) = 1.03;
uniform float saturation : hint_range(0.0, 2.0) = 1.08;
uniform vec3 shadow_tint : source_color = vec3(0.22, 0.14, 0.42);
uniform float shadow_tint_strength : hint_range(0.0, 0.6) = 0.10;
uniform sampler2D screen_texture : hint_screen_texture, repeat_disable, filter_nearest;

float bayer4(vec2 position) {
    ivec2 p = ivec2(floor(position));
    int xy = p.x ^ p.y;
    int value = (xy & 1) * 8 + (p.y & 1) * 4 + (xy & 2) + ((p.y & 2) >> 1);
    return float(value) / 16.0;
}

void vertex() {
    POSITION = vec4(VERTEX.xy, 1.0, 1.0);
}

void fragment() {
    float size = max(1.0, float(pixel_size) / float(grid_scale));
    vec2 block = floor(FRAGCOORD.xy / size);
    vec2 sample_coord = block * size + floor(size * 0.5) + 0.5;

    vec2 coord = sample_coord / VIEWPORT_SIZE;
    vec3 color = texture(screen_texture, coord).rgb;
    float luma = dot(color, vec3(0.2126, 0.7152, 0.0722));

    if (treatment == 1) {
        // A short halation around saturated lights, sampled at world resolution.
        // The sharp centre sample carries the road markings and distant windows.
        vec2 d = 1.35 / VIEWPORT_SIZE;
        vec3 glow = max(texture(screen_texture, coord + d).rgb - 0.53, vec3(0.0));
        glow += max(texture(screen_texture, coord - d).rgb - 0.53, vec3(0.0));
        glow += max(texture(screen_texture, coord + vec2(d.x, -d.y)).rgb - 0.53, vec3(0.0));
        glow += max(texture(screen_texture, coord + vec2(-d.x, d.y)).rgb - 0.53, vec3(0.0));
        color = mix(vec3(luma), color, 1.09) + glow * 0.19;
        color += vec3(0.018, 0.024, 0.058) * (1.0 - smoothstep(0.03, 0.45, luma));
        color *= vec3(1.04, 1.015, 1.02);
    } else if (treatment == 2) {
        color = mix(vec3(luma), color, 1.18);
        color = color * vec3(1.08, 1.01, 0.91) + vec3(0.065, 0.035, 0.12);
        color = floor(clamp(color, vec3(0.0), vec3(1.0)) * 18.0 + 0.18 + 0.62 * bayer4(block)) / 18.0;
    } else {
        color = mix(vec3(luma), color, saturation);
        color = (color - vec3(0.5)) * contrast + vec3(0.5);

        float shadow_amount = 1.0 - smoothstep(0.08, 0.58, luma);
        vec3 tinted_shadow = color * mix(vec3(1.0), shadow_tint * 2.25, shadow_tint_strength);
        color = mix(color, tinted_shadow, shadow_amount);

        float steps = max(4.0, color_steps);
        float dither = (bayer4(block) - 0.5) * dither_strength;
        color = floor(clamp(color, vec3(0.0), vec3(1.0)) * steps + dither) / steps;
    }

    ALBEDO = clamp(color, vec3(0.0), vec3(1.0));
    ALPHA = 1.0;
}
