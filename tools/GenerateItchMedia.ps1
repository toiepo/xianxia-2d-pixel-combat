# Composes authentic itch.io cover (630x500) and 4 crisp 960x540 screenshots
# directly from real packed sprites, stages, HUD icons, and additive VFX into dist/itch_media/.
# Uses ONLY built-in .NET System.Drawing (C# 5 compatible).

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

Add-Type -AssemblyName System.Drawing

if (-not ([System.Management.Automation.PSTypeName]'ItchMediaComposer').Type) {
    Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @"
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

public static class ItchMediaComposer
{
    public static Bitmap ToArgb32(Bitmap src)
    {
        var dst = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(dst))
        {
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImage(src, new Rectangle(0, 0, src.Width, src.Height));
        }
        return dst;
    }

    public static void RgbToHsv(float r, float g, float b, out float h, out float s, out float v)
    {
        float max = Math.Max(r, Math.Max(g, b));
        float min = Math.Min(r, Math.Min(g, b));
        float d = max - min;
        v = max;
        s = max <= 0.0001f ? 0f : d / max;
        if (d <= 0.0001f) { h = 0f; return; }
        if (max == r) h = ((g - b) / d + (g < b ? 6f : 0f)) / 6f;
        else if (max == g) h = ((b - r) / d + 2f) / 6f;
        else h = ((r - g) / d + 4f) / 6f;
    }

    public static void HsvToRgb(float h, float s, float v, out float r, out float g, out float b)
    {
        float i = (float)Math.Floor(h * 6f);
        float f = h * 6f - i;
        float p = v * (1f - s);
        float q = v * (1f - f * s);
        float t = v * (1f - (1f - f) * s);
        switch (((int)i) % 6)
        {
            case 0: r = v; g = t; b = p; break;
            case 1: r = q; g = v; b = p; break;
            case 2: r = p; g = v; b = t; break;
            case 3: r = p; g = q; b = v; break;
            case 4: r = t; g = p; b = v; break;
            default: r = v; g = p; b = q; break;
        }
    }

    public static Bitmap RecolorTealRobe(Bitmap src, float targetHue, float satMult, float valMult)
    {
        var dst = ToArgb32(src);
        var rect = new Rectangle(0, 0, dst.Width, dst.Height);
        var data = dst.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        byte[] buf = new byte[data.Stride * dst.Height];
        Marshal.Copy(data.Scan0, buf, 0, buf.Length);
        for (int y = 0; y < dst.Height; y++)
        {
            int row = y * data.Stride;
            for (int x = 0; x < dst.Width; x++)
            {
                int p = row + x * 4;
                if (buf[p + 3] < 20) continue;
                float r = buf[p + 2] / 255f, g = buf[p + 1] / 255f, b = buf[p] / 255f;
                float h, s, v;
                RgbToHsv(r, g, b, out h, out s, out v);
                if (h >= 0.38f && h <= 0.68f && s >= 0.14f && v >= 0.12f)
                {
                    float nr, ng, nb;
                    HsvToRgb(targetHue, Math.Min(1f, s * satMult), Math.Min(1f, v * valMult), out nr, out ng, out nb);
                    buf[p + 2] = (byte)Math.Max(0, Math.Min(255, (int)(nr * 255f)));
                    buf[p + 1] = (byte)Math.Max(0, Math.Min(255, (int)(ng * 255f)));
                    buf[p]     = (byte)Math.Max(0, Math.Min(255, (int)(nb * 255f)));
                }
            }
        }
        Marshal.Copy(buf, 0, data.Scan0, buf.Length);
        dst.UnlockBits(data);
        return dst;
    }

    public static void DrawAdditiveVfx(Bitmap canvas, Bitmap sheet, Rectangle srcRect, Rectangle dstRect, Color tint, bool preserveSource, bool flipH, float rotDeg, float boost, float blackLow, float blackHigh)
    {
        var patch = new Bitmap(srcRect.Width, srcRect.Height, PixelFormat.Format32bppArgb);
        using (var pg = Graphics.FromImage(patch))
        {
            pg.CompositingMode = CompositingMode.SourceCopy;
            pg.DrawImage(sheet, new Rectangle(0, 0, patch.Width, patch.Height), srcRect, GraphicsUnit.Pixel);
        }
        if (flipH) patch.RotateFlip(RotateFlipType.RotateNoneFlipX);

        var scaled = new Bitmap(dstRect.Width, dstRect.Height, PixelFormat.Format32bppArgb);
        using (var sg = Graphics.FromImage(scaled))
        {
            sg.CompositingMode = CompositingMode.SourceCopy;
            sg.InterpolationMode = InterpolationMode.HighQualityBicubic;
            sg.DrawImage(patch, new Rectangle(0, 0, scaled.Width, scaled.Height));
        }
        patch.Dispose();

        Bitmap finalPatch = scaled;
        if (Math.Abs(rotDeg) > 0.1f)
        {
            int diag = (int)Math.Ceiling(Math.Sqrt(dstRect.Width * dstRect.Width + dstRect.Height * dstRect.Height));
            var rot = new Bitmap(diag, diag, PixelFormat.Format32bppArgb);
            using (var rg = Graphics.FromImage(rot))
            {
                rg.Clear(Color.Transparent);
                rg.TranslateTransform(diag * 0.5f, diag * 0.5f);
                rg.RotateTransform(rotDeg);
                rg.DrawImage(scaled, -dstRect.Width * 0.5f, -dstRect.Height * 0.5f);
            }
            scaled.Dispose();
            finalPatch = rot;
        }

        int offX = dstRect.X + dstRect.Width / 2 - finalPatch.Width / 2;
        int offY = dstRect.Y + dstRect.Height / 2 - finalPatch.Height / 2;

        var cRect = new Rectangle(0, 0, canvas.Width, canvas.Height);
        var pRect = new Rectangle(0, 0, finalPatch.Width, finalPatch.Height);
        var cData = canvas.LockBits(cRect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        var pData = finalPatch.LockBits(pRect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        byte[] cBuf = new byte[cData.Stride * canvas.Height];
        byte[] pBuf = new byte[pData.Stride * finalPatch.Height];
        Marshal.Copy(cData.Scan0, cBuf, 0, cBuf.Length);
        Marshal.Copy(pData.Scan0, pBuf, 0, pBuf.Length);

        float tr = tint.R / 255f, tg = tint.G / 255f, tb = tint.B / 255f;
        for (int py = 0; py < finalPatch.Height; py++)
        {
            int cy = offY + py;
            if (cy < 0 || cy >= canvas.Height) continue;
            int pRow = py * pData.Stride;
            int cRow = cy * cData.Stride;
            for (int px = 0; px < finalPatch.Width; px++)
            {
                int cx = offX + px;
                if (cx < 0 || cx >= canvas.Width) continue;
                int pi = pRow + px * 4;
                if (pBuf[pi + 3] < 8) continue;
                float r = pBuf[pi + 2] / 255f, g = pBuf[pi + 1] / 255f, b = pBuf[pi] / 255f;
                float luma = Math.Max(r, Math.Max(g, b));
                float t = (luma - blackLow) / Math.Max(0.01f, blackHigh - blackLow);
                if (t <= 0f) continue;
                if (t > 1f) t = 1f;
                float mask = t * t * (3f - 2f * t);

                float addR, addG, addB;
                if (preserveSource)
                {
                    addR = r * boost * mask;
                    addG = g * boost * mask;
                    addB = b * boost * mask;
                }
                else
                {
                    float coreMix = Math.Max(0f, Math.Min(1f, (luma - 0.65f) / 0.35f));
                    addR = (tr * (1f - coreMix) + 1f * coreMix) * luma * boost * mask;
                    addG = (tg * (1f - coreMix) + 1f * coreMix) * luma * boost * mask;
                    addB = (tb * (1f - coreMix) + 1f * coreMix) * luma * boost * mask;
                }

                int ci = cRow + cx * 4;
                int nr = Math.Min(255, cBuf[ci + 2] + (int)(addR * 255f));
                int ng = Math.Min(255, cBuf[ci + 1] + (int)(addG * 255f));
                int nb = Math.Min(255, cBuf[ci]     + (int)(addB * 255f));
                cBuf[ci + 2] = (byte)nr;
                cBuf[ci + 1] = (byte)ng;
                cBuf[ci]     = (byte)nb;
            }
        }

        Marshal.Copy(cBuf, 0, cData.Scan0, cBuf.Length);
        canvas.UnlockBits(cData);
        finalPatch.UnlockBits(pData);
        finalPatch.Dispose();
    }

    public static void DrawOutlinedText(Graphics g, string text, Font font, float x, float y, Color fill, Color outline, int thickness, StringFormat sf)
    {
        using (var path = new GraphicsPath())
        {
            float emSize = font.Size * g.DpiY / 72f;
            path.AddString(text, font.FontFamily, (int)font.Style, emSize, new PointF(x + 2, y + 3), sf);
            using (var shadowBrush = new SolidBrush(Color.FromArgb(200, 3, 5, 10)))
                g.FillPath(shadowBrush, path);
        }
        using (var path = new GraphicsPath())
        {
            float emSize = font.Size * g.DpiY / 72f;
            path.AddString(text, font.FontFamily, (int)font.Style, emSize, new PointF(x, y), sf);
            using (var pen = new Pen(outline, thickness * 2f))
            {
                pen.LineJoin = LineJoin.Round;
                g.DrawPath(pen, path);
            }
            using (var brush = new SolidBrush(fill))
                g.FillPath(brush, path);
        }
    }
}
"@
}

$repoRoot = Split-Path -Parent $PSScriptRoot
$assets   = Join-Path $repoRoot "Assets"
$outDir   = Join-Path $repoRoot "dist\itch_media"
New-Item -ItemType Directory -Force -Path $outDir | Out-Null

# Load fighter atlases & manifests (supports both legacy frame_size/pivot and cell_width/pivot_x schemas)
function Load-Fighter($charId) {
    $dir = Join-Path $assets "Characters\$charId"
    $bmp = [System.Drawing.Bitmap]::FromFile((Join-Path $dir "visual_pack\$charId.png"))
    $man = Get-Content -Raw (Join-Path $dir "anim_manifest.json") | ConvertFrom-Json
    $cw = if ($man.PSObject.Properties['cell_width']) { [int]$man.cell_width } else { [int]$man.frame_size.w }
    $ch = if ($man.PSObject.Properties['cell_height']) { [int]$man.cell_height } else { [int]$man.frame_size.h }
    $px = if ($man.PSObject.Properties['pivot_x']) { [int]$man.pivot_x } else { [int]$man.pivot.x }
    $py = if ($man.PSObject.Properties['pivot_y']) { [int]$man.pivot_y } else { [int]$man.pivot.y }
    return @{ Bmp = $bmp; Man = $man; CW = $cw; CH = $ch; PX = $px; PY = $py; Cols = [int][math]::Floor($bmp.Width / $cw) }
}

function Get-FrameCrop($fighter, [string]$clipName, [int]$frameIdx, [bool]$flipH, [double]$recolorHue = -1.0, [double]$recolorSat = 1.0, [double]$recolorVal = 1.0) {
    $idx = [int]$fighter.Man.animations.$clipName.frames[$frameIdx].index
    $cw = [int]$fighter.CW; $ch = [int]$fighter.CH
    $sx = ($idx % $fighter.Cols) * $cw; $sy = [math]::Floor($idx / $fighter.Cols) * $ch
    $cell = New-Object System.Drawing.Bitmap $cw, $ch, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($cell)
    $g.CompositingMode = [System.Drawing.Drawing2D.CompositingMode]::SourceCopy
    $g.DrawImage($fighter.Bmp, (New-Object System.Drawing.Rectangle 0, 0, $cw, $ch), $sx, $sy, $cw, $ch, [System.Drawing.GraphicsUnit]::Pixel)
    $g.Dispose()
    if ($recolorHue -ge 0.0) {
        $rc = [ItchMediaComposer]::RecolorTealRobe($cell, [float]$recolorHue, [float]$recolorSat, [float]$recolorVal)
        $cell.Dispose()
        $cell = $rc
    }
    $px = [int]$fighter.PX; $py = [int]$fighter.PY
    if ($flipH) {
        $cell.RotateFlip([System.Drawing.RotateFlipType]::RotateNoneFlipX)
        $px = $cw - $px
    }
    return @{ Bmp = $cell; PivotX = $px; PivotY = $py; W = $cw; H = $ch }
}

function Draw-FighterAt($g, $frame, [float]$feetX, [float]$feetY, [float]$scale) {
    $dw = [int][math]::Round($frame.W * $scale)
    $dh = [int][math]::Round($frame.H * $scale)
    $dx = [int][math]::Round($feetX - $frame.PivotX * $scale)
    $dy = [int][math]::Round($feetY - $frame.PivotY * $scale)
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::Half
    $g.DrawImage($frame.Bmp, (New-Object System.Drawing.Rectangle $dx, $dy, $dw, $dh))
}

function Draw-MirroredFloor($g, $floorTex, [int]$canvasW, [int]$floorY, [int]$floorH) {
    $tw = [int][math]::Round($floorTex.Width * ($floorH / [double]$floorTex.Height))
    $flip = [ItchMediaComposer]::ToArgb32($floorTex)
    $flip.RotateFlip([System.Drawing.RotateFlipType]::RotateNoneFlipX)
    $i = 0; $x = 0
    while ($x -lt $canvasW) {
        $src = if ($i % 2 -eq 1) { $flip } else { $floorTex }
        $g.DrawImage($src, (New-Object System.Drawing.Rectangle $x, $floorY, $tw, $floorH))
        $x += $tw; $i++
    }
    $flip.Dispose()
}

function Draw-BattleHud($g, [string]$p1Name, [string]$p2Name, [string]$p1ColorHex, [string]$p2ColorHex, [float]$p1HpFrac, [float]$p2HpFrac, [float]$p1QiFrac, [float]$p2QiFrac, [string]$timer, [int]$p1Wins, [int]$p2Wins, [string]$p1CharId, [string]$p2CharId) {
    $w = 960
    $bgDark = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(215, 10, 16, 26))
    $border = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(220, 198, 162, 82)), 2
    $fName = New-Object System.Drawing.Font "Consolas", 13, ([System.Drawing.FontStyle]::Bold)
    $fTimer = New-Object System.Drawing.Font "Times New Roman", 24, ([System.Drawing.FontStyle]::Bold)
    $p1Col = [System.Drawing.ColorTranslator]::FromHtml($p1ColorHex)
    $p2Col = [System.Drawing.ColorTranslator]::FromHtml($p2ColorHex)

    # Timer box
    $g.FillRectangle($bgDark, 444, 14, 72, 46)
    $g.DrawRectangle($border, 444, 14, 72, 46)
    $sfC = New-Object System.Drawing.StringFormat
    $sfC.Alignment = [System.Drawing.StringAlignment]::Center
    $sfC.LineAlignment = [System.Drawing.StringAlignment]::Center
    $tBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(242, 224, 152))
    $g.DrawString($timer, $fTimer, $tBrush, (New-Object System.Drawing.RectangleF 444, 14, 72, 46), $sfC)

    # Round pips
    $pipOn = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(228, 186, 86))
    $pipOff = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(180, 26, 36, 52))
    for ($i = 0; $i -lt 2; $i++) {
        $g.FillRectangle($(if ($i -lt $p1Wins) { $pipOn } else { $pipOff }), (416 - $i * 20), 16, 14, 14)
        $g.DrawRectangle($border, (416 - $i * 20), 16, 14, 14)
        $g.FillRectangle($(if ($i -lt $p2Wins) { $pipOn } else { $pipOff }), (530 + $i * 20), 16, 14, 14)
        $g.DrawRectangle($border, (530 + $i * 20), 16, 14, 14)
    }

    # Names
    $b1 = New-Object System.Drawing.SolidBrush $p1Col
    $b2 = New-Object System.Drawing.SolidBrush $p2Col
    $sfR = New-Object System.Drawing.StringFormat; $sfR.Alignment = [System.Drawing.StringAlignment]::Far
    $g.DrawString($p1Name, $fName, $b1, 22, 12)
    $g.DrawString($p2Name, $fName, $b2, 938, 12, $sfR)

    # HP Bars
    $barBg = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(225, 18, 22, 32))
    $barPen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(200, 100, 120, 145)), 2
    $hp1 = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(62, 198, 134))
    $hp2 = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(218, 84, 72))
    $g.FillRectangle($barBg, 22, 34, 408, 22)
    $g.FillRectangle($hp1, 22, 34, [int](408 * $p1HpFrac), 22)
    $g.DrawRectangle($barPen, 22, 34, 408, 22)

    $g.FillRectangle($barBg, 530, 34, 408, 22)
    $p2W = [int](408 * $p2HpFrac)
    $g.FillRectangle($hp2, (530 + 408 - $p2W), 34, $p2W, 22)
    $g.DrawRectangle($barPen, 530, 34, 408, 22)

    # Qi & Guard Bars
    $qiBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(68, 174, 224))
    $gdBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(216, 188, 78))
    $g.FillRectangle($barBg, 22, 60, 250, 9); $g.FillRectangle($qiBrush, 22, 60, [int](250 * $p1QiFrac), 9); $g.DrawRectangle($barPen, 22, 60, 250, 9)
    $g.FillRectangle($barBg, 22, 72, 190, 6); $g.FillRectangle($gdBrush, 22, 72, 176, 6)

    $q2W = [int](250 * $p2QiFrac)
    $g.FillRectangle($barBg, 688, 60, 250, 9); $g.FillRectangle($qiBrush, (688 + 250 - $q2W), 60, $q2W, 9); $g.DrawRectangle($barPen, 688, 60, 250, 9)
    $g.FillRectangle($barBg, 748, 72, 190, 6); $g.FillRectangle($gdBrush, 766, 72, 172, 6)

    # Skill cooldown icons
    $iconNames = @('skill_1.png','skill_2.png','dash.png','ult_cast.png')
    for ($i = 0; $i -lt 4; $i++) {
        $p1Icon = Join-Path $assets "Characters\$p1CharId\icons\$($iconNames[$i])"
        $p2Icon = Join-Path $assets "Characters\$p2CharId\icons\$($iconNames[$i])"
        if (Test-Path $p1Icon) {
            $im = [System.Drawing.Bitmap]::FromFile($p1Icon)
            $g.DrawImage($im, (New-Object System.Drawing.Rectangle (22 + $i * 42), 84, 36, 36))
            $g.DrawRectangle($border, (22 + $i * 42), 84, 36, 36)
            $im.Dispose()
        }
        if (Test-Path $p2Icon) {
            $im = [System.Drawing.Bitmap]::FromFile($p2Icon)
            $g.DrawImage($im, (New-Object System.Drawing.Rectangle (902 - $i * 42), 84, 36, 36))
            $g.DrawRectangle($border, (902 - $i * 42), 84, 36, 36)
            $im.Dispose()
        }
    }

    $bgDark.Dispose(); $border.Dispose(); $fName.Dispose(); $fTimer.Dispose(); $tBrush.Dispose(); $sfC.Dispose(); $sfR.Dispose()
    $pipOn.Dispose(); $pipOff.Dispose(); $b1.Dispose(); $b2.Dispose(); $barBg.Dispose(); $barPen.Dispose(); $hp1.Dispose(); $hp2.Dispose(); $qiBrush.Dispose(); $gdBrush.Dispose()
}

