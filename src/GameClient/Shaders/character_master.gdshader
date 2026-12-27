shader_type canvas_item;

// Master Character Shader (Mobile-ready, no Normal Map required)
// Supports: Hit Flash, HSV Teal/Cyan Robe Palette Swap (preserving skin/gold/hair), and simple Rim Light.

uniform float flash_amount : hint_range(0.0, 1.0) = 0.0;
uniform vec4 flash_color : source_color = vec4(1.0, 1.0, 1.0, 1.0);

uniform bool enable_palette_swap = false;
uniform float target_hue : hint_range(0.0, 1.0) = 0.98;
uniform float target_sat_mult : hint_range(0.0, 2.0) = 1.08;
uniform float target_val_mult : hint_range(0.0, 2.0) = 0.88;
uniform float robe_swap_strength : hint_range(0.0, 1.0) = 0.95;

uniform vec4 rim_color : source_color = vec4(0.55, 0.88, 1.0, 1.0);
uniform float rim_strength : hint_range(0.0, 2.0) = 0.45;

vec3 rgb2hsv(vec3 c) {
    vec4 K = vec4(0.0, -1.0 / 3.0, 2.0 / 3.0, -1.0);
    vec4 p = mix(vec4(c.bg, K.wz), vec4(c.gb, K.xy), step(c.b, c.g));
    vec4 q = mix(vec4(p.xyw, c.r), vec4(c.r, p.yzx), step(p.x, c.r));
    float d = q.x - min(q.w, q.y);
    float e = 1.0e-10;
    return vec3(abs(q.z + (q.w - q.y) / (6.0 * d + e)), d / (q.x + e), q.x);
}

vec3 hsv2rgb(vec3 c) {
    vec4 K = vec4(1.0, 2.0 / 3.0, 1.0 / 3.0, 3.0);
    vec3 p = abs(fract(c.xxx + K.xyz) * 6.0 - K.www);
    return c.z * mix(K.xxx, clamp(p - K.xxx, 0.0, 1.0), c.y);
}

void fragment() {
    vec4 tex = texture(TEXTURE, UV);
    vec3 col = tex.rgb;

    if (tex.a > 0.05) {
        if (enable_palette_swap) {
            vec3 hsv = rgb2hsv(col);
            // Smoothly mask teal/cyan robes (H ~0.40..0.65), excluding skin, gold trim, black hair & dark outlines.
            float h_mask = smoothstep(0.38, 0.43, hsv.x) * (1.0 - smoothstep(0.62, 0.68, hsv.x));
            float s_mask = smoothstep(0.14, 0.24, hsv.y);
            float v_mask = smoothstep(0.12, 0.20, hsv.z);
            float mask = h_mask * s_mask * v_mask;

            if (mask > 0.001) {
                vec3 swapped = hsv2rgb(vec3(
                    target_hue,
                    clamp(hsv.y * target_sat_mult, 0.0, 1.0),
                    clamp(hsv.z * target_val_mult, 0.0, 1.0)
                ));
                col = mix(col, swapped, mask * robe_swap_strength);
            }
        }

        // 4-neighbor alpha edge Rim Light (fast, mobile-friendly, no Normal Map)
        vec2 px = TEXTURE_PIXEL_SIZE;
        float a_up    = texture(TEXTURE, UV + vec2(0.0, -px.y)).a;
        float a_down  = texture(TEXTURE, UV + vec2(0.0,  px.y)).a;
        float a_left  = texture(TEXTURE, UV + vec2(-px.x, 0.0)).a;
        float a_right = texture(TEXTURE, UV + vec2( px.x, 0.0)).a;
        float edge = clamp(1.0 - min(min(a_up, a_down), min(a_left, a_right)), 0.0, 1.0);
        col += rim_color.rgb * (edge * rim_strength);

        // Hit Flash override
        col = mix(col, flash_color.rgb * 1.4, flash_amount);
    }

    COLOR = vec4(col, tex.a);
}
