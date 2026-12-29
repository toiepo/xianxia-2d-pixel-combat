# Automated Windows Desktop PC Demo packager for IMMORTAL BLADE DUEL (v0.9-pc-demo).
# Exports Windows .exe + .pck + data_* folder + lean runtime Assets/ (zero raw sheets or previews)
# and generates README_DEMO.txt. Supports -DryRun and -Zip.

param(
    [switch]$DryRun,
    [switch]$Zip
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$clientDir = Join-Path $repoRoot "src\GameClient"
$assetsSrc = Join-Path $repoRoot "Assets"
$distRoot  = Join-Path $repoRoot "dist"
$outDir    = Join-Path $distRoot "ImmortalBladeDuel_Demo"
$exePath   = Join-Path $outDir "ImmortalBladeDuel.exe"
$zipPath   = Join-Path $distRoot "ImmortalBladeDuel_Demo_v0.9.zip"

Write-Host "=== ExportWindowsDemo (v0.9-pc-demo) | DryRun=$DryRun | Zip=$Zip ==="

# 1. Manifest verification against repo Assets/
$required = @(
    "Characters\sword_cultivator_01\stats.json",
    "Characters\sword_cultivator_01\moveset.json",
    "Characters\sword_cultivator_01\anim_manifest.json",
    "Characters\sword_cultivator_01\visual_pack\sword_cultivator_01.png",
    "Characters\dark_sword_01\stats.json",
    "Characters\thunder_spear_01\stats.json",
    "Characters\thunder_spear_01\moveset.json",
    "Characters\thunder_spear_01\anim_manifest.json",
    "Characters\thunder_spear_01\visual_pack\thunder_spear_01.png",
    "Characters\lotus_fan_01\stats.json",
    "Characters\lotus_fan_01\moveset.json",
    "Characters\lotus_fan_01\projectiles.json",
    "Characters\lotus_fan_01\anim_manifest.json",
    "Characters\lotus_fan_01\visual_config.json",
    "Characters\lotus_fan_01\portrait.png",
    "Characters\lotus_fan_01\icons",
    "Characters\lotus_fan_01\visual_pack\lotus_fan_01.png",
    "Characters\boss_sword_demon_01\boss_config.json",
    "Stages\cloud_pavilion_01\arena.json",
    "Stages\bamboo_grove_01\arena.json",
    "Stages\thunder_peak_01\arena.json",
    "Stages\lotus_shrine_01\arena.json",
    "Stages\sword_tomb_01\arena.json",
    "Data\ai_profiles.json",
    "VFX\combat",
    "VFX\thunder_spear_01",
    "VFX\lotus_fan_01",
    "Audio\sfx",
    "Audio\BGM\bgm_menu.ogg",
    "Audio\BGM\bgm_duel_calm.ogg",
    "Audio\BGM\bgm_duel_fierce.ogg",
    "Audio\BGM\bgm_boss_p1.ogg",
    "Audio\BGM\bgm_boss_p2.ogg"
)

$missing = @()
foreach ($rel in $required) {
    $full = Join-Path $assetsSrc $rel
    if (-not (Test-Path $full)) { $missing += $rel }
}
if ($missing.Count -gt 0) {
    throw "Missing required runtime asset(s): $($missing -join ', ')"
}
Write-Host "[OK] Runtime manifest verified ($($required.Count)/$($required.Count) entries)."

# 1b. Explicit BGM (.ogg > 0 KB) manifest check (and confirm Raw/BgmForge stay excluded)
$bgmTracks = @(
    "Audio\BGM\bgm_menu.ogg",
    "Audio\BGM\bgm_duel_calm.ogg",
    "Audio\BGM\bgm_duel_fierce.ogg",
    "Audio\BGM\bgm_boss_p1.ogg",
    "Audio\BGM\bgm_boss_p2.ogg"
)
$bgmReady = 0
foreach ($rel in $bgmTracks) {
    $full = Join-Path $assetsSrc $rel
    if (-not (Test-Path $full)) { throw "Missing BGM file: $rel" }
    $len = (Get-Item $full).Length
    if ($len -le 0) { throw "BGM file is empty (0 bytes): $rel" }
    $kb = [math]::Round($len / 1024.0, 1)
    Write-Host ("  [BGM] {0,-22} {1,7:N1} KB  OK" -f (Split-Path -Leaf $rel), $kb)
    $bgmReady++
}
Write-Host "[OK] BGM manifest verified ($bgmReady/$($bgmTracks.Count) .ogg tracks > 0 KB). Excludes Assets/Raw/Audio/ & tools/BgmForge/."

# 2. Check Godot executable & Export Templates
$godotCmd = Get-Command "Godot_v4.8-stable_mono_win64_console.exe" -ErrorAction SilentlyContinue
$templateDir = Join-Path $env:APPDATA "Godot\export_templates\4.8.stable.mono"
$hasMonoTemplates = (Test-Path (Join-Path $templateDir "windows_release_x86_64.exe"))

if ($godotCmd) { Write-Host "[OK] Godot CLI: $($godotCmd.Source)" } else { Write-Host "[WARN] Godot_v4.8-stable_mono_win64_console.exe not found on PATH." -ForegroundColor Yellow }
if ($hasMonoTemplates) { Write-Host "[OK] Export Templates (.NET): $templateDir" } else { Write-Host "[WARN] Godot 4.8.stable.mono export templates not found at $templateDir" -ForegroundColor Yellow }

# 3. Release build check
dotnet build (Join-Path $repoRoot "XianxiaCombat.sln") -c Release --no-restore
if ($LASTEXITCODE -ne 0) { throw "Release build failed." }
Write-Host "[OK] dotnet build -c Release succeeded."

if ($DryRun) {
    Write-Host "[DryRun] Skipped Godot export and file copy. Ready to run: powershell -ExecutionPolicy Bypass -File tools\ExportWindowsDemo.ps1 -Zip"
    exit 0
}

if (-not $godotCmd) { throw "Cannot export: Godot_v4.8-stable_mono_win64_console.exe not found on PATH." }
if (-not $hasMonoTemplates) {
    throw "Cannot export: Missing Godot 4.8 .NET Export Templates at $templateDir. Open Godot 4.8 Mono -> Editor -> Manage Export Templates -> Download and Install."
}

# 4. Clean output directory and run Godot Release export
if (Test-Path $outDir) { Remove-Item -Path $outDir -Recurse -Force }
New-Item -ItemType Directory -Force -Path $outDir | Out-Null

& $godotCmd.Source --headless --path $clientDir --export-release "Windows Desktop" $exePath
if ($LASTEXITCODE -ne 0) { throw "Godot export failed with exit code $LASTEXITCODE." }

# 5. Copy lean runtime Assets/ (strictly exclude Raw/, *_backup*, previews, concept refs)
$assetsDst = Join-Path $outDir "Assets"
New-Item -ItemType Directory -Force -Path $assetsDst | Out-Null

Get-ChildItem -Path $assetsSrc -Recurse -File | ForEach-Object {
    $rel = $_.FullName.Substring($assetsSrc.Length + 1)
    if ($rel -match '(^|\\)(Raw|sample)(\\|$)' -or $rel -match '_backup' -or
        $_.Name -in @('atlas_preview.png','slice_preview.png','concept_ref.png','stage_composite_preview.png','.gdignore')) {
        return
    }
    $targetFile = Join-Path $assetsDst $rel
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $targetFile) | Out-Null
    Copy-Item -Path $_.FullName -Destination $targetFile -Force
}
Write-Host "[OK] Copied lean runtime Assets/ to $assetsDst"

