# Clean dual-row sprite sheet, portrait, and VFX packer for characters whose raw sheets
# pack 2 animations per file (e.g. lotus_fan_01). Protects ivory robes (#F4EFE6), masks
# bottom-right watermarks, uses body-core pivot_x anchoring, and emits red/green preview guides.

param(
    [Parameter(Mandatory=$true)][string]$CharacterId,
    [Parameter(Mandatory=$true)][string]$ConfigPath,
    [switch]$VerifyOnly,
    [switch]$SkipPreview
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

Add-Type -AssemblyName System.Drawing

if (-not ([System.Management.Automation.PSTypeName]'DualRowPacker').Type) {
    Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

public static class DualRowPacker
{
    public static void MaskWatermark(Bitmap bmp, bool isDarkBg)
    {
        int w = bmp.Width, h = bmp.Height;
        int x0 = (int)(w * 0.935);
        int y0 = (int)(h * 0.915);
        Color fill = isDarkBg ? Color.FromArgb(255, 0, 0, 0) : Color.FromArgb(255, 255, 255, 255);
        using (var g = Graphics.FromImage(bmp))
        using (var br = new SolidBrush(fill))
        {
            g.FillRectangle(br, x0, y0, w - x0, h - y0);
        }
    }

    public static void CleanWhiteBgProtectIvory(Bitmap bmp, int bgMinRgb, int bgMaxSat, int innerMinRgb, int innerMaxSat, bool defringe)
    {
        int w = bmp.Width, h = bmp.Height;
        var rect = new Rectangle(0, 0, w, h);
        var data = bmp.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        int stride = data.Stride;
        byte[] buf = new byte[stride * h];
        Marshal.Copy(data.Scan0, buf, 0, buf.Length);

        bool[] visited = new bool[w * h];
        var q = new Queue<int>(w * 2 + h * 2);

        Action<int, int> tryEnq = (x, y) =>
        {
            int id = y * w + x;
            if (visited[id]) return;
            int p = y * stride + x * 4;
            int r = buf[p + 2], g = buf[p + 1], b = buf[p];
            int minC = Math.Min(r, Math.Min(g, b));
            int maxC = Math.Max(r, Math.Max(g, b));
            if (minC >= bgMinRgb && (maxC - minC) <= bgMaxSat)
            {
                visited[id] = true;
                q.Enqueue(id);
            }
        };

        for (int x = 0; x < w; x++) { tryEnq(x, 0); tryEnq(x, h - 1); }
        for (int y = 0; y < h; y++) { tryEnq(0, y); tryEnq(w - 1, y); }

        while (q.Count > 0)
        {
            int id = q.Dequeue();
            int x = id % w, y = id / w;
            buf[y * stride + x * 4 + 3] = 0;
            if (x > 0) tryEnq(x - 1, y);
            if (x + 1 < w) tryEnq(x + 1, y);
            if (y > 0) tryEnq(x, y - 1);
            if (y + 1 < h) tryEnq(x, y + 1);
        }

        // Remove strictly pure-white trapped gaps between sleeves/ribbons/fans without touching ivory #F4EFE6.
        for (int y = 0; y < h; y++)
        {
            int row = y * stride;
            for (int x = 0; x < w; x++)
            {
                int id = y * w + x;
                if (visited[id]) continue;
                int p = row + x * 4;
                int r = buf[p + 2], g = buf[p + 1], b = buf[p];
                int minC = Math.Min(r, Math.Min(g, b));
                int maxC = Math.Max(r, Math.Max(g, b));
                if (minC >= innerMinRgb && (maxC - minC) <= innerMaxSat)
                {
                    visited[id] = true;
                    buf[p + 3] = 0;
                }
            }
        }

        // 1px outer halo defringe strictly touching cleared background.
        if (defringe)
        {
            var clearIds = new List<int>();
            for (int y = 0; y < h; y++)
            {
                int row = y * stride;
                for (int x = 0; x < w; x++)
                {
                    int id = y * w + x;
                    if (visited[id]) continue;
                    int p = row + x * 4;
                    if (buf[p + 3] <= 12) continue;
                    bool adj = (x > 0 && visited[id - 1]) || (x + 1 < w && visited[id + 1]) ||
                               (y > 0 && visited[id - w]) || (y + 1 < h && visited[id + w]);
                    if (!adj) continue;
                    int r = buf[p + 2], g = buf[p + 1], b = buf[p];
                    int minC = Math.Min(r, Math.Min(g, b));
                    int maxC = Math.Max(r, Math.Max(g, b));
                    if (minC >= 232 && (maxC - minC) <= 12)
                        clearIds.Add(id);
                }
            }
            for (int i = 0; i < clearIds.Count; i++)
            {
                int id = clearIds[i];
                buf[(id / w) * stride + (id % w) * 4 + 3] = 0;
            }
        }

        Marshal.Copy(buf, 0, data.Scan0, buf.Length);
        bmp.UnlockBits(data);
    }

    public static void ZeroNearBlackBg(Bitmap bmp, int maxRgb = 14)
    {
        int w = bmp.Width, h = bmp.Height;
        var rect = new Rectangle(0, 0, w, h);
        var data = bmp.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        int stride = data.Stride;
        byte[] buf = new byte[stride * h];
        Marshal.Copy(data.Scan0, buf, 0, buf.Length);
        for (int y = 0; y < h; y++)
        {
            int row = y * stride;
            for (int x = 0; x < w; x++)
            {
                int p = row + x * 4;
                int r = buf[p + 2], g = buf[p + 1], b = buf[p];
                if (r <= maxRgb && g <= maxRgb && b <= maxRgb)
                {
                    buf[p] = 0; buf[p + 1] = 0; buf[p + 2] = 0; buf[p + 3] = 255;
                }
            }
        }
        Marshal.Copy(buf, 0, data.Scan0, buf.Length);
        bmp.UnlockBits(data);
    }

    public static int[] FindRowSplits(Bitmap bmp, int rows, bool isDarkBg)
    {
        int w = bmp.Width, h = bmp.Height;
        var rect = new Rectangle(0, 0, w, h);
        var data = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        int stride = data.Stride;
        byte[] buf = new byte[stride * h];
        Marshal.Copy(data.Scan0, buf, 0, buf.Length);
        bmp.UnlockBits(data);

        int[] splits = new int[rows + 1];
        splits[0] = 0;
        splits[rows] = h;
        for (int r = 1; r < rows; r++)
        {
            int center = (int)Math.Round(h * (r / (double)rows));
            int band = (int)(h * 0.14);
            int yMin = Math.Max(1, center - band);
            int yMax = Math.Min(h - 2, center + band);
            int bestY = center;
            int bestCnt = int.MaxValue;
            int bestDist = int.MaxValue;
            for (int y = yMin; y <= yMax; y++)
            {
                int row = y * stride;
                int cnt = 0;
                for (int x = 0; x < w; x++)
                {
                    int p = row + x * 4;
                    bool on = isDarkBg
                        ? (buf[p + 2] > 20 || buf[p + 1] > 20 || buf[p] > 20)
                        : (buf[p + 3] > 20);
                    if (on) cnt++;
                }
                int dist = Math.Abs(y - center);
                if (cnt < bestCnt || (cnt == bestCnt && dist < bestDist))
                {
                    bestCnt = cnt;
                    bestDist = dist;
                    bestY = y;
                }
            }
            splits[r] = bestY;
        }
        return splits;
    }

    public static Rectangle[] SplitRowColumns(Bitmap rowBmp, int cols, bool isDarkBg)
    {
        int w = rowBmp.Width, h = rowBmp.Height;
        var rect = new Rectangle(0, 0, w, h);
        var data = rowBmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        int stride = data.Stride;
        byte[] buf = new byte[stride * h];
        Marshal.Copy(data.Scan0, buf, 0, buf.Length);
        rowBmp.UnlockBits(data);

        int[] colCount = new int[w];
        for (int x = 0; x < w; x++)
        {
            int cnt = 0;
            for (int y = 0; y < h; y++)
            {
                int p = y * stride + x * 4;
                bool on = isDarkBg
                    ? (buf[p + 2] > 20 || buf[p + 1] > 20 || buf[p] > 20)
                    : (buf[p + 3] > 20);
                if (on) cnt++;
            }
            colCount[x] = cnt;
        }

        // Find cols-1 optimal valley dividers between adjacent columns.
        int[] dividers = new int[cols + 1];
        dividers[0] = 0;
        dividers[cols] = w;
        for (int c = 1; c < cols; c++)
        {
            int approx = (int)Math.Round(w * (c / (double)cols));
            int span = (int)(w * (0.38 / cols));
            int xMin = Math.Max(dividers[c - 1] + 8, approx - span);
            int xMax = Math.Min(w - 8, approx + span);
            int bestX = approx;
            int bestVal = int.MaxValue;
            for (int x = xMin; x <= xMax; x++)
            {
                int val = colCount[x];
                if (val < bestVal) { bestVal = val; bestX = x; }
            }
            dividers[c] = bestX;
        }

        var bounds = new Rectangle[cols];
        for (int c = 0; c < cols; c++)
        {
            int x0 = dividers[c], x1 = dividers[c + 1];
            int minX = x1, maxX = x0 - 1, minY = h, maxY = -1;
            for (int y = 0; y < h; y++)
            {
                int row = y * stride;
                for (int x = x0; x < x1; x++)
                {
                    int p = row + x * 4;
                    bool on = isDarkBg
                        ? (buf[p + 2] > 20 || buf[p + 1] > 20 || buf[p] > 20)
                        : (buf[p + 3] > 20);
                    if (on)
                    {
                        if (x < minX) minX = x;
                        if (x > maxX) maxX = x;
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                    }
                }
            }
            bounds[c] = maxX >= minX
                ? new Rectangle(minX, minY, maxX - minX + 1, maxY - minY + 1)
                : new Rectangle(x0, 0, Math.Max(1, x1 - x0), h);
        }
        return bounds;
    }

    // Returns [coreX, minX, minY, maxX, maxY] weighted toward the torso/leg column density.
    public static int[] MeasureBodyCore(Bitmap frame)
    {
        int w = frame.Width, h = frame.Height;
        var rect = new Rectangle(0, 0, w, h);
        var data = frame.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        int stride = data.Stride;
        byte[] buf = new byte[stride * h];
        Marshal.Copy(data.Scan0, buf, 0, buf.Length);
        frame.UnlockBits(data);

        int minX = w, minY = h, maxX = -1, maxY = -1;
        for (int y = 0; y < h; y++)
        {
            int row = y * stride;
            for (int x = 0; x < w; x++)
            {
                if (buf[row + x * 4 + 3] > 20)
                {
                    if (x < minX) minX = x;
                    if (y < minY) minY = y;
                    if (x > maxX) maxX = x;
                    if (y > maxY) maxY = y;
                }
            }
        }
        if (maxX < minX) return new[] { w / 2, 0, 0, 0, 0 };

        int torsoStartY = minY + (int)((maxY - minY) * 0.25);
        int torsoEndY = minY + (int)((maxY - minY) * 0.90);
        double sumWx = 0, sumW = 0;
        for (int x = minX; x <= maxX; x++)
        {
            int colPx = 0;
            for (int y = torsoStartY; y <= torsoEndY; y++)
                if (buf[y * stride + x * 4 + 3] > 20) colPx++;
            double weight = colPx * colPx; // emphasize core body column over outstretched fans/ribbons
            sumWx += x * weight;
            sumW += weight;
        }
        int coreX = sumW > 0 ? (int)Math.Round(sumWx / sumW) : (minX + maxX) / 2;
        return new[] { coreX, minX, minY, maxX, maxY };
    }
}
"@
}

$repoRoot = Split-Path -Parent $PSScriptRoot
$cfg = Get-Content -Raw -Path $ConfigPath | ConvertFrom-Json
$rawDir = Join-Path $repoRoot "Assets\Raw\Characters\$CharacterId"
$outCharDir = Join-Path $repoRoot "Assets\Characters\$CharacterId"
$outAtlasDir = Join-Path $outCharDir "visual_pack"
New-Item -ItemType Directory -Force -Path $outAtlasDir | Out-Null

$cellW = [int]$cfg.cell_width
$cellH = [int]$cfg.cell_height
$atlasSize = [int]$cfg.atlas_size
$targetIdleH = [int]$cfg.target_idle_height
$pivotX = [int]$cfg.pivot_x
$footY = [int]$cfg.foot_y
$bgMin = [int]$cfg.bg_min_rgb
$bgSat = [int]$cfg.max_saturation
$inMin = [int]$cfg.interior_white_min_rgb
$inSat = [int]$cfg.interior_white_max_sat
$defringe = [bool]$cfg.defringe_edge

$clips = [ordered]@{}
$allFrames = New-Object System.Collections.Generic.List[object]

function Clone-ToArgb([string]$path) {
    $tmp = [System.Drawing.Bitmap]::new($path)
    $dst = New-Object System.Drawing.Bitmap($tmp.Width, $tmp.Height, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($dst)
    $g.DrawImage($tmp, 0, 0, $tmp.Width, $tmp.Height)
    $g.Dispose()
    $tmp.Dispose()
    return $dst
}

foreach ($entry in $cfg.dual_row_sheets) {
    $path = Join-Path $rawDir $entry.file
    if (-not (Test-Path $path)) { throw "Missing dual-row sheet: $path" }
    $sheet = Clone-ToArgb $path
    if ($cfg.mask_bottom_right_watermark) { [DualRowPacker]::MaskWatermark($sheet, $false) }
    [DualRowPacker]::CleanWhiteBgProtectIvory($sheet, $bgMin, $bgSat, $inMin, $inSat, $defringe)
    $rowSplits = [DualRowPacker]::FindRowSplits($sheet, 2, $false)
    $rowsDef = @($entry.top, $entry.bottom)
    $cols = [int]$entry.cols

    for ($r = 0; $r -lt 2; $r++) {
        $y0 = $rowSplits[$r]
        $rh = $rowSplits[$r + 1] - $y0
        $rowBmp = New-Object System.Drawing.Bitmap($sheet.Width, $rh, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $rg = [System.Drawing.Graphics]::FromImage($rowBmp)
        $rg.DrawImage($sheet, (New-Object System.Drawing.Rectangle(0, 0, $sheet.Width, $rh)), 0, $y0, $sheet.Width, $rh, [System.Drawing.GraphicsUnit]::Pixel)
        $rg.Dispose()

        $colBoxes = [DualRowPacker]::SplitRowColumns($rowBmp, $cols, $false)

        $def = $rowsDef[$r]
        $indices = @()
        for ($c = 0; $c -lt $cols; $c++) {
            $b = $colBoxes[$c]
            $crop = New-Object System.Drawing.Bitmap($b.Width, $b.Height, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
            $cg = [System.Drawing.Graphics]::FromImage($crop)
            $cg.DrawImage($rowBmp, (New-Object System.Drawing.Rectangle(0, 0, $b.Width, $b.Height)), $b.X, $b.Y, $b.Width, $b.Height, [System.Drawing.GraphicsUnit]::Pixel)
            $cg.Dispose()

            $m = [DualRowPacker]::MeasureBodyCore($crop)
            $idx = $allFrames.Count
            $indices += $idx
            $allFrames.Add([PSCustomObject]@{
                Index = $idx
                Clip = [string]$def.clip
                Airborne = [bool]$def.airborne
                Bitmap = $crop
                CoreX = $m[0]
                Width = $crop.Width
                Height = $crop.Height
            })
        }
        $clips[[string]$def.clip] = [PSCustomObject]@{
            loop = [bool]$def.loop
            ticks = [int]$def.ticks
            indices = $indices
        }
        $rowBmp.Dispose()
    }
    $sheet.Dispose()
}

# Lock uniform scale strictly from idle frame 0 height -> targetIdleH (60px).
$idleFrames = @($allFrames | Where-Object { $_.Clip -eq "idle" })
$idleAvgH = ($idleFrames | Measure-Object -Property Height -Average).Average
$globalScale = $targetIdleH / $idleAvgH
Write-Host ("[DualRowPacker] {0}: totalFrames={1}, idleAvgH={2:F1}px, globalScale={3:F4}" -f $CharacterId, $allFrames.Count, $idleAvgH, $globalScale)

$colsPerAtlas = [int][Math]::Floor($atlasSize / $cellW)
$rowsNeeded = [int][Math]::Ceiling($allFrames.Count / $colsPerAtlas)
$atlasH = [Math]::Min($atlasSize, [Math]::Max(256, [int]([Math]::Pow(2, [Math]::Ceiling([Math]::Log($rowsNeeded * $cellH, 2))))))
$atlas = New-Object System.Drawing.Bitmap($atlasSize, $atlasH, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$ag = [System.Drawing.Graphics]::FromImage($atlas)
$ag.Clear([System.Drawing.Color]::Transparent)
$ag.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
$ag.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality

$previewW = [int]($colsPerAtlas * $cellW)
$previewH = [int]($rowsNeeded * $cellH)
$preview = New-Object System.Drawing.Bitmap($previewW, $previewH, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$pg = [System.Drawing.Graphics]::FromImage($preview)
$pg.Clear([System.Drawing.Color]::FromArgb(255, 20, 25, 40))
$penPivot = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(190, 255, 65, 65), 1)
$penFoot  = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(190, 65, 255, 110), 1)
$penCell  = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(90, 120, 140, 180), 1)
$clipWarn = 0

foreach ($f in $allFrames) {
    $sw = [Math]::Max(1, [int][Math]::Round($f.Width * $globalScale))
    $sh = [Math]::Max(1, [int][Math]::Round($f.Height * $globalScale))
    $scCoreX = [int][Math]::Round($f.CoreX * $globalScale)

    $dx = $pivotX - $scCoreX
    if ($f.Airborne) {
        $dy = [int][Math]::Round(($cellH - $sh) * 0.5)
    } else {
        $dy = $footY - $sh
    }

    if ($dx -lt 0 -or $dy -lt 0 -or ($dx + $sw) -gt $cellW -or ($dy + $sh) -gt $cellH) {
        $dx = [Math]::Max(0, [Math]::Min($cellW - $sw, $dx))
        $dy = [Math]::Max(0, [Math]::Min($cellH - $sh, $dy))
        $clipWarn++
    }

    $col = [int]($f.Index % $colsPerAtlas)
    $row = [int][Math]::Floor($f.Index / $colsPerAtlas)
    $ox = [int]($col * $cellW)
    $oy = [int]($row * $cellH)

    $dstRect = New-Object System.Drawing.Rectangle(($ox + $dx), ($oy + $dy), $sw, $sh)
    $ag.DrawImage($f.Bitmap, $dstRect)
    $pg.DrawImage($f.Bitmap, $dstRect)
    $pg.DrawRectangle($penCell, $ox, $oy, ($cellW - 1), ($cellH - 1))
    $pg.DrawLine($penPivot, ($ox + $pivotX), $oy, ($ox + $pivotX), ($oy + $cellH - 1))
    $pg.DrawLine($penFoot, $ox, ($oy + $footY), ($ox + $cellW - 1), ($oy + $footY))
    $f.Bitmap.Dispose()
}

$ag.Dispose()
$pg.Dispose()
$penPivot.Dispose(); $penFoot.Dispose(); $penCell.Dispose()

# Build anim_manifest.json with base clips + runtime aliases.
$animsObj = [ordered]@{}
foreach ($k in $clips.Keys) {
    $c = $clips[$k]
    $frameArr = @($c.indices | ForEach-Object { [ordered]@{ index = $_; ticks = $c.ticks } })
    $animsObj[$k] = [ordered]@{ loop = $c.loop; frames = $frameArr }
}
if ($cfg.aliases) {
    foreach ($prop in $cfg.aliases.PSObject.Properties) {
        $aliasName = $prop.Name
        $spec = [string]$prop.Value
        if ($spec -match '^([^:]+):(.+)$') {
            $srcName = $Matches[1]
            $pick = @($Matches[2].Split(',') | ForEach-Object { [int]$_ })
            $src = $clips[$srcName]
            $frameArr = @($pick | ForEach-Object { [ordered]@{ index = $src.indices[$_]; ticks = $src.ticks } })
            $animsObj[$aliasName] = [ordered]@{ loop = $false; frames = $frameArr }
        } else {
            $src = $clips[$spec]
            $frameArr = @($src.indices | ForEach-Object { [ordered]@{ index = $_; ticks = $src.ticks } })
            $animsObj[$aliasName] = [ordered]@{ loop = $src.loop; frames = $frameArr }
        }
    }
}

$manifest = [ordered]@{
    sprite_sheet = "visual_pack/$CharacterId.png"
    cell_width   = $cellW
    cell_height  = $cellH
    pivot_x      = $pivotX
    pivot_y      = $footY
    frame_size   = [ordered]@{ w = $cellW; h = $cellH }
    pivot        = [ordered]@{ x = $pivotX; y = $footY }
    render_scale = 1
    animations   = $animsObj
}

if (-not $VerifyOnly) {
    $atlasPath = Join-Path $outAtlasDir "$CharacterId.png"
    $atlas.Save($atlasPath, [System.Drawing.Imaging.ImageFormat]::Png)
    $manifestPath = Join-Path $outCharDir "anim_manifest.json"
    ($manifest | ConvertTo-Json -Depth 6) | Set-Content -Path $manifestPath -Encoding UTF8
    if (-not $SkipPreview) {
        $previewPath = Join-Path $rawDir "atlas_preview.png"
        $preview.Save($previewPath, [System.Drawing.Imaging.ImageFormat]::Png)
    }
    Write-Host "[OK] Saved atlas (${atlasSize}x${atlasH}), manifest, and preview (clipWarnings=$clipWarn)."
}
$atlas.Dispose()
$preview.Dispose()

# Crop crisp square portrait.png from right half of concept_ref.png.
if ($cfg.portrait_source -and -not $VerifyOnly) {
    $cPath = Join-Path $rawDir $cfg.portrait_source
    if (Test-Path $cPath) {
        $concept = Clone-ToArgb $cPath
        $rx = [int]($concept.Width * 0.50)
        $rw = $concept.Width - $rx
        $half = New-Object System.Drawing.Bitmap($rw, $concept.Height, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $hg = [System.Drawing.Graphics]::FromImage($half)
        $hg.DrawImage($concept, (New-Object System.Drawing.Rectangle(0, 0, $rw, $concept.Height)), $rx, 0, $rw, $concept.Height, [System.Drawing.GraphicsUnit]::Pixel)
        $hg.Dispose(); $concept.Dispose()
        [DualRowPacker]::CleanWhiteBgProtectIvory($half, $bgMin, $bgSat, $inMin, $inSat, $defringe)

        $m = [DualRowPacker]::MeasureBodyCore($half)
        $bx = [Math]::Max(0, $m[1] - 8); $by = [Math]::Max(0, $m[2] - 8)
        $bw = [Math]::Min($half.Width - $bx, ($m[3] - $m[1] + 1) + 16)
        $bh = [Math]::Min($half.Height - $by, ($m[4] - $m[2] + 1) + 16)
        $side = [Math]::Max($bw, $bh)
        $port = New-Object System.Drawing.Bitmap(128, 128, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $pg2 = [System.Drawing.Graphics]::FromImage($port)
        $pg2.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $pg2.Clear([System.Drawing.Color]::Transparent)
        $ox = [int](($side - $bw) * 0.5 * (128.0 / $side))
        $oy = [int](($side - $bh) * 0.5 * (128.0 / $side))
        $dw = [int]($bw * (128.0 / $side))
        $dh = [int]($bh * (128.0 / $side))
        $pg2.DrawImage($half, (New-Object System.Drawing.Rectangle($ox, $oy, $dw, $dh)), $bx, $by, $bw, $bh, [System.Drawing.GraphicsUnit]::Pixel)
        $pg2.Dispose(); $half.Dispose()
        $port.Save((Join-Path $outCharDir "portrait.png"), [System.Drawing.Imaging.ImageFormat]::Png)
        $port.Dispose()
        Write-Host "[OK] Saved portrait.png (128x128)."
    }
}

# Export VFX strips into Assets/VFX/lotus_fan_01/.
if ($cfg.vfx_output_dir -and $cfg.vfx_raw_dir -and -not $VerifyOnly) {
    $vfxOut = Join-Path $repoRoot $cfg.vfx_output_dir
    $vfxRaw = Join-Path $repoRoot $cfg.vfx_raw_dir
    New-Item -ItemType Directory -Force -Path $vfxOut | Out-Null

    function Export-VfxRows([string]$file, [int]$rows, [int]$cols, [bool]$isDark, [string[]]$names, [int[]]$outW, [int[]]$outH) {
        $vp = Join-Path $vfxRaw $file
        if (-not (Test-Path $vp)) { Write-Host "[WARN] Missing VFX sheet: $vp"; return }
        $vb = Clone-ToArgb $vp
        [DualRowPacker]::MaskWatermark($vb, $isDark)
        if ($isDark) { [DualRowPacker]::ZeroNearBlackBg($vb, 14) }
        else { [DualRowPacker]::CleanWhiteBgProtectIvory($vb, $bgMin, $bgSat, $inMin, $inSat, $defringe) }
        $rs = [DualRowPacker]::FindRowSplits($vb, $rows, $isDark)
        for ($r = 0; $r -lt $rows; $r++) {
            $y0 = $rs[$r]; $rh = $rs[$r + 1] - $y0
            $rb = New-Object System.Drawing.Bitmap($vb.Width, $rh, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
            $g = [System.Drawing.Graphics]::FromImage($rb)
            $g.DrawImage($vb, (New-Object System.Drawing.Rectangle(0, 0, $vb.Width, $rh)), 0, $y0, $vb.Width, $rh, [System.Drawing.GraphicsUnit]::Pixel)
            $g.Dispose()

            $cb = [DualRowPacker]::SplitRowColumns($rb, $cols, $isDark)
            $cw = $outW[$r]; $ch = $outH[$r]
            $stripW = [int]($cw * $cols)
            $strip = New-Object System.Drawing.Bitmap($stripW, $ch, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
            $sg = [System.Drawing.Graphics]::FromImage($strip)
            $sg.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
            $sg.Clear($(if ($isDark) { [System.Drawing.Color]::FromArgb(255, 0, 0, 0) } else { [System.Drawing.Color]::Transparent }))

            for ($c = 0; $c -lt $cols; $c++) {
                $box = $cb[$c]
                $scale = [Math]::Min(($cw - 6.0) / $box.Width, ($ch - 6.0) / $box.Height)
                $dw = [Math]::Max(1, [int][Math]::Round($box.Width * $scale))
                $dh = [Math]::Max(1, [int][Math]::Round($box.Height * $scale))
                $dx = [int]($c * $cw + [Math]::Round(($cw - $dw) * 0.5))
                $dy = [int][Math]::Round(($ch - $dh) * 0.5)
                $dstVfx = New-Object System.Drawing.Rectangle($dx, $dy, $dw, $dh)
                $sg.DrawImage($rb, $dstVfx, $box.X, $box.Y, $box.Width, $box.Height, [System.Drawing.GraphicsUnit]::Pixel)
            }
            $sg.Dispose(); $rb.Dispose()
            $strip.Save((Join-Path $vfxOut $names[$r]), [System.Drawing.Imaging.ImageFormat]::Png)
            $strip.Dispose()
            Write-Host "[OK] Exported VFX $($names[$r]) (${cols}f @ ${cw}x${ch})."
        }
        $vb.Dispose()
    }

    Export-VfxRows $cfg.vfx_projectiles_sheet 2 4 $false @("proj_lotus_fan.png", "proj_lotus_petal.png") @(96, 96) @(96, 96)
    Export-VfxRows $cfg.vfx_energy_sheet 3 4 $true @("vfx_lotus_slash.png", "vfx_lotus_gust.png", "vfx_lotus_ult.png") @(128, 128, 128) @(128, 128, 192)

    # Generate 4 crisp 32x32 skill cooldown icons directly from packed character/VFX assets.
    $iconsDir = Join-Path $outCharDir "icons"
    New-Item -ItemType Directory -Force -Path $iconsDir | Out-Null
    $iconBg = [System.Drawing.Color]::FromArgb(255, 22, 16, 30)

    function Save-IconFromStrip([string]$stripPath, [int]$cols, [int]$frameIdx, [string]$outName, [bool]$isDarkBg) {
        if (-not (Test-Path $stripPath)) { return }
        $s = Clone-ToArgb $stripPath
        $fw = [int]($s.Width / $cols); $fh = $s.Height
        $cell = New-Object System.Drawing.Bitmap($fw, $fh, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $cg = [System.Drawing.Graphics]::FromImage($cell)
        $cg.DrawImage($s, (New-Object System.Drawing.Rectangle(0, 0, $fw, $fh)), ($frameIdx * $fw), 0, $fw, $fh, [System.Drawing.GraphicsUnit]::Pixel)
        $cg.Dispose(); $s.Dispose()

        if ($isDarkBg) {
            # Convert black additive background to alpha for crisp compositing over dark icon frame.
            $d = $cell.LockBits((New-Object System.Drawing.Rectangle(0, 0, $fw, $fh)), [System.Drawing.Imaging.ImageLockMode]::ReadWrite, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
            $buf = New-Object byte[] ($d.Stride * $fh)
            [System.Runtime.InteropServices.Marshal]::Copy($d.Scan0, $buf, 0, $buf.Length)
            for ($i = 0; $i -lt $buf.Length; $i += 4) {
                $mx = [Math]::Max($buf[$i], [Math]::Max($buf[$i + 1], $buf[$i + 2]))
                $buf[$i + 3] = if ($mx -le 18) { [byte]0 } else { [byte][Math]::Min(255, [int]($mx * 1.15)) }
            }
            [System.Runtime.InteropServices.Marshal]::Copy($buf, 0, $d.Scan0, $buf.Length)
            $cell.UnlockBits($d)
        }

        $m = [DualRowPacker]::MeasureBodyCore($cell)
        $bx = [Math]::Max(0, $m[1] - 2); $by = [Math]::Max(0, $m[2] - 2)
        $bw = [Math]::Min($fw - $bx, ($m[3] - $m[1] + 1) + 4)
        $bh = [Math]::Min($fh - $by, ($m[4] - $m[2] + 1) + 4)

        $icon = New-Object System.Drawing.Bitmap(32, 32, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $ig = [System.Drawing.Graphics]::FromImage($icon)
        $ig.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $ig.Clear($iconBg)
        $sc = [Math]::Min(28.0 / [Math]::Max(1, $bw), 28.0 / [Math]::Max(1, $bh))
        $dw = [Math]::Max(1, [int][Math]::Round($bw * $sc))
        $dh = [Math]::Max(1, [int][Math]::Round($bh * $sc))
        $dx = [int][Math]::Round((32 - $dw) * 0.5)
        $dy = [int][Math]::Round((32 - $dh) * 0.5)
        $ig.DrawImage($cell, (New-Object System.Drawing.Rectangle($dx, $dy, $dw, $dh)), $bx, $by, $bw, $bh, [System.Drawing.GraphicsUnit]::Pixel)
        $ig.Dispose(); $cell.Dispose()
        $icon.Save((Join-Path $iconsDir $outName), [System.Drawing.Imaging.ImageFormat]::Png)
        $icon.Dispose()
        Write-Host "[OK] Exported icon $outName (32x32)."
    }

    Save-IconFromStrip (Join-Path $vfxOut "proj_lotus_fan.png") 4 0 "skill_1.png" $false
    Save-IconFromStrip (Join-Path $vfxOut "vfx_lotus_gust.png") 4 2 "skill_2.png" $true
    Save-IconFromStrip (Join-Path $vfxOut "vfx_lotus_ult.png")  4 2 "ult_cast.png" $true

    # Dash icon from dash_fwd frame 1 inside the packed atlas.
    $atlasPathI = Join-Path $outAtlasDir "$CharacterId.png"
    if ((Test-Path $atlasPathI) -and $clips.Contains("dash_fwd")) {
        $ab = Clone-ToArgb $atlasPathI
        $dashIdx = [int]$clips["dash_fwd"].indices[1]
        $dc = $dashIdx % $colsPerAtlas; $dr = [int][Math]::Floor($dashIdx / $colsPerAtlas)
        $dcrop = New-Object System.Drawing.Bitmap($cellW, $cellH, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $dg = [System.Drawing.Graphics]::FromImage($dcrop)
        $dg.DrawImage($ab, (New-Object System.Drawing.Rectangle(0, 0, $cellW, $cellH)), ($dc * $cellW), ($dr * $cellH), $cellW, $cellH, [System.Drawing.GraphicsUnit]::Pixel)
        $dg.Dispose(); $ab.Dispose()
        $dm = [DualRowPacker]::MeasureBodyCore($dcrop)
        $dbx = [Math]::Max(0, $dm[1] - 2); $dby = [Math]::Max(0, $dm[2] - 2)
        $dbw = [Math]::Min($cellW - $dbx, ($dm[3] - $dm[1] + 1) + 4)
        $dbh = [Math]::Min($cellH - $dby, ($dm[4] - $dm[2] + 1) + 4)
        $dicon = New-Object System.Drawing.Bitmap(32, 32, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $dig = [System.Drawing.Graphics]::FromImage($dicon)
        $dig.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $dig.Clear($iconBg)
        $dsc = [Math]::Min(28.0 / [Math]::Max(1, $dbw), 28.0 / [Math]::Max(1, $dbh))
        $ddw = [Math]::Max(1, [int][Math]::Round($dbw * $dsc))
        $ddh = [Math]::Max(1, [int][Math]::Round($dbh * $dsc))
        $dig.DrawImage($dcrop, (New-Object System.Drawing.Rectangle([int][Math]::Round((32 - $ddw) * 0.5), [int][Math]::Round((32 - $ddh) * 0.5), $ddw, $ddh)), $dbx, $dby, $dbw, $dbh, [System.Drawing.GraphicsUnit]::Pixel)
        $dig.Dispose(); $dcrop.Dispose()
        $dicon.Save((Join-Path $iconsDir "dash.png"), [System.Drawing.Imaging.ImageFormat]::Png)
        $dicon.Dispose()
        Write-Host "[OK] Exported icon dash.png (32x32)."
    }
}
