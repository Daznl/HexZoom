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

uniform ivec4 reach;           // how far each level's texture goes from its middle
// Red is the land. Green and blue are the hex's number.
uniform sampler2D land1 : filter_nearest, repeat_disable;
uniform sampler2D land2 : filter_nearest, repeat_disable;
uniform sampler2D land3 : filter_nearest, repeat_disable;
uniform sampler2D land4 : filter_nearest, repeat_disable;
uniform sampler2DArray art : filter_linear_mipmap, repeat_disable;

const float ROOT7 = 2.6457513;
const vec2 ZOOM = vec2(2.5, 0.8660254);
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

// A hex's land and number.
ivec2 hex_info(ivec2 h, int on) {
	int far = reach[on - 1];
	ivec2 t = clamp(h + ivec2(far), ivec2(0), ivec2(2 * far));
	vec3 texel;
	if (on == 1) texel = texelFetch(land1, t, 0).rgb;
	else if (on == 2) texel = texelFetch(land2, t, 0).rgb;
	else if (on == 3) texel = texelFetch(land3, t, 0).rgb;
	else texel = texelFetch(land4, t, 0).rgb;
	ivec3 bytes = ivec3(texel * 255.0 + 0.5);
	return ivec2(bytes.r, bytes.g + bytes.b * 256);
}

int number_of_ancestor(ivec2 h, int from, int to) {
	for (int i = from; i > to; i--) h = parent_of(h);
	return hex_info(h, to).y;
}

vec3 draw_level(vec2 p, float hex_px, int on, float seconds) {
	vec2 turn = vec2(1.0, 0.0);
	for (int i = 1; i < on; i++) {
		p = times(p, ZOOM);
		turn = times(turn, ZOOM / ROOT7);
		hex_px /= ROOT7;
	}
	ivec2 h = hex_at(p);
	vec2 off = p - centre(h);
	ivec2 info = hex_info(h, on);
	int land = min(info.x, 11);

	// Each level's grid is turned, but the art is turned back so mountains point north.
	vec2 up = times(off, vec2(turn.x, -turn.y));
	vec2 uv = vec2(0.5) + vec2(up.x, -up.y * 0.883) * 0.84;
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
		if (number_of_ancestor(h, on, hover.y) == hover.x) {
			colour = colour * 1.12 + 0.05;
			if (number_of_ancestor(next, on, hover.y) != hover.x) colour = mix(vec3(1.0), colour, smoothstep(1.5, 2.8, edge));
		} else if (hover.y > 1 && number_of_ancestor(h, on, hover.y - 1) == hover_parent) {
			colour = colour * 1.05 + 0.02;
			if (number_of_ancestor(next, on, hover.y - 1) != hover_parent)
				colour = mix(mix(colour, vec3(1.0), 0.6), colour, smoothstep(1.0, 2.0, edge));
		}
	}
	if (selected.y > 0 && selected.y <= on && number_of_ancestor(h, on, selected.y) == selected.x
			&& number_of_ancestor(next, on, selected.y) != selected.x) {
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
