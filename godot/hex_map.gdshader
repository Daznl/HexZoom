shader_type canvas_item;
// Works out which hex each pixel of the planet is in, so zooming is smooth and no hex ever needs its own node.

uniform vec2 size = vec2(1280.0, 800.0);
uniform float px = 300.0;      // the ball's radius in pixels
uniform float ball = 2.0;      // the ball's radius in level 1 hexes
uniform vec2 cam;              // what's in the middle of the screen. Level 1 hexes, +y is north.
uniform vec2 period = vec2(10.0, 0.0); // how far apart copies of the map are

uniform int level = 1;
uniform float fade = 0.0;      // how far through the change to the next level in
uniform ivec2 hover;           // hex number, level. Level 0 means none.
uniform int hover_parent = -1;
uniform ivec2 selected;

uniform int radius = 5;         // rings of level 1 hexes round hex 0
uniform ivec2 period_hex = ivec2(6, 5); // period as a level 1 hex
// Every hex, by number: hex n is at (n % 2048, n / 2048). landN is its land. In extraN, red is its river (bits 0-5 the
// sides it runs through, bits 6-7 how big) and green its resource. In heightN, red and green are the height of its surface
// in metres, plus 32768.
uniform sampler2D land1 : filter_nearest, repeat_disable;
uniform sampler2D land2 : filter_nearest, repeat_disable;
uniform sampler2D land3 : filter_nearest, repeat_disable;
uniform sampler2D land4 : filter_nearest, repeat_disable;
uniform sampler2D extra1 : filter_nearest, repeat_disable;
uniform sampler2D extra2 : filter_nearest, repeat_disable;
uniform sampler2D extra3 : filter_nearest, repeat_disable;
uniform sampler2D extra4 : filter_nearest, repeat_disable;
uniform sampler2D height1 : filter_nearest, repeat_disable;
uniform sampler2D height2 : filter_nearest, repeat_disable;
uniform sampler2D height3 : filter_nearest, repeat_disable;
uniform sampler2D height4 : filter_nearest, repeat_disable;
uniform sampler2DArray art : filter_linear_mipmap, repeat_disable;

const int WIDE = 2048;
const int LANDS = 16;
const float ROOT7 = 2.6457513;
const vec2 ZOOM = vec2(2.5, 0.8660254);
const ivec2 PETALS[7] = { ivec2(0, 0), ivec2(1, 0), ivec2(0, 1), ivec2(-1, 1), ivec2(-1, 0), ivec2(0, -1), ivec2(1, -1) };
const int PETAL_BY_RESIDUE[7] = { 0, 1, 5, 6, 3, 2, 4 };
// Shown where the art is see-through.
const vec3 BASE[16] = { // the average colour of each picture
	vec3(0.09, 0.19, 0.31), vec3(0.23, 0.46, 0.64), vec3(0.29, 0.68, 0.65), vec3(0.94, 0.83, 0.57),
	vec3(0.98, 0.71, 0.37), vec3(0.53, 0.66, 0.38), vec3(0.42, 0.59, 0.24), vec3(0.40, 0.60, 0.24),
	vec3(0.65, 0.55, 0.38), vec3(0.42, 0.34, 0.28), vec3(0.43, 0.47, 0.51), vec3(0.83, 0.95, 0.98),
	vec3(0.25, 0.41, 0.22), vec3(0.33, 0.34, 0.18), vec3(0.16, 0.42, 0.16), vec3(0.60, 0.65, 0.55) };

// The colour of each resource's marker: none, marble, salt, coal, iron, tin, copper, oil, silver, gold, gems.
const vec3 RESOURCE[11] = {
	vec3(0.0), vec3(0.93, 0.92, 0.88), vec3(1.0, 1.0, 1.0), vec3(0.12, 0.12, 0.12), vec3(0.62, 0.32, 0.2),
	vec3(0.68, 0.72, 0.75), vec3(0.85, 0.48, 0.2), vec3(0.05, 0.05, 0.1), vec3(0.82, 0.85, 0.9), vec3(1.0, 0.8, 0.1),
	vec3(0.75, 0.2, 0.95) };
