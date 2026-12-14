shader_type spatial;
render_mode world_vertex_coords;

uniform float half_width = 8.0;
varying vec2 road;

void vertex() {
	road = VERTEX.xz;
}

void fragment() {
	// A narrow highlight aligned with the sky disc, broken up into streaks
	// on the wet asphalt. There is no reflection camera or screen readback.
	vec2 ray = road - CAMERA_POSITION_WORLD.xz;
	float along = max(1.0, ray.y);
	float offset = (ray.x + 0.13 * ray.y) / along;
	float sun = 1.0 / (1.0 + 110.0 * offset * offset);
	float ripple = 0.78 + 0.22 * sin(road.y * 8.0 + sin(road.x * 4.0));
	float distance_fade = smoothstep(4.0, 24.0, along);
	vec3 sun_hue = mix(vec3(0.42, 0.05, 0.16), vec3(0.68, 0.34, 0.06), sun);
	vec3 sunset = sun_hue * sun * distance_fade * mix(ripple, 1.0, smoothstep(12.0, 32.0, along));
	float edge = max(0.0, half_width - abs(road.x));
	vec3 neon = mix(vec3(0.03, 0.78, 0.88), vec3(0.98, 0.06, 0.44), step(0.0, road.x));
	float line = 1.0 - smoothstep(0.045, 0.045 + max(0.01, fwidth(road.x)), abs(edge - 0.19));
	float sheen = (0.14 + 0.07 * ripple) / (1.0 + edge * edge * 0.75);
	EMISSION = sunset + neon * (line + sheen);
	ALBEDO = vec3(0.045, 0.055, 0.115);
	ROUGHNESS = 0.59;
	METALLIC = 0.08;
}