$sword = Load-Fighter "sword_cultivator_01"
$spear = Load-Fighter "thunder_spear_01"

$vfxParry  = [System.Drawing.Bitmap]::FromFile((Join-Path $assets "VFX\combat\vfx_parry_flash.png"))
$vfxGuard  = [System.Drawing.Bitmap]::FromFile((Join-Path $assets "VFX\combat\vfx_guard_spark.png"))
$vfxPillar = [System.Drawing.Bitmap]::FromFile((Join-Path $assets "VFX\combat\vfx_sword_pillar.png"))
$vfxSeal   = [System.Drawing.Bitmap]::FromFile((Join-Path $assets "VFX\combat\vfx_ult_seal.png"))
$vfxLance  = [System.Drawing.Bitmap]::FromFile((Join-Path $assets "VFX\thunder_spear_01\vfx_thunder_lance.png"))
$vfxThrust = [System.Drawing.Bitmap]::FromFile((Join-Path $assets "VFX\thunder_spear_01\vfx_thunder_thrust.png"))
$vfxTSpark = [System.Drawing.Bitmap]::FromFile((Join-Path $assets "VFX\thunder_spear_01\vfx_thunder_spark.png"))

$sfCenter = New-Object System.Drawing.StringFormat; $sfCenter.Alignment = [System.Drawing.StringAlignment]::Center
$goldTitle = [System.Drawing.Color]::FromArgb(228, 198, 110)
$darkOutline = [System.Drawing.Color]::FromArgb(8, 12, 22)

