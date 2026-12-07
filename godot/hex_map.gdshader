shader_type canvas_item;
// Works out which hex each pixel of the globe is in, so zooming is smooth and no hex ever needs its own node.

uniform vec2 size = vec2(1280.0, 800.0);
uniform float px = 300.0;      // the globe's radius in pixels
uniform vec3 east = vec3(1.0, 0.0, 0.0); // which way is right, up and towards us
uniform vec3 north = vec3(0.0, 1.0, 0.0);
uniform vec3 near = vec3(0.0, 0.0, 1.0);

uniform int level = 1;
uniform float fade = 0.0;      // how far through the change to the next level in
uniform ivec2 hover;           // hex number, level. Level 0 means none.
uniform int hover_parent = -1;
uniform ivec2 selected;

uniform vec3 corners[60];      // three for each face
uniform vec3 middles[20];
uniform vec2 edges[4];         // for each level, how far its grid runs along a face's edge
uniform ivec4 origin_q;        // for each level, how its textures are laid out
uniform ivec4 origin_r;
uniform ivec4 width;
// Red is the land. Green and blue are the hex's number.
uniform sampler2D land1 : filter_nearest, repeat_disable;
uniform sampler2D land2 : filter_nearest, repeat_disable;
uniform sampler2D land3 : filter_nearest, repeat_disable;
uniform sampler2D land4 : filter_nearest, repeat_disable;
uniform sampler2DArray art : filter_linear_mipmap, repeat_disable;

const ivec2 PETALS[7] = { ivec2(0, 0), ivec2(1, 0), ivec2(0, 1), ivec2(-1, 1), ivec2(-1, 0), ivec2(0, -1), ivec2(1, -1) };
const int PETAL_BY_RESIDUE[7] = { 0, 1, 5, 6, 3, 2, 4 };
// Shown where the art is see-through.
const vec3 BASE[12] = {
	vec3(0.06, 0.28, 0.38), vec3(0.16, 0.44, 0.48), vec3(0.30, 0.52, 0.53), vec3(0.84, 0.68, 0.49),
	vec3(0.83, 0.64, 0.43), vec3(0.51, 0.57, 0.24), vec3(0.51, 0.57, 0.20), vec3(0.45, 0.50, 0.18),
	vec3(0.69, 0.55, 0.36), vec3(0.54, 0.40, 0.26), vec3(0.50, 0.38, 0.26), vec3(0.80, 0.80, 0.80) };

vec2 times(vec2 a, vec2 b) { return vec2(a.x * b.x - a.y * b.y, a.x * b.y + a.y * b.x); }
vec2 over(vec2 a, vec2 b) { return times(a, vec2(b.x, -b.y)) / dot(b, b); }

vec2 centre(ivec2 h) { return vec2(float(h.x) + float(h.y) * 0.5, float(h.y) * 0.8660254); }

ivec2 hex_at(vec2 p) {
	float r = p.y / 0.8660254;
	float q = p.x - r * 0.5;
	vec3 cube = vec3(q, r, -q - r);
	vec3 whole = round(cube);
	vec3 d = abs(whole - cube);
	if (d.x > d.y && d.x > d.z) whole.x = -whole.y - whole.z;
	else if (d.y > d.z) whole.y = -whole.x - whole.z;
	return ivec2(whole.xy);
}

ivec2 parent_of(ivec2 h) {
	int residue = (h.x + 5 * h.y) % 7;
	if (residue < 0) residue += 7;
	ivec2 c = h - PETALS[PETAL_BY_RESIDUE[residue]];
	return ivec2((3 * c.x + c.y) / 7, (2 * c.y - c.x) / 7);
}

// A hex's land and number. Number -1 means it's nowhere near this face.
ivec2 hex_info(ivec2 h, int on, int face) {
	int w = width[on - 1];
	ivec2 t = h - ivec2(origin_q[on - 1], origin_r[on - 1]);
	if (t.x < 0 || t.y < 0 || t.x >= w || t.y >= w) return ivec2(0, -1);
	t.y += face * w;
	vec3 texel;
	if (on == 1) texel = texelFetch(land1, t, 0).rgb;
	else if (on == 2) texel = texelFetch(land2, t, 0).rgb;
	else if (on == 3) texel = texelFetch(land3, t, 0).rgb;
	else texel = texelFetch(land4, t, 0).rgb;
	ivec3 bytes = ivec3(texel * 255.0 + 0.5);
	return ivec2(bytes.r, bytes.g + bytes.b * 256);
}

int number_of_ancestor(ivec2 h, int from, int to, int face) {
	for (int i = from; i > to; i--) h = parent_of(h);
	return hex_info(h, to, face).y;
}

// A direction -> where that is on a face, with the face's first edge running from 0 to 1.
vec2 on_face(vec3 dir, int face) {
	vec3 a = corners[face * 3];
	vec3 b = corners[face * 3 + 1];
	vec3 c = corners[face * 3 + 2];
	vec3 w = vec3(dot(dir, cross(b, c)), dot(dir, cross(c, a)), dot(dir, cross(a, b)));
	return vec2(w.y + w.z * 0.5, w.z * 0.8660254) / (w.x + w.y + w.z);
}

vec3 from_face(vec2 p, int face) {
	float c = p.y / 0.8660254;
	float b = p.x - c * 0.5;
	return normalize(corners[face * 3] * (1.0 - b - c) + corners[face * 3 + 1] * b + corners[face * 3 + 2] * c);
}

