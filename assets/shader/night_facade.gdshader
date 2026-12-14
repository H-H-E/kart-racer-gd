shader_type spatial;
render_mode unshaded;

uniform vec3 base_tint;
uniform vec3 accent;
varying vec2 grid;
varying vec3 window_light;
varying vec2 shading;
varying vec3 wall_tint;
varying flat vec3 facade;

void vertex() {
	// Face-local dimensions keep window spacing independent of tower size.
	vec3 dimensions = vec3(length(MODEL_MATRIX[0].xyz), length(MODEL_MATRIX[1].xyz), length(MODEL_MATRIX[2].xyz));
	float width = mix(dimensions.x, dimensions.z, abs(NORMAL.x));
	float style = floor(INSTANCE_CUSTOM.y * 3.0 + 0.5);
	float hotel = 1.0 - step(0.5, style);
	float deco = 1.0 - step(0.5, abs(style - 1.0));
	float ribbon = step(1.5, style);
	facade = vec3(hotel, deco, INSTANCE_CUSTOM.w);
	vec2 cells = max(vec2(2.0), floor(vec2(width * (0.62 + 0.22 * deco + 0.26 * ribbon), dimensions.y * 0.57)));
	float seed = INSTANCE_CUSTOM.z;
	grid = UV * cells + vec2(floor(seed * 113.0));
	// Reuse face coordinates for the harbour. Local space keeps every
	// highlight anchored as the expressway changes its origin.
	if (abs(INSTANCE_CUSTOM.w - 0.5) < 0.1) {
		grid = VERTEX.xz * dimensions.xz;
	}
	float palette = INSTANCE_CUSTOM.x;
	vec3 plaster = mix(vec3(0.28, 0.11, 0.24), vec3(0.06, 0.36, 0.42), smoothstep(0.24, 0.64, palette));
	plaster = mix(plaster, vec3(0.42, 0.24, 0.14), smoothstep(0.75, 0.94, palette));
	wall_tint = mix(base_tint, plaster, 0.25 + 0.36 * hotel + 0.14 * deco);
	wall_tint += hotel * vec3(0.095, 0.057, 0.063);
	if (abs(INSTANCE_CUSTOM.w - 0.25) < 0.1) {
		wall_tint = INSTANCE_CUSTOM.rgb;
		// Long boxes form the boot stripe and hull. Narrow and lift the
		// forward end together, then rake the two shorter cabin pieces.
		if (dimensions.z > 8.0 && VERTEX.z > 0.0) {
			VERTEX.x *= 0.42;
			VERTEX.z += 0.065 * VERTEX.y;
			VERTEX.y += 0.38 / dimensions.y;
		} else if (dimensions.z > 2.0 && VERTEX.y > 0.0 && VERTEX.z > 0.0) {
			VERTEX.z -= 0.14;
		}
	}
	window_light = mix(accent, vec3(1.0, 0.68, 0.30), smoothstep(0.3, 0.85, seed));
	window_light = mix(window_light, vec3(1.0, 0.32, 0.66), (1.0 - step(0.22, palette)) * 0.70);
	shading = vec2(0.62 + 0.38 * abs(NORMAL.z), 1.0 - abs(NORMAL.y));
}

vec3 harbor(vec2 p, vec3 view_dir) {
	// Distant lights stay on their horizon bearings. Break up their
	// reflections with short world-space ripples and fade subpixel detail.
	float across = view_dir.z / max(abs(view_dir.x), 0.18);
	float fade = 1.0 - smoothstep(0.8, 3.4, fwidth(p.x));
	float wave = fract(floor(p.x * 0.78) * 0.618 + floor(p.y * 0.16) * 0.22);
	float column = across * 6.8 + (wave - 0.5) * 0.43 * fade;
	float tone = fract(floor(column) * 0.376);
	float glint = 1.0 - smoothstep(0.04, 0.33, abs(fract(column) - 0.5));
	vec3 pool = mix(vec3(0.09, 0.025, 0.16), vec3(0.012, 0.12, 0.25), smoothstep(-10.0, 54.0, p.x));
	vec3 light = mix(vec3(0.09, 0.68, 0.88), vec3(0.93, 0.13, 0.42), step(0.35, tone));
	light = mix(light, vec3(1.0, 0.52, 0.22), step(0.76, tone));
	return pool + light * glint * (0.16 + fade * (wave * wave * 0.62 - 0.12));
}

vec3 building(vec2 uv) {
	vec2 cell = floor(grid);
	vec2 local = abs(fract(grid) - 0.5);
	vec2 aa = max(fwidth(grid) * 0.7, vec2(0.01));
	vec2 pane_size = vec2(0.34 + 0.08 * facade.x - 0.12 * facade.y, 0.21 + 0.09 * facade.y);
	vec2 pane = 1.0 - smoothstep(pane_size - aa, pane_size + aa, local);
	float room = fract(52.982 * fract(dot(cell, vec2(0.06711, 0.005837))));
	float lit = step(0.63 - 0.12 * facade.x, room);
	float detail = 1.0 - smoothstep(0.3, 0.95, max(aa.x, aa.y));
	float mullion = smoothstep(0.014, 0.036 + aa.x, local.x);
	float windows = mix(0.065, lit * pane.x * pane.y * (0.66 + 0.34 * mullion), detail) * shading.y;
	float top = (1.0 - smoothstep(0.01, 0.038, uv.y)) * shading.y;
	float belt = (1.0 - smoothstep(0.01, 0.028, abs(uv.y - 0.83))) * shading.y * facade.x;
	float edge = (1.0 - smoothstep(0.009, 0.030 + fwidth(uv.x), min(uv.x, 1.0 - uv.x))) * shading.y;
	float grooves = mix(smoothstep(0.40, 0.49, local.y), smoothstep(0.36, 0.47, local.x), facade.y) * detail;
	vec3 plaster = wall_tint * shading.x * (1.21 - 0.51 * uv.y - 0.33 * grooves);
	// Occasional occupied rooms glow warm against cool neon trim. Reuse
	// the stable occupancy hash and fade the variation at distance.
	vec3 lamp = mix(window_light, vec3(1.0, 0.62, 0.26), step(0.87, room) * detail * 0.80);
	vec3 lights = lamp * windows * 0.66 + window_light * (top * 0.39 + edge * (0.07 + 0.16 * facade.y) + belt * 0.32);
	return mix(plaster + lights, wall_tint * 0.48 + window_light * 0.49, facade.z);
}

void fragment() {
	if (abs(facade.z - 0.5) < 0.1) {
		ALBEDO = harbor(grid, mat3(INV_VIEW_MATRIX) * VIEW);
	} else if (abs(facade.z - 0.25) < 0.1) {
		ALBEDO = wall_tint * (0.81 + 0.19 * NORMAL.y);
	} else if (abs(facade.z - 0.75) < 0.1) {
		float flute = 1.0 - smoothstep(0.09, 0.18, abs(fract(UV.x * 3.0) - 0.5));
		float cap = step(UV.y, 0.095);
		ALBEDO = wall_tint + window_light * (0.18 + 0.64 * max(flute, cap));
	} else {
		ALBEDO = building(UV);
	}
}
