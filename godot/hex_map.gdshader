shader_type canvas_item;
// Works out which hex each pixel of the planet is in, so zooming is smooth and no hex ever needs its own node.
// Every hex is a column standing up from the ball to its real height. Each pixel's line of sight is followed in from above
// the highest peak until it runs into the top or the side of one. main.gd's pick() does the same to find what's under the mouse.
//
// Space is measured in level 1 hexes from the ball's centre. +z comes out through cam (see below), +y is away from us when
// the view is tilted, and +x is to the right.

uniform vec2 size = vec2(1280.0, 800.0);
uniform float px = 300.0;      // the ball's radius in pixels
uniform float ball = 2.0;      // the ball's radius in level 1 hexes
uniform vec2 cam;              // the spot on the map at the top of +z. Level 1 hexes, +y is north.
uniform float tilt = 0.0;      // how far the view leans over from looking straight down, in radians
uniform vec2 turn = vec2(1.0, 0.0); // how far it's turned round: cosine and sine
uniform float pivot = 1.0;     // the point in the middle of the screen: 0 is the ball's centre, 1 its surface at cam
uniform float lift = 0.0001;   // how far out a metre of height is
uniform float tallest = 9000.0; // the highest and lowest tops on this level, in metres
uniform float lowest = 0.0;
uniform vec2 period = vec2(10.0, 0.0); // how far apart copies of the map are

uniform int level = 1;
uniform int samples = 4;       // looks per pixel, 1 to 4
uniform ivec2 hover;           // hex number, level. Level 0 means none.
uniform int hover_parent = -1;
uniform ivec2 selected;

uniform int radius = 5;         // rings of level 1 hexes round hex 0
uniform ivec2 period_hex = ivec2(6, 5); // period as a level 1 hex
// Every hex, by number: hex n is at (n % 2048, n / 2048). landN is its land. In extraN, red is its river (bits 0-5 the
// sides it runs through, bits 6-7 how big) and green its resource (bits 0-3), how much sand is on the shore (4-5) and how big the
// waves are (6-7), from 0 to 3. In heightN, red and green are the low and high
// bytes of the height of its surface in metres, and alpha is above 0 if that is below the sea.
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
// For each level 2 hex, how high the tallest top in and around it reaches, packed the same way. Above that there's only air.
uniform sampler2D roofs : filter_nearest, repeat_disable;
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
// The outlines round the level 1 and level 2 hexes the mouse is in. No land is these colours.
const vec3 FAMILY[2] = { vec3(1.0, 0.3, 0.1), vec3(0.74, 0.42, 1.0) };
const vec3 RIVER = vec3(0.2, 0.47, 0.86);
const vec3 STREAM = vec3(0.42, 0.72, 0.98); // paler, as it's thin and has to show on dark rock
const float RIVER_WIDE[4] = { 0.027, 0.04, 0.07, 0.105 }; // half as wide as a stream, river, big river and great river, in hexes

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

// Its river, and its resource and shore.
ivec2 extra_of(int number, int on) {
	ivec2 t = ivec2(number % WIDE, number / WIDE);
	vec2 v;
	if (on == 1) v = texelFetch(extra1, t, 0).rg;
	else if (on == 2) v = texelFetch(extra2, t, 0).rg;
	else if (on == 3) v = texelFetch(extra3, t, 0).rg;
	else v = texelFetch(extra4, t, 0).rg;
	return ivec2(v * 255.0 + 0.5);
}

float metres(vec4 v) { return floor(v.r * 255.0 + 0.5) + floor(v.g * 255.0 + 0.5) * 256.0 - (v.a > 0.5 ? 65536.0 : 0.0); }

// Metres above sea level of the surface: the ground, or the water on it.
float height_of(int number, int on) {
	ivec2 t = ivec2(number % WIDE, number / WIDE);
	vec4 v;
	if (on == 1) v = texelFetch(height1, t, 0);
	else if (on == 2) v = texelFetch(height2, t, 0);
	else if (on == 3) v = texelFetch(height3, t, 0);
	else v = texelFetch(height4, t, 0);
	return metres(v);
}

int up(int number, int levels) {
	for (int i = 0; i < levels; i++) number /= 7;
	return number;
}

// Which spot on the map a point in space is over: straight out from cam, measured along the ball's surface.
vec2 spot_of(vec3 at) {
	float out_by = length(at.xy);
	float angle = atan(out_by, at.z);
	return cam + times(at.xy * (out_by < 1e-5 ? 1.0 / at.z : angle / out_by), turn) * ball;
}