vec3 draw_level(vec3 dir, int face, int on, float seconds) {
	vec2 edge_line = edges[on - 1];
	vec2 p = times(on_face(dir, face), edge_line);
	// Flat faces bulge into a sphere, so hexes are biggest in the middle of a face.
	float hex_px = px * 1.3232 / length(edge_line) * pow(dot(dir, middles[face]), 1.5);
	ivec2 h = hex_at(p);
	vec2 off = p - centre(h);
	ivec2 info = hex_info(h, on, face);
	int land = min(info.x, 11);

	// Turn the art so mountains point north.
	vec2 middle = over(centre(h), edge_line);
	vec3 here = from_face(middle, face);
	vec3 to_north = vec3(0.0, 1.0, 0.0) - here * here.y;
	to_north = dot(to_north, to_north) < 0.0001 ? vec3(0.0, 0.0, -1.0) : normalize(to_north);
	vec2 up = normalize(times(on_face(here + to_north * 0.01, face) - middle, edge_line));
	vec2 uv = vec2(0.5) + vec2(dot(off, vec2(up.y, -up.x)), -dot(off, up) * 0.883) * 0.84;
	vec4 picture = textureLod(art, vec3(uv, float(land)), max(0.0, log2(215.0 / hex_px)));
	vec3 colour = mix(BASE[land], picture.rgb, picture.a);
	if (land == 11) colour = mix(colour, vec3(0.93, 0.96, 1.0), 0.5); // IceCap's art is the same as Peak's
	colour *= 0.94 + 0.12 * fract(sin(float(info.y) * 12.9898) * 43758.5453);

	// Which of the six sides is nearest, and how many pixels away?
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
	float thick = biggest == 1 ? 2.0 : 0.6 + 0.5 * float(depth);
	float dark = biggest == 1 ? 0.75 : 0.28 + 0.14 * float(depth);
	colour *= 1.0 - dark * (1.0 - smoothstep(thick - 0.5, thick + 0.7, edge));

	if (hover.y > 0 && hover.y <= on) {
		if (number_of_ancestor(h, on, hover.y, face) == hover.x) {
			colour = colour * 1.12 + 0.05;
			if (number_of_ancestor(next, on, hover.y, face) != hover.x) colour = mix(vec3(1.0), colour, smoothstep(1.5, 2.8, edge));
		} else if (hover.y > 1 && number_of_ancestor(h, on, hover.y - 1, face) == hover_parent) {
			colour = colour * 1.05 + 0.02;
			if (number_of_ancestor(next, on, hover.y - 1, face) != hover_parent)
				colour = mix(mix(colour, vec3(1.0), 0.6), colour, smoothstep(1.0, 2.0, edge));
		}
	}
	if (selected.y > 0 && selected.y <= on && number_of_ancestor(h, on, selected.y, face) == selected.x
			&& number_of_ancestor(next, on, selected.y, face) != selected.x) {
		float glow = 0.8 + 0.2 * sin(seconds * 4.0);
		colour = mix(vec3(1.0, 0.82, 0.25) * glow, colour, smoothstep(2.5, 4.0, edge));
	}
	return colour;
}

vec3 space(vec2 at, float from_middle) {
	// Mostly nothing, with the odd star and a glow of air round the planet.
	vec2 box = floor(at / 14.0);
	vec2 chance = fract(sin(vec2(dot(box, vec2(127.1, 311.7)), dot(box, vec2(269.5, 183.3)))) * 43758.5453);
	float star = chance.x > 0.96 ? smoothstep(1.3, 0.2, distance(at, (box + 0.2 + 0.6 * chance.yx) * 14.0)) * chance.y : 0.0;
	float air = exp(-(from_middle - 1.0) * 14.0);
	return vec3(0.025, 0.03, 0.055) + star * 0.8 + vec3(0.25, 0.5, 0.9) * air * 0.45;
}

void fragment() {
	vec2 pixel = UV * size;
	vec2 p = (pixel - size * 0.5) / px;
	p.y = -p.y;
	float from_middle = length(p);
	vec3 colour = vec3(0.0);
	float rim = smoothstep(1.0, 1.0 - 1.5 / px, from_middle);
	if (rim > 0.0) {
		float depth = sqrt(max(0.0, 1.0 - from_middle * from_middle));
		vec3 dir = normalize(east * p.x + north * p.y + near * depth);
		int face = 0;
		for (int f = 1; f < 20; f++) if (dot(dir, middles[f]) > dot(dir, middles[face])) face = f;
		colour = draw_level(dir, face, level, TIME);
		if (fade > 0.0) colour = mix(colour, draw_level(dir, face, level + 1, TIME), fade);
		// Sunlight from over our left shoulder, and a haze towards the horizon.
		float sun = dot(vec3(p, depth), normalize(vec3(-0.45, 0.45, 1.0)));
		colour *= 0.35 + 0.75 * smoothstep(-0.15, 0.85, sun);
		colour = mix(colour, vec3(0.45, 0.68, 0.95), pow(1.0 - depth, 3.0) * 0.55);
	}
	if (rim < 1.0) colour = mix(space(pixel, max(1.0, from_middle)), colour, rim);
	COLOR = vec4(colour, 1.0);
}
