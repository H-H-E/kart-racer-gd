shader_type spatial;
render_mode unshaded, world_vertex_coords;
varying vec3 p;

void vertex() {
	p = VERTEX;
}

void fragment() {
	vec3 hue = mix(vec3(.03, .82, .88), vec3(.98, .06, .44), step(0., p.x));
	float aa = max(fwidth(p.y), .007);
	float stripe = 1. - smoothstep(.031, .031 + aa, abs(p.y - .77));
	float visible = 1. - smoothstep(.12, .85, fwidth(p.z));
	float stud = step(.92, fract(p.z * .25)) * step(abs(p.y - .49), .125);
	float joint = smoothstep(.96, .99, fract(p.z * .25));
	vec3 panel = vec3(.055, .068, .155) + .13 * hue * p.y;
	ALBEDO = panel * (1. - .6 * joint * visible) + hue * stripe * .84
		+ vec3(.98, .68, .14) * stud * visible;
}
