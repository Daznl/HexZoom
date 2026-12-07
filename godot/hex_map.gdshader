shader_type canvas_item;
// Works out which hex each pixel is in, so zooming is smooth and no hex ever needs its own node.

uniform vec2 size = vec2(1280.0, 800.0);
uniform vec2 cam;              // middle of the screen, in level 1 coordinates (+y is north)
uniform float px = 100.0;      // pixels between level 1 hexes
uniform int level = 1;
uniform float fade = 0.0;      // how far through the change to the next level in
uniform sampler2D land1 : filter_nearest, repeat_disable;
uniform sampler2D land2 : filter_nearest, repeat_disable;
uniform sampler2D land3 : filter_nearest, repeat_disable;
uniform sampler2D land4 : filter_nearest, repeat_disable;
uniform ivec4 reach;           // how far each level's land texture extends from its middle
uniform sampler2DArray art : filter_linear_mipmap, repeat_disable;
uniform ivec3 hover;           // q, r, level. Level 0 means none.
uniform ivec3 selected;

const vec2 ZOOM = vec2(2.5, 0.8660254);
const vec3 OUTSIDE = vec3(0.07, 0.08, 0.10);
const ivec2 PETALS[7] = { ivec2(0, 0), ivec2(1, 0), ivec2(0, 1), ivec2(-1, 1), ivec2(-1, 0), ivec2(0, -1), ivec2(1, -1) };
const int PETAL_BY_RESIDUE[7] = { 0, 1, 5, 6, 3, 2, 4 };
// Shown where the art is see-through.
const vec3 BASE[12] = {
	vec3(0.06, 0.28, 0.38), vec3(0.16, 0.44, 0.48), vec3(0.30, 0.52, 0.53), vec3(0.84, 0.68, 0.49),
	vec3(0.83, 0.64, 0.43), vec3(0.51, 0.57, 0.24), vec3(0.51, 0.57, 0.20), vec3(0.45, 0.50, 0.18),
	vec3(0.69, 0.55, 0.36), vec3(0.54, 0.40, 0.26), vec3(0.50, 0.38, 0.26), vec3(0.80, 0.80, 0.80) };

vec2 times(vec2 a, vec2 b) { return vec2(a.x * b.x - a.y * b.y, a.x * b.y + a.y * b.x); }

vec2 centre(ivec2 h) { return vec2(float(h.x) + float(h.y) * 0.5, float(h.y) * 0.8660254); }

ivec2 hex_at(vec2 p) {
	float r = p.y / 0.8660254;
	float q = p.x - r * 0.5;
	vec3 cube = vec3(q, r, -q - r);
	vec3 near = round(cube);
	vec3 d = abs(near - cube);
	if (d.x > d.y && d.x > d.z) near.x = -near.y - near.z;
	else if (d.y > d.z) near.y = -near.x - near.z;
	return ivec2(near.xy);
}

ivec2 parent_of(ivec2 h) {
	int residue = (h.x + 5 * h.y) % 7;
	if (residue < 0) residue += 7;
	ivec2 c = h - PETALS[PETAL_BY_RESIDUE[residue]];
	return ivec2((3 * c.x + c.y) / 7, (2 * c.y - c.x) / 7);
}

ivec2 ancestor(ivec2 h, int from, int to) {
	for (int i = from; i > to; i--) h = parent_of(h);
	return h;
}

int land_at(ivec2 h, int on) {
	int far = reach[on - 1];
	if (abs(h.x) > far || abs(h.y) > far) return 255;
	ivec2 t = h + ivec2(far);
	float value;
	if (on == 1) value = texelFetch(land1, t, 0).r;
	else if (on == 2) value = texelFetch(land2, t, 0).r;
	else if (on == 3) value = texelFetch(land3, t, 0).r;
	else value = texelFetch(land4, t, 0).r;
	return int(value * 255.0 + 0.5);
}

vec3 draw_level(vec2 p, int on) {
	vec2 turn = vec2(1.0, 0.0);
	float hex_px = px;
	for (int i = 1; i < on; i++) {
		p = times(p, ZOOM);
		turn = times(turn, ZOOM / 2.6457513);
		hex_px /= 2.6457513;
	}
	ivec2 h = hex_at(p);
	int land = land_at(h, on);
	if (land == 255) return OUTSIDE;
	vec2 off = p - centre(h);

	// Each level's grid is turned, but the art is turned back so mountains always point up.
	vec2 up = times(off, vec2(turn.x, -turn.y));
	vec2 uv = vec2(0.5) + vec2(up.x, -up.y * 0.883) * 0.84;
	vec4 picture = textureLod(art, vec3(uv, float(land)), max(0.0, log2(215.0 / hex_px)));
	vec3 colour = mix(BASE[land], picture.rgb, picture.a);
	if (land == 11) colour = mix(colour, vec3(0.93, 0.96, 1.0), 0.5); // IceCap's art is the same as Peak's
	colour *= 0.94 + 0.12 * fract(sin(dot(vec2(h), vec2(12.9898, 78.233))) * 43758.5453);

	// Which of the six edges is nearest, and how many pixels away?
	int side = int(round(atan(off.y, off.x) / 1.0471976) + 6.0) % 6;
	float edge = (0.5 - dot(off, vec2(cos(float(side) * 1.0471976), sin(float(side) * 1.0471976)))) * hex_px;
	ivec2 next = h + PETALS[side + 1];

	// The further out the two sides stay different, the bigger the border.
	ivec2 a = h;
	ivec2 b = next;
	int biggest = on;
	for (int l = on; l > 1; l--) {
		a = parent_of(a);
		b = parent_of(b);
		if (a == b) break;
		biggest = l - 1;
	}
	int depth = on - biggest;
	float width = biggest == 1 ? 2.0 : 0.6 + 0.5 * float(depth);
	float dark = biggest == 1 ? 0.75 : 0.28 + 0.14 * float(depth);
	colour *= 1.0 - dark * (1.0 - smoothstep(width - 0.5, width + 0.7, edge));

	if (hover.z > 0 && hover.z <= on) {
		ivec2 mine = ancestor(h, on, hover.z);
		if (mine == hover.xy) {
			colour = colour * 1.12 + 0.05;
			if (ancestor(next, on, hover.z) != hover.xy) colour = mix(vec3(1.0), colour, smoothstep(1.5, 2.8, edge));
		} else if (hover.z > 1 && parent_of(mine) == parent_of(hover.xy)) {
			colour = colour * 1.05 + 0.02;
			if (parent_of(ancestor(next, on, hover.z)) != parent_of(hover.xy))
				colour = mix(mix(colour, vec3(1.0), 0.6), colour, smoothstep(1.0, 2.0, edge));
		}
	}
	if (selected.z > 0 && selected.z <= on && ancestor(h, on, selected.z) == selected.xy
			&& ancestor(next, on, selected.z) != selected.xy) {
		float glow = 0.8 + 0.2 * sin(TIME * 4.0);
		colour = mix(vec3(1.0, 0.82, 0.25) * glow, colour, smoothstep(2.5, 4.0, edge));
	}
	return colour;
}

void fragment() {
	vec2 from_middle = UV * size - size * 0.5;
	vec2 p = cam + vec2(from_middle.x, -from_middle.y) / px;
	vec3 colour = draw_level(p, level);
	if (fade > 0.0) colour = mix(colour, draw_level(p, level + 1), fade);
	COLOR = vec4(colour, 1.0);
}
