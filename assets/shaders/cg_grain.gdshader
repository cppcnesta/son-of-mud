// 动画 CG 用：胶片颗粒。按「叠加」混合把噪点压在已经画好的画面上，每秒换 12 次。
shader_type canvas_item;

uniform float amount : hint_range(0.0, 1.0) = 0.09;
uniform sampler2D screen_tex : hint_screen_texture, filter_linear;

float hash(vec2 p) {
	return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

void fragment() {
	vec3 b = texture(screen_tex, SCREEN_UV).rgb;
	float n = hash(floor(FRAGCOORD.xy / 1.5) + floor(TIME * 12.0) * vec2(37.0, 17.0));
	vec3 o = mix(2.0 * b * n, 1.0 - 2.0 * (1.0 - b) * (1.0 - n), step(0.5, b));
	COLOR = vec4(mix(b, o, amount), 1.0);
}
