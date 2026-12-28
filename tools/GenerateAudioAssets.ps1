# Generates 19 crisp 16-bit mono PCM WAV SFX into Assets/Audio/sfx/ (13 upgraded combat + 6 UI/match).
$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot
$outDir = Join-Path $repoRoot "Assets\Audio\sfx"
New-Item -ItemType Directory -Force -Path $outDir | Out-Null

$sr = 22050
$rng = New-Object System.Random(20261228)

function Save-Wav {
    param([string]$Name, [double[]]$Samples)
    $path = Join-Path $outDir ($Name + ".wav")
    $fs = [System.IO.File]::Create($path)
    $bw = New-Object System.IO.BinaryWriter($fs)
    $dataBytes = $Samples.Length * 2
    $bw.Write([System.Text.Encoding]::ASCII.GetBytes("RIFF"))
    $bw.Write([int](36 + $dataBytes))
    $bw.Write([System.Text.Encoding]::ASCII.GetBytes("WAVEfmt "))
    $bw.Write([int]16)
    $bw.Write([int16]1)
    $bw.Write([int16]1)
    $bw.Write([int]$sr)
    $bw.Write([int]($sr * 2))
    $bw.Write([int16]2)
    $bw.Write([int16]16)
    $bw.Write([System.Text.Encoding]::ASCII.GetBytes("data"))
    $bw.Write([int]$dataBytes)
    foreach ($s in $Samples) {
        $c = [Math]::Max(-0.98, [Math]::Min(0.98, $s))
        $bw.Write([int16][Math]::Round($c * 32767.0))
    }
    $bw.Dispose()
    $fs.Dispose()
}

function Make-Whoosh([double]$dur, [double]$amp, [double]$alphaBase, [double]$toneFreq) {
    $n = [int]($sr * $dur); $buf = New-Object double[] $n; $lp = 0.0; $ph = 0.0
    for ($i = 0; $i -lt $n; $i++) {
        $u = $i / [double]$n
        $w = $rng.NextDouble() * 2.0 - 1.0
        $alpha = $alphaBase * (0.30 + 0.70 * [Math]::Sin($u * [Math]::PI))
        $lp += ($w - $lp) * $alpha
        $ph += 2.0 * [Math]::PI * ($toneFreq * (1.25 - 0.55 * $u)) / $sr
        $env = [Math]::Pow([Math]::Sin($u * [Math]::PI), 0.68)
        $buf[$i] = ($lp * 1.65 + [Math]::Sin($ph) * 0.22) * $env * $amp
    }
    return $buf
}

function Make-Impact([double]$dur, [double]$f0, [double]$f1, [double]$amp, [double]$metalAmt, [double]$crackAmt) {
    $n = [int]($sr * $dur); $buf = New-Object double[] $n; $ph = 0.0
    for ($i = 0; $i -lt $n; $i++) {
        $u = $i / [double]$n; $t = $i / [double]$sr
        $f = $f0 * [Math]::Pow($f1 / $f0, $u)
        $ph += 2.0 * [Math]::PI * $f / $sr
        $w = $rng.NextDouble() * 2.0 - 1.0
        $env = [Math]::Exp(-$u * 6.0)
        $crack = $w * $crackAmt * [Math]::Exp(-$u * 24.0)
        $metal = $metalAmt * ([Math]::Sin(2.0 * [Math]::PI * ($f0 * 4.3) * $t) + 0.6 * [Math]::Sin(2.0 * [Math]::PI * ($f0 * 6.1) * $t)) * [Math]::Exp(-$u * 11.0)
        $buf[$i] = ([Math]::Sin($ph) * 0.78 + $crack + $metal) * $env * $amp
    }
    return $buf
}

function Make-MetalRing([double]$dur, [double]$f1, [double]$f2, [double]$f3, [double]$amp) {
    $n = [int]($sr * $dur); $buf = New-Object double[] $n
    for ($i = 0; $i -lt $n; $i++) {
        $u = $i / [double]$n; $t = $i / [double]$sr
        $w = $rng.NextDouble() * 2.0 - 1.0
        $atk = [Math]::Min(1.0, $i / 30.0)
        $env = [Math]::Exp(-$u * 4.6) * $atk
        $s = 0.45 * [Math]::Sin(2.0 * [Math]::PI * $f1 * $t) +
             0.35 * [Math]::Sin(2.0 * [Math]::PI * $f2 * $t) +
             0.20 * [Math]::Sin(2.0 * [Math]::PI * $f3 * $t) +
             0.35 * $w * [Math]::Exp(-$u * 28.0)
        $buf[$i] = $s * $env * $amp
    }
    return $buf
}

