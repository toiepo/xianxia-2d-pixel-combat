# Generates placeholder 64x64 pixel-art sprite sheet (PNG) and procedural 16-bit PCM SFX (WAV)
# using ONLY built-in .NET Framework classes (no external dependencies).

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

Add-Type -AssemblyName System.Drawing

$repoRoot = Split-Path -Parent $PSScriptRoot
$visualDir = Join-Path $repoRoot "Assets\Characters\sword_cultivator_01\visual_pack"
$sfxDir = Join-Path $repoRoot "Assets\Audio\sfx"

New-Item -ItemType Directory -Force -Path $visualDir | Out-Null
New-Item -ItemType Directory -Force -Path $sfxDir | Out-Null

# --- 1. Generate 512x512 sprite sheet (8x8 grid of 64x64 frames) ---
$sheetPath = Join-Path $visualDir "sword_cultivator_01.png"
$frameW = 64
$frameH = 64
$cols = 8
$rows = 8

$bmp = New-Object System.Drawing.Bitmap ($frameW * $cols), ($frameH * $rows), ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::None
$g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::Half
$g.Clear([System.Drawing.Color]::Transparent)

# Exact palette colors targeted by character_master.gdshader Palette Swap
$cRobeDark  = [System.Drawing.Color]::FromArgb(255, 0x1F, 0x4E, 0x79) # src_color_0
$cRobeLight = [System.Drawing.Color]::FromArgb(255, 0x3B, 0x82, 0xC4) # src_color_1
$cEnergy    = [System.Drawing.Color]::FromArgb(255, 0x8F, 0xD3, 0xFF) # src_color_2
$cSkin      = [System.Drawing.Color]::FromArgb(255, 0xF2, 0xD2, 0xB6)
$cHair      = [System.Drawing.Color]::FromArgb(255, 0x18, 0x1C, 0x28)
$cGold      = [System.Drawing.Color]::FromArgb(255, 0xE6, 0xC2, 0x6A)
$cOutline   = [System.Drawing.Color]::FromArgb(255, 0x0E, 0x16, 0x24)

$bRobeDark  = New-Object System.Drawing.SolidBrush $cRobeDark
$bRobeLight = New-Object System.Drawing.SolidBrush $cRobeLight
$bEnergy    = New-Object System.Drawing.SolidBrush $cEnergy
$bSkin      = New-Object System.Drawing.SolidBrush $cSkin
$bHair      = New-Object System.Drawing.SolidBrush $cHair
$bGold      = New-Object System.Drawing.SolidBrush $cGold
$pOutline   = New-Object System.Drawing.Pen $cOutline, 1
$pSword     = New-Object System.Drawing.Pen $cEnergy, 2
$pSwordEdge = New-Object System.Drawing.Pen ([System.Drawing.Color]::White), 1
$pHilt      = New-Object System.Drawing.Pen $cGold, 2

