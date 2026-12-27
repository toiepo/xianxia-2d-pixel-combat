# Packs raw AI-generated action sprite grids from Assets/Raw/{CharacterId}/
# into a single 2048x2048 Atlas (128x128 cells, feet aligned to pivot (64, 128))
# and generates Assets/Characters/{CharacterId}/anim_manifest.json matching 60Hz ticks.
# Uses ONLY built-in .NET Framework classes (no external dependencies).

param(
    [string]$CharacterId = "sword_cultivator_01",
    [int]$CellSize = 128,
    [int]$AtlasSize = 2048,
    [double]$RenderScale = 1.0,
    [int]$BgTolerance = 28,
    [switch]$AllowPartial,
    [switch]$SkipBgRemove
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

Add-Type -AssemblyName System.Drawing

$repoRoot = Split-Path -Parent $PSScriptRoot
$rawDir   = Join-Path $repoRoot "Assets\Raw\$CharacterId"
$charDir  = Join-Path $repoRoot "Assets\Characters\$CharacterId"
$outPng   = Join-Path $charDir  "visual_pack\$CharacterId.png"
$outJson  = Join-Path $charDir  "anim_manifest.json"

# Exact 22-animation spec (157 frames total, fits 16x16 = 256 cells in 2048x2048 Atlas)
$specs = @(
    @{ Name = "idle";            File = "idle.png";            Cols = 4; Rows = 2; Frames = 8;  Loop = $true;  Ticks = @(5,5,5,5,5,5,5,5) }
    @{ Name = "run";             File = "run.png";             Cols = 4; Rows = 2; Frames = 8;  Loop = $true;  Ticks = @(4,4,4,4,4,4,4,4) }
    @{ Name = "jump_up";         File = "jump_up.png";         Cols = 3; Rows = 2; Frames = 6;  Loop = $false; Ticks = @(4,4,4,4,4,4) }
    @{ Name = "fall";            File = "fall.png";            Cols = 3; Rows = 2; Frames = 6;  Loop = $true;  Ticks = @(4,4,4,4,4,4) }
    @{ Name = "dash";            File = "dash.png";            Cols = 3; Rows = 2; Frames = 6;  Loop = $false; Ticks = @(2,2,2,2,2,2) }
    @{ Name = "atk_1";           File = "atk_1.png";           Cols = 4; Rows = 2; Frames = 8;  Loop = $false; Ticks = @(3,2,1,2,2,3,3,3) }
    @{ Name = "atk_2";           File = "atk_2.png";           Cols = 4; Rows = 2; Frames = 8;  Loop = $false; Ticks = @(3,3,2,1,2,3,4,4) }
    @{ Name = "atk_3";           File = "atk_3.png";           Cols = 5; Rows = 2; Frames = 10; Loop = $false; Ticks = @(3,3,2,2,2,2,3,3,4,4) }
    @{ Name = "air_atk_1";       File = "air_atk_1.png";       Cols = 4; Rows = 2; Frames = 7;  Loop = $false; Ticks = @(2,2,1,2,2,3,4) }
    @{ Name = "skill_1";         File = "skill_1.png";         Cols = 5; Rows = 2; Frames = 10; Loop = $false; Ticks = @(3,3,2,2,2,2,3,3,3,3) }
    @{ Name = "skill_2";         File = "skill_2.png";         Cols = 5; Rows = 2; Frames = 10; Loop = $false; Ticks = @(2,2,2,2,3,3,3,3,4,4) }
    @{ Name = "ult_freeze_pose"; File = "ult_freeze_pose.png"; Cols = 3; Rows = 2; Frames = 6;  Loop = $false; Ticks = @(4,4,4,4,4,4) }
    @{ Name = "ult_cast";        File = "ult_cast.png";        Cols = 4; Rows = 4; Frames = 16; Loop = $false; Ticks = @(2,2,3,3,3,3,3,3,3,3,3,3,3,3,4,4) }
    @{ Name = "guard";           File = "guard.png";           Cols = 4; Rows = 1; Frames = 4;  Loop = $true;  Ticks = @(4,4,4,4) }
    @{ Name = "blockstun";       File = "blockstun.png";       Cols = 4; Rows = 1; Frames = 4;  Loop = $false; Ticks = @(4,4,4,4) }
    @{ Name = "parry";           File = "parry.png";           Cols = 3; Rows = 2; Frames = 6;  Loop = $false; Ticks = @(2,2,2,3,3,4) }
    @{ Name = "hit";             File = "hit.png";             Cols = 5; Rows = 1; Frames = 5;  Loop = $false; Ticks = @(3,3,3,4,4) }
    @{ Name = "air_hit";         File = "air_hit.png";         Cols = 5; Rows = 1; Frames = 5;  Loop = $false; Ticks = @(3,3,3,4,4) }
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
    $w = $Cell.Width; $h = $Cell.Height
    $corners = @(
        $Cell.GetPixel(0, 0),
        $Cell.GetPixel($w - 1, 0),
        $Cell.GetPixel(0, $h - 1),
        $Cell.GetPixel($w - 1, $h - 1)
    )
    $bgR = [int](($corners | Measure-Object R -Average).Average)
    $bgG = [int](($corners | Measure-Object G -Average).Average)
    $bgB = [int](($corners | Measure-Object B -Average).Average)

    $minX = $w; $minY = $h; $maxX = -1; $maxY = -1
    for ($y = 0; $y -lt $h; $y++) {
        for ($x = 0; $x -lt $w; $x++) {
            $p = $Cell.GetPixel($x, $y)
            if ($DoRemove -and $p.A -gt 0) {
                $dr = [math]::Abs([int]$p.R - $bgR)
                $dg = [math]::Abs([int]$p.G - $bgG)
                $db = [math]::Abs([int]$p.B - $bgB)
                if ($dr -le $Tol -and $dg -le $Tol -and $db -le $Tol) {
                    $Cell.SetPixel($x, $y, [System.Drawing.Color]::Transparent)
                    continue
                }
            }
            if ($Cell.GetPixel($x, $y).A -gt 12) {
                if ($x -lt $minX) { $minX = $x }
                if ($y -lt $minY) { $minY = $y }
                if ($x -gt $maxX) { $maxX = $x }
                if ($y -gt $maxY) { $maxY = $y }
            }
        }
    }
    return @{ Empty = ($maxX -lt $minX); X = $minX; Y = $minY; W = ($maxX - $minX + 1); H = ($maxY - $minY + 1) }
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

foreach ($s in $present) {
    $srcPath = Join-Path $rawDir $s.File
    $srcBmp = [System.Drawing.Bitmap]::FromFile($srcPath)
    $cw = [int]([math]::Floor($srcBmp.Width / $s.Cols))
    $ch = [int]([math]::Floor($srcBmp.Height / $s.Rows))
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
            $scale = 1.0
            if ($bounds.W -gt $CellSize -or $bounds.H -gt $CellSize) {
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
