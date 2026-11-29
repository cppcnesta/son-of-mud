// 血河 / 血池流动（S1_07 前景的血河、S1_02 地面层的血池）。
// 只动红色的部分（bloodness：红得比绿、蓝都明显的像素），石头、拱门、骨头这些不动；
// 血的轮廓不动：越靠近血的边缘流得越少，边上一圈保持原图。
// 做法：两层沿 flow_dir 慢慢平移的原图交替淡入淡出（每层每个周期只移 flow_distance 像素，再从头开始），
// 加一点顺着流向走的波纹扰动，看起来像一直在往前流。数值都按原图像素算（和缩放无关）。
// 半身陷进血里：同一张图再放一份在主角前面（BloodFront 节点，z 比主角高），打开 blood_only，只画血；
// clip_above_y 以上（全局 Y 更小）的部分不画，那里的血仍然只在主角后面。两份用同一套流动，看起来是同一片血。
shader_type canvas_item;

/// 流向（原图像素方向，y 向下）。S1_07 的血河顺着坡往左下；S1_02 的血池往左。
uniform vec2 flow_dir = vec2(-0.93, 0.37);
/// 一个周期流过多远（原图像素）。
uniform float flow_distance = 140.0;
/// 一个周期几秒。
uniform float period = 4.0;
/// 波纹扰动有多大（原图像素）。
uniform float wobble = 10.0;
/// 离边缘多远开始流（原图像素），边上这一圈保持原图。
uniform float edge = 24.0;
/// 多红才算血：红减去绿、蓝里大的那个，低于 red_min 不动，高于 red_max 完全流动。
uniform float red_min = 0.12;
uniform float red_max = 0.25;
/// 只画血（盖在主角前面的那一份用）：不是血的像素透明。
uniform bool blood_only = false;
/// 全局 Y 小于它（更高）的部分不画，只在 blood_only 时用。默认不裁。
uniform float clip_above_y = -100000.0;

varying vec2 world_pos;

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 0.0, 1.0)).xy;
}

float bloodness(vec4 c) {
	return c.a * smoothstep(red_min, red_max, c.r - max(c.g, c.b));
}

void fragment() {
	vec4 base = texture(TEXTURE, UV);
	COLOR = base;
	if (bloodness(base) > 0.0) {
		vec2 px = TEXTURE_PIXEL_SIZE;
		vec2 d = normalize(flow_dir);
		vec2 n = vec2(-d.y, d.x);

		// 离边缘多远：周围 6 个方向 edge 像素处，最不像血的那个
		float inner = 1.0;
		inner = min(inner, bloodness(texture(TEXTURE, UV + vec2(edge, 0.0) * px)));
		inner = min(inner, bloodness(texture(TEXTURE, UV + vec2(-edge, 0.0) * px)));
		inner = min(inner, bloodness(texture(TEXTURE, UV + vec2(0.0, edge) * px)));
		inner = min(inner, bloodness(texture(TEXTURE, UV + vec2(0.0, -edge) * px)));
		inner = min(inner, bloodness(texture(TEXTURE, UV + vec2(edge, edge) * 0.7 * px)));
		inner = min(inner, bloodness(texture(TEXTURE, UV - vec2(edge, edge) * 0.7 * px)));
		inner = clamp((inner - 0.5) * 2.0, 0.0, 1.0);
		inner *= inner;

		if (inner > 0.0) {
			// 波纹：坐标按原图像素的一半算（预览就是按这个尺度调的）
			vec2 p = UV / px * 0.5;
			float along = dot(p, d);
			float across = dot(p, n);
			float t = TIME;
			float w = sin(along * 0.045 - t * 2.2 + sin(across * 0.06) * 1.5)
					+ 0.5 * sin(along * 0.11 + across * 0.05 - t * 3.1);
			w *= wobble;

			vec3 sum = vec3(0.0);
			for (int i = 0; i < 2; i++) {
				float f = fract(t / period + float(i) * 0.5);
				float weight = 1.0 - abs(2.0 * f - 1.0);
				vec2 offset = (d * f * flow_distance - n * w) * inner;
				vec4 c = texture(TEXTURE, UV - offset * px);
				// 采样到血外面的就用原色，边缘不会被拖进别的颜色
				sum += (bloodness(c) > 0.5 ? c.rgb : base.rgb) * weight;
			}
			COLOR = vec4(sum, base.a);
		}
	}
	if (blood_only) {
		COLOR.a *= bloodness(base);
		if (world_pos.y < clip_above_y) COLOR.a = 0.0;
	}
}