function Draw-CultivatorFrame {
    param(
        [int]$Index,
        [int]$LeanX = 0,
        [int]$OffsetY = 0,
        [float]$SwordAngleDeg = -30,
        [int]$SwordLen = 22,
        [bool]$SwordRaised = $false,
        [bool]$Guarding = $false,
        [bool]$Down = $false,
        [bool]$Hurt = $false,
        [bool]$Stride = $false,
        [int]$CapeFlare = 0,
        [bool]$Aura = $false
    )

    $cx = ($Index % $cols) * $frameW + 32
    $by = [math]::Floor($Index / $cols) * $frameH + 64 # feet touch Y = 63

    if ($Down) {
        # Lying on floor silhouette
        $g.FillRectangle($bRobeDark, $cx - 18, $by - 10, 32, 8)
        $g.FillRectangle($bRobeLight, $cx - 12, $by - 10, 18, 4)
        $g.FillRectangle($bSkin, $cx + 12, $by - 12, 8, 8)
        $g.FillRectangle($bHair, $cx + 14, $by - 13, 8, 5)
        $g.DrawLine($pSword, $cx - 22, $by - 3, $cx - 2, $by - 6)
        return
    }

    if ($Aura) {
        $bAura = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(110, 0x8F, 0xD3, 0xFF))
        $g.FillEllipse($bAura, $cx - 18 + $LeanX, $by - 48 + $OffsetY, 36, 46)
        $bAura.Dispose()
    }

    $hy = $by + $OffsetY
    $hx = $cx + $LeanX

    # Flowing cape / sash behind
    $capePoints = [System.Drawing.Point[]]@(
        (New-Object System.Drawing.Point ($hx - 5), ($hy - 30)),
        (New-Object System.Drawing.Point ($hx - 12 - $CapeFlare), ($hy - 8)),
        (New-Object System.Drawing.Point ($hx - 3), ($hy - 6))
    )
    $g.FillPolygon($bRobeDark, $capePoints)

    # Legs / feet (anchor at bottom y = 63)
    $legSpread = if ($Stride) { 6 } else { 2 }
    $g.FillRectangle($bRobeDark, $hx - 4 - $legSpread, $hy - 12, 5, 12)
    $g.FillRectangle($bRobeDark, $hx + 0 + $legSpread, $hy - 12, 5, 12)
    $g.FillRectangle($bHair, $hx - 4 - $legSpread, $hy - 3, 6, 3)
    $g.FillRectangle($bHair, $hx + 0 + $legSpread, $hy - 3, 6, 3)

    # Robe torso
    $torsoShift = if ($Hurt) { -3 } else { 0 }
    $g.FillRectangle($bRobeDark, $hx - 6 + $torsoShift, $hy - 30, 13, 20)
    $g.FillRectangle($bRobeLight, $hx - 3 + $torsoShift, $hy - 29, 8, 17)
    $g.FillRectangle($bGold, $hx - 6 + $torsoShift, $hy - 15, 13, 2) # waist belt
    $g.DrawRectangle($pOutline, $hx - 6 + $torsoShift, $hy - 30, 13, 20)

    # Head + topknot hair
    $headX = $hx - 4 + $torsoShift
    $headY = $hy - 40
    $g.FillRectangle($bSkin, $headX, $headY, 9, 9)
    $g.FillRectangle($bHair, $headX - 1, $headY - 2, 11, 4)
    $g.FillRectangle($bHair, $headX + 1, $headY - 5, 5, 3) # xianxia topknot
    $g.FillRectangle($bGold, $headX + 1, $headY - 3, 5, 1) # hairpin
    # Long hair strand back
    $g.FillRectangle($bHair, $headX - 4 - [int]($CapeFlare / 2), $headY + 2, 4, 14)

    # Sword + Arm
    if ($Guarding) {
        $g.FillRectangle($bRobeLight, $hx + 4, $hy - 28, 4, 10)
        $g.DrawLine($pSword, $hx + 8, $hy - 36, $hx + 8, $hy - 6)
        $g.DrawLine($pHilt, $hx + 5, $hy - 14, $hx + 11, $hy - 14)
        $bShield = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(120, 0x8F, 0xD3, 0xFF))
        $g.FillRectangle($bShield, $hx + 10, $hy - 38, 3, 30)
        $bShield.Dispose()
    } else {
        $sx = $hx + 3 + $torsoShift
        $sy = if ($SwordRaised) { $hy - 34 } else { $hy - 22 }
        $rad = $SwordAngleDeg * [math]::PI / 180.0
        $tx = $sx + [int]([math]::Cos($rad) * $SwordLen)
        $ty = $sy + [int]([math]::Sin($rad) * $SwordLen)
        $g.DrawLine($pHilt, $sx - 3, $sy, $sx + 3, $sy)
        $g.DrawLine($pSword, $sx, $sy, $tx, $ty)
        $g.DrawLine($pSwordEdge, $sx, $sy, $tx, $ty)
    }
}

