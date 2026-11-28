// 切换形态的替身（S2_03 水闸演出）：从脚往上露出（reveal 0→1），交界处一道柔和的水光；
// invert 为真时反过来（只留交界线以上的部分，给被换掉的那个形态用）。tint 把颜色往水的颜色靠（化成水时用）。
// 帧图是一行的序列帧，UV.y 从帧顶 0 到帧底 1。
shader_type canvas_item;

uniform float reveal = 1.0;
uniform bool invert = false;
uniform float soft = 0.035;
uniform float glow = 0.0;
uniform vec4 glow_color : source_color = vec4(0.86, 0.97, 1.0, 1.0);
uniform float tint = 0.0;
uniform vec4 tint_color : source_color = vec4(0.392, 0.847, 0.937, 1.0);

void fragment() {
	vec4 vc = COLOR;
	vec4 c = texture(TEXTURE, UV);
	float line = 1.0 - reveal * (1.0 + 2.0 * soft) + soft;
	float m = smoothstep(line - soft, line + soft, UV.y);
	if (invert) m = 1.0 - m;
	c.rgb = mix(c.rgb, tint_color.rgb, clamp(tint, 0.0, 1.0) * 0.8);
	float g = glow * (1.0 - smoothstep(0.0, soft * 1.4, abs(UV.y - line)));
	c.rgb = mix(c.rgb, glow_color.rgb, g * 0.75);
	COLOR = vec4(c.rgb, c.a * m) * vc;
}