# =========================================================
# 1. COVER IMAGE (630x500)
# =========================================================
$cover = New-Object System.Drawing.Bitmap 630, 500, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$cg = [System.Drawing.Graphics]::FromImage($cover)
$cg.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$cg.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
$cg.Clear([System.Drawing.Color]::FromArgb(5, 9, 20))

$cpSky = [System.Drawing.Bitmap]::FromFile((Join-Path $assets "Stages\cloud_pavilion_01\layer_0_sky.png"))
$cpFlr = [System.Drawing.Bitmap]::FromFile((Join-Path $assets "Stages\cloud_pavilion_01\floor_tile.png"))
$cg.DrawImage($cpSky, (New-Object System.Drawing.Rectangle -95, 0, 820, 440))
$topGrad = New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Object System.Drawing.Point 0, 0), (New-Object System.Drawing.Point 0, 175), ([System.Drawing.Color]::FromArgb(245, 5, 9, 20)), ([System.Drawing.Color]::FromArgb(0, 5, 9, 20))
$cg.FillRectangle($topGrad, 0, 0, 630, 174)
$topGrad.Dispose()
Draw-MirroredFloor $cg $cpFlr 630 412 88
$cpSky.Dispose(); $cpFlr.Dispose()

# Facing combat clash silhouette
$cSword = Get-FrameCrop $sword "skill_1" 3 $false
$cSpear = Get-FrameCrop $spear "skill_1" 3 $true
Draw-FighterAt $cg $cSword 200 418 2.95
Draw-FighterAt $cg $cSpear 430 418 2.95
$cSword.Bmp.Dispose(); $cSpear.Bmp.Dispose()