function Make-Gong([double]$dur, [double]$baseFreq, [double]$amp, [bool]$rumble) {
    $n = [int]($sr * $dur); $buf = New-Object double[] $n
    for ($i = 0; $i -lt $n; $i++) {
        $u = $i / [double]$n; $t = $i / [double]$sr
        $atk = [Math]::Min(1.0, $i / 90.0)
        $env = [Math]::Exp(-$u * 2.6) * $atk
        $s = 0.52 * [Math]::Sin(2.0 * [Math]::PI * $baseFreq * $t) +
             0.26 * [Math]::Sin(2.0 * [Math]::PI * ($baseFreq * 2.015) * $t) +
             0.14 * [Math]::Sin(2.0 * [Math]::PI * ($baseFreq * 3.18) * $t) +
             0.08 * [Math]::Sin(2.0 * [Math]::PI * ($baseFreq * 4.72) * $t)
        if ($rumble) { $s += 0.34 * [Math]::Sin(2.0 * [Math]::PI * ($baseFreq * 0.5) * $t) }
        $buf[$i] = $s * $env * $amp
    }
    return $buf
}

function Make-ToneSweep([double]$dur, [double]$f0, [double]$f1, [double]$amp, [double]$noiseAmt) {
    $n = [int]($sr * $dur); $buf = New-Object double[] $n; $ph = 0.0
    for ($i = 0; $i -lt $n; $i++) {
        $u = $i / [double]$n
        $f = $f0 + ($f1 - $f0) * $u
        $ph += 2.0 * [Math]::PI * $f / $sr
        $w = $rng.NextDouble() * 2.0 - 1.0
        $env = [Math]::Sin($u * [Math]::PI)
        $buf[$i] = ([Math]::Sin($ph) * (1.0 - $noiseAmt) + $w * $noiseAmt) * $env * $amp
    }
    return $buf
}

# 13 upgraded combat SFX
Save-Wav "sword_swing_light"  (Make-Whoosh 0.11 0.42 0.52 920)
Save-Wav "sword_swing_mid"    (Make-Whoosh 0.15 0.48 0.40 680)
Save-Wav "sword_swing_heavy"  (Make-Whoosh 0.22 0.56 0.30 420)
Save-Wav "sword_dash_through" (Make-Whoosh 0.20 0.52 0.58 1080)
Save-Wav "sword_wave_cast"    (Make-ToneSweep 0.25 560 1540 0.46 0.24)
Save-Wav "sword_wave_hit"     (Make-Impact 0.18 320 75 0.52 0.26 0.42)
Save-Wav "hit_impact"         (Make-Impact 0.11 195 62 0.58 0.10 0.55)
Save-Wav "block_thud"         (Make-Impact 0.095 270 115 0.45 0.42 0.30)
Save-Wav "parry_clang"        (Make-MetalRing 0.30 1320 1980 2860 0.58)
Save-Wav "clash_ring"         (Make-MetalRing 0.34 1180 1770 2640 0.62)
Save-Wav "guard_break"        (Make-Impact 0.38 250 44 0.68 0.45 0.60)
Save-Wav "pillar_impact"      (Make-Impact 0.48 155 38 0.72 0.36 0.52)
Save-Wav "ult_cast_voice"     (Make-Gong 0.68 220.0 0.58 $true)

# 6 new UI & Match flow SFX
Save-Wav "ui_move"            (Make-ToneSweep 0.055 860 1040 0.28 0.0)
Save-Wav "ui_confirm"         (Make-MetalRing 0.14 587.33 880.0 1174.66 0.34)
Save-Wav "ui_cancel"          (Make-ToneSweep 0.11 460 285 0.28 0.0)
Save-Wav "round_gong"         (Make-Gong 0.98 146.83 0.60 $false)
Save-Wav "boss_phase2"        (Make-Gong 0.90 98.0 0.68 $true)
Save-Wav "ko_impact"          (Make-Impact 0.62 135 34 0.76 0.30 0.55)

Write-Output "Generated 19 SFX WAV files in $outDir"
Get-ChildItem $outDir -Filter "*.wav" | Measure-Object | Select-Object -ExpandProperty Count
