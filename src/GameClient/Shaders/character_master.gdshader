shader_type canvas_item;

// Master Character Shader (Mobile-ready, no Normal Map required)
// Supports: Hit Flash, Palette Swap with swap_tolerance + fallback tint, and simple Rim Light.

uniform float flash_amount : hint_range(0.0, 1.0) = 0.0;
uniform vec4 flash_color : source_color = vec4(1.0, 1.0, 1.0, 1.0);

uniform bool enable_palette_swap = false;
uniform float swap_tolerance : hint_range(0.01, 0.6) = 0.12;
uniform vec4 src_color_0 : source_color = vec4(0.1216, 0.3059, 0.4745, 1.0); // #1F4E79
uniform vec4 dst_color_0 : source_color = vec4(0.4745, 0.1216, 0.1804, 1.0); // #791F2E
uniform vec4 src_color_1 : source_color = vec4(0.2314, 0.5098, 0.7686, 1.0); // #3B82C4
uniform vec4 dst_color_1 : source_color = vec4(0.7686, 0.2314, 0.3059, 1.0); // #C43B4E
uniform vec4 src_color_2 : source_color = vec4(0.5608, 0.8275, 1.0000, 1.0); // #8FD3FF
uniform vec4 dst_color_2 : source_color = vec4(1.0000, 0.6824, 0.3608, 1.0); // #FFAE5C

uniform vec4 fallback_tint : source_color = vec4(1.0, 1.0, 1.0, 1.0);
uniform float fallback_tint_strength : hint_range(0.0, 1.0) = 0.0;

uniform vec4 rim_color : source_color = vec4(0.55, 0.88, 1.0, 1.0);
uniform float rim_strength : hint_range(0.0, 2.0) = 0.45;

void fragment() {
    vec4 tex = texture(TEXTURE, UV);
    vec3 col = tex.rgb;

    if (tex.a > 0.05) {
        if (enable_palette_swap) {
            bool swapped = false;
            if (distance(col, src_color_0.rgb) < swap_tolerance) {
                col = dst_color_0.rgb;
                swapped = true;
            } else if (distance(col, src_color_1.rgb) < swap_tolerance) {
                col = dst_color_1.rgb;
                swapped = true;
            } else if (distance(col, src_color_2.rgb) < swap_tolerance) {
                col = dst_color_2.rgb;
                swapped = true;
            }
            if (!swapped && fallback_tint_strength > 0.001) {
                col = mix(col, col * fallback_tint.rgb, fallback_tint_strength);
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