# Bright clash flash between weapons
$pfSrc = New-Object System.Drawing.Rectangle ([int]($vfxParry.Width / 5 * 2)), ([int]($vfxParry.Height * 0.20)), ([int]($vfxParry.Width / 5)), ([int]($vfxParry.Height * 0.58))
[ItchMediaComposer]::DrawAdditiveVfx($cover, $vfxParry, $pfSrc, (New-Object System.Drawing.Rectangle 205, 195, 220, 220), ([System.Drawing.Color]::FromArgb(255, 218, 92)), $false, $false, 0, 1.35, 0.08, 0.28)

# Dramatic dark vignette bottom & edges for title pop
$botVig = New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Object System.Drawing.Point 0, 0), (New-Object System.Drawing.Point 0, 165), ([System.Drawing.Color]::FromArgb(190, 4, 8, 18)), ([System.Drawing.Color]::FromArgb(0, 4, 8, 18))
$cg.FillRectangle($botVig, 0, 0, 630, 165); $botVig.Dispose()

$fCovTitle = New-Object System.Drawing.Font "Times New Roman", 36, ([System.Drawing.FontStyle]::Bold)
$fCovSub = New-Object System.Drawing.Font "Times New Roman", 13, ([System.Drawing.FontStyle]::Italic)
$fCovBadge = New-Object System.Drawing.Font "Consolas", 10, ([System.Drawing.FontStyle]::Bold)
[ItchMediaComposer]::DrawOutlinedText($cg, "IMMORTAL BLADE DUEL", $fCovTitle, 315, 28, $goldTitle, $darkOutline, 4, $sfCenter)

