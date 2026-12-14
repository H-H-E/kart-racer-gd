shader_type spatial;
uniform vec4 paint : source_color;
varying vec3 finish;
varying vec3 lamps;
varying float glazing;
varying float glass_height;

void vertex() {
	// The tint mask leaves chrome, glass, tires and running lights independent.
	finish = mix(COLOR.rgb, paint.rgb, max(0., UV.x));
	glazing = max(0., -UV.x);
	glass_height = VERTEX.y;
	lamps = COLOR.rgb * UV.y;
}

void fragment() {
	float rim = 1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0);
	// A broad sky reflection rolls across the raked windscreen on turns.
	vec3 reflected = mat3(INV_VIEW_MATRIX) * reflect(-VIEW, NORMAL);
	float streak = abs(reflected.x + reflected.y * .38 - .24);
	// A broken sunset band sits low on the side glass and rolls up the
	// windscreen at grazing angles. Use the car's local height, even on ramps.
	float horizon = glass_height + .23 * reflected.y - .08 * reflected.x;
	float sunset = 1.0 - smoothstep(.015, .135, abs(horizon - 1.03));
	vec3 sky = mix(vec3(.09, .009, .08), vec3(.025, .26, .48), smoothstep(.96, 1.43, horizon));
	sky += vec3(.49, .085, .075) * sunset;
	sky += vec3(.18, .23, .27) * (1. - smoothstep(.012, .062, streak));
	ALBEDO = finish;
	EMISSION = lamps + finish * 0.14 + vec3(0.042, 0.09, 0.16) * rim * rim + sky * glazing * .68;
	ROUGHNESS = 0.4;
	METALLIC = 0.16;
}
