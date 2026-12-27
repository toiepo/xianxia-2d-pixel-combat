# Packs raw AI-generated action sprite grids from Assets/Raw/{CharacterId}/
# into a single 2048x2048 Atlas (128x128 cells, feet aligned to pivot (64, 128))
# and generates Assets/Characters/{CharacterId}/anim_manifest.json matching 60Hz ticks.
# Uses ONLY built-in .NET Framework classes (no external dependencies).

param(
    [string]$CharacterId = "sword_cultivator_01",
    [int]$CellSize = 0,
    [int]$AtlasSize = 0,
    [int]$TargetIdleHeightPx = 0,
    [double]$RenderScale = 0.0,
    [int]$BgTolerance = 0,
    [switch]$AllowPartial,
    [switch]$SkipBgRemove
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

Add-Type -AssemblyName System.Drawing

# Fast LockBits 4-connected edge BFS flood-fill background remover (keeps interior whites intact)
if (-not ([System.Management.Automation.PSTypeName]'AtlasBgCleaner').Type) {
    Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

public static class AtlasBgCleaner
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
                int p = y * stride + x * 4;
                buf[p + 3] = 0; // transparent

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

        Marshal.Copy(buf, 0, data.Scan0, buf.Length);
        cell.UnlockBits(data);
        return maxX < minX ? new[] { 1, 0, 0, 0, 0 } : new[] { 0, minX, minY, maxX - minX + 1, maxY - minY + 1 };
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

# Load defaults from pack_config.json when present (CLI params override)
$cfg = $null
if (Test-Path $cfgPath) {
    $cfg = Get-Content -Raw -Path $cfgPath | ConvertFrom-Json
}
if ($CellSize -le 0)           { $CellSize = if ($cfg -and $cfg.cell_size) { [int]$cfg.cell_size } else { 128 } }
if ($AtlasSize -le 0)          { $AtlasSize = if ($cfg -and $cfg.atlas_size) { [int]$cfg.atlas_size } else { 2048 } }
if ($TargetIdleHeightPx -le 0) { $TargetIdleHeightPx = if ($cfg -and $cfg.target_idle_height_px) { [int]$cfg.target_idle_height_px } else { 60 } }
if ($RenderScale -le 0.0)      { $RenderScale = if ($cfg -and $cfg.render_scale) { [double]$cfg.render_scale } else { 1.0 } }
if ($BgTolerance -le 0)        { $BgTolerance = if ($cfg -and $cfg.bg_tolerance) { [int]$cfg.bg_tolerance } else { 32 } }

# Exact 22-animation spec (157 frames total, fits 16x16 = 256 cells in 2048x2048 Atlas)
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
    @{ Name = "ult_cast";        File = "ult_cast.png";        Cols = 4; Rows = 2; Frames = 8;  Loop = $false; Ticks = @(4,5,5,8,8,6,6,6) }
    @{ Name = "guard";           File = "guard.png";           Cols = 3; Rows = 1; Frames = 3;  Loop = $true;  Ticks = @(4,5,5); RefFrame = 0 }
    @{ Name = "blockstun";       File = "blockstun.png";       Cols = 3; Rows = 1; Frames = 3;  Loop = $false; Ticks = @(3,4,4); RefFrame = 2 }
    @{ Name = "parry";           File = "parry.png";           Cols = 3; Rows = 2; Frames = 6;  Loop = $false; Ticks = @(2,2,2,3,3,4) }
    @{ Name = "hit";             File = "hit.png";             Cols = 3; Rows = 1; Frames = 3;  Loop = $false; Ticks = @(3,4,5); RefFrame = 2 }
    @{ Name = "air_hit";         File = "air_hit.png";         Cols = 3; Rows = 1; Frames = 3;  Loop = $false; Ticks = @(4,4,4); RefFrame = 0 }
    @{ Name = "knockdown";       File = "knockdown.png";       Cols = 3; Rows = 2; Frames = 6;  Loop = $false; Ticks = @(3,3,3,4,4,4) }
    @{ Name = "getup";           File = "getup.png";           Cols = 3; Rows = 2; Frames = 6;  Loop = $false; Ticks = @(3,3,3,4,4,4) }
    @{ Name = "victory";         File = "victory.png";         Cols = 3; Rows = 2; Frames = 6;  Loop = $true;  Ticks = @(5,5,5,5,5,5) }
    @{ Name = "defeat";          File = "defeat.png";          Cols = 3; Rows = 2; Frames = 6;  Loop = $false; Ticks = @(5,5,5,5,5,5) }
)

if (-not (Test-Path $rawDir)) {
    New-Item -ItemType Directory -Force -Path $rawDir | Out-Null
}

# Check presence of all raw files
$missing = @()
$present = @()
foreach ($s in $specs) {
    $path = Join-Path $rawDir $s.File
    if (Test-Path $path) { $present += $s } else { $missing += $s }
}

if ($missing.Count -gt 0 -and -not $AllowPartial) {
    Write-Host "=== PackCharacterAtlas Status ($CharacterId) ==="
    Write-Host "Raw folder : $rawDir"
    Write-Host "Present    : $($present.Count) / $($specs.Count)"
    Write-Host "Missing    : $($missing.Count) / $($specs.Count)"
    Write-Host ""
    Write-Host ("{0,-18} {1,-22} {2,-6} {3,-8} {4}" -f "Animation", "File", "Grid", "Frames", "Status")
    Write-Host ("-" * 70)
    foreach ($s in $specs) {
        $ok = Test-Path (Join-Path $rawDir $s.File)
        $status = if ($ok) { "OK" } else { "MISSING" }
        Write-Host ("{0,-18} {1,-22} {2}x{3,-4} {4,-8} {5}" -f $s.Name, $s.File, $s.Rows, $s.Cols, $s.Frames, $status)
    }
    Write-Host ""
    Write-Host "No files overwritten. Add missing PNGs or pass -AllowPartial to pack present clips."
    exit 0
}

$atlasCols = [int]($AtlasSize / $CellSize)
$atlasMaxFrames = $atlasCols * $atlasCols
$totalPlanned = ($present | ForEach-Object { $_.Frames } | Measure-Object -Sum).Sum
if ($totalPlanned -gt $atlasMaxFrames) {
    throw "Planned frames ($totalPlanned) exceed Atlas capacity ($atlasMaxFrames cells of ${CellSize}px in ${AtlasSize}px)."
}

function Remove-SolidBackgroundAndGetBounds {
    param([System.Drawing.Bitmap]$Cell, [int]$Tol, [bool]$DoRemove)
    $res = [AtlasBgCleaner]::Process($Cell, $Tol, $DoRemove)
    return @{ Empty = ($res[0] -eq 1); X = $res[1]; Y = $res[2]; W = $res[3]; H = $res[4] }
}

New-Item -ItemType Directory -Force -Path (Split-Path -Parent $outPng) | Out-Null

$atlas = New-Object System.Drawing.Bitmap $AtlasSize, $AtlasSize, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$ag = [System.Drawing.Graphics]::FromImage($atlas)
$ag.Clear([System.Drawing.Color]::Transparent)
$ag.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
$ag.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::Half

$animationsObj = [ordered]@{}
$nextIndex = 0
$pivotX = [int]($CellSize / 2)
$pivotY = $CellSize

# First pass on idle.png to establish one uniform scale matching target_idle_height_px
$uniformScale = 1.0
$idleSpec = $present | Where-Object { $_.Name -eq "idle" } | Select-Object -First 1
if ($idleSpec -and $TargetIdleHeightPx -gt 0) {
    $idleBmp = [System.Drawing.Bitmap]::FromFile((Join-Path $rawDir $idleSpec.File))
    $icw = [int]([math]::Floor($idleBmp.Width / $idleSpec.Cols))
    $ich = [int]([math]::Floor($idleBmp.Height / $idleSpec.Rows))
    $heights = @()
    for ($f = 0; $f -lt $idleSpec.Frames; $f++) {
        $col = $f % $idleSpec.Cols
        $row = [math]::Floor($f / $idleSpec.Cols)
        $cell = New-Object System.Drawing.Bitmap $icw, $ich, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $cg = [System.Drawing.Graphics]::FromImage($cell)
        $cg.DrawImage($idleBmp, (New-Object System.Drawing.Rectangle 0, 0, $icw, $ich), ($col * $icw), ($row * $ich), $icw, $ich, [System.Drawing.GraphicsUnit]::Pixel)
        $cg.Dispose()
        $b = Remove-SolidBackgroundAndGetBounds -Cell $cell -Tol $BgTolerance -DoRemove (-not $SkipBgRemove)
        $cell.Dispose()
        if (-not $b.Empty) { $heights += $b.H }
    }
    $idleBmp.Dispose()
    if ($heights.Count -gt 0) {
        $avgH = ($heights | Measure-Object -Average).Average
        $uniformScale = $TargetIdleHeightPx / [double]$avgH
        Write-Host ("Uniform scale from idle avgH={0:N1}px -> target={1}px : {2:N4}" -f $avgH, $TargetIdleHeightPx, $uniformScale)
    }
}

foreach ($s in $present) {
    $srcPath = Join-Path $rawDir $s.File
    $srcBmp = [System.Drawing.Bitmap]::FromFile($srcPath)
    $cw = [int]([math]::Floor($srcBmp.Width / $s.Cols))
    $ch = [int]([math]::Floor($srcBmp.Height / $s.Rows))
    $clipScale = $uniformScale
    if ($s.ContainsKey("RefFrame") -and $s.RefFrame -ge 0 -and $TargetIdleHeightPx -gt 0) {
        $rf = [int]$s.RefFrame
        $rcol = $rf % $s.Cols
        $rrow = [math]::Floor($rf / $s.Cols)
        $refCell = New-Object System.Drawing.Bitmap $cw, $ch, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $rcg = [System.Drawing.Graphics]::FromImage($refCell)
        $rcg.DrawImage($srcBmp, (New-Object System.Drawing.Rectangle 0, 0, $cw, $ch), ($rcol * $cw), ($rrow * $ch), $cw, $ch, [System.Drawing.GraphicsUnit]::Pixel)
        $rcg.Dispose()
        $rb = Remove-SolidBackgroundAndGetBounds -Cell $refCell -Tol $BgTolerance -DoRemove (-not $SkipBgRemove)
        $refCell.Dispose()
        if (-not $rb.Empty) {
            $clipScale = $TargetIdleHeightPx / [double]$rb.H
            Write-Host ("Calibrated {0} from ref frame {1} (H={2}px -> target={3}px) : {4:N4}" -f $s.Name, $rf, $rb.H, $TargetIdleHeightPx, $clipScale)
        }
    }
    $frameEntries = @()

    for ($f = 0; $f -lt $s.Frames; $f++) {
        $col = $f % $s.Cols
        $row = [math]::Floor($f / $s.Cols)
        $cell = New-Object System.Drawing.Bitmap $cw, $ch, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $cg = [System.Drawing.Graphics]::FromImage($cell)
        $cg.DrawImage($srcBmp, (New-Object System.Drawing.Rectangle 0, 0, $cw, $ch), ($col * $cw), ($row * $ch), $cw, $ch, [System.Drawing.GraphicsUnit]::Pixel)
        $cg.Dispose()

        $bounds = Remove-SolidBackgroundAndGetBounds -Cell $cell -Tol $BgTolerance -DoRemove (-not $SkipBgRemove)
        $destX = ($nextIndex % $atlasCols) * $CellSize
        $destY = [math]::Floor($nextIndex / $atlasCols) * $CellSize

        if (-not $bounds.Empty) {
            $scale = $clipScale
            if (($bounds.W * $scale) -gt $CellSize -or ($bounds.H * $scale) -gt $CellSize) {
                $scale = [math]::Min($CellSize / [double]$bounds.W, $CellSize / [double]$bounds.H)
            }
            $dw = [math]::Max(1, [int]([math]::Round($bounds.W * $scale)))
            $dh = [math]::Max(1, [int]([math]::Round($bounds.H * $scale)))
            # Align horizontally centered and feet at bottom (pivot = (CellSize/2, CellSize))
            $drawX = $destX + $pivotX - [int]([math]::Floor($dw / 2))
            $drawY = $destY + $pivotY - $dh
            $ag.DrawImage($cell, (New-Object System.Drawing.Rectangle $drawX, $drawY, $dw, $dh), $bounds.X, $bounds.Y, $bounds.W, $bounds.H, [System.Drawing.GraphicsUnit]::Pixel)
        }

        $cell.Dispose()
        $frameEntries += [ordered]@{ index = $nextIndex; ticks = [int]$s.Ticks[$f] }
        $nextIndex++
    }

    $srcBmp.Dispose()
    $animationsObj[$s.Name] = [ordered]@{
        loop = [bool]$s.Loop
        frames = $frameEntries
    }
}

$atlas.Save($outPng, [System.Drawing.Imaging.ImageFormat]::Png)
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
Write-Host "Packed $nextIndex frames into $outPng ($AtlasSize x $AtlasSize)"
Write-Host "Wrote manifest: $outJson"