// How far along a line it first meets a ball of some size round the centre, or last leaves it. Far off if it never does.
float meets(vec3 from, vec3 way, float size_of, float which) {
	float b = dot(from, way);
	float far = length(from);
	float under = b * b - (far - size_of) * (far + size_of);
	return under < 0.0 ? 1e9 : -b + which * sqrt(under);
}

struct Hit {
	bool any;
	bool wall;    // the side of a column, not its top
	float along;  // how far along the line
	ivec2 hex;    // on the shown level's grid
	int number;
	vec2 off;     // from the middle of the hex, in hexes of this level
};

// How far along a line leaves the hex it's in, as a share of the way to a spot so far over. At most 1.
float leaves(vec2 off, vec2 over_there) {
	float share = 1.0;
	for (int s = 0; s < 6; s++) {
		vec2 outward = vec2(cos(float(s) * 1.0471976), sin(float(s) * 1.0471976));
		float speed = dot(over_there, outward);
		if (speed > 1e-5) share = min(share, max(0.0, 0.5 - dot(off, outward)) / speed);
	}
	return share;
}

// Follows a line through the columns until it runs into one, going from each hex straight to the next one it crosses.
// most is how many moves it may take: if that might not get it to the end, it makes longer ones and misses some corners.
// grid turns level 1 hexes into this level's, and copy is how far over the copy of the map we're looking at is.
Hit follow(vec3 from, vec3 way, float far, float hex_wide, int most, int on, vec2 grid, vec2 copy) {
	float shortest = far / hex_wide * 2.2 < float(most) ? 0.0 : far / float(most);
	Hit hit;
	hit.any = false;
	hit.wall = false;
	hit.along = 0.0;
	for (int i = 0; i <= most; i++) {
		vec3 at = from + way * hit.along;
		vec2 here = spot_of(at) - copy;
		if (on > 2) {
			// High above everything nearby, it can go straight to the next level 2 hex, or down to the highest top in this one.
			vec2 wide_spot = times(here, ZOOM);
			ivec2 wide_hex = hex_at(wide_spot);
			int number = number_of(wide_hex, 2);
			float roof = ball + (metres(texelFetch(roofs, ivec2(number % WIDE, number / WIDE), 0)) + 5.0) * lift;
			if (length(at) > roof) {
				vec2 wide_over = times(spot_of(at + way / ROOT7) - copy, ZOOM) - wide_spot;
				float next = hit.along + max((leaves(wide_spot - centre(wide_hex), wide_over) + 0.002) / ROOT7, shortest);
				float down = meets(from, way, roof, -1.0);
				if (down < 1e8 && down > hit.along) next = min(next, down + 0.001 * hex_wide);
				if (next >= far) return hit;
				hit.along = next;
				continue;
			}
		}
		vec2 spot = times(here, grid);
		hit.hex = hex_at(spot);
		hit.off = spot - centre(hit.hex);
		hit.number = number_of(hit.hex, on);
		float top = ball + height_of(hit.number, on) * lift;
		if (length(at) <= top) { // it's already below the top, so it came in through the side
			hit.any = true;
			hit.wall = i > 0;
			return hit;
		}
		// Where does it leave this hex? Over such a short way the map is as good as flat.
		vec2 over_there = times(spot_of(at + way * hex_wide) - copy, grid) - spot;
		float next = min(hit.along + max((leaves(hit.off, over_there) + 0.004) * hex_wide, shortest), far);
		if (length(from + way * next) <= top) { // it comes down on the top before then
			float exact = meets(from, way, top, -1.0);
			hit.any = true;
			hit.along = exact < 1e8 ? clamp(exact, hit.along, next) : next;
			hit.off = times(spot_of(from + way * hit.along) - copy, grid) - centre(hit.hex);
			return hit;
		}
		if (next >= far) return hit;
		hit.along = next;
	}
	return hit;
}

int side_of(vec2 off) { return int(round(atan(off.y, off.x) / 1.0471976) + 6.0) % 6; }
vec2 side_way(int side) { return vec2(cos(float(side) * 1.0471976), sin(float(side) * 1.0471976)); }

bool inside(int number, int on, ivec2 hex) { return hex.y > 0 && hex.y <= on && up(number, on - hex.y) == hex.x; }

