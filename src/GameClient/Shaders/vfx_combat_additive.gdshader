shader_type canvas_item;
render_mode blend_add, unshaded;

uniform vec4 tint_color : source_color = vec4(0.22, 0.95, 1.0, 1.0);
uniform vec4 core_color : source_color = vec4(1.0, 1.0, 1.0, 1.0);
uniform float hdr_boost : hint_range(0.5, 3.0) = 1.65;
uniform float fade_alpha : hint_range(0.0, 1.0) = 1.0;
uniform float preserve_source_color : hint_range(0.0, 1.0) = 0.0;
uniform float black_cutoff_low : hint_range(0.0, 0.5) = 0.08;
uniform float black_cutoff_high : hint_range(0.05, 0.8) = 0.25;

void fragment() {
    vec4 tex = texture(TEXTURE, UV);
    float luma = dot(tex.rgb, vec3(0.299, 0.587, 0.114));
    float mask = smoothstep(black_cutoff_low, black_cutoff_high, luma);
    float core_t = smoothstep(0.55, 0.92, luma);
    vec3 ramp = mix(tint_color.rgb, core_color.rgb, core_t) * luma;
    vec3 preserved = tex.rgb * tint_color.rgb;
    vec3 base_rgb = mix(ramp, preserved, preserve_source_color);
    float alpha_out = mask * fade_alpha;
    COLOR = vec4(base_rgb * hdr_boost * alpha_out, alpha_out);
}