# idle (0..3)
Draw-CultivatorFrame 0 -OffsetY 0  -SwordAngleDeg 20  -CapeFlare 1
Draw-CultivatorFrame 1 -OffsetY -1 -SwordAngleDeg 18  -CapeFlare 2
Draw-CultivatorFrame 2 -OffsetY -2 -SwordAngleDeg 16  -CapeFlare 3
Draw-CultivatorFrame 3 -OffsetY -1 -SwordAngleDeg 18  -CapeFlare 2
# run (4..7)
Draw-CultivatorFrame 4 -LeanX 3 -OffsetY -1 -SwordAngleDeg 155 -Stride $true  -CapeFlare 6
Draw-CultivatorFrame 5 -LeanX 3 -OffsetY 0  -SwordAngleDeg 160 -Stride $false -CapeFlare 5
Draw-CultivatorFrame 6 -LeanX 3 -OffsetY -1 -SwordAngleDeg 152 -Stride $true  -CapeFlare 7
Draw-CultivatorFrame 7 -LeanX 3 -OffsetY 0  -SwordAngleDeg 158 -Stride $false -CapeFlare 5
# jump_up (8..9), fall (10..11)
Draw-CultivatorFrame 8  -LeanX 1 -OffsetY -3 -SwordAngleDeg -60 -CapeFlare 4
Draw-CultivatorFrame 9  -LeanX 2 -OffsetY -4 -SwordAngleDeg -50 -CapeFlare 5
Draw-CultivatorFrame 10 -LeanX -1 -OffsetY -2 -SwordAngleDeg 65 -CapeFlare 3
Draw-CultivatorFrame 11 -LeanX -1 -OffsetY -1 -SwordAngleDeg 75 -CapeFlare 4
# dash (12..14)
Draw-CultivatorFrame 12 -LeanX 6 -OffsetY -2 -SwordAngleDeg 170 -CapeFlare 9 -Aura $true
Draw-CultivatorFrame 13 -LeanX 8 -OffsetY -2 -SwordAngleDeg 178 -CapeFlare 11 -Aura $true
Draw-CultivatorFrame 14 -LeanX 5 -OffsetY -1 -SwordAngleDeg 165 -CapeFlare 8
# atk_1 (16..19) horizontal slash
Draw-CultivatorFrame 16 -LeanX -2 -SwordAngleDeg -120 -SwordRaised $true -CapeFlare 2
Draw-CultivatorFrame 17 -LeanX 4  -SwordAngleDeg 0    -SwordLen 26 -CapeFlare 4
Draw-CultivatorFrame 18 -LeanX 5  -SwordAngleDeg 18   -SwordLen 25 -CapeFlare 5
Draw-CultivatorFrame 19 -LeanX 2  -SwordAngleDeg 35   -SwordLen 21 -CapeFlare 3
# atk_2 (20..23) rising slash
Draw-CultivatorFrame 20 -LeanX -2 -SwordAngleDeg 70   -CapeFlare 2
Draw-CultivatorFrame 21 -LeanX 4  -SwordAngleDeg -25  -SwordLen 27 -CapeFlare 5
Draw-CultivatorFrame 22 -LeanX 5  -SwordAngleDeg -55  -SwordLen 25 -CapeFlare 6
Draw-CultivatorFrame 23 -LeanX 2  -SwordAngleDeg -35  -SwordLen 22 -CapeFlare 3
# atk_3 (24..27) heavy uppercut launcher
Draw-CultivatorFrame 24 -LeanX -4 -OffsetY 2 -SwordAngleDeg 110 -CapeFlare 4
Draw-CultivatorFrame 25 -LeanX 4  -OffsetY -2 -SwordAngleDeg -75 -SwordLen 30 -Aura $true -CapeFlare 6
Draw-CultivatorFrame 26 -LeanX 6  -OffsetY -3 -SwordAngleDeg -85 -SwordLen 28 -Aura $true -CapeFlare 7
Draw-CultivatorFrame 27 -LeanX 3  -OffsetY 0  -SwordAngleDeg -40 -SwordLen 22 -CapeFlare 4
# air_atk_1 (28..31)
Draw-CultivatorFrame 28 -LeanX -2 -OffsetY -2 -SwordAngleDeg -100 -SwordRaised $true
Draw-CultivatorFrame 29 -LeanX 4  -OffsetY -2 -SwordAngleDeg 10   -SwordLen 24
Draw-CultivatorFrame 30 -LeanX 4  -OffsetY -2 -SwordAngleDeg 35   -SwordLen 23
Draw-CultivatorFrame 31 -LeanX 1  -OffsetY -2 -SwordAngleDeg 60
# skill_1 (32..35) sword wave cast
Draw-CultivatorFrame 32 -LeanX -3 -SwordAngleDeg -110 -Aura $true -CapeFlare 3
Draw-CultivatorFrame 33 -LeanX 3  -SwordAngleDeg -10  -SwordLen 26 -Aura $true -CapeFlare 6
Draw-CultivatorFrame 34 -LeanX 5  -SwordAngleDeg 0    -SwordLen 28 -Aura $true -CapeFlare 7
Draw-CultivatorFrame 35 -LeanX 2  -SwordAngleDeg 18   -CapeFlare 4
# skill_2 (36..40) piercing dash slash
Draw-CultivatorFrame 36 -LeanX -3 -OffsetY 1 -SwordAngleDeg 165 -Aura $true -CapeFlare 5
Draw-CultivatorFrame 37 -LeanX 6  -OffsetY -1 -SwordAngleDeg 0  -SwordLen 29 -Aura $true -CapeFlare 10
Draw-CultivatorFrame 38 -LeanX 7  -OffsetY -1 -SwordAngleDeg 0  -SwordLen 29 -Aura $true -CapeFlare 12
Draw-CultivatorFrame 39 -LeanX 6  -OffsetY -1 -SwordAngleDeg -10 -SwordLen 27 -Aura $true -CapeFlare 9
Draw-CultivatorFrame 40 -LeanX 2  -SwordAngleDeg 20 -CapeFlare 4
# ult_cast (41..44) skyward sword summon
Draw-CultivatorFrame 41 -OffsetY -2 -SwordAngleDeg -90 -SwordRaised $true -Aura $true -CapeFlare 6
Draw-CultivatorFrame 42 -OffsetY -4 -SwordAngleDeg -90 -SwordRaised $true -SwordLen 30 -Aura $true -CapeFlare 9
Draw-CultivatorFrame 43 -OffsetY -4 -SwordAngleDeg -90 -SwordRaised $true -SwordLen 32 -Aura $true -CapeFlare 11
Draw-CultivatorFrame 44 -OffsetY -2 -SwordAngleDeg -60 -Aura $true -CapeFlare 7
# guard (45..46), blockstun (47), parry (48..49)
Draw-CultivatorFrame 45 -Guarding $true -CapeFlare 1
Draw-CultivatorFrame 46 -Guarding $true -OffsetY -1 -CapeFlare 2
Draw-CultivatorFrame 47 -Guarding $true -LeanX -3 -CapeFlare 4
Draw-CultivatorFrame 48 -LeanX 2 -SwordAngleDeg -70 -SwordLen 25 -Aura $true -CapeFlare 5
Draw-CultivatorFrame 49 -LeanX 4 -SwordAngleDeg -45 -SwordLen 26 -Aura $true -CapeFlare 6
# hit (50..51), air_hit (52..53)
Draw-CultivatorFrame 50 -Hurt $true -LeanX -3 -SwordAngleDeg 130 -CapeFlare 4
Draw-CultivatorFrame 51 -Hurt $true -LeanX -4 -SwordAngleDeg 145 -CapeFlare 5
Draw-CultivatorFrame 52 -Hurt $true -LeanX -4 -OffsetY -4 -SwordAngleDeg 160 -CapeFlare 5
Draw-CultivatorFrame 53 -Hurt $true -LeanX -5 -OffsetY -3 -SwordAngleDeg 175 -CapeFlare 6
# knockdown (54..55), getup (56..57)
Draw-CultivatorFrame 54 -Hurt $true -OffsetY 6 -SwordAngleDeg 150
Draw-CultivatorFrame 55 -Down $true
Draw-CultivatorFrame 56 -OffsetY 4 -SwordAngleDeg 40
Draw-CultivatorFrame 57 -OffsetY 1 -SwordAngleDeg 20
# victory (58..59), defeat (60..61)
Draw-CultivatorFrame 58 -SwordAngleDeg -85 -SwordRaised $true -Aura $true -CapeFlare 3
Draw-CultivatorFrame 59 -SwordAngleDeg -85 -SwordRaised $true -Aura $true -CapeFlare 5
Draw-CultivatorFrame 60 -Hurt $true -OffsetY 5 -SwordAngleDeg 95
Draw-CultivatorFrame 61 -Down $true