// Is this hex in the same level k hex as the one under the mouse?
bool related(int number, int on, int k) { return hover.y >= k && on >= k && up(number, on - k) == up(hover.x, hover.y - k); }

// The outlines of the level 1 and level 2 hexes the mouse is in. Both sides of a border draw half of it, so a hex standing
// in front of one side doesn't hide it. Where the two share a border, level 2's goes just inside level 1's, so both are
// whole. e is how many pixels away the border between number and other is.
vec3 outline(vec3 colour, int number, int other, int on, float e, float hex_px) {
	float scale = clamp(hex_px / 60.0, 0.6, 1.3);
	float from = 0.0;
	for (int k = 1; k <= min(2, hover.y - 1); k++) {
		bool ours = related(number, on, k);
		if (ours == related(other, on, k) || (from > 0.0 && !ours)) continue;
		float to = from + (k == 1 ? 3.2 : 2.4) * scale;
		float past = smoothstep(from - 0.5, from + 0.5, e + (from > 0.0 ? 0.0 : 1.0));
		colour = mix(colour, vec3(0.03), past * 0.7 * (1.0 - smoothstep(to + 0.8, to + 2.2, e))); // a dark rim
		colour = mix(colour, FAMILY[k - 1], past * (1.0 - smoothstep(to - 0.5, to + 0.5, e)));
		from = to;
	}
	return colour;
}

float speck(vec2 at) { return fract(sin(dot(at, vec2(127.1, 311.7))) * 43758.5453); }

// Smooth noise from 0 to 1, with bumps about 1 across.
float noise(vec2 at) {
	vec2 box = floor(at);
	vec2 f = at - box;
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(speck(box), speck(box + vec2(1.0, 0.0)), f.x), mix(speck(box + vec2(0.0, 1.0)), speck(box + vec2(1.0, 1.0)), f.x), f.y);
}

// The sea, and the beach along either side of the line between sea and land. A sea hex knows how much sand and how big the waves are;
// near a border those blend into the next hex's, and so does the colour of the water, so nothing changes suddenly
// from hex to hex. covered is how much of what's here is sand.
vec3 draw_shore(vec3 colour, ivec2 h, vec2 off, int land, int own, float high, int lands[6], int shores[6], float hex_px, float seconds, out float covered) {
	covered = 0.0;
	bool sea = land <= 2;
	if (hex_px > 90.0) { // close up it's drawn in the same pixels as the art
		vec2 pixels = vec2(62.72, 54.3);
		off = (floor(off * pixels) + 0.5) / pixels;
	}
	float shore = 9.0; // how far it is to the line between land and sea, in hexes
	float all = sea ? 1.0 : 0.0001;
	float sand = sea ? float(own & 3) : 0.0;
	float waves = sea ? float(own >> 2) : 0.0;
	vec3 water = sea ? BASE[land] : vec3(0.0);
	for (int s = 0; s < 6; s++) {
		vec2 outward = side_way(s);
		float e = 0.5 - dot(off, outward);
		if (e > 0.5) continue;
		bool wet = lands[s] <= 2;
		if (wet != sea) shore = min(shore, length(vec2(e, max(0.0, abs(dot(off, vec2(-outward.y, outward.x))) - 0.288675))));
		if (!wet) continue;
		float share = max(0.0, 1.0 - e / 0.5);
		if (!sea) share *= share;
		all += share;
		sand += share * float(shores[s] & 3);
		waves += share * float(shores[s] >> 2);
		water += share * BASE[lands[s]];
	}
	if (sea) colour += water / all - BASE[land];
	if (shore > 0.5) return colour;
	sand /= all;
	waves /= all * 3.0;

	vec2 spot = centre(h) + off;
	float ragged = noise(spot * 4.0) - 0.5;
	float fine = 0.6 / hex_px; // softens edges by a pixel
	vec3 dry = BASE[3] * (0.97 + 0.06 * speck(floor(spot * 63.0)));
	if (!sea) {
		if (high >= 40.0 || land == 3) return colour; // the top of a cliff, or sand already
		float wide = 0.17 * min(sand, 1.0) + 0.1 * max(sand - 1.0, 0.0) + ragged * 0.12 * min(sand, 1.0);
		covered = 1.0 - smoothstep(wide - fine, wide + fine, shore);
		return mix(colour, dry, covered);
	}
	// The water's paler where it's shallow, beside the land.
	colour = mix(colour, BASE[2] * 1.06, 0.75 * (1.0 - smoothstep(0.05, 0.45, shore)));
	// Each wave runs a little way up the sand and back, leaving it wet.
	float wash = sin(seconds * 1.1 + noise(spot * 1.5) * 9.0);
	float beach = min(sand, 1.0) * (0.15 + ragged * 0.12) + 0.05 * max(sand - 1.0, 0.0);
	float edge = beach - min(sand, 1.0) * (0.015 + 0.03 * waves) * (0.5 + 0.5 * wash);
	float moving = smoothstep(14.0, 34.0, hex_px);
	float d = shore - edge;
	if (beach > 0.0) {
		float wet = smoothstep(edge - 0.055 - fine, edge - 0.02, shore);
		covered = 1.0 - smoothstep(-fine, fine, d);
		colour = mix(colour, dry * mix(1.0, 0.8, wet), covered);
	}
	// Foam: the edge of the water, and behind it lines of waves rolling in, longer and whiter where the waves are big.
	float reach = 0.12 + 0.33 * waves;
	float roll = fract(d / 0.15 + seconds * 0.22 + noise(spot * 2.0) * 0.9);
	float line = smoothstep(0.0, 0.1, roll) * (1.0 - smoothstep(0.14, 0.34, roll));
	float broken = smoothstep(0.34, 0.55, noise(spot * vec2(6.0, 6.0) + vec2(seconds * 0.05, 0.0)));
	float foam = line * broken * (1.0 - smoothstep(reach * 0.4, reach, d)) * (0.25 + 0.65 * waves);
	float lip = (0.018 + 0.03 * waves) * (0.75 + 0.25 * wash) + (1.0 - min(sand, 1.0)) * 0.04 * waves * (0.5 + 0.5 * sin(seconds * 1.7 + noise(spot * 3.0) * 12.0));
	foam = max(foam, (1.0 - smoothstep(lip - fine, lip + 0.02, d)) * (0.45 + 0.5 * waves));
	foam *= smoothstep(-fine, fine, d) * moving * (1.0 - covered);
	return mix(colour, vec3(0.96, 0.99, 1.0), foam);
}