# 6. Write README_DEMO.txt
$readme = @"
IMMORTAL BLADE DUEL — PC Demo (v0.9)
====================================

Launch: Run ImmortalBladeDuel.exe

Game Modes:
- Boss Challenge : 2-phase duel vs Bloodblade Demon Lord (Asura Sword Tomb default)
- Versus CPU     : BO3 duel against Easy / Normal / Hard AI (random opponent)
- Local Versus   : 2-player local match on one keyboard
- Training       : Practice combos, hitboxes (F1), and Save/Load State (F6/F7)

Controls (Player 1):
- Move           : A / D
- Jump (x2)      : W / Space
- Dash           : U
- Guard / Parry  : I (tap within window to Parry & reflect projectiles)
- Attack Combo   : J  (J -> J -> J for finisher; Jump + J for air strike)
- Skill 1        : K  (Ranged Qi projectile)
- Skill 2        : L  (Piercing dash strike)
- Ultimate       : O  (Requires 100 Qi)

Controls (Player 2 — Local Versus):
- Move           : Left / Right Arrow
- Jump (x2)      : Up Arrow
- Actions        : Numpad 1..6 (Attack, Skill 1, Skill 2, Dash, Guard, Ultimate)

Character & Stage Select:
- P1 / P2 Pick   : A/D (+ J/Space)  |  Left/Right (+ KP1/Enter)  or Mouse click
- Stage Select   : Q / E (or click arrows)  |  R for Random Stage

System Shortcuts:
- Alt + Enter    : Toggle Fullscreen / Windowed (saved automatically)
- F3             : Toggle VFX Quality (High / Low)
- F1             : Toggle Hitbox Overlay (Training Mode)
- F6 / F7        : Save / Load Training State (Training Mode)
- Esc            : Pause / Back
"@
Set-Content -Path (Join-Path $outDir "README_DEMO.txt") -Value $readme -Encoding UTF8

# 7. Verify output completeness
$pckPath = [System.IO.Path]::ChangeExtension($exePath, ".pck")
$dataDirs = @(Get-ChildItem -Path $outDir -Directory -Filter "data_*")
if (-not (Test-Path $exePath) -or -not (Test-Path $pckPath) -or $dataDirs.Count -eq 0) {
    throw "Incomplete Godot Mono export! Expected .exe, .pck, and data_* directory in $outDir."
}
Write-Host "[OK] Export verified: ImmortalBladeDuel.exe, .pck, $($dataDirs[0].Name), Assets/, README_DEMO.txt"

if ($Zip) {
    if (Test-Path $zipPath) { Remove-Item -Path $zipPath -Force }
    Compress-Archive -Path "$outDir\*" -DestinationPath $zipPath -CompressionLevel Optimal
    Write-Host "[OK] Packaged ZIP: $zipPath"
}