$goldLine = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(210, 224, 182, 82)), 2
$cg.DrawLine($goldLine, 120, 92, 296, 92)
$cg.DrawLine($goldLine, 334, 92, 510, 92)
$goldLine.Dispose()
[ItchMediaComposer]::DrawOutlinedText($cg, "◆", (New-Object System.Drawing.Font "Segoe UI Symbol", 11), 315, 80, $goldTitle, $darkOutline, 1, $sfCenter)
[ItchMediaComposer]::DrawOutlinedText($cg, "— Pinnacle of Sword Intent —", $fCovSub, 315, 102, ([System.Drawing.Color]::FromArgb(182, 212, 232)), $darkOutline, 2, $sfCenter)

# Corner Demo badge
$bFill = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(215, 12, 18, 32))
$bPen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(230, 224, 182, 82)), 2
$cg.FillRectangle($bFill, 488, 456, 124, 28)
$cg.DrawRectangle($bPen, 488, 456, 124, 28)
$bTxt = New-Object System.Drawing.SolidBrush $goldTitle
$cg.DrawString("PC DEMO v0.9", $fCovBadge, $bTxt, 550, 462, $sfCenter)
$bFill.Dispose(); $bPen.Dispose(); $bTxt.Dispose(); $fCovTitle.Dispose(); $fCovSub.Dispose(); $fCovBadge.Dispose()

$cover.Save((Join-Path $outDir "cover_630x500.png"), [System.Drawing.Imaging.ImageFormat]::Png)
$cg.Dispose(); $cover.Dispose()
Write-Host "[OK] cover_630x500.png"

# =========================================================
# 2. SCREENSHOT 1 — MAIN MENU (960x540)
# =========================================================
$s1 = New-Object System.Drawing.Bitmap 960, 540, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g1 = [System.Drawing.Graphics]::FromImage($s1)
$g1.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$g1.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
$g1.Clear([System.Drawing.Color]::FromArgb(5, 9, 20))

$cpSky2 = [System.Drawing.Bitmap]::FromFile((Join-Path $assets "Stages\cloud_pavilion_01\layer_0_sky.png"))
$cpSky2.RotateFlip([System.Drawing.RotateFlipType]::RotateNoneFlipX)
$cpFlr2 = [System.Drawing.Bitmap]::FromFile((Join-Path $assets "Stages\cloud_pavilion_01\floor_tile.png"))
$g1.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
$g1.DrawImage($cpSky2, (New-Object System.Drawing.Rectangle -360, 0, 1520, 540))
Draw-MirroredFloor $g1 $cpFlr2 960 448 96
$cpSky2.Dispose(); $cpFlr2.Dispose()

$mSword = Get-FrameCrop $sword "idle" 0 $false
$mSpear = Get-FrameCrop $spear "idle" 0 $true
Draw-FighterAt $g1 $mSword 580 448 2.15
Draw-FighterAt $g1 $mSpear 790 448 2.15
$mSword.Bmp.Dispose(); $mSpear.Bmp.Dispose()

# Ambient cyan/violet motes
$cyanMote = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(170, 92, 210, 224))
$vioMote = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(170, 184, 142, 230))
foreach ($pt in @(@(540,360),@(605,310),@(565,260),@(620,400),@(525,420))) { $g1.FillRectangle($cyanMote, $pt[0], $pt[1], 4, 4) }
foreach ($pt in @(@(745,350),@(810,295),@(775,245),@(835,385),@(720,415))) { $g1.FillRectangle($vioMote, $pt[0], $pt[1], 4, 4) }
$cyanMote.Dispose(); $vioMote.Dispose()

# Left horizontal gradient scrim
$scrim = New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Object System.Drawing.Point 0, 0), (New-Object System.Drawing.Point 560, 0), ([System.Drawing.Color]::FromArgb(215, 6, 11, 22)), ([System.Drawing.Color]::FromArgb(0, 6, 11, 22))
$g1.FillRectangle($scrim, 0, 0, 560, 540); $scrim.Dispose()

$fMenuT = New-Object System.Drawing.Font "Times New Roman", 23, ([System.Drawing.FontStyle]::Bold)
$fMenuS = New-Object System.Drawing.Font "Times New Roman", 11, ([System.Drawing.FontStyle]::Italic)
$fBtn   = New-Object System.Drawing.Font "Segoe UI", 13, ([System.Drawing.FontStyle]::Regular)
$fBtnB  = New-Object System.Drawing.Font "Segoe UI", 13, ([System.Drawing.FontStyle]::Bold)
$fFoot  = New-Object System.Drawing.Font "Consolas", 10, ([System.Drawing.FontStyle]::Regular)

[ItchMediaComposer]::DrawOutlinedText($g1, "IMMORTAL BLADE DUEL", $fMenuT, 32, 34, $goldTitle, $darkOutline, 3, (New-Object System.Drawing.StringFormat))
$gPen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(190, 224, 182, 82)), 2
$g1.DrawLine($gPen, 34, 78, 198, 78); $g1.DrawLine($gPen, 228, 78, 392, 78); $gPen.Dispose()
[ItchMediaComposer]::DrawOutlinedText($g1, "◆", (New-Object System.Drawing.Font "Segoe UI Symbol", 9), 213, 68, $goldTitle, $darkOutline, 1, $sfCenter)
[ItchMediaComposer]::DrawOutlinedText($g1, "— Pinnacle of Sword Intent —", $fMenuS, 34, 86, ([System.Drawing.Color]::FromArgb(174, 200, 220)), $darkOutline, 1, (New-Object System.Drawing.StringFormat))

