shader_type spatial;
render_mode unshaded;

// The batched cab shares one surface between its lamps, door numbers
// and roof sign. The source mesh is authored lengthwise along local X.
uniform vec3 sign_color : source_color = vec3(1.0, 0.78, 0.12);
uniform bool rival = false;
varying vec2 panel;
varying flat float roof;
varying float face;

void vertex() {
	roof = step(2.28, VERTEX.y);
	// Leave the front and the existing NEON CAB wordmark on the sides clear.
	face = -NORMAL.x;
	panel = vec2(VERTEX.z / 0.624 + 0.5, (VERTEX.y - 2.31) / 0.37);
	if (rival && roof > 0.5) {
		// Widen the top only, leaving the base and side rails in place.
		VERTEX.z *= 1.0 + 0.38 * smoothstep(0.60, 0.98, panel.y);
	}
}

void fragment() {
	vec3 ink = vec3(0.022, 0.026, 0.085);
	vec3 lamp = vec3(1.15, 1.26, 1.42);
	if (roof > 0.5) {
		float end = smoothstep(0.55, 0.85, face);
		float detail = 1.0 - smoothstep(0.10, 0.24, fwidth(panel.x));
		float stripe = step(0.14, panel.y) * (1.0 - step(0.72, panel.y));
		float checks = mod(floor(panel.x * 6.0) + floor((panel.y - 0.14) * 3.45), 2.0);
		float slashes = step(0.46, fract(panel.x * 3.0 - panel.y * 0.67));
		float mark = rival ? slashes : checks;
		vec3 board = mix(sign_color, ink, stripe * mark * end * detail);
		lamp = mix(board, vec3(1.0, 0.95, 0.79), smoothstep(0.74, 1.0, panel.y) * 0.55);
	}
	ALBEDO = lamp;
}
