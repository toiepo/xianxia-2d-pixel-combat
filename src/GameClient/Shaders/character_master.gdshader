shader_type canvas_item;

// Master Character Shader (Mobile-ready, no Normal Map required)
// Supports: Hit Flash, HSV Teal/Cyan Robe Palette Swap (preserving skin/gold/hair), and simple Rim Light.

uniform float flash_amount : hint_range(0.0, 1.0) = 0.0;
uniform vec4 flash_color : source_color = vec4(1.0, 1.0, 1.0, 1.0);

uniform bool enable_palette_swap = false;
uniform int swap_mode = 0; // 0 = teal/cyan robes (sword_cultivator_01/dark_sword_01/Boss), 1 = white-silver robes + violet accents (thunder_spear_01)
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
            if (swap_mode == 2) {
                // Mode 2: lotus_fan_01 mirror swap — recolor lotus pink & jade ribbons to plum purple + obsidian/gold
                // while strictly protecting skin tones, black hair/outlines, and ivory robe (#F4EFE6).
                float dark_guard = smoothstep(0.18, 0.26, hsv.z);
                float ivory_guard = 1.0 - (1.0 - smoothstep(0.08, 0.14, hsv.y)) * smoothstep(0.76, 0.86, hsv.z);

                // Protect warm peach/tan skin tones (H ~0.04..0.13, moderate saturation, bright value).
                float skin_h = smoothstep(0.03, 0.06, hsv.x) * (1.0 - smoothstep(0.11, 0.15, hsv.x));
                float skin_mask = skin_h * smoothstep(0.14, 0.24, hsv.y) * smoothstep(0.45, 0.60, hsv.z);
                float not_skin = 1.0 - skin_mask;

                // Target 1: Lotus pink / magenta accents (H ~0.86..1.0 or 0.0..0.03, S >= 0.15).
                float pink_h = smoothstep(0.84, 0.90, hsv.x) + (1.0 - smoothstep(0.02, 0.05, hsv.x));
                float pink_mask = clamp(pink_h, 0.0, 1.0) * smoothstep(0.15, 0.23, hsv.y) * not_skin * dark_guard * ivory_guard;

                // Target 2: Jade green / teal ribbons & sash (H ~0.34..0.54, S >= 0.14) -> obsidian/gold trim.
                float jade_h = smoothstep(0.32, 0.37, hsv.x) * (1.0 - smoothstep(0.52, 0.57, hsv.x));
                float jade_mask = jade_h * smoothstep(0.13, 0.21, hsv.y) * not_skin * dark_guard * ivory_guard;

                if (pink_mask > 0.001) {
                    vec3 plum = hsv2rgb(vec3(
                        target_hue,
                        clamp(hsv.y * target_sat_mult, 0.18, 0.90),
                        clamp(hsv.z * target_val_mult, 0.14, 0.82)
                    ));
                    col = mix(col, plum, pink_mask * robe_swap_strength);
                }
                if (jade_mask > 0.001) {
                    float is_trim = smoothstep(0.62, 0.78, hsv.z);
                    vec3 gold = hsv2rgb(vec3(0.12, 0.72, clamp(hsv.z * 0.92, 0.35, 0.88)));
                    vec3 obsidian = hsv2rgb(vec3(0.76, 0.20, clamp(hsv.z * 0.42, 0.12, 0.44)));
                    col = mix(col, mix(obsidian, gold, is_trim * 0.65), jade_mask * robe_swap_strength);
                }
            } else if (swap_mode == 1) {
                // Mode 1: thunder_spear_01 mirror swap — recolor white/silver robes & violet accents
                // while strictly excluding warm skin tones and dark hair/outlines.
                float skin_hue = (1.0 - smoothstep(0.11, 0.16, hsv.x)) + smoothstep(0.92, 0.97, hsv.x);
                float skin_mask = clamp(skin_hue, 0.0, 1.0) * smoothstep(0.13, 0.22, hsv.y) * smoothstep(0.28, 0.40, hsv.z);
                float not_skin = 1.0 - skin_mask;
                float dark_guard = smoothstep(0.22, 0.30, hsv.z);

                // Target 1: White/silver robes & armor plates (low saturation, mid-high brightness).
                float robe_s = 1.0 - smoothstep(0.11, 0.18, hsv.y);
                float robe_v = smoothstep(0.32, 0.44, hsv.z);
                float robe_mask = robe_s * robe_v * not_skin * dark_guard;

                // Target 2: Violet/lavender ribbons, tassel & belt (H ~0.68..0.88, S >= 0.14).
                float violet_h = smoothstep(0.65, 0.70, hsv.x) * (1.0 - smoothstep(0.86, 0.91, hsv.x));
                float violet_s = smoothstep(0.12, 0.20, hsv.y);
                float violet_mask = violet_h * violet_s * not_skin * dark_guard;

                if (robe_mask > 0.001) {
                    vec3 recolored_robe = hsv2rgb(vec3(
                        target_hue,
                        clamp(0.28 * target_sat_mult, 0.18, 0.55),
                        clamp(hsv.z * target_val_mult * 0.62, 0.15, 0.68)
                    ));
                    col = mix(col, recolored_robe, robe_mask * robe_swap_strength);
                }
                if (violet_mask > 0.001) {
                    vec3 recolored_accent = hsv2rgb(vec3(
                        target_hue,
                        clamp(hsv.y * target_sat_mult * 1.15, 0.0, 1.0),
                        clamp(hsv.z * target_val_mult, 0.18, 1.0)
                    ));
                    col = mix(col, recolored_accent, violet_mask * robe_swap_strength);
                }
            } else {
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