$labels = @("Boss Challenge","Versus CPU","Local Versus","Training","Settings","Quit")
$by = 132
for ($i = 0; $i -lt $labels.Length; $i++) {
    if ($i -eq 4) {
        $sp = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(80, 224, 182, 82)), 1
        $g1.DrawLine($sp, 38, $by + 4, 290, $by + 4); $sp.Dispose()
        $by += 14
    }
    if ($i -eq 0) {
        $fb = New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Object System.Drawing.Point 32, 0), (New-Object System.Drawing.Point 404, 0), ([System.Drawing.Color]::FromArgb(220, 36, 56, 76)), ([System.Drawing.Color]::FromArgb(0, 26, 36, 50))
        $g1.FillRectangle($fb, 32, $by, 372, 36); $fb.Dispose()
        $bar = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(224, 182, 82))
        $g1.FillRectangle($bar, 32, $by + 2, 4, 32); $bar.Dispose()
        [ItchMediaComposer]::DrawOutlinedText($g1, "◆  $($labels[$i])", $fBtnB, 52, $by + 7, ([System.Drawing.Color]::FromArgb(230, 217, 168)), $darkOutline, 1, (New-Object System.Drawing.StringFormat))
    } else {
        $nb = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(46, 5, 10, 22))
        $g1.FillRectangle($nb, 32, $by, 372, 36); $nb.Dispose()
        [ItchMediaComposer]::DrawOutlinedText($g1, $labels[$i], $fBtn, 48, $by + 7, ([System.Drawing.Color]::FromArgb(217, 224, 230)), $darkOutline, 1, (New-Object System.Drawing.StringFormat))
    }
    $by += 40
}

# Footer Bar
$footBg = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(205, 4, 8, 18))
$footLine = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(100, 224, 182, 82)), 1
$g1.FillRectangle($footBg, 0, 502, 960, 38); $g1.DrawLine($footLine, 0, 502, 960, 502)
$dBr = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(195, 215, 225))
$hBr = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(154, 176, 194))
$sfR = New-Object System.Drawing.StringFormat; $sfR.Alignment = [System.Drawing.StringAlignment]::Far
$g1.DrawString("Confront the Bloodblade Demon Lord across two Blood Moon phases.", $fFoot, $dBr, 20, 513)
$g1.DrawString("[↑↓] Navigate  [Enter/J] Select  [Esc] Quit  v0.9", $fFoot, $hBr, 940, 513, $sfR)
$footBg.Dispose(); $footLine.Dispose(); $dBr.Dispose(); $hBr.Dispose(); $sfR.Dispose()
$fMenuT.Dispose(); $fMenuS.Dispose(); $fBtn.Dispose(); $fBtnB.Dispose(); $fFoot.Dispose()

$s1.Save((Join-Path $outDir "screenshot_1_main_menu.png"), [System.Drawing.Imaging.ImageFormat]::Png)
$g1.Dispose(); $s1.Dispose()
Write-Host "[OK] screenshot_1_main_menu.png"

# =========================================================
# 3. SCREENSHOT 2 — THUNDERPEAK CLIFF COMBAT (960x540)
# =========================================================
$s2 = New-Object System.Drawing.Bitmap 960, 540, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g2 = [System.Drawing.Graphics]::FromImage($s2)
$g2.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$g2.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
$g2.Clear([System.Drawing.Color]::FromArgb(6, 8, 18))

$tpFar  = [System.Drawing.Bitmap]::FromFile((Join-Path $assets "Stages\thunder_peak_01\bg_far.png"))
$tpMid  = [System.Drawing.Bitmap]::FromFile((Join-Path $assets "Stages\thunder_peak_01\bg_mid.png"))
$tpFlr  = [System.Drawing.Bitmap]::FromFile((Join-Path $assets "Stages\thunder_peak_01\floor_strip.png"))
$tpPlat = [System.Drawing.Bitmap]::FromFile((Join-Path $assets "Stages\thunder_peak_01\platform_oneway.png"))
$tpProp = [System.Drawing.Bitmap]::FromFile((Join-Path $assets "Stages\thunder_peak_01\prop_right.png"))
$g2.DrawImage($tpFar, (New-Object System.Drawing.Rectangle -80, 0, 1120, 472))
$g2.DrawImage($tpMid, (New-Object System.Drawing.Rectangle -80, 0, 1120, 472))
Draw-MirroredFloor $g2 $tpFlr 960 448 96
$g2.DrawImage($tpPlat, (New-Object System.Drawing.Rectangle 368, 366, 224, 64))
$g2.DrawImage($tpProp, (New-Object System.Drawing.Rectangle 868, 286, 68, 164))
$tpPropL = [ItchMediaComposer]::ToArgb32($tpProp); $tpPropL.RotateFlip([System.Drawing.RotateFlipType]::RotateNoneFlipX)
$g2.DrawImage($tpPropL, (New-Object System.Drawing.Rectangle 24, 286, 68, 164))
$tpFar.Dispose(); $tpMid.Dispose(); $tpFlr.Dispose(); $tpPlat.Dispose(); $tpProp.Dispose(); $tpPropL.Dispose()

# Rain streaks
$rainPen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(110, 170, 200, 232)), 2
for ($i = 0; $i -lt 48; $i++) {
    $rx = ($i * 73) % 980; $ry = ($i * 119) % 440
    $g2.DrawLine($rainPen, $rx, $ry, $rx - 10, $ry + 28)
}
$rainPen.Dispose()

$tP1 = Get-FrameCrop $spear "skill_1" 3 $false
$tP2 = Get-FrameCrop $sword "guard" 1 $true
Draw-FighterAt $g2 $tP1 250 448 2.15
Draw-FighterAt $g2 $tP2 715 448 2.15
$tP1.Bmp.Dispose(); $tP2.Bmp.Dispose()