const vec3 RIVER = vec3(0.2, 0.47, 0.86);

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

int hex_length(ivec2 h) { return (abs(h.x) + abs(h.y) + abs(h.x + h.y)) / 2; }
ivec2 hex_times(ivec2 a, ivec2 b) { return ivec2(a.x * b.x - a.y * b.y, a.x * b.y + a.y * b.x + a.y * b.y); }

int petal_of(ivec2 h) {
	int residue = (h.x + 5 * h.y) % 7;
	if (residue < 0) residue += 7;
	return PETAL_BY_RESIDUE[residue];
}

int spiral_index(ivec2 h) {
	int ring = hex_length(h);
	for (int side = 0; side < 6; side++) {
		ivec2 corner = PETALS[side + 1] * ring;
		int along = hex_length(h - corner);
		if (along < ring && corner + PETALS[(side + 2) % 6 + 1] * along == h) return 3 * ring * (ring - 1) + 1 + side * ring + along;
	}
	return 0;
}

// A hex's number (see planet.gd), however far off the map it is.
int number_of(ivec2 h, int on) {
	int digits = 0;
	int place = 1;
	for (int i = on; i > 1; i--) {
		digits += petal_of(h) * place;
		place *= 7;
		h = parent_of(h);
	}
	if (hex_length(h) > radius) {
		ivec2 guess = hex_at(over(centre(h), period));
		for (int k = 0; k < 7; k++) {
			ivec2 moved = h - hex_times(guess + PETALS[k], period_hex);
			if (hex_length(moved) <= radius) { h = moved; break; }
		}
	}
	return spiral_index(h) * place + digits;
}

int land_of(int number, int on) {
	ivec2 t = ivec2(number % WIDE, number / WIDE);
	float value;
	if (on == 1) value = texelFetch(land1, t, 0).r;
	else if (on == 2) value = texelFetch(land2, t, 0).r;
	else if (on == 3) value = texelFetch(land3, t, 0).r;
	else value = texelFetch(land4, t, 0).r;
	return int(value * 255.0 + 0.5);
}

// Its river and resource.
ivec2 extra_of(int number, int on) {
	ivec2 t = ivec2(number % WIDE, number / WIDE);
	vec2 v;
	if (on == 1) v = texelFetch(extra1, t, 0).rg;
	else if (on == 2) v = texelFetch(extra2, t, 0).rg;
	else if (on == 3) v = texelFetch(extra3, t, 0).rg;
	else v = texelFetch(extra4, t, 0).rg;
	return ivec2(v * 255.0 + 0.5);
}

// Metres above sea level of the surface: the ground, or the water on it.
float height_of(int number, int on) {
	ivec2 t = ivec2(number % WIDE, number / WIDE);
	vec2 v;
	if (on == 1) v = texelFetch(height1, t, 0).rg;
	else if (on == 2) v = texelFetch(height2, t, 0).rg;
	else if (on == 3) v = texelFetch(height3, t, 0).rg;
	else v = texelFetch(height4, t, 0).rg;
	return floor(v.r * 255.0 + 0.5) * 256.0 + floor(v.g * 255.0 + 0.5) - 32768.0;
}

int up(int number, int levels) {
	for (int i = 0; i < levels; i++) number /= 7;
	return number;
}

