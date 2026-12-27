# Generates crisp native hi-bit pixel art stage layers for Cloud Pavilion Arena (cloud_pavilion_01)
# using pure built-in .NET System.Drawing (zero external dependencies).
# Palette locked to low-saturation moody midnight indigo / slate blue / mist grey so cyan & crimson
# 60px fighters pop sharply in the center combat zone.

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

$repoRoot = Split-Path -Parent $PSScriptRoot
$outDir = Join-Path $repoRoot "Assets\Stages\cloud_pavilion_01"
New-Item -ItemType Directory -Force -Path $outDir | Out-Null

if (-not ([System.Management.Automation.PSTypeName]'CloudPavilionGen').Type) {
    Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @"
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

public static class CloudPavilionGen
{
    private static readonly int[,] Bayer4 = {
        {  0,  8,  2, 10 },
        { 12,  4, 14,  6 },
        {  3, 11,  1,  9 },
        { 15,  7, 13,  5 }
    };

    private static Color Mix(Color a, Color b, float t)
    {
        if (t <= 0f) return a;
        if (t >= 1f) return b;
        return Color.FromArgb(
            (int)(a.A + (b.A - a.A) * t),
            (int)(a.R + (b.R - a.R) * t),
            (int)(a.G + (b.G - a.G) * t),
            (int)(a.B + (b.B - a.B) * t));
    }

    private static float PeriodicHash(int x, int period, int seed)
    {
        int px = ((x % period) + period) % period;
        unchecked
        {
            uint h = (uint)(px * 374761393 + seed * 668265263);
            h = (h ^ (h >> 13)) * 1274126177u;
            h = h ^ (h >> 16);
            return (h & 0xFFFF) / 65535f;
        }
    }

    private static float PeriodicNoise(float x, int period, int octaves, int seed)
    {
        float sum = 0f, amp = 0.5f, norm = 0f;
        int freq = 1;
        for (int o = 0; o < octaves; o++)
        {
            float scaled = x * freq;
            int i0 = (int)Math.Floor(scaled);
            float f = scaled - i0;
            f = f * f * (3f - 2f * f);
            int p = Math.Max(1, period * freq);
            float v0 = PeriodicHash(i0, p, seed + o * 31);
            float v1 = PeriodicHash(i0 + 1, p, seed + o * 31);
            sum += (v0 + (v1 - v0) * f) * amp;
            norm += amp;
            amp *= 0.5f;
            freq *= 2;
        }
        return sum / norm;
    }

    private static void DrawPagoda(Bitmap bmp, int cx, int baseY, int tiers, int baseW, Color sil, Color eaveHighlight, Color lantern)
    {
        int w = bmp.Width, h = bmp.Height;
        int y = baseY;
        for (int t = 0; t < tiers; t++)
        {
            int bodyW = Math.Max(6, baseW - t * 4);
            int bodyH = 7 - (t == tiers - 1 ? 1 : 0);
            int roofW = bodyW + 8 - Math.Min(2, t);
            // Body
            for (int yy = y - bodyH; yy < y; yy++)
                for (int xx = cx - bodyW / 2; xx <= cx + bodyW / 2; xx++)
                    if (xx >= 0 && xx < w && yy >= 0 && yy < h)
                        bmp.SetPixel(xx, yy, sil);
            // Tiny glowing lantern window speck
            if (bodyW >= 8 && y - 3 >= 0 && y - 3 < h && cx >= 0 && cx < w)
                bmp.SetPixel(cx, y - 3, lantern);
            // Curved upturned pagoda roof
            int roofY = y - bodyH;
            for (int xx = cx - roofW / 2; xx <= cx + roofW / 2; xx++)
            {
                if (xx < 0 || xx >= w) continue;
                int dist = Math.Abs(xx - cx);
                int lift = dist >= roofW / 2 - 2 ? 1 : 0;
                int thick = dist <= roofW / 2 - 4 ? 3 : 2;
                for (int ry = 0; ry < thick; ry++)
                {
                    int py = roofY - lift - ry;
                    if (py >= 0 && py < h)
                        bmp.SetPixel(xx, py, ry == thick - 1 ? eaveHighlight : sil);
                }
            }
            y -= bodyH + 3;
        }
        // Spire
        for (int sy = 0; sy < 7; sy++)
            if (y - sy >= 0 && y - sy < h && cx >= 0 && cx < w)
                bmp.SetPixel(cx, y - sy, sy < 2 ? eaveHighlight : sil);
    }

    private static void DrawLantern(Bitmap bmp, int cx, int cy)
    {
        int w = bmp.Width, h = bmp.Height;
        // Soft warm pixel glow (subtle, non-HDR so it never steals focus from fighters)
        for (int y = cy - 9; y <= cy + 9; y++)
            for (int x = cx - 9; x <= cx + 9; x++)
            {
                if (x < 0 || x >= w || y < 0 || y >= h) continue;
                float d = (float)Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                if (d > 9f) continue;
                float a = (1f - d / 9f);
                a = a * a * 0.28f;
                var cur = bmp.GetPixel(x, y);
                int nr = Math.Min(255, cur.R + (int)(205 * a));
                int ng = Math.Min(255, cur.G + (int)(145 * a));
                int nb = Math.Min(255, cur.B + (int)(55 * a));
                int na = Math.Max(cur.A, (int)(a * 255));
                bmp.SetPixel(x, y, Color.FromArgb(na, nr, ng, nb));
            }
        // Lantern frame & amber core
        for (int y = cy - 3; y <= cy + 3; y++)
            for (int x = cx - 2; x <= cx + 2; x++)
            {
                if (x < 0 || x >= w || y < 0 || y >= h) continue;
                if (y == cy - 3 || y == cy + 3)
                    bmp.SetPixel(x, y, Color.FromArgb(255, 24, 28, 38));
                else
                {
                    bool core = (Math.Abs(x - cx) <= 1 && Math.Abs(y - cy) <= 1);
                    bmp.SetPixel(x, y, core ? Color.FromArgb(255, 224, 178, 96) : Color.FromArgb(255, 168, 108, 48));
                }
            }
    }

    private static void DrawTwistedPine(Bitmap bmp, int baseX, int baseY, int dir, int scaleH)
    {
        int w = bmp.Width, h = bmp.Height;
        Color bark = Color.FromArgb(255, 16, 22, 34);
        Color needleDark = Color.FromArgb(255, 14, 24, 38);
        Color needleRim = Color.FromArgb(255, 32, 48, 70);

        // Curved trunk rising from bottom corner
        for (int i = 0; i < scaleH; i++)
        {
            float t = i / (float)scaleH;
            int tx = baseX + dir * (int)(Math.Sin(t * 2.1f) * 20f + t * 28f);
            int ty = baseY - i;
            int thick = Math.Max(3, (int)((1f - t * 0.65f) * 11f));
            for (int dx = -thick / 2; dx <= thick / 2; dx++)
                if (tx + dx >= 0 && tx + dx < w && ty >= 0 && ty < h)
                    bmp.SetPixel(tx + dx, ty, bark);
        }

        // Layered flat pine foliage clusters leaning gently inward from the outer edge only
        int[][] clusters = {
            new[] { baseX + dir * 24, baseY - scaleH + 10, 32, 10 },
            new[] { baseX + dir * 48, baseY - scaleH + 34, 28, 9 },
            new[] { baseX + dir * 12, baseY - scaleH + 54, 26, 8 }
        };
        foreach (var cl in clusters)
        {
            int cx = cl[0], cy = cl[1], rx = cl[2], ry = cl[3];
            for (int y = cy - ry; y <= cy + ry; y++)
                for (int x = cx - rx; x <= cx + rx; x++)
                {
                    if (x < 0 || x >= w || y < 0 || y >= h) continue;
                    float nx = (x - cx) / (float)rx;
                    float ny = (y - cy) / (float)ry;
                    float jitter = (PeriodicHash(x * 3, 97, y) - 0.5f) * 0.28f;
                    if (nx * nx + ny * ny + jitter <= 1f)
                    {
                        bool topEdge = ny < -0.42f;
                        bmp.SetPixel(x, y, topEdge ? needleRim : needleDark);
                    }
                }
        }
    }

    public static void GenerateAll(string outDir)
    {
        const int W = 640, H = 270;

        // ------------------------------------------------------------------
        // 1. layer_0_sky.png (640x270, opaque) — deep indigo sky, subtle Milky Way, pale-silver moon upper-left
        // ------------------------------------------------------------------
        var sky = new Bitmap(W, H, PixelFormat.Format32bppArgb);
        Color[] skyStops = {
            Color.FromArgb(255, 10, 14, 28),
            Color.FromArgb(255, 14, 22, 42),
            Color.FromArgb(255, 22, 33, 56),
            Color.FromArgb(255, 34, 48, 74),
            Color.FromArgb(255, 44, 60, 86)
        };
        for (int y = 0; y < H; y++)
        {
            float t = (y / (float)(H - 1)) * (skyStops.Length - 1);
            int idx = Math.Min(skyStops.Length - 2, (int)t);
            float f = t - idx;
            for (int x = 0; x < W; x++)
            {
                float bayer = (Bayer4[y & 3, x & 3] + 0.5f) / 16f;
                Color c = f > bayer ? skyStops[idx + 1] : skyStops[idx];
                // Subtle diagonal Milky Way stardust band
                float mwDist = Math.Abs((x * 0.36f + y) - 255f);
                if (mwDist < 48f)
                {
                    float mw = (1f - mwDist / 48f);
                    float n = PeriodicNoise(x * 0.04f + y * 0.015f, 32, 3, 77);
                    if (n > 0.48f && mw * (n - 0.45f) > bayer * 0.25f)
                        c = Mix(c, Color.FromArgb(255, 58, 76, 108), 0.35f);
                }
                sky.SetPixel(x, y, c);
            }
        }
        // Subtle pixel stars
        var rng = new Random(20261228);
        for (int i = 0; i < 110; i++)
        {
            int sx = rng.Next(0, W);
            int sy = rng.Next(4, 195);
            int bri = rng.Next(120, 215);
            Color sc = Color.FromArgb(255, (int)(bri * 0.82f), (int)(bri * 0.90f), bri);
            sky.SetPixel(sx, sy, sc);
            if (i % 14 == 0 && sx + 1 < W && sy + 1 < H)
            {
                sky.SetPixel(sx + 1, sy, sc);
                sky.SetPixel(sx, sy + 1, Mix(sky.GetPixel(sx, sy + 1), sc, 0.55f));
            }
        }
        // Large luminous pale-silver full moon in upper-left sky (no tree branches over moon)
        int mx = 164, my = 68, mr = 31;
        for (int y = my - 66; y <= my + 66; y++)
            for (int x = mx - 66; x <= mx + 66; x++)
            {
                if (x < 0 || x >= W || y < 0 || y >= H) continue;
                float d = (float)Math.Sqrt((x - mx) * (x - mx) + (y - my) * (y - my));
                if (d <= mr)
                {
                    // Soft craters via quantized pixel pattern
                    float cNoise = PeriodicNoise(x * 0.11f, 32, 2, 101) * PeriodicNoise(y * 0.11f, 32, 2, 202);
                    Color mCol;
                    if (d > mr - 2f) mCol = Color.FromArgb(255, 178, 194, 214);
                    else if (cNoise > 0.34f) mCol = Color.FromArgb(255, 194, 206, 222);
                    else if (cNoise > 0.25f) mCol = Color.FromArgb(255, 210, 220, 232);
                    else mCol = Color.FromArgb(255, 224, 230, 238); // <= 0.93 to stay friendly with 2D Bloom
                    sky.SetPixel(x, y, mCol);
                }
                else if (d <= 66f)
                {
                    float g = 1f - (d - mr) / (66f - mr);
                    int band = (int)(g * 4f);
                    if (band > 0)
                    {
                        float bayer = (Bayer4[y & 3, x & 3] + 0.5f) / 16f;
                        if (g * g * 0.65f > bayer * 0.55f)
                            sky.SetPixel(x, y, Mix(sky.GetPixel(x, y), Color.FromArgb(255, 118, 144, 178), band * 0.09f));
                    }
                }
            }
        // Thin drifting horizontal night mist ribbons near moon horizon
        for (int bandIdx = 0; bandIdx < 3; bandIdx++)
        {
            int by = 92 + bandIdx * 24;
            for (int x = 0; x < W; x++)
            {
                float wave = PeriodicNoise(x / 80f, 8, 2, 41 + bandIdx * 17);
                int hh = (int)(3 + wave * 6);
                for (int dy = 0; dy < hh; dy++)
                {
                    int py = by + dy + (int)((wave - 0.5f) * 6);
                    if (py < 0 || py >= H) continue;
                    float distMoon = Math.Abs(x - mx);
                    if (bandIdx == 0 && distMoon < 42) continue; // Keep moon face clean
                    sky.SetPixel(x, py, Mix(sky.GetPixel(x, py), Color.FromArgb(255, 76, 98, 126), 0.16f));
                }
            }
        }
        sky.Save(Path.Combine(outDir, "layer_0_sky.png"), ImageFormat.Png);
        sky.Dispose();

        // ------------------------------------------------------------------
        // 2. layer_1_mountains.png (640x270, transparent) — jagged indigo ridges + distant pagodas
        // ------------------------------------------------------------------
        var mtn = new Bitmap(W, H, PixelFormat.Format32bppArgb);
        // Far ridge
        Color ridgeFar = Color.FromArgb(230, 28, 42, 66);
        Color ridgeFarRim = Color.FromArgb(245, 58, 78, 106);
        for (int x = 0; x < W; x++)
        {
            float n = PeriodicNoise(x / 160f, 4, 4, 13);
            float peaks = (float)Math.Abs(Math.Sin(x * Math.PI / 160f)) * 42f;
            int topY = (int)(168 - n * 58f - peaks * 0.45f);
            for (int y = topY; y < H; y++)
            {
                float mistT = Math.Min(1f, Math.Max(0f, (y - topY) / 95f));
                Color c = y <= topY + 1 ? ridgeFarRim : Mix(ridgeFar, Color.FromArgb(245, 36, 52, 78), mistT);
                mtn.SetPixel(x, y, c);
            }
        }
        // Distant pagodas on outer/mid-far peaks (kept away from dead center fight line)
        DrawPagoda(mtn, 108, 134, 3, 18, Color.FromArgb(245, 22, 34, 54), Color.FromArgb(250, 62, 84, 114), Color.FromArgb(255, 210, 162, 84));
        DrawPagoda(mtn, 514, 128, 4, 22, Color.FromArgb(245, 20, 31, 50), Color.FromArgb(250, 58, 80, 110), Color.FromArgb(255, 214, 168, 88));
        // Closer misty ridge
        Color ridgeNear = Color.FromArgb(250, 19, 28, 46);
        Color ridgeNearRim = Color.FromArgb(255, 42, 58, 84);
        for (int x = 0; x < W; x++)
        {
            float n = PeriodicNoise(x / 160f + 1.3f, 4, 3, 91);
            int topY = (int)(192 - n * 44f);
            for (int y = topY; y < H; y++)
            {
                float mistT = Math.Min(1f, Math.Max(0f, (y - topY) / 70f));
                Color c = y <= topY + 1 ? ridgeNearRim : Mix(ridgeNear, Color.FromArgb(255, 28, 42, 66), mistT);
                mtn.SetPixel(x, y, c);
            }
        }
        mtn.Save(Path.Combine(outDir, "layer_1_mountains.png"), ImageFormat.Png);
        mtn.Dispose();

        // ------------------------------------------------------------------
        // 3. layer_2_midground.png (640x270, transparent) — rolling cloud sea, balustrade, outer pillars + lanterns + pines
        // ------------------------------------------------------------------
        var mid = new Bitmap(W, H, PixelFormat.Format32bppArgb);
        // Rolling sea of clouds (lower third, low-contrast dark slate)
        for (int x = 0; x < W; x++)
        {
            float puff1 = PeriodicNoise(x / 64f, 10, 3, 211);
            int top1 = (int)(206 - puff1 * 20f);
            for (int y = top1; y < H; y++)
            {
                Color c = y <= top1 + 2 ? Color.FromArgb(200, 62, 82, 108) : (y <= top1 + 8 ? Color.FromArgb(215, 40, 56, 80) : Color.FromArgb(230, 26, 38, 58));
                mid.SetPixel(x, y, c);
            }
        }
        // Subtle weathered carved stone balustrade spanning bottom midground (y = 224..252)
        Color railDark = Color.FromArgb(235, 24, 34, 50);
        Color railLight = Color.FromArgb(240, 44, 58, 78);
        for (int x = 0; x < W; x++)
        {
            for (int y = 224; y < 228; y++) mid.SetPixel(x, y, y == 224 ? railLight : railDark);
            for (int y = 248; y < 254; y++) mid.SetPixel(x, y, railDark);
            if ((x % 32) < 5)
                for (int y = 228; y < 248; y++) mid.SetPixel(x, y, (x % 32) == 0 ? railLight : railDark);
        }
        // Outer stone pillars with subtle warm amber lanterns (center kept completely open!)
        int[] pillarXs = { 92, 548 };
        foreach (int px in pillarXs)
        {
            Color pCol = Color.FromArgb(255, 28, 38, 54);
            Color pRim = Color.FromArgb(255, 52, 68, 92);
            for (int y = 138; y < 254; y++)
                for (int x = px - 7; x <= px + 7; x++)
                    mid.SetPixel(x, y, (x == px - 7 || x == px + 7) ? pRim : pCol);
            // Pillar cap
            for (int y = 130; y < 138; y++)
                for (int x = px - 13; x <= px + 13; x++)
                    mid.SetPixel(x, y, y <= 132 ? pRim : pCol);
            // Cross arm + hanging lantern facing slightly inward
            int armDir = px < W / 2 ? 1 : -1;
            for (int dx = 0; dx < 16; dx++)
                mid.SetPixel(px + armDir * dx, 152, pRim);
            for (int dy = 1; dy <= 10; dy++)
                mid.SetPixel(px + armDir * 15, 152 + dy, pCol);
            DrawLantern(mid, px + armDir * 15, 166);
        }
        // Quiet twisted pine silhouettes framing far left & far right edges only
        DrawTwistedPine(mid, 12, 260, 1, 148);
        DrawTwistedPine(mid, W - 13, 260, -1, 154);
        mid.Save(Path.Combine(outDir, "layer_2_midground.png"), ImageFormat.Png);
        mid.Dispose();

        // ------------------------------------------------------------------
        // 4. floor_tile.png (64x48, seamless horizontal) — crisp pale-blue footing line at y = 0
        // ------------------------------------------------------------------
        var floor = new Bitmap(64, 48, PixelFormat.Format32bppArgb);
        for (int y = 0; y < 48; y++)
            for (int x = 0; x < 64; x++)
            {
                Color c;
                if (y == 0) c = Color.FromArgb(255, 152, 184, 212);       // crisp footing line right at Y=0
                else if (y == 1) c = Color.FromArgb(255, 92, 118, 148);
                else if (y < 6) c = Color.FromArgb(255, 56, 70, 92);      // beveled top stone slab
                else if (y == 6) c = Color.FromArgb(255, 22, 28, 40);     // deep shadow crease
                else if (y < 24) c = Color.FromArgb(255, 34, 42, 56);     // upper carved frieze
                else if (y == 24) c = Color.FromArgb(255, 20, 26, 36);
                else c = Color.FromArgb(255, 24, 30, 42);                 // deep base stone

                // Vertical slab mortar seams (seamless at x=0 and x=32)
                if (y >= 2 && y < 6 && (x == 0 || x == 32)) c = Color.FromArgb(255, 32, 40, 54);
                if (y >= 7 && y < 24 && (x == 0 || x == 32)) c = Color.FromArgb(255, 18, 24, 34);
                if (y >= 25 && (x == 16 || x == 48)) c = Color.FromArgb(255, 16, 20, 30);

                // Subtle muted slate-cyan carved trim dash
                if ((y == 14 || y == 15) && ((x >= 10 && x <= 22) || (x >= 42 && x <= 54)))
                    c = Color.FromArgb(255, 62, 102, 126);
                if (y == 14 && (x == 16 || x == 48))
                    c = Color.FromArgb(255, 94, 146, 174);

                floor.SetPixel(x, y, c);
            }
        floor.Save(Path.Combine(outDir, "floor_tile.png"), ImageFormat.Png);
        floor.Dispose();

        // ------------------------------------------------------------------
        // 5. platform_jade.png (80x18, transparent) — exact 5.0 * 16 = 80px wide one_way jade slab
        // ------------------------------------------------------------------
        var plat = new Bitmap(80, 18, PixelFormat.Format32bppArgb);
        for (int x = 0; x < 80; x++)
        {
            // Luminous top footing edge strictly at y = 0 (matches physics Y = 4.0 exactly)
            plat.SetPixel(x, 0, (x == 0 || x == 79) ? Color.FromArgb(220, 118, 164, 194) : Color.FromArgb(255, 168, 206, 228));
            plat.SetPixel(x, 1, Color.FromArgb(255, 92, 130, 158));
            for (int y = 2; y <= 6; y++)
            {
                bool bevel = x <= 1 || x >= 78;
                Color c = bevel ? Color.FromArgb(255, 36, 50, 70)
                    : (y <= 3 ? Color.FromArgb(255, 58, 80, 106) : Color.FromArgb(255, 38, 54, 76));
                if (y == 4 && (x >= 10 && x <= 69) && (x % 12 < 6))
                    c = Color.FromArgb(255, 76, 126, 148);
                plat.SetPixel(x, y, c);
            }
            if (x >= 3 && x <= 76)
                plat.SetPixel(x, 7, Color.FromArgb(255, 22, 32, 48));
            // Underside carved jade glow lip
            if (x >= 8 && x <= 71)
                plat.SetPixel(x, 8, Color.FromArgb(215, 78, 142, 166));
            // Layered soft pixel cloud wisp underneath
            float wisp = PeriodicNoise(x / 18f, 12, 2, 303);
            int drop = (int)(2 + wisp * 7 * (1f - Math.Abs(x - 40f) / 42f));
            for (int y = 9; y < Math.Min(18, 9 + drop); y++)
            {
                float alphaT = 1f - (y - 9f) / 9f;
                int a = (int)(alphaT * 115);
                plat.SetPixel(x, y, Color.FromArgb(a, 112, 142, 174));
            }
        }
        plat.Save(Path.Combine(outDir, "platform_jade.png"), ImageFormat.Png);
        plat.Dispose();
    }
}
"@
}

[CloudPavilionGen]::GenerateAll($outDir)
Write-Host "Generated 5 hi-bit pixel art stage PNGs in $outDir"
Get-ChildItem $outDir -Filter *.png | Select-Object Name, Length