$lanceSrc = New-Object System.Drawing.Rectangle ([int]($vfxLance.Width / 3)), 0, ([int]($vfxLance.Width / 3)), ([int]($vfxLance.Height / 2))
[ItchMediaComposer]::DrawAdditiveVfx($s2, $vfxLance, $lanceSrc, (New-Object System.Drawing.Rectangle 350, 316, 260, 110), ([System.Drawing.Color]::White), $true, $false, 0, 1.30, 0.08, 0.25)

$gsSrc = New-Object System.Drawing.Rectangle ([int]($vfxGuard.Width / 5 * 2)), ([int]($vfxGuard.Height * 0.20)), ([int]($vfxGuard.Width / 5)), ([int]($vfxGuard.Height * 0.58))
[ItchMediaComposer]::DrawAdditiveVfx($s2, $vfxGuard, $gsSrc, (New-Object System.Drawing.Rectangle 595, 312, 130, 130), ([System.Drawing.Color]::FromArgb(56, 242, 255)), $false, $true, 0, 1.30, 0.08, 0.25)

Draw-BattleHud $g2 "THUNDER LANCER" "AZURE SWORDSMAN" "#B884E6" "#48D8E6" 0.88 0.72 0.56 0.82 "84" 1 0 "thunder_spear_01" "sword_cultivator_01"
$s2.Save((Join-Path $outDir "screenshot_2_thunder_combat.png"), [System.Drawing.Imaging.ImageFormat]::Png)
$g2.Dispose(); $s2.Dispose()
Write-Host "[OK] screenshot_2_thunder_combat.png"

# =========================================================
# 4. SCREENSHOT 3 — BOSS ECLIPSE ON SWORD TOMB (960x540)
# =========================================================
$s3 = New-Object System.Drawing.Bitmap 960, 540, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g3 = [System.Drawing.Graphics]::FromImage($s3)
$g3.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$g3.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
$g3.Clear([System.Drawing.Color]::FromArgb(2, 2, 2))

$stFar  = [System.Drawing.Bitmap]::FromFile((Join-Path $assets "Stages\sword_tomb_01\bg_far.png"))
$stMid  = [System.Drawing.Bitmap]::FromFile((Join-Path $assets "Stages\sword_tomb_01\bg_mid.png"))
$stFlr  = [System.Drawing.Bitmap]::FromFile((Join-Path $assets "Stages\sword_tomb_01\floor_strip.png"))
$stPlat = [System.Drawing.Bitmap]::FromFile((Join-Path $assets "Stages\sword_tomb_01\platform_oneway.png"))
$stProp = [System.Drawing.Bitmap]::FromFile((Join-Path $assets "Stages\sword_tomb_01\prop_right.png"))
$g3.DrawImage($stFar, (New-Object System.Drawing.Rectangle -80, 0, 1120, 472))
$g3.DrawImage($stMid, (New-Object System.Drawing.Rectangle -80, 0, 1120, 472))
Draw-MirroredFloor $g3 $stFlr 960 448 96
$g3.DrawImage($stPlat, (New-Object System.Drawing.Rectangle 190, 320, 176, 40))
$g3.DrawImage($stPlat, (New-Object System.Drawing.Rectangle 594, 320, 176, 40))
$g3.DrawImage($stProp, (New-Object System.Drawing.Rectangle 834, 300, 114, 148))
$stPropL = [ItchMediaComposer]::ToArgb32($stProp); $stPropL.RotateFlip([System.Drawing.RotateFlipType]::RotateNoneFlipX)
$g3.DrawImage($stPropL, (New-Object System.Drawing.Rectangle 12, 300, 114, 148))
$stFar.Dispose(); $stMid.Dispose(); $stFlr.Dispose(); $stPlat.Dispose(); $stProp.Dispose(); $stPropL.Dispose()

# Embers rising
$emBr = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(200, 232, 74, 54))
for ($i = 0; $i -lt 30; $i++) { $g3.FillRectangle($emBr, (($i * 89 + 40) % 920), (440 - (($i * 53) % 340)), 4, 4) }
$emBr.Dispose()

$uP1 = Get-FrameCrop $sword "ult_cast" 3 $false
$uBoss = Get-FrameCrop $sword "hit" 1 $true 0.98 1.22 0.78
Draw-FighterAt $g3 $uP1 265 448 2.15
Draw-FighterAt $g3 $uBoss 665 448 2.15
$uP1.Bmp.Dispose(); $uBoss.Bmp.Dispose()

$sealSrc = New-Object System.Drawing.Rectangle ([int]($vfxSeal.Width / 4 * 2)), 0, ([int]($vfxSeal.Width / 4)), $vfxSeal.Height
$pilSrc  = New-Object System.Drawing.Rectangle ([int]($vfxPillar.Width / 6 * 2)), 95, ([int]($vfxPillar.Width / 6)), 555
[ItchMediaComposer]::DrawAdditiveVfx($s3, $vfxSeal, $sealSrc, (New-Object System.Drawing.Rectangle 545, 412, 240, 72), ([System.Drawing.Color]::FromArgb(56, 242, 255)), $false, $false, 0, 1.35, 0.08, 0.25)
[ItchMediaComposer]::DrawAdditiveVfx($s3, $vfxPillar, $pilSrc, (New-Object System.Drawing.Rectangle 530, 28, 270, 428), ([System.Drawing.Color]::FromArgb(56, 242, 255)), $false, $false, 0, 1.28, 0.12, 0.30)

$fUlt = New-Object System.Drawing.Font "Times New Roman", 28, ([System.Drawing.FontStyle]::Bold)
[ItchMediaComposer]::DrawOutlinedText($g3, "MYRIAD SWORDS!", $fUlt, 480, 118, ([System.Drawing.Color]::FromArgb(236, 206, 98)), $darkOutline, 4, $sfCenter)
$fUlt.Dispose()

