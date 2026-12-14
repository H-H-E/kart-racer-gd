shader_type sky;

void sky() {
	// A fixed horizon landmark in the direction of the expressway.
	vec3 sun = normalize(vec3(-0.13, 0.17, 1.0));
	float d = distance(EYEDIR, sun);
	float elevation = max(0.0, EYEDIR.y);
	vec3 band = mix(vec3(0.92, 0.24, 0.19), vec3(0.76, 0.10, 0.32), smoothstep(0.0, 0.16, elevation));
	vec3 night = mix(band, vec3(0.014, 0.036, 0.185), smoothstep(0.10, 0.46, elevation));
	float haze = exp(-5.2 * d);
	night += vec3(0.58, 0.14, 0.055) * haze;
	float streak = sin(EYEDIR.x * 13.0 + EYEDIR.y * 42.0) * sin(EYEDIR.x * 7.0 - EYEDIR.y * 28.0);
	float clouds = smoothstep(0.18, 0.72, streak) * smoothstep(0.03, 0.14, elevation) * (1.0 - smoothstep(0.24, 0.46, elevation));
	night = mix(night, vec3(0.96, 0.24, 0.31) + vec3(0.22, 0.12, 0.0) * haze, clouds * 0.48);
	float y = (EYEDIR.y - sun.y) / 0.123;
	float stripe = smoothstep(0.0, 0.07, fract(y * 8.0) - max(0.0, 0.12 - y * 0.34));
	float disc = (1.0 - smoothstep(0.120, 0.124, d)) * mix(stripe, 1.0, smoothstep(0.1, 0.4, y));
	vec3 sunset = mix(vec3(1.0, 0.34, 0.09), vec3(1.0, 0.88, 0.24), clamp(y * 0.58 + 0.46, 0.0, 1.0));
	COLOR = mix(vec3(0.018, 0.024, 0.095), mix(night, sunset, disc), smoothstep(-0.04, 0.005, EYEDIR.y));
}