vec3 draw_level(vec2 p, float hex_px, int on, float seconds) {
	vec2 sun = normalize(vec2(-1.0, 1.0)); // from the upper left, like the light on the ball. Turned with each level.
	for (int i = 1; i < on; i++) {
		p = times(p, ZOOM);
		sun = times(sun, ZOOM / ROOT7);
		hex_px /= ROOT7;
	}
	ivec2 h = hex_at(p);
	vec2 off = p - centre(h);
	int number = number_of(h, on);
	int land = min(land_of(number, on), LANDS - 1);
	ivec2 extra = extra_of(number, on);
	int river = extra.x;
	int resource = min(extra.y, 10);
	// Heights in "steps": a drop of this many metres between neighbours looks as steep on every level, since deeper hexes
	// are closer together.
	float steps = pow(ROOT7, float(on - 3)) / 600.0;

	// The art turns with its hex, as in the original: each level is the one above turned 19.1 degrees, pictures and all.
	// The art fills its square with a hexagon squashed to fit, so stretch it back to a regular one.
	vec2 uv = vec2(0.5) + vec2(off.x, -off.y * 0.866) * 0.98;
	float lod = max(0.0, log2(256.0 / hex_px));
	vec4 picture = textureLod(art, vec3(uv, float(land)), lod);
	vec3 colour = mix(BASE[land], picture.rgb, picture.a);
	colour *= 0.94 + 0.12 * fract(sin(float(number) * 12.9898) * 43758.5453);

	// Borders show the family tree. Every side is checked, not just the nearest, so corners where a thin border meets
	// a thick one come out right. Hexes with the same parent get a faint line. Where the parents differ, the border is
	// thicker the further up the two sides stay different, with a soft shadow inside it so each family reads as a tile.
	// Height, for a 3D look: a hex higher than its neighbour slopes down to it, lit on the side facing the sun and
	// darker on the far side, and a lower hex lies in the shadow of a higher one between it and the sun.
	float scale = clamp(hex_px / 150.0, 0.35, 1.0);
	float line = 0.0;
	float shadow = 0.0;
	float light = 1.0;
	float high = height_of(number, on) * steps;
	for (int s = 0; s < 6; s++) {
		vec2 outward = vec2(cos(float(s) * 1.0471976), sin(float(s) * 1.0471976));
		float e = (0.5 - dot(off, outward)) * hex_px;
		if (e > max(40.0, 0.4 * hex_px)) continue;
		int other = number_of(h + PETALS[s + 1], on);
		float drop = high - height_of(other, on) * steps;
		float facing = dot(outward, sun);
		// Every land hex is a slightly raised tile, so even flat ground has a little bevel round its edge.
		if (land > 2) light *= 1.0 + facing * 0.16 * (1.0 - smoothstep(0.0, 0.07 * hex_px, e));
		if (drop > 0.0) {
			float slope = min(0.08 + 0.045 * drop, 0.32) * hex_px;
			light *= 1.0 + facing * min(0.3 + 0.08 * drop, 0.6) * (1.0 - smoothstep(0.0, slope, e));
		} else if (drop < 0.0 && facing > 0.0) {
			float cast = min(0.1 * -drop, 0.45) * hex_px * facing;
			light *= 1.0 - min(0.25 + 0.06 * -drop, 0.5) * (1.0 - smoothstep(0.0, cast, e));
		}
		if (e > 40.0) continue;
		int apart = 0; // how many levels up the two sides are still in different hexes
		for (int k = 1; k < on; k++) {
			if (up(number, k) == up(other, k)) break;
			apart = k;
		}
		if (on == 1) line = max(line, 0.5 * (1.0 - smoothstep(0.8, 1.9, e)));
		else if (apart == 0) line = max(line, 0.22 * (1.0 - smoothstep(0.2, 1.2, e)));
		else {
			float a = float(apart);
			float w = (1.0 + 1.25 * a) * scale;
			line = max(line, min(0.55 + 0.12 * a, 0.88) * (1.0 - smoothstep(w - 0.5, w + 0.7, e)));
			shadow = max(shadow, (0.1 + 0.05 * a) * (1.0 - smoothstep(w, w + (8.0 + 6.0 * a) * scale, e)));
		}
	}
	// Hexes only a few pixels across would be all border, so the borders fade out as they get that small.
	float seen = smoothstep(3.0, 10.0, hex_px);
	colour *= (1.0 - shadow * seen) * (1.0 - line * seen) * mix(1.0, light, seen);
	if (land > 2) colour *= 0.9 + 0.03 * clamp(height_of(number, on) / 1000.0, 0.0, 5.0); // high ground a little brighter

	// Rivers run from the middle of the hex to the middle of each side they cross, wider for bigger ones.
	if ((river & 63) != 0 && land > 2) {
		float wide = max(0.035 + 0.03 * float(river >> 6), 0.7 / hex_px);
		float near = 1.0;
		for (int s = 0; s < 6; s++) {
			if ((river & (1 << s)) == 0) continue;
			vec2 end = 0.5 * vec2(cos(float(s) * 1.0471976), sin(float(s) * 1.0471976));
			vec2 along = end * clamp(dot(off, end) / 0.25, 0.0, 1.0);
			near = min(near, length(off - along));
		}
		float water = (1.0 - smoothstep(wide - 0.6 / hex_px, wide + 0.6 / hex_px, near)) * smoothstep(2.0, 6.0, hex_px);
		colour = mix(colour, RIVER * (0.85 + 0.1 * light), water);
	}

	// A resource is a small marked stone off the middle of the hex.
	if (resource > 0 && on >= 3) { // above level 3 it's only the best one inside, which would be everywhere
		float r = max(0.08, 2.5 / hex_px);
		float d = length(off - vec2(0.2, -0.18));
		float seen_stone = smoothstep(4.0, 9.0, hex_px);
		colour = mix(colour, vec3(0.05), (1.0 - smoothstep(r, r + 1.2 / hex_px, d)) * seen_stone);
		colour = mix(colour, RESOURCE[resource], (1.0 - smoothstep(r - 1.5 / hex_px, r - 0.5 / hex_px, d)) * seen_stone);
	}

	// Which of the six sides is nearest, and how many pixels away? (For the hover and selection outlines.)
	int side = int(round(atan(off.y, off.x) / 1.0471976) + 6.0) % 6;
	float edge = (0.5 - dot(off, vec2(cos(float(side) * 1.0471976), sin(float(side) * 1.0471976)))) * hex_px;
	int next = number_of(h + PETALS[side + 1], on);

	if (hover.y > 0 && hover.y <= on) {
		if (up(number, on - hover.y) == hover.x) {
			colour = colour * 1.12 + 0.05;
			if (up(next, on - hover.y) != hover.x) colour = mix(vec3(1.0), colour, smoothstep(1.5, 2.8, edge));
		} else if (hover.y > 1 && up(number, on - hover.y + 1) == hover_parent) {
			colour = colour * 1.05 + 0.02;
			if (up(next, on - hover.y + 1) != hover_parent)
				colour = mix(mix(colour, vec3(1.0), 0.6), colour, smoothstep(1.0, 2.0, edge));
		}
	}
	if (selected.y > 0 && selected.y <= on && up(number, on - selected.y) == selected.x
			&& up(next, on - selected.y) != selected.x) {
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
		// Lay the flat map over the ball: straight out from the middle of the screen, measured along the ball's surface.
		float curve = from_middle < 0.001 ? 1.0 : asin(min(from_middle, 1.0)) / from_middle;
		vec2 spot = cam + p * curve * ball;
		spot -= times(centre(hex_at(over(spot, period))), period);
		float hex_px = px / ball / curve;
		colour = draw_level(spot, hex_px, level, TIME);
		if (fade > 0.0) colour = mix(colour, draw_level(spot, hex_px, level + 1, TIME), fade);
		// Sunlight from over our left shoulder, and a haze towards the horizon.
		float sun = dot(vec3(p, depth), normalize(vec3(-0.45, 0.45, 1.0)));
		colour *= 0.35 + 0.75 * smoothstep(-0.15, 0.85, sun);
		colour = mix(colour, vec3(0.45, 0.68, 0.95), pow(1.0 - depth, 3.0) * 0.55);
	}
	if (rim < 1.0) colour = mix(space(pixel, max(1.0, from_middle)), colour, rim);
	COLOR = vec4(colour, 1.0);
}