Draw-BattleHud $g3 "AZURE SWORDSMAN" "BLOODBLADE LORD [P2]" "#48D8E6" "#E64A4E" 0.64 0.34 0.0 0.72 "61" 1 1 "sword_cultivator_01" "boss_sword_demon_01"
$s3.Save((Join-Path $outDir "screenshot_3_boss_eclipse.png"), [System.Drawing.Imaging.ImageFormat]::Png)
$g3.Dispose(); $s3.Dispose()
Write-Host "[OK] screenshot_3_boss_eclipse.png"

# =========================================================
# 5. SCREENSHOT 4 — LOTUS SHRINE JUGGLE COMBO (960x540)
# =========================================================
$s4 = New-Object System.Drawing.Bitmap 960, 540, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g4 = [System.Drawing.Graphics]::FromImage($s4)
$g4.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$g4.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
$g4.Clear([System.Drawing.Color]::FromArgb(20, 38, 42))

$lsFar  = [System.Drawing.Bitmap]::FromFile((Join-Path $assets "Stages\lotus_shrine_01\bg_far.png"))
$lsMid  = [System.Drawing.Bitmap]::FromFile((Join-Path $assets "Stages\lotus_shrine_01\bg_mid.png"))
$lsFlr  = [System.Drawing.Bitmap]::FromFile((Join-Path $assets "Stages\lotus_shrine_01\floor_strip.png"))
$lsPlat = [System.Drawing.Bitmap]::FromFile((Join-Path $assets "Stages\lotus_shrine_01\platform_oneway.png"))
$lsProp = [System.Drawing.Bitmap]::FromFile((Join-Path $assets "Stages\lotus_shrine_01\prop_right.png"))
$g4.DrawImage($lsFar, (New-Object System.Drawing.Rectangle -80, 0, 1120, 472))
$g4.DrawImage($lsMid, (New-Object System.Drawing.Rectangle -80, 0, 1120, 472))
Draw-MirroredFloor $g4 $lsFlr 960 448 96
$g4.DrawImage($lsPlat, (New-Object System.Drawing.Rectangle 190, 384, 192, 66))
$g4.DrawImage($lsPlat, (New-Object System.Drawing.Rectangle 578, 384, 192, 66))
$g4.DrawImage($lsProp, (New-Object System.Drawing.Rectangle 866, 294, 64, 156))
$lsPropL = [ItchMediaComposer]::ToArgb32($lsProp); $lsPropL.RotateFlip([System.Drawing.RotateFlipType]::RotateNoneFlipX)
$g4.DrawImage($lsPropL, (New-Object System.Drawing.Rectangle 30, 294, 64, 156))
$lsFar.Dispose(); $lsMid.Dispose(); $lsFlr.Dispose(); $lsPlat.Dispose(); $lsProp.Dispose(); $lsPropL.Dispose()

$ffBr = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(200, 232, 196, 94))
for ($i = 0; $i -lt 22; $i++) { $g4.FillRectangle($ffBr, (($i * 97 + 60) % 860), (420 - (($i * 41) % 280)), 4, 4) }
$ffBr.Dispose()

$lP1 = Get-FrameCrop $spear "atk_3" 3 $false
$lP2 = Get-FrameCrop $sword "air_hit" 1 $true 0.76 1.35 0.68
Draw-FighterAt $g4 $lP1 395 448 2.15
Draw-FighterAt $g4 $lP2 520 355 2.15
$lP1.Bmp.Dispose(); $lP2.Bmp.Dispose()

$thSrc = New-Object System.Drawing.Rectangle ([int]($vfxThrust.Width / 5 * 2)), 0, ([int]($vfxThrust.Width / 5)), $vfxThrust.Height
$tsSrc = New-Object System.Drawing.Rectangle ([int]($vfxTSpark.Width / 5 * 2)), 0, ([int]($vfxTSpark.Width / 5)), $vfxTSpark.Height
[ItchMediaComposer]::DrawAdditiveVfx($s4, $vfxThrust, $thSrc, (New-Object System.Drawing.Rectangle 415, 258, 175, 115), ([System.Drawing.Color]::White), $true, $false, -28, 1.30, 0.08, 0.25)
[ItchMediaComposer]::DrawAdditiveVfx($s4, $vfxTSpark, $tsSrc, (New-Object System.Drawing.Rectangle 460, 260, 120, 120), ([System.Drawing.Color]::White), $true, $false, 12, 1.25, 0.08, 0.25)

$fCombo = New-Object System.Drawing.Font "Times New Roman", 22, ([System.Drawing.FontStyle]::Bold)
$fComboS = New-Object System.Drawing.Font "Consolas", 13, ([System.Drawing.FontStyle]::Bold)
[ItchMediaComposer]::DrawOutlinedText($g4, "4 HITS", $fCombo, 28, 200, ([System.Drawing.Color]::FromArgb(236, 206, 98)), $darkOutline, 3, (New-Object System.Drawing.StringFormat))
[ItchMediaComposer]::DrawOutlinedText($g4, "264 DMG", $fComboS, 32, 236, ([System.Drawing.Color]::FromArgb(196, 224, 240)), $darkOutline, 2, (New-Object System.Drawing.StringFormat))
$fCombo.Dispose(); $fComboS.Dispose()

Draw-BattleHud $g4 "THUNDER LANCER" "OBSIDIAN SWORDSMAN" "#B884E6" "#AD70E0" 0.80 0.46 0.68 0.44 "73" 0 1 "thunder_spear_01" "dark_sword_01"
$s4.Save((Join-Path $outDir "screenshot_4_lotus_shrine.png"), [System.Drawing.Imaging.ImageFormat]::Png)
$g4.Dispose(); $s4.Dispose()
Write-Host "[OK] screenshot_4_lotus_shrine.png"

$sword.Bmp.Dispose(); $spear.Bmp.Dispose()
$vfxParry.Dispose(); $vfxGuard.Dispose(); $vfxPillar.Dispose(); $vfxSeal.Dispose(); $vfxLance.Dispose(); $vfxThrust.Dispose(); $vfxTSpark.Dispose()
$sfCenter.Dispose()
Write-Host "=== Done! All 5 itch.io assets saved to $outDir ==="
