// 动画 CG 用：移焦时把图层糊掉。radius 是贴图像素，0 就是不糊。
// 圆盘里取 24 个点平均（按透明度加权，边缘不会发黑）。
shader_type canvas_item;

uniform float radius = 0.0;

void fragment() {
	if (radius < 0.01) {
		COLOR = texture(TEXTURE, UV) * COLOR;
	} else {
		vec4 sum = vec4(0.0);
		for (int i = 0; i < 24; i++) {
			float r = sqrt((float(i) + 0.5) / 24.0);
			float a = float(i) * 2.39996;
			vec4 c = texture(TEXTURE, UV + vec2(cos(a), sin(a)) * r * radius * TEXTURE_PIXEL_SIZE);
			sum += vec4(c.rgb * c.a, c.a);
		}
		vec4 avg = sum / 24.0;
		COLOR = vec4(avg.a > 0.0001 ? avg.rgb / avg.a : vec3(0.0), avg.a) * COLOR;
	}
}
