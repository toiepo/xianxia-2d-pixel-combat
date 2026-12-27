# Packs raw AI-generated action sprite grids from Assets/Raw/{CharacterId}/
# into a single 2048x2048 Atlas (128x128 cells, feet aligned to pivot (64, 128)),
# generates Assets/Characters/{CharacterId}/anim_manifest.json matching 60Hz ticks,
# prints a scale calibration report, and optionally outputs a dark-bg atlas_preview.png.
# Uses ONLY built-in .NET Framework classes (no external dependencies).

param(
    [string]$CharacterId = "sword_cultivator_01",
    [int]$CellSize = 0,
    [int]$AtlasSize = 0,
    [int]$TargetIdleHeightPx = 0,
    [double]$RenderScale = 0.0,
    [int]$BgTolerance = 0,
    [switch]$AllowPartial,
    [switch]$SkipBgRemove,
    [switch]$SkipPreview
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

Add-Type -AssemblyName System.Drawing

# Fast LockBits 4-connected edge BFS flood-fill background remover
# Also finds the largest opaque component's bottom Y (MainBodyBottomY = boots baseline, ignoring floating swords/sparks).
if (-not ([System.Management.Automation.PSTypeName]'AtlasBgCleanerV2').Type) {
    Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

public static class AtlasBgCleanerV2
{
    public static int[] Process(Bitmap cell, int tolerance, bool removeBg)
    {
        int w = cell.Width;
        int h = cell.Height;
        var rect = new Rectangle(0, 0, w, h);
        var data = cell.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        int stride = data.Stride;
        byte[] buf = new byte[stride * h];
        Marshal.Copy(data.Scan0, buf, 0, buf.Length);

        if (removeBg)
        {
            int[] cx = { 0, w - 1, 0, w - 1 };
            int[] cy = { 0, 0, h - 1, h - 1 };
            int sumR = 0, sumG = 0, sumB = 0;
            for (int k = 0; k < 4; k++)
            {
                int i = cy[k] * stride + cx[k] * 4;
                sumB += buf[i];
                sumG += buf[i + 1];
                sumR += buf[i + 2];
            }
            int bgR = sumR / 4, bgG = sumG / 4, bgB = sumB / 4;

            bool[] visited = new bool[w * h];
            var queue = new Queue<int>(w * 2 + h * 2);

            Action<int, int> tryEnqueue = (x, y) =>
            {
                int id = y * w + x;
                if (visited[id]) return;
                int p = y * stride + x * 4;
                if (buf[p + 3] == 0) { visited[id] = true; queue.Enqueue(id); return; }
                int dr = Math.Abs(buf[p + 2] - bgR);
                int dg = Math.Abs(buf[p + 1] - bgG);
                int db = Math.Abs(buf[p] - bgB);
                if (dr <= tolerance && dg <= tolerance && db <= tolerance)
                {
                    visited[id] = true;
                    queue.Enqueue(id);
                }
            };

            for (int x = 0; x < w; x++) { tryEnqueue(x, 0); tryEnqueue(x, h - 1); }
            for (int y = 0; y < h; y++) { tryEnqueue(0, y); tryEnqueue(w - 1, y); }

            while (queue.Count > 0)
            {
                int id = queue.Dequeue();
                int x = id % w;
                int y = id / w;
                buf[y * stride + x * 4 + 3] = 0;
                if (x > 0) tryEnqueue(x - 1, y);
                if (x + 1 < w) tryEnqueue(x + 1, y);
                if (y > 0) tryEnqueue(x, y - 1);
                if (y + 1 < h) tryEnqueue(x, y + 1);
            }
        }

        int minX = w, minY = h, maxX = -1, maxY = -1;
        for (int y = 0; y < h; y++)
        {
            int row = y * stride;
            for (int x = 0; x < w; x++)
            {
                if (buf[row + x * 4 + 3] > 12)
                {
                    if (x < minX) minX = x;
                    if (y < minY) minY = y;
                    if (x > maxX) maxX = x;
                    if (y > maxY) maxY = y;
                }
            }
        }

        int mainBottomY = maxY;
        if (maxX >= minX)
        {
            // Find largest 4-connected opaque component (= main character body, ignores detached sword/sparks).
            bool[] seen = new bool[w * h];
            var q = new Queue<int>();
            int bestSize = 0;
            for (int y = minY; y <= maxY; y++)
            {
                int row = y * stride;
                for (int x = minX; x <= maxX; x++)
                {
                    int id = y * w + x;
                    if (seen[id] || buf[row + x * 4 + 3] <= 12) continue;
                    seen[id] = true;
                    q.Enqueue(id);
                    int compSize = 0;
                    int compMaxY = y;
                    while (q.Count > 0)
                    {
                        int cur = q.Dequeue();
                        int cx = cur % w;
                        int cy = cur / w;
                        compSize++;
                        if (cy > compMaxY) compMaxY = cy;
                        if (cx > 0) { int n = cur - 1; if (!seen[n] && buf[cy * stride + (cx - 1) * 4 + 3] > 12) { seen[n] = true; q.Enqueue(n); } }
                        if (cx + 1 < w) { int n = cur + 1; if (!seen[n] && buf[cy * stride + (cx + 1) * 4 + 3] > 12) { seen[n] = true; q.Enqueue(n); } }
                        if (cy > minY) { int n = cur - w; if (!seen[n] && buf[(cy - 1) * stride + cx * 4 + 3] > 12) { seen[n] = true; q.Enqueue(n); } }
                        if (cy < maxY) { int n = cur + w; if (!seen[n] && buf[(cy + 1) * stride + cx * 4 + 3] > 12) { seen[n] = true; q.Enqueue(n); } }
                    }
                    if (compSize > bestSize)
                    {
                        bestSize = compSize;
                        mainBottomY = compMaxY;
                    }
                }
            }
        }

        Marshal.Copy(buf, 0, data.Scan0, buf.Length);
        cell.UnlockBits(data);
        return maxX < minX
            ? new[] { 1, 0, 0, 0, 0, 0 }
            : new[] { 0, minX, minY, maxX - minX + 1, maxY - minY + 1, mainBottomY };
    }
}
"@
}

$repoRoot = Split-Path -Parent $PSScriptRoot
$rawDir   = Join-Path $repoRoot "Assets\Raw\$CharacterId"
$charDir  = Join-Path $repoRoot "Assets\Characters\$CharacterId"
$cfgPath  = Join-Path $rawDir   "pack_config.json"
$outPng   = Join-Path $charDir  "visual_pack\$CharacterId.png"
$outJson  = Join-Path $charDir  "anim_manifest.json"
$prevPng  = Join-Path $rawDir   "atlas_preview.png"

$cfg = $null
if (Test-Path $cfgPath) {
    $cfg = Get-Content -Raw -Path $cfgPath | ConvertFrom-Json
}
if ($CellSize -le 0)           { $CellSize = if ($cfg -and $cfg.cell_size) { [int]$cfg.cell_size } else { 128 } }
if ($AtlasSize -le 0)          { $AtlasSize = if ($cfg -and $cfg.atlas_size) { [int]$cfg.atlas_size } else { 2048 } }
if ($TargetIdleHeightPx -le 0) { $TargetIdleHeightPx = if ($cfg -and $cfg.target_idle_height_px) { [int]$cfg.target_idle_height_px } else { 60 } }
if ($RenderScale -le 0.0)      { $RenderScale = if ($cfg -and $cfg.render_scale) { [double]$cfg.render_scale } else { 1.0 } }
if ($BgTolerance -le 0)        { $BgTolerance = if ($cfg -and $cfg.bg_tolerance) { [int]$cfg.bg_tolerance } else { 32 } }
$genPreview = (-not $SkipPreview) -and ($null -eq $cfg -or $null -eq $cfg.PSObject.Properties["generate_preview"] -or [bool]$cfg.generate_preview)

# Exact 22-animation spec (142 frames total <= 256 cells in 2048x2048 Atlas)
# Loop = $false for all combat, defense, reaction, and end-match clips (only idle/run/fall loop).
$specs = @(
    @{ Name = "idle";            File = "idle.png";            Cols = 4; Rows = 2; Frames = 8;  Loop = $true;  Ticks = @(5,5,5,5,5,5,5,5) }
    @{ Name = "run";             File = "run.png";             Cols = 4; Rows = 2; Frames = 8;  Loop = $true;  Ticks = @(4,4,4,4,4,4,4,4) }
    @{ Name = "jump_up";         File = "jump_up.png";         Cols = 3; Rows = 2; Frames = 6;  Loop = $false; Ticks = @(4,4,4,4,4,4) }
    @{ Name = "fall";            File = "fall.png";            Cols = 3; Rows = 2; Frames = 6;  Loop = $true;  Ticks = @(4,4,4,4,4,4) }
    @{ Name = "dash";            File = "dash.png";            Cols = 3; Rows = 2; Frames = 6;  Loop = $false; Ticks = @(2,2,2,2,2,2) }
    @{ Name = "atk_1";           File = "atk_1.png";           Cols = 4; Rows = 2; Frames = 8;  Loop = $false; Ticks = @(2,1,1,1,3,3,4,4) }
    @{ Name = "atk_2";           File = "atk_2.png";           Cols = 4; Rows = 2; Frames = 8;  Loop = $false; Ticks = @(3,3,2,1,2,3,4,4) }
    @{ Name = "atk_3";           File = "atk_3.png";           Cols = 5; Rows = 2; Frames = 10; Loop = $false; Ticks = @(3,3,2,2,2,2,3,3,4,4); RefFrame = 9 }
    @{ Name = "air_atk_1";       File = "air_atk_1.png";       Cols = 4; Rows = 2; Frames = 8;  Loop = $false; Ticks = @(2,2,1,2,2,2,2,3) }
    @{ Name = "skill_1";         File = "skill_1.png";         Cols = 4; Rows = 2; Frames = 8;  Loop = $false; Ticks = @(3,3,2,2,4,4,4,4) }
    @{ Name = "skill_2";         File = "skill_2.png";         Cols = 5; Rows = 2; Frames = 10; Loop = $false; Ticks = @(2,2,2,2,3,3,3,3,4,4); RefFrame = 9 }
    @{ Name = "ult_freeze_pose"; File = "ult_freeze_pose.png"; Cols = 3; Rows = 2; Frames = 6;  Loop = $false; Ticks = @(4,4,4,4,4,4) }
    @{ Name = "ult_cast";        File = "ult_cast.png";        Cols = 4; Rows = 2; Frames = 8;  Loop = $false; Ticks = @(4,5,5,8,8,6,6,6); UseMainBodyBaseline = $true }
    @{ Name = "guard";           File = "guard.png";           Cols = 3; Rows = 1; Frames = 3;  Loop = $false; Ticks = @(4,5,5); RefFrame = 0 }
    @{ Name = "blockstun";       File = "blockstun.png";       Cols = 3; Rows = 1; Frames = 3;  Loop = $false; Ticks = @(3,4,4); RefFrame = 2 }
    @{ Name = "parry";           File = "parry.png";           Cols = 3; Rows = 2; Frames = 6;  Loop = $false; Ticks = @(2,2,2,2,3,3); UseMainBodyBaseline = $true }
    @{ Name = "hit";             File = "hit.png";             Cols = 3; Rows = 1; Frames = 3;  Loop = $false; Ticks = @(3,4,5); RefFrame = 2 }
    @{ Name = "air_hit";         File = "air_hit.png";         Cols = 3; Rows = 1; Frames = 3;  Loop = $false; Ticks = @(4,4,4); ScaleFromClip = "hit"; Align = "center" }
    @{ Name = "knockdown";       File = "knockdown.png";       Cols = 3; Rows = 2; Frames = 6;  Loop = $false; Ticks = @(3,3,3,3,3,3); ScaleFromClip = "getup" }
    @{ Name = "getup";           File = "getup.png";           Cols = 3; Rows = 2; Frames = 6;  Loop = $false; Ticks = @(2,2,2,2,2,2); RefFrame = 5 }
    @{ Name = "victory";         File = "victory.png";         Cols = 3; Rows = 2; Frames = 6;  Loop = $false; Ticks = @(5,5,5,5,5,5) }
    @{ Name = "defeat";          File = "defeat.png";          Cols = 3; Rows = 2; Frames = 6;  Loop = $false; Ticks = @(5,5,5,5,5,5); ScaleFromClip = "getup" }
)

if (-not (Test-Path $rawDir)) { New-Item -ItemType Directory -Force -Path $rawDir | Out-Null }

$missing = @(); $present = @()
foreach ($s in $specs) {
    if (Test-Path (Join-Path $rawDir $s.File)) { $present += $s } else { $missing += $s }
}

if ($missing.Count -gt 0 -and -not $AllowPartial) {
    Write-Host "=== PackCharacterAtlas Status ($CharacterId): $($present.Count)/$($specs.Count) present ==="
    foreach ($s in $specs) {
        $status = if (Test-Path (Join-Path $rawDir $s.File)) { "OK" } else { "MISSING" }
        Write-Host ("{0,-18} {1,-22} {2}x{3,-4} {4,-8} {5}" -f $s.Name, $s.File, $s.Rows, $s.Cols, $s.Frames, $status)
    }
    exit 0
}

$atlasCols = [int]($AtlasSize / $CellSize)
$atlasMaxFrames = $atlasCols * $atlasCols
$totalPlanned = ($present | ForEach-Object { $_.Frames } | Measure-Object -Sum).Sum
if ($totalPlanned -gt $atlasMaxFrames) {
    throw "Planned frames ($totalPlanned) exceed Atlas capacity ($atlasMaxFrames cells of ${CellSize}px in ${AtlasSize}px)."
}

function Clean-And-Measure {
    param([System.Drawing.Bitmap]$Cell, [int]$Tol, [bool]$DoRemove)
    $res = [AtlasBgCleanerV2]::Process($Cell, $Tol, $DoRemove)
    return @{ Empty = ($res[0] -eq 1); X = $res[1]; Y = $res[2]; W = $res[3]; H = $res[4]; MainBottomY = $res[5] }
}

# Pre-compute reference scales from idle and any clip declaring RefFrame
$scaleMap = @{}
$uniformScale = 1.0
$idleSpec = $present | Where-Object { $_.Name -eq "idle" } | Select-Object -First 1
if ($idleSpec -and $TargetIdleHeightPx -gt 0) {
    $idleBmp = [System.Drawing.Bitmap]::FromFile((Join-Path $rawDir $idleSpec.File))
    $icw = [int]([math]::Floor($idleBmp.Width / $idleSpec.Cols))
    $ich = [int]([math]::Floor($idleBmp.Height / $idleSpec.Rows))
    $heights = @()
    for ($f = 0; $f -lt $idleSpec.Frames; $f++) {
        $col = $f % $idleSpec.Cols; $row = [math]::Floor($f / $idleSpec.Cols)
        $cell = New-Object System.Drawing.Bitmap $icw, $ich, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $cg = [System.Drawing.Graphics]::FromImage($cell)
        $cg.DrawImage($idleBmp, (New-Object System.Drawing.Rectangle 0, 0, $icw, $ich), ($col * $icw), ($row * $ich), $icw, $ich, [System.Drawing.GraphicsUnit]::Pixel)
        $cg.Dispose()
        $b = Clean-And-Measure -Cell $cell -Tol $BgTolerance -DoRemove (-not $SkipBgRemove)
        $cell.Dispose()
        if (-not $b.Empty) { $heights += $b.H }
    }
    $idleBmp.Dispose()
    if ($heights.Count -gt 0) {
        $avgH = ($heights | Measure-Object -Average).Average
        $uniformScale = $TargetIdleHeightPx / [double]$avgH
        $scaleMap["idle"] = $uniformScale
    }
}

foreach ($s in $present) {
    if ($s.ContainsKey("RefFrame") -and $s.RefFrame -ge 0 -and $TargetIdleHeightPx -gt 0) {
        $srcBmp = [System.Drawing.Bitmap]::FromFile((Join-Path $rawDir $s.File))
        $cw = [int]([math]::Floor($srcBmp.Width / $s.Cols))
        $ch = [int]([math]::Floor($srcBmp.Height / $s.Rows))
        $rf = [int]$s.RefFrame
        $rcol = $rf % $s.Cols; $rrow = [math]::Floor($rf / $s.Cols)
        $cell = New-Object System.Drawing.Bitmap $cw, $ch, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $cg = [System.Drawing.Graphics]::FromImage($cell)
        $cg.DrawImage($srcBmp, (New-Object System.Drawing.Rectangle 0, 0, $cw, $ch), ($rcol * $cw), ($rrow * $ch), $cw, $ch, [System.Drawing.GraphicsUnit]::Pixel)
        $cg.Dispose(); $srcBmp.Dispose()
        $rb = Clean-And-Measure -Cell $cell -Tol $BgTolerance -DoRemove (-not $SkipBgRemove)
        $cell.Dispose()
        if (-not $rb.Empty) { $scaleMap[$s.Name] = $TargetIdleHeightPx / [double]$rb.H }
    }
}

New-Item -ItemType Directory -Force -Path (Split-Path -Parent $outPng) | Out-Null
$atlas = New-Object System.Drawing.Bitmap $AtlasSize, $AtlasSize, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$ag = [System.Drawing.Graphics]::FromImage($atlas)
$ag.Clear([System.Drawing.Color]::Transparent)
$ag.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
$ag.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::Half

$animationsObj = [ordered]@{}
$reportRows = @()
$previewClips = @()
$nextIndex = 0
$pivotX = [int]($CellSize / 2)
$pivotY = $CellSize

foreach ($s in $present) {
    $srcBmp = [System.Drawing.Bitmap]::FromFile((Join-Path $rawDir $s.File))
    $cw = [int]([math]::Floor($srcBmp.Width / $s.Cols))
    $ch = [int]([math]::Floor($srcBmp.Height / $s.Rows))

    $clipScale = $uniformScale
    if ($s.ContainsKey("ScaleFromClip") -and $scaleMap.ContainsKey($s.ScaleFromClip)) {
        $clipScale = $scaleMap[$s.ScaleFromClip]
    } elseif ($scaleMap.ContainsKey($s.Name)) {
        $clipScale = $scaleMap[$s.Name]
    }
    $useMainBaseline = $s.ContainsKey("UseMainBodyBaseline") -and [bool]$s.UseMainBodyBaseline
    $alignMode = if ($s.ContainsKey("Align")) { [string]$s.Align } else { "feet" }

    $frameEntries = @()
    $clipIndices = @()
    $rawHeights = @()
    $finalHeights = @()

    for ($f = 0; $f -lt $s.Frames; $f++) {
        $col = $f % $s.Cols; $row = [math]::Floor($f / $s.Cols)
        $cell = New-Object System.Drawing.Bitmap $cw, $ch, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $cg = [System.Drawing.Graphics]::FromImage($cell)
        $cg.DrawImage($srcBmp, (New-Object System.Drawing.Rectangle 0, 0, $cw, $ch), ($col * $cw), ($row * $ch), $cw, $ch, [System.Drawing.GraphicsUnit]::Pixel)
        $cg.Dispose()

        $bounds = Clean-And-Measure -Cell $cell -Tol $BgTolerance -DoRemove (-not $SkipBgRemove)
        $destX = ($nextIndex % $atlasCols) * $CellSize
        $destY = [math]::Floor($nextIndex / $atlasCols) * $CellSize

        if (-not $bounds.Empty) {
            $scale = $clipScale
            if (($bounds.W * $scale) -gt $CellSize -or ($bounds.H * $scale) -gt $CellSize) {
                $scale = [math]::Min($CellSize / [double]$bounds.W, $CellSize / [double]$bounds.H)
            }
            $dw = [math]::Max(1, [int]([math]::Round($bounds.W * $scale)))
            $dh = [math]::Max(1, [int]([math]::Round($bounds.H * $scale)))
            $drawX = $destX + $pivotX - [int]([math]::Floor($dw / 2))

            if ($alignMode -eq "center") {
                # Center vertically around mid-height of a standing character (pivotY - target/2) so airborne hurt floats naturally.
                $centerTargetY = $pivotY - [int]([math]::Round($TargetIdleHeightPx / 2.0))
                $drawY = $destY + $centerTargetY - [int]([math]::Floor($dh / 2))
            } elseif ($useMainBaseline) {
                # Align largest connected component bottom (= boots) to pivotY while preserving detached sword/sparks.
                $bodyBottomScaled = [int]([math]::Round(($bounds.MainBottomY - $bounds.Y + 1) * $scale))
                $drawY = $destY + $pivotY - $bodyBottomScaled
            } else {
                $drawY = $destY + $pivotY - $dh
            }
            # Safety clamp so full frame (including floating sword/sparks) never clips outside the cell.
            $drawY = [math]::Max($destY, [math]::Min($destY + $CellSize - $dh, $drawY))

            $ag.DrawImage($cell, (New-Object System.Drawing.Rectangle $drawX, $drawY, $dw, $dh), $bounds.X, $bounds.Y, $bounds.W, $bounds.H, [System.Drawing.GraphicsUnit]::Pixel)
            $rawHeights += $bounds.H
            $finalHeights += $dh
        }

        $cell.Dispose()
        $frameEntries += [ordered]@{ index = $nextIndex; ticks = [int]$s.Ticks[$f] }
        $clipIndices += $nextIndex
        $nextIndex++
    }

    $srcBmp.Dispose()
    $animationsObj[$s.Name] = [ordered]@{ loop = [bool]$s.Loop; frames = $frameEntries }
    $avgRawH = if ($rawHeights.Count -gt 0) { ($rawHeights | Measure-Object -Average).Average } else { 0 }
    $avgFinH = if ($finalHeights.Count -gt 0) { ($finalHeights | Measure-Object -Average).Average } else { 0 }
    $totalTicks = ($s.Ticks | Measure-Object -Sum).Sum
    $alignDesc = if ($alignMode -eq "center") { "center" } elseif ($useMainBaseline) { "bodyFeet" } else { "feet" }
    $reportRows += [pscustomobject]@{
        Clip = $s.Name; Grid = "$($s.Rows)x$($s.Cols)"; Cells = $s.Frames; Ticks = $totalTicks
        Loop = $s.Loop; RawH = [math]::Round($avgRawH, 1); Scale = [math]::Round($clipScale, 4)
        FinalH = [math]::Round($avgFinH, 1); Align = $alignDesc
    }
    $previewClips += @{ Name = $s.Name; Indices = $clipIndices; Align = $alignDesc; Loop = $s.Loop; Ticks = $totalTicks }
}

$atlas.Save($outPng, [System.Drawing.Imaging.ImageFormat]::Png)

# Render dark-background preview sheet (each clip on its own labeled row, faint baseline at feet)
if ($genPreview) {
    $maxCols = ($previewClips | ForEach-Object { $_.Indices.Count } | Measure-Object -Maximum).Maximum
    $labelW = 148; $pCell = 96
    $pw = $labelW + $maxCols * $pCell + 8
    $ph = $previewClips.Count * $pCell + 8
    $prev = New-Object System.Drawing.Bitmap $pw, $ph, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $pg = [System.Drawing.Graphics]::FromImage($prev)
    $pg.Clear([System.Drawing.Color]::FromArgb(255, 18, 24, 36))
    $pg.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
    $pg.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::Half
    $borderPen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(80, 70, 90, 120)), 1
    $basePen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(140, 60, 210, 240)), 1
    $font = New-Object System.Drawing.Font "Consolas", 8.5, ([System.Drawing.FontStyle]::Regular)
    $textBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(230, 220, 232, 240))

    for ($r = 0; $r -lt $previewClips.Count; $r++) {
        $pc = $previewClips[$r]
        $ry = 4 + $r * $pCell
        $pg.DrawString("$($pc.Name)`n$($pc.Indices.Count)f | $($pc.Ticks)t | $($pc.Align)", $font, $textBrush, 8, ($ry + 26))
        for ($c = 0; $c -lt $pc.Indices.Count; $c++) {
            $idx = $pc.Indices[$c]
            $sx = ($idx % $atlasCols) * $CellSize
            $sy = [math]::Floor($idx / $atlasCols) * $CellSize
            $dx = $labelW + $c * $pCell
            $pg.DrawRectangle($borderPen, $dx, $ry, $pCell - 2, $pCell - 2)
            $pg.DrawLine($basePen, $dx + 2, $ry + $pCell - 4, $dx + $pCell - 4, $ry + $pCell - 4)
            $pg.DrawImage($atlas, (New-Object System.Drawing.Rectangle $dx, $ry, ($pCell - 2), ($pCell - 2)), $sx, $sy, $CellSize, $CellSize, [System.Drawing.GraphicsUnit]::Pixel)
        }
    }
    $prev.Save($prevPng, [System.Drawing.Imaging.ImageFormat]::Png)
    $font.Dispose(); $textBrush.Dispose(); $borderPen.Dispose(); $basePen.Dispose(); $pg.Dispose(); $prev.Dispose()
    Write-Host "Wrote dark preview: $prevPng ($pw x $ph)"
}

$ag.Dispose()
$atlas.Dispose()

$manifest = [ordered]@{
    sprite_sheet = "visual_pack/$CharacterId.png"
    frame_size = [ordered]@{ w = $CellSize; h = $CellSize }
    pivot = [ordered]@{ x = $pivotX; y = $pivotY }
    render_scale = $RenderScale
    animations = $animationsObj
}
$manifest | ConvertTo-Json -Depth 6 | Set-Content -Path $outJson -Encoding UTF8

Write-Host ""
Write-Host "=== Scale Calibration Report ($CharacterId) — Total Cells: $nextIndex / $atlasMaxFrames ==="
$reportRows | Format-Table -AutoSize
Write-Host "Packed $nextIndex frames into $outPng ($AtlasSize x $AtlasSize)"
Write-Host "Wrote manifest: $outJson"
