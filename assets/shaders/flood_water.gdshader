// 洪水水体（S2_03 水闸）：用背景水图 far_02 当水面，按世界横坐标让水面上下起伏；
// 水图本身下边是毛边，往下用同色的水体补满（取两者里更不透明的那个，不会叠出深色带子）。
// 贴图的 UV 按整张图算；精灵的 region 比图高，超出部分全靠补的水体。
shader_type canvas_item;

uniform vec2 tex_size = vec2(3603.0, 2401.0);
// 精灵的左边在世界里的横坐标、精灵的缩放（算世界坐标用）
uniform float world_left = 0.0;
uniform vec2 sprite_scale = vec2(1.0, 1.0);
// 起伏的幅度（世界像素）
uniform float wave_amp = 2.6;
uniform float wave_time = 0.0;
// 补的水体：颜色（带透明度）、从贴图第几行开始补、多少行内补满
uniform vec4 body_color : source_color = vec4(0.219, 0.502, 0.709, 0.474);
uniform float fill_from = 2010.0;
uniform float fill_ramp = 150.0;

void fragment() {
	vec4 vc = COLOR;
	vec2 px = UV * tex_size;
	float wx = world_left + px.x * sprite_scale.x;
	float dy_world = wave_amp * (0.62 * sin(wx * 0.0105 + wave_time * 1.55) + 0.38 * sin(wx * 0.027 - wave_time * 2.15 + 1.7));
	float sy = px.y - dy_world / sprite_scale.y;
	vec4 c = vec4(0.0);
	if (sy >= 0.0 && sy <= tex_size.y) c = texture(TEXTURE, vec2(UV.x, sy / tex_size.y));
	float fill = smoothstep(fill_from, fill_from + fill_ramp, sy) * body_color.a;
	float a = max(c.a, fill);
	vec3 rgb = a > 0.0 ? mix(body_color.rgb, c.rgb, c.a / a) : c.rgb;
	COLOR = vec4(rgb, a) * vc;
}