$bmp.Save($sheetPath, [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose()
$bmp.Dispose()
Write-Host "Generated sprite sheet: $sheetPath"

# --- 2. Generate 13 short procedural 16-bit PCM WAV files (22050 Hz, mono) ---
function Write-ProceduralWav {
    param(
        [string]$FileName,
        [double]$DurationSec,
        [double]$StartFreq,
        [double]$EndFreq,
        [double]$NoiseMix = 0.25,
        [double]$Volume = 0.5,
        [int]$Seed = 1
    )

    $sampleRate = 22050
    $numSamples = [int]($sampleRate * $DurationSec)
    $dataSize = $numSamples * 2
    $fullPath = Join-Path $sfxDir $FileName

    $fs = [System.IO.File]::Open($fullPath, [System.IO.FileMode]::Create, [System.IO.FileAccess]::Write)
    $bw = New-Object System.IO.BinaryWriter $fs
    $rng = New-Object System.Random $Seed

    # RIFF header
    $bw.Write([System.Text.Encoding]::ASCII.GetBytes("RIFF"))
    $bw.Write([int](36 + $dataSize))
    $bw.Write([System.Text.Encoding]::ASCII.GetBytes("WAVE"))
    # fmt chunk
    $bw.Write([System.Text.Encoding]::ASCII.GetBytes("fmt "))
    $bw.Write([int]16)
    $bw.Write([int16]1)              # PCM
    $bw.Write([int16]1)              # Mono
    $bw.Write([int]$sampleRate)
    $bw.Write([int]($sampleRate * 2))
    $bw.Write([int16]2)
    $bw.Write([int16]16)
    # data chunk
    $bw.Write([System.Text.Encoding]::ASCII.GetBytes("data"))
    $bw.Write([int]$dataSize)

    $phase = 0.0
    for ($i = 0; $i -lt $numSamples; $i++) {
        $t = $i / [double]$numSamples
        $freq = $StartFreq + ($EndFreq - $StartFreq) * $t
        $phase += 2.0 * [math]::PI * $freq / $sampleRate
        $env = [math]::Pow(1.0 - $t, 1.8)
        $tone = [math]::Sin($phase)
        $noise = ($rng.NextDouble() * 2.0 - 1.0)
        $sample = ($tone * (1.0 - $NoiseMix) + $noise * $NoiseMix) * $env * $Volume
        $pcm = [int16]([math]::Max(-32767, [math]::Min(32767, [int]($sample * 32767))))
        $bw.Write($pcm)
    }

    $bw.Dispose()
    $fs.Dispose()
}

Write-ProceduralWav "sword_swing_light.wav"  0.12 620 180 0.55 0.45 101
Write-ProceduralWav "sword_swing_mid.wav"    0.16 520 140 0.60 0.50 102
Write-ProceduralWav "sword_swing_heavy.wav"  0.22 380  90 0.65 0.60 103
Write-ProceduralWav "hit_impact.wav"         0.10 240  60 0.70 0.65 104
Write-ProceduralWav "block_thud.wav"         0.09 190  80 0.45 0.55 105
Write-ProceduralWav "parry_clang.wav"        0.28 1480 920 0.15 0.70 106
Write-ProceduralWav "clash_ring.wav"         0.30 1120 680 0.25 0.70 107
Write-ProceduralWav "guard_break.wav"        0.35 320  55 0.75 0.75 108
Write-ProceduralWav "sword_wave_cast.wav"    0.24 460 980 0.35 0.55 109
Write-ProceduralWav "sword_wave_hit.wav"     0.18 760 220 0.50 0.60 110
Write-ProceduralWav "sword_dash_through.wav" 0.20 900 260 0.60 0.55 111
Write-ProceduralWav "ult_cast_voice.wav"     0.55 220 520 0.12 0.70 112
Write-ProceduralWav "pillar_impact.wav"      0.32 160  45 0.65 0.75 113

Write-Host "Generated 13 procedural WAV files in: $sfxDir"