// The top of a column. sun is the way to the sun across this level's grid, and shade how much of its light gets here.
vec3 draw_top(ivec2 h, vec2 off, int number, float hex_px, int on, vec2 sun, float shade, float slant, float seconds) {
	int land = min(land_of(number, on), LANDS - 1);
	ivec2 extra = extra_of(number, on);
	int river = extra.x;
	int resource = min(extra.y & 15, 10);

	// The art turns with its hex, as in the original: each level is the one above turned 19.1 degrees, pictures and all.
	// The art fills its square with a hexagon squashed to fit, so stretch it back to a regular one.
	vec2 uv = vec2(0.5) + vec2(off.x, -off.y * 0.866) * 0.98;
	float lod = max(0.0, log2(256.0 / (hex_px * sqrt(max(slant, 0.1)))));
	vec4 picture = textureLod(art, vec3(uv, float(land)), lod);
	vec3 colour = mix(BASE[land], picture.rgb, picture.a);
	float high = height_of(number, on);
	int others[6];
	int lands[6];
	int shores[6];
	bool mixed = false; // whether the water changes near here, or there's a shore
	bool coast = false;
	for (int s = 0; s < 6; s++) {
		others[s] = number;
		lands[s] = land;
		shores[s] = 0;
		if ((0.5 - dot(off, side_way(s))) * hex_px > max(40.0, 0.52 * hex_px)) continue; // too far off to matter
		others[s] = number_of(h + PETALS[s + 1], on);
		lands[s] = min(land_of(others[s], on), LANDS - 1);
		if (lands[s] == land) continue;
		if ((lands[s] <= 2) != (land <= 2)) coast = true;
		else if (land <= 2) mixed = true;
	}
	if (coast) {
		for (int s = 0; s < 6; s++) if (lands[s] <= 2) shores[s] = extra_of(others[s], on).y >> 4;
	}
	// Each hex is a slightly different shade. Less so for water, so the sea looks like one thing.
	colour *= 1.0 + (land > 2 ? 0.12 : 0.04) * (fract(sin(float(number) * 12.9898) * 43758.5453) - 0.5);
	float covered = 0.0; // by sand
	if (coast || mixed) colour = draw_shore(colour, h, off, land, extra.y >> 4, high, lands, shores, hex_px, seconds, covered);

	// Borders show the family tree. Every side is checked, not just the nearest, so corners where a thin border meets
	// a thick one come out right. Hexes with the same parent get a faint line. Where the parents differ, the border is
	// thicker the further up the two sides stay different, with a soft shadow inside it so each family reads as a tile.
	float scale = clamp(hex_px / 150.0, 0.35, 1.0);
	float line = 0.0;
	float shadow = 0.0;
	float light = 1.0;
	float hex_wide = pow(ROOT7, -float(on - 1)); // in level 1 hexes
	for (int s = 0; s < 6; s++) {
		vec2 outward = side_way(s);
		float e = (0.5 - dot(off, outward)) * hex_px;
		if (e > max(40.0, 0.4 * hex_px)) continue;
		int other = others[s];
		float drop = (high - height_of(other, on)) * lift / hex_wide; // in hexes
		// Every land hex has a little bevel round its edge, lit on the side facing the sun, so even flat ground reads as tiles.
		// It's stronger above a drop. At the foot of a higher neighbour it's a little darker, as less sky shines in there.
		if (land > 2) light *= 1.0 + dot(outward, sun) * (0.16 + 0.2 * min(max(drop, 0.0), 1.0)) * (1.0 - smoothstep(0.0, 0.07 * hex_px, e));
		if (drop < 0.0) light *= 1.0 - min(-drop, 1.0) * 0.35 * (1.0 - smoothstep(0.0, min(-drop, 1.0) * 0.4 * hex_px, e));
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
	line *= 1.0 - 0.75 * covered; // sand lies over them
	shadow *= 1.0 - covered;
	light = mix(light, 1.0, 0.7 * covered);
	colour *= (1.0 - shadow * seen) * (1.0 - line * seen) * mix(1.0, light, seen);
	if (land > 2) colour *= 0.9 + 0.03 * clamp(high / 1000.0, 0.0, 5.0); // high ground a little brighter

	// Rivers run from the middle of the hex to the middle of each side they cross, wider for bigger ones. In the sea only across the beach.
	if ((river & 63) != 0 && (land > 2 || covered > 0.0)) {
		float wide = max(RIVER_WIDE[river >> 6], 0.7 / hex_px);
		float near = 1.0;
		for (int s = 0; s < 6; s++) {
			if ((river & (1 << s)) == 0) continue;
			vec2 end = 0.5 * side_way(s);
			vec2 along = end * clamp(dot(off, end) / 0.25, 0.0, 1.0);
			near = min(near, length(off - along));
		}
		float water = (1.0 - smoothstep(wide - 0.6 / hex_px, wide + 0.6 / hex_px, near)) * (river < 64 ? smoothstep(4.0, 12.0, hex_px) : smoothstep(2.0, 6.0, hex_px));
		if (land <= 2) water *= covered;
		colour = mix(colour, (river < 64 ? STREAM : RIVER) * (0.85 + 0.1 * light), water);
	}

	// A resource is a small marked stone off the middle of the hex.
	if (resource > 0 && on >= 3) { // above level 3 it's only the best one inside, which would be everywhere
		float r = max(0.08, 2.5 / hex_px);
		float d = length(off - vec2(0.2, -0.18));
		float seen_stone = smoothstep(4.0, 9.0, hex_px);
		colour = mix(colour, vec3(0.05), (1.0 - smoothstep(r, r + 1.2 / hex_px, d)) * seen_stone);
		colour = mix(colour, RESOURCE[resource], (1.0 - smoothstep(r - 1.5 / hex_px, r - 0.5 / hex_px, d)) * seen_stone);
	}
	colour *= mix(0.58, 1.0, shade);

	// Which of the six sides is nearest, and how many pixels away? (For the hover and selection outlines.)
	int side = side_of(off);
	float edge = (0.5 - dot(off, side_way(side))) * hex_px;
	int next = others[side];

	if (hover.y > 1) {
		for (int s = 0; s < 6; s++) {
			float e = (0.5 - dot(off, side_way(s))) * hex_px;
			if (e < 10.0) colour = outline(colour, number, others[s], on, e, hex_px);
		}
	}
	if (inside(number, on, hover)) {
		colour = colour * 1.12 + 0.05;
		if (!inside(next, on, hover)) colour = mix(vec3(1.0), colour, smoothstep(1.5, 2.8, edge));
	} else if (hover.y > 1 && inside(number, on, ivec2(hover_parent, hover.y - 1))) {
		colour = colour * 1.05 + 0.02;
		if (!inside(next, on, ivec2(hover_parent, hover.y - 1)))
			colour = mix(mix(colour, vec3(1.0), 0.6), colour, smoothstep(1.0, 2.0, edge));
	} else if (hover.y > 2 && related(number, on, hover.y - 2)) { // cousins: the same, but fainter
		colour = colour * 1.04 + 0.015;
		if (up(number, 1) != up(next, 1) && related(next, on, hover.y - 2)) colour = mix(mix(colour, vec3(1.0), 0.35), colour, smoothstep(1.0, 2.0, edge));
	}
	if (inside(number, on, selected) && !inside(next, on, selected)) {
		float glow = 0.8 + 0.2 * sin(seconds * 4.0);
		colour = mix(vec3(1.0, 0.82, 0.25) * glow, colour, smoothstep(2.5, 4.0, edge));
	}
	return colour;
}

// The side of a column: bare earth and rock in layers, with the land's own colour hanging over the top of it.
vec3 draw_wall(ivec2 h, vec2 off, int number, float metres, float hex_px, int on, float upright, float seconds) {
	int land = min(land_of(number, on), LANDS - 1);
	int side = side_of(off);
	float top = height_of(number, on);
	float below = (top - metres) * lift * pow(ROOT7, float(on - 1)); // how far down from the top, in hexes
	int other = number_of(h + PETALS[side + 1], on);
	float foot = (metres - height_of(other, on)) * lift * pow(ROOT7, float(on - 1));
	vec3 rock = mix(vec3(0.46, 0.36, 0.27), vec3(0.47, 0.45, 0.44), smoothstep(800.0, 3200.0, metres));
	if (land == 3 || land == 4) rock = vec3(0.72, 0.54, 0.33);
	else if (land == 11) rock = mix(rock, vec3(0.68, 0.8, 0.88), 0.75);
	else if (land <= 2) rock = BASE[land] * 0.9;
	// Layers of rock, the same height all over the planet.
	float layer = metres / 180.0;
	float clear = clamp(180.0 * lift * px / ball * upright / 5.0, 0.0, 1.0); // they blur together when they get thin
	rock *= 1.0 + (0.16 * fract(sin(floor(layer) * 78.233) * 43758.5453) - 0.08) * clear;
	vec3 colour = mix(BASE[land] * 0.8, rock, smoothstep(0.05, 0.11, below));
	colour *= 0.94 + 0.12 * fract(sin(float(number) * 12.9898) * 43758.5453);
	float seen = smoothstep(3.0, 10.0, hex_px);
	colour *= 1.0 - 0.35 * seen * (1.0 - smoothstep(0.0, 0.25, foot)); // darker at the foot

	// A river that crosses this side falls down it.
	int river = extra_of(number, on).x;
	float across = dot(off, vec2(-side_way(side).y, side_way(side).x));
	if ((river & (1 << side)) != 0 && land > 2) {
		float wide = max(RIVER_WIDE[river >> 6], 0.7 / hex_px);
		float streak = 0.5 + 0.5 * sin(across * 160.0 + sin(below * 9.0 - seconds * 5.0) * 1.5);
		colour = mix(colour, mix(river < 64 ? STREAM : RIVER, vec3(0.8, 0.9, 1.0), 0.25 + 0.3 * streak),
			(1.0 - smoothstep(wide - 0.6 / hex_px, wide + 0.6 / hex_px, abs(across))) * (river < 64 ? smoothstep(4.0, 12.0, hex_px) : smoothstep(2.0, 6.0, hex_px)));
	}
	// Dark lines down the corners and along the top.
	float corner = (0.2887 - abs(across)) * hex_px;
	colour *= 1.0 - 0.4 * seen * (1.0 - smoothstep(0.3, 1.3, corner));
	colour *= 1.0 - 0.35 * seen * (1.0 - smoothstep(0.3, 1.3, below * hex_px * upright));
	if (inside(number, on, hover)) colour = colour * 1.12 + 0.05;
	if (hover.y > 1) colour = outline(colour, number, other, on, below * hex_px * upright, hex_px);
	if (inside(number, on, selected)) colour = mix(colour, vec3(1.0, 0.82, 0.25), 0.25);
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

vec3 look(vec2 pixel, float seconds) {
	vec2 p = (pixel - size * 0.5) / px * ball;
	p.y = -p.y;
	vec3 to_us = vec3(0.0, -sin(tilt), cos(tilt));
	vec3 upward = vec3(0.0, cos(tilt), sin(tilt));
	vec3 from = vec3(p.x, 0.0, ball * pivot) + upward * p.y;
	float from_middle = length(vec2(p.x, p.y + ball * pivot * sin(tilt))) / ball;
	vec3 nothing = space(pixel, max(1.0, from_middle));

	float outer = ball + (tallest + 1.0) * lift;
	float start = meets(from, -to_us, outer, -1.0);
	if (start > 1e8) return nothing;
	float far = min(meets(from, -to_us, ball + lowest * lift - 1e-5, -1.0), meets(from, -to_us, outer, 1.0)) - start;
	from -= to_us * start;

	vec2 grid = vec2(1.0, 0.0); // this level's grid is level 1's, stretched and turned
	for (int i = 1; i < level; i++) grid = times(grid, ZOOM);
	float hex_wide = 1.0 / length(grid);
	vec2 copy = times(centre(hex_at(over(spot_of(from - to_us * far), period))), period);

	Hit hit = follow(from, -to_us, far, hex_wide, 220, level, grid, copy);
	if (!hit.any) return nothing;

	vec3 at = from - to_us * hit.along;
	float high = length(at);
	vec3 ground = at / high; // straight up from here
	float facing = dot(ground, to_us);
	// Hexes are drawn wider than they are far from cam, since the flat map has to stretch to go round the ball.
	float angle = atan(length(at.xy), at.z);
	float hex_px = px / ball * hex_wide * (angle < 0.001 ? 1.0 : clamp(sin(angle) / angle, 0.1, 1.0));

	// The sun is always over our left shoulder, so shadows fall the same way everywhere.
	vec3 left = vec3(-0.86, 0.5, 0.0);
	vec3 level_left = normalize(left - ground * dot(left, ground));
	vec3 sun = normalize(level_left + ground * 0.95);
	vec2 sun_flat = normalize(times(times(left.xy, turn), grid));

	// Is anything between here and the sun?
	vec3 outward = ground;
	if (hit.wall) {
		vec2 way = side_way(side_of(hit.off));
		way = over(over(way, grid), turn) * length(grid);
		vec3 across = vec3(way, 0.0);
		outward = normalize(across - ground * dot(across, ground));
	}
	float shade = clamp(dot(outward, sun) * 4.0, 0.0, 1.0);
	float small = smoothstep(2.5, 6.0, hex_px);
	if (shade > 0.0 && small > 0.0) {
		vec3 begin = at + (outward * 0.02 + sun * 0.01) * hex_wide;
		float until = (tallest * lift + ball - high) / dot(ground, sun);
		if (until > 0.0) {
			Hit block = follow(begin, sun, until, hex_wide, 60, level, grid, copy);
			if (block.any) shade = 0.0;
		}
	}
	shade = mix(1.0, shade, small);

	vec3 colour;
	if (hit.wall) {
		colour = draw_wall(hit.hex, hit.off, hit.number, (high - ball) / lift, hex_px, level, sqrt(max(0.0, 1.0 - facing * facing)), seconds);
		colour *= 0.64 + 0.5 * max(0.0, dot(outward, sun)) * shade;
	} else colour = draw_top(hit.hex, hit.off, hit.number, hex_px, level, sun_flat, shade, facing, seconds);

	// The ball as a whole is lit the same way, with a haze towards the horizon.
	vec3 seen_from_here = vec3(ground.x, dot(ground, upward), facing);
	float day = dot(seen_from_here, normalize(vec3(-0.45, 0.45, 1.0)));
	colour *= 0.35 + 0.75 * smoothstep(-0.15, 0.85, day);
	return mix(colour, vec3(0.45, 0.68, 0.95), pow(1.0 - clamp(facing, 0.0, 1.0), 3.0) * 0.55);
}

void fragment() {
	// Several looks per pixel smooth the edges of the columns. main.gd asks for fewer if the game runs slowly.
	const vec2 SPREAD[4] = { vec2(-0.125, -0.375), vec2(0.375, -0.125), vec2(-0.375, 0.125), vec2(0.125, 0.375) };
	vec3 colour = vec3(0.0);
	for (int i = 0; i < samples; i++) colour += look(UV * size + (samples == 1 ? vec2(0.0) : SPREAD[i]), TIME);
	COLOR = vec4(colour / float(samples), 1.0);
}
