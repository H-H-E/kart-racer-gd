shader_type spatial;
render_mode unshaded;

// Both sides of the drive-through use these metre-scale wall panels.
uniform float half_length = 12.0;
varying vec2 wall;
varying flat float broad_side;

void vertex() {
	wall = VERTEX.zy;
	broad_side = abs(NORMAL.x);
}

void fragment() {
	vec3 enamel = vec3(0.042, 0.047, 0.135);
	vec3 aqua = vec3(0.10, 0.90, 0.95);
	vec3 cream = vec3(1.0, 0.75, 0.36);
	float end = half_length - abs(wall.x);
	float row = wall.y;
	float aa = max(fwidth(row), 0.01);
	float jamb = 1.0 - smoothstep(0.12, 0.18, end);
	// Reflective entrance posts and a double pinstripe above the windows.
	float crown = 1.0 - smoothstep(0.055, 0.055 + aa, abs(row - 2.09));
	float sill = 1.0 - smoothstep(0.035, 0.035 + aa, abs(row + 1.62));
	vec3 paint = mix(enamel, vec3(0.09, 0.13, 0.23), step(1.24, row));
	float cell = abs(fract(end * 0.39) - 0.5);
	float glass = (1.0 - smoothstep(0.41, 0.46, cell)) * (1.0 - smoothstep(0.50, 0.56, abs(row - 0.42)));
	float shutter = 1.0 - step(0.76, fract(row * 4.2));
	vec3 pane = mix(vec3(0.02, 0.26, 0.41), vec3(0.90, 0.42, 0.17), step(0.65, fract(floor(end * 0.39) * 0.43)));
	paint = mix(paint, pane * (0.7 + 0.3 * shutter), glass * broad_side);
	float tile = mod(floor(end * 3.0) + floor((row - 1.32) * 3.0), 2.0);
	paint = mix(paint, cream, tile * step(1.32, row) * step(row, 1.98) * broad_side * 0.73);
	paint = mix(paint, aqua, max(crown, sill * 0.64));
	ALBEDO = mix(paint, aqua * 0.79, jamb * step(-1.62, row));
}
