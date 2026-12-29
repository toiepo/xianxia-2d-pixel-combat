# Multi-character Atlas packer supporting rectangular cells (e.g. 160x128 for long spears),
# asymmetric pivot_x, white-robe-safe 4-border BFS flood-fill + edge-only defringe,
# global idle scale lock, clipping warnings, -AllowPartial, and -VerifyOnly.
# Uses ONLY built-in .NET Framework classes (no external dependencies).

param(
    [string]$CharacterId = "sword_cultivator_01",
    [int]$CellSize = 0,
    [int]$AtlasSize = 0,
    [int]$TargetIdleHeightPx = 0,
    [double]$RenderScale = 0.0,
    [int]$BgTolerance = 0,
    [switch]$AllowPartial,
    [switch]$VerifyOnly,
    [switch]$SkipBgRemove,
    [switch]$SkipPreview
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

Add-Type -AssemblyName System.Drawing

# Delegate dual-row combined-sheet characters (e.g. lotus_fan_01) to PackDualRowAtlas.ps1
# so sword_cultivator_01 & thunder_spear_01 remain 100% untouched.
$_repoRootCheck = Split-Path -Parent $PSScriptRoot
$_cfgCheck = Join-Path $_repoRootCheck "Assets\Raw\Characters\$CharacterId\pack_config.json"
if (Test-Path $_cfgCheck) {
    $_cfgObj = Get-Content -Raw -Path $_cfgCheck | ConvertFrom-Json
    if ($_cfgObj.PSObject.Properties['dual_row_sheets']) {
        & (Join-Path $PSScriptRoot "PackDualRowAtlas.ps1") -CharacterId $CharacterId -ConfigPath $_cfgCheck -VerifyOnly:$VerifyOnly -SkipPreview:$SkipPreview
        exit 0
    }
}

if (-not ([System.Management.Automation.PSTypeName]'AtlasBgCleanerV3').Type) {
    Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

public static class AtlasBgCleanerV3
{
    public static int[] Process(Bitmap cell, int tolerance, int maxSaturation, bool defringeEdge, bool removeBg)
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
                int r = buf[p + 2], g = buf[p + 1], b = buf[p];
                int dr = Math.Abs(r - bgR), dg = Math.Abs(g - bgG), db = Math.Abs(b - bgB);
                bool match = dr <= tolerance && dg <= tolerance && db <= tolerance;
                if (match && maxSaturation > 0)
                {
                    int maxC = Math.Max(r, Math.Max(g, b));
                    int minC = Math.Min(r, Math.Min(g, b));
                    match = (maxC - minC) <= maxSaturation && maxC >= 200;
                }
                if (match)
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

            // Defringe strictly the 1px halo directly adjacent to flood-filled background (preserves white armor interior).
            if (defringeEdge)
            {
                int haloTol = tolerance + 28;
                int haloSat = maxSaturation > 0 ? maxSaturation + 10 : 32;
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
                        bool touchesBg =
                            (x > 0 && visited[id - 1]) || (x + 1 < w && visited[id + 1]) ||
                            (y > 0 && visited[id - w]) || (y + 1 < h && visited[id + w]);
                        if (!touchesBg) continue;
                        int r = buf[p + 2], g = buf[p + 1], b = buf[p];
                        int maxC = Math.Max(r, Math.Max(g, b));
                        int minC = Math.Min(r, Math.Min(g, b));
                        int dr = Math.Abs(r - bgR), dg = Math.Abs(g - bgG), db = Math.Abs(b - bgB);
                        if (maxC >= 215 && (maxC - minC) <= haloSat && dr <= haloTol && dg <= haloTol && db <= haloTol)
                            clearIds.Add(id);
                    }
                }
                for (int i = 0; i < clearIds.Count; i++)
                {
                    int id = clearIds[i];
                    buf[(id / w) * stride + (id % w) * 4 + 3] = 0;
                }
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
        int mainCenterX = maxX >= minX ? (minX + maxX) / 2 : 0;
        if (maxX >= minX)
        {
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
                    int compSize = 0, compMaxY = y;
                    long sumX = 0;
                    while (q.Count > 0)
                    {
                        int cur = q.Dequeue();
                        int cx = cur % w, cy = cur / w;
                        compSize++;
                        sumX += cx;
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
                        mainCenterX = (int)(sumX / compSize);
                    }
                }
            }
        }

        Marshal.Copy(buf, 0, data.Scan0, buf.Length);
        cell.UnlockBits(data);
        return maxX < minX
            ? new[] { 1, 0, 0, 0, 0, 0, 0 }
            : new[] { 0, minX, minY, maxX - minX + 1, maxY - minY + 1, mainBottomY, mainCenterX };
    }
}

public static class SheetComponentSplitter
{
    private class CompInfo
    {
        public int Id;
        public int Area;
        public long SumX;
        public long SumY;
        public int MinX, MinY, MaxX, MaxY;
        public double CenterX { get { return SumX / (double)Math.Max(1, Area); } }
        public double CenterY { get { return SumY / (double)Math.Max(1, Area); } }
    }

    public static Bitmap[] SplitSheet(Bitmap sheet, int rows, int cols, int tolerance, int maxSaturation, bool defringeEdge, bool removeBg)
    {
        int w = sheet.Width, h = sheet.Height;
        int rowH = h / rows;
        var results = new List<Bitmap>(rows * cols);

        for (int r = 0; r < rows; r++)
        {
            int y0 = r * rowH;
            int rh = (r == rows - 1) ? (h - y0) : rowH;
            var rowBmp = new Bitmap(w, rh, PixelFormat.Format32bppArgb);
            using (var rg = Graphics.FromImage(rowBmp))
            {
                rg.DrawImage(sheet, new Rectangle(0, 0, w, rh), 0, y0, w, rh, GraphicsUnit.Pixel);
            }

            // Clean row background once with white-robe-safe edge BFS + 1px edge defringe.
            AtlasBgCleanerV3.Process(rowBmp, tolerance, maxSaturation, defringeEdge, removeBg);

            var data = rowBmp.LockBits(new Rectangle(0, 0, w, rh), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            int stride = data.Stride;
            byte[] buf = new byte[stride * rh];
            Marshal.Copy(data.Scan0, buf, 0, buf.Length);
            rowBmp.UnlockBits(data);

            int[] labels = new int[w * rh];
            var comps = new List<CompInfo>();
            var q = new Queue<int>();
            int nextLabel = 1;

            for (int y = 0; y < rh; y++)
            {
                int rowOff = y * stride;
                for (int x = 0; x < w; x++)
                {
                    int idx = y * w + x;
                    if (labels[idx] != 0 || buf[rowOff + x * 4 + 3] <= 12) continue;
                    var ci = new CompInfo { Id = nextLabel, MinX = x, MaxX = x, MinY = y, MaxY = y };
                    labels[idx] = nextLabel;
                    q.Enqueue(idx);
                    while (q.Count > 0)
                    {
                        int cur = q.Dequeue();
                        int cx = cur % w, cy = cur / w;
                        ci.Area++;
                        ci.SumX += cx;
                        ci.SumY += cy;
                        if (cx < ci.MinX) ci.MinX = cx;
                        if (cx > ci.MaxX) ci.MaxX = cx;
                        if (cy < ci.MinY) ci.MinY = cy;
                        if (cy > ci.MaxY) ci.MaxY = cy;
                        for (int dy = -2; dy <= 2; dy++)
                        {
                            int ny = cy + dy; if (ny < 0 || ny >= rh) continue;
                            for (int dx = -2; dx <= 2; dx++)
                            {
                                int nx = cx + dx; if (nx < 0 || nx >= w) continue;
                                int n = ny * w + nx;
                                if (labels[n] != 0 || buf[ny * stride + nx * 4 + 3] <= 12) continue;
                                labels[n] = nextLabel;
                                q.Enqueue(n);
                            }
                        }
                    }
                    comps.Add(ci);
                    nextLabel++;
                }
            }

            // Pick the top `cols` largest components (the characters), sorted left-to-right.
            comps.Sort((a, b) => b.Area.CompareTo(a.Area));
            int mainCount = Math.Min(cols, comps.Count);
            var mains = comps.GetRange(0, mainCount);
            mains.Sort((a, b) => a.CenterX.CompareTo(b.CenterX));

            var owner = new int[nextLabel];
            for (int i = 0; i < mainCount; i++) owner[mains[i].Id] = i + 1;

            // Attach nearby small sparks/ribbons/dust puffs to closest main character bbox; drop far specks (e.g. corner watermarks).
            for (int i = mainCount; i < comps.Count; i++)
            {
                var sc = comps[i];
                if (sc.Area < 6) continue;
                double bestDist = 48.0;
                int bestSlot = 0;
                for (int m = 0; m < mainCount; m++)
                {
                    var mc = mains[m];
                    double dx = 0;
                    if (sc.MaxX < mc.MinX) dx = mc.MinX - sc.MaxX;
                    else if (sc.MinX > mc.MaxX) dx = sc.MinX - mc.MaxX;
                    double dy = 0;
                    if (sc.MaxY < mc.MinY) dy = mc.MinY - sc.MaxY;
                    else if (sc.MinY > mc.MaxY) dy = sc.MinY - mc.MaxY;
                    double d = Math.Sqrt(dx * dx + dy * dy);
                    if (d < bestDist)
                    {
                        bestDist = d;
                        bestSlot = m + 1;
                    }
                }
                owner[sc.Id] = bestSlot;
            }

            for (int slot = 0; slot < cols; slot++)
            {
                int slotId = slot + 1;
                if (slot >= mainCount)
                {
                    results.Add(new Bitmap(8, 8, PixelFormat.Format32bppArgb));
                    continue;
                }
                int bMinX = w, bMinY = rh, bMaxX = -1, bMaxY = -1;
                for (int y = 0; y < rh; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        int lbl = labels[y * w + x];
                        if (lbl != 0 && owner[lbl] == slotId)
                        {
                            if (x < bMinX) bMinX = x;
                            if (x > bMaxX) bMaxX = x;
                            if (y < bMinY) bMinY = y;
                            if (y > bMaxY) bMaxY = y;
                        }
                    }
                }
                int pad = 2;
                int sx = Math.Max(0, bMinX - pad);
                int sy = Math.Max(0, bMinY - pad);
                int ex = Math.Min(w - 1, bMaxX + pad);
                int ey = Math.Min(rh - 1, bMaxY + pad);
                int cwOut = Math.Max(1, ex - sx + 1);
                int chOut = Math.Max(1, ey - sy + 1);

                var outBmp = new Bitmap(cwOut, chOut, PixelFormat.Format32bppArgb);
                var oData = outBmp.LockBits(new Rectangle(0, 0, cwOut, chOut), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                int oStride = oData.Stride;
                byte[] oBuf = new byte[oStride * chOut];
                for (int y = sy; y <= ey; y++)
                {
                    for (int x = sx; x <= ex; x++)
                    {
                        int lbl = labels[y * w + x];
                        if (lbl != 0 && owner[lbl] == slotId)
                        {
                            int srcP = y * stride + x * 4;
                            int dstP = (y - sy) * oStride + (x - sx) * 4;
                            oBuf[dstP] = buf[srcP];
                            oBuf[dstP + 1] = buf[srcP + 1];
                            oBuf[dstP + 2] = buf[srcP + 2];
                            oBuf[dstP + 3] = buf[srcP + 3];
                        }
                    }
                }
                Marshal.Copy(oBuf, 0, oData.Scan0, oBuf.Length);
                outBmp.UnlockBits(oData);
                results.Add(outBmp);
            }

            rowBmp.Dispose();
        }

        return results.ToArray();
    }
}
"@
}

function Get-JsonProp($obj, [string]$name, $default) {
    if ($null -eq $obj) { return $default }
    $p = $obj.PSObject.Properties[$name]
    if ($null -eq $p -or $null -eq $p.Value) { return $default }
    return $p.Value
}

$repoRoot = Split-Path -Parent $PSScriptRoot
$rawDir   = Join-Path $repoRoot "Assets\Raw\$CharacterId"
$charDir  = Join-Path $repoRoot "Assets\Characters\$CharacterId"
$cfgPath  = Join-Path $rawDir   "pack_config.json"
$outPng   = Join-Path $charDir  "visual_pack\$CharacterId.png"
$outJson  = Join-Path $charDir  "anim_manifest.json"
$prevPng  = Join-Path $rawDir   "atlas_preview.png"

$cfg = if (Test-Path $cfgPath) { Get-Content -Raw -Path $cfgPath | ConvertFrom-Json } else { $null }

$legacyCellSize = [int](Get-JsonProp $cfg "cell_size" 128)
$cellW = if ($CellSize -gt 0) { $CellSize } else { [int](Get-JsonProp $cfg "cell_width" $legacyCellSize) }
$cellH = if ($CellSize -gt 0) { $CellSize } else { [int](Get-JsonProp $cfg "cell_height" $legacyCellSize) }
if ($AtlasSize -le 0) { $AtlasSize = [int](Get-JsonProp $cfg "atlas_size" 2048) }
if ($TargetIdleHeightPx -le 0) {
    $tCfg = Get-JsonProp $cfg "target_idle_height" (Get-JsonProp $cfg "target_idle_height_px" 60)
    $TargetIdleHeightPx = [int]$tCfg
}
if ($RenderScale -le 0.0) { $RenderScale = [double](Get-JsonProp $cfg "render_scale" 1.0) }
if ($BgTolerance -le 0) {
    $tolCfg = Get-JsonProp $cfg "white_key_threshold" (Get-JsonProp $cfg "bg_tolerance" 32)
    $BgTolerance = [int]$tolCfg
}
$whiteMaxSat = [int](Get-JsonProp $cfg "white_max_saturation" 0)
$defringeEdge = [bool](Get-JsonProp $cfg "defringe_edge" $false)
$lockGlobalScale = [bool](Get-JsonProp $cfg "lock_global_scale" $false)
$useBodyCenterX = [bool](Get-JsonProp $cfg "use_main_body_center_x" $false)
$useComponentSplit = [bool](Get-JsonProp $cfg "use_component_split" $false)
$anchorXRatio = Get-JsonProp $cfg "anchor_x_ratio" $null
$pivotX = [int](Get-JsonProp $cfg "pivot_x" ($(if ($null -ne $anchorXRatio) { [math]::Round($cellW * [double]$anchorXRatio) } else { [int]($cellW / 2) })))
$pivotY = [int](Get-JsonProp $cfg "baseline_y" (Get-JsonProp $cfg "pivot_y" $cellH))
$genPreview = (-not $SkipPreview) -and (-not $VerifyOnly) -and [bool](Get-JsonProp $cfg "generate_preview" $true)

# Default 22-animation spec (overridable via pack_config.json "clips")
$defaultSpecs = @(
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

$specs = @()
$cfgClips = Get-JsonProp $cfg "clips" $null
if ($null -ne $cfgClips) {
    foreach ($c in $cfgClips) {
        $entry = @{
            Name = [string]$c.name; File = [string]$c.file
            Cols = [int]$c.cols; Rows = [int]$c.rows; Frames = [int]$c.frames
            Loop = [bool]$c.loop; Ticks = @($c.ticks | ForEach-Object { [int]$_ })
        }
        $rf = Get-JsonProp $c "ref_frame" $null
        if ($null -ne $rf) { $entry["RefFrame"] = [int]$rf }
        $sfc = Get-JsonProp $c "scale_from_clip" $null
        if ($null -ne $sfc) { $entry["ScaleFromClip"] = [string]$sfc }
        $mb = Get-JsonProp $c "use_main_body_baseline" $null
        if ($null -ne $mb) { $entry["UseMainBodyBaseline"] = [bool]$mb }
        $al = Get-JsonProp $c "align" $null
        if ($null -ne $al) { $entry["Align"] = [string]$al }
        $sm = Get-JsonProp $c "scale_multiplier" $null
        if ($null -ne $sm) { $entry["ScaleMultiplier"] = [double]$sm }
        $specs += $entry
    }
} else {
    $specs = $defaultSpecs
}

if (-not (Test-Path $rawDir)) { New-Item -ItemType Directory -Force -Path $rawDir | Out-Null }

$missing = @(); $present = @()
foreach ($s in $specs) {
    if (Test-Path (Join-Path $rawDir $s.File)) { $present += $s } else { $missing += $s }
}

Write-Host "=== PackCharacterAtlas ($CharacterId) | Cell: ${cellW}x${cellH} | Pivot: ($pivotX,$pivotY) | SatKey: $whiteMaxSat | LockScale: $lockGlobalScale | Clips: $($present.Count)/$($specs.Count) ==="
if ($missing.Count -gt 0 -and -not $AllowPartial) {
    foreach ($s in $specs) {
        $status = if (Test-Path (Join-Path $rawDir $s.File)) { "OK" } else { "MISSING" }
        Write-Host ("  {0,-18} {1,-22} {2}x{3,-4} {4,-6} {5}" -f $s.Name, $s.File, $s.Rows, $s.Cols, $s.Frames, $status)
    }
    if (-not $VerifyOnly) { Write-Host "Use -AllowPartial to pack available clips." }
    exit 0
}

$atlasColsX = [int]([math]::Floor($AtlasSize / $cellW))
$atlasColsY = [int]([math]::Floor($AtlasSize / $cellH))
$atlasMaxFrames = $atlasColsX * $atlasColsY
$totalPlanned = ($present | ForEach-Object { $_.Frames } | Measure-Object -Sum).Sum
if ($totalPlanned -gt $atlasMaxFrames) {
    throw "Planned frames ($totalPlanned) exceed Atlas capacity ($atlasMaxFrames cells of ${cellW}x${cellH} in ${AtlasSize}x${AtlasSize})."
}

function Clean-And-Measure {
    param([System.Drawing.Bitmap]$Cell, [switch]$AlreadyCleaned)
    $doRemove = (-not $SkipBgRemove) -and (-not $AlreadyCleaned)
    $res = [AtlasBgCleanerV3]::Process($Cell, $BgTolerance, $whiteMaxSat, $defringeEdge, $doRemove)
    return @{ Empty = ($res[0] -eq 1); X = $res[1]; Y = $res[2]; W = $res[3]; H = $res[4]; MainBottomY = $res[5]; MainCenterX = $res[6] }
}

function Extract-ClipCells {
    param($Spec)
    $srcBmp = [System.Drawing.Bitmap]::FromFile((Join-Path $rawDir $Spec.File))
    if ($useComponentSplit) {
        $arr = [SheetComponentSplitter]::SplitSheet($srcBmp, [int]$Spec.Rows, [int]$Spec.Cols, $BgTolerance, $whiteMaxSat, $defringeEdge, (-not $SkipBgRemove))
        $srcBmp.Dispose()
        return $arr
    }
    $cw = [int]([math]::Floor($srcBmp.Width / $Spec.Cols))
    $ch = [int]([math]::Floor($srcBmp.Height / $Spec.Rows))
    $list = @()
    for ($f = 0; $f -lt $Spec.Frames; $f++) {
        $col = $f % $Spec.Cols; $row = [math]::Floor($f / $Spec.Cols)
        $cell = New-Object System.Drawing.Bitmap $cw, $ch, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $cg = [System.Drawing.Graphics]::FromImage($cell)
        $cg.DrawImage($srcBmp, (New-Object System.Drawing.Rectangle 0, 0, $cw, $ch), ($col * $cw), ($row * $ch), $cw, $ch, [System.Drawing.GraphicsUnit]::Pixel)
        $cg.Dispose()
        $list += $cell
    }
    $srcBmp.Dispose()
    return $list
}

if ($present.Count -eq 0) {
    Write-Host "No raw clip sheets found in $rawDir yet. Missing: $($missing.Count) clips."
    if ($missing.Count -gt 0) {
        Write-Host "Missing list: $(($missing | ForEach-Object { $_.File }) -join ', ')"
    }
    exit 0
}

# Pre-compute global idle scale (and per-clip RefFrame scales only when lock_global_scale is false)
$scaleMap = @{}
$uniformScale = 1.0
$idleSpec = $present | Where-Object { $_.Name -eq "idle" } | Select-Object -First 1
if ($idleSpec -and $TargetIdleHeightPx -gt 0) {
    $idleCells = Extract-ClipCells -Spec $idleSpec
    $heights = @()
    for ($f = 0; $f -lt [math]::Min($idleSpec.Frames, $idleCells.Length); $f++) {
        $b = Clean-And-Measure -Cell $idleCells[$f] -AlreadyCleaned:$useComponentSplit
        if (-not $b.Empty) { $heights += $b.H }
    }
    foreach ($ic in $idleCells) { $ic.Dispose() }
    if ($heights.Count -gt 0) {
        $avgH = ($heights | Measure-Object -Average).Average
        $uniformScale = $TargetIdleHeightPx / [double]$avgH
        $scaleMap["idle"] = $uniformScale
    }
}

foreach ($s in $present) {
    if ($s.ContainsKey("RefFrame") -and $s.RefFrame -ge 0 -and $TargetIdleHeightPx -gt 0) {
        $refCells = Extract-ClipCells -Spec $s
        $rf = [int]$s.RefFrame
        if ($rf -lt $refCells.Length) {
            $rb = Clean-And-Measure -Cell $refCells[$rf] -AlreadyCleaned:$useComponentSplit
            if (-not $rb.Empty) { $scaleMap[$s.Name] = $TargetIdleHeightPx / [double]$rb.H }
        }
        foreach ($rc in $refCells) { $rc.Dispose() }
    }
}

$atlas = $null; $ag = $null
if (-not $VerifyOnly) {
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $outPng) | Out-Null
    $atlas = New-Object System.Drawing.Bitmap $AtlasSize, $AtlasSize, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $ag = [System.Drawing.Graphics]::FromImage($atlas)
    $ag.Clear([System.Drawing.Color]::Transparent)
    $ag.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
    $ag.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::Half
}

$animationsObj = [ordered]@{}
$reportRows = @()
$clipWarnings = @()
$previewClips = @()
$nextIndex = 0

foreach ($s in $present) {
    $clipCells = Extract-ClipCells -Spec $s

    $clipScale = $uniformScale
    if ($s.ContainsKey("ScaleFromClip") -and $scaleMap.ContainsKey($s.ScaleFromClip)) { $clipScale = $scaleMap[$s.ScaleFromClip] }
    elseif ($scaleMap.ContainsKey($s.Name)) { $clipScale = $scaleMap[$s.Name] }
    if ($s.ContainsKey("ScaleMultiplier")) { $clipScale = $clipScale * [double]$s.ScaleMultiplier }
    $useMainBaseline = $s.ContainsKey("UseMainBodyBaseline") -and [bool]$s.UseMainBodyBaseline
    $alignMode = if ($s.ContainsKey("Align")) { [string]$s.Align } else { "feet" }

    $frameEntries = @(); $clipIndices = @(); $rawHeights = @(); $finalHeights = @()

    for ($f = 0; $f -lt $s.Frames; $f++) {
        $cell = $clipCells[$f]
        $cw = $cell.Width; $ch = $cell.Height
        $bounds = Clean-And-Measure -Cell $cell -AlreadyCleaned:$useComponentSplit
        $destX = ($nextIndex % $atlasColsX) * $cellW
        $destY = [math]::Floor($nextIndex / $atlasColsX) * $cellH

        if (-not $bounds.Empty) {
            # Check raw cell border clipping only for uniform-grid mode (component-split crops tightly with 2px pad).
            if (-not $useComponentSplit -and ($bounds.X -le 1 -or $bounds.Y -le 1 -or ($bounds.X + $bounds.W) -ge ($cw - 1) -or ($bounds.Y + $bounds.H) -ge ($ch - 1))) {
                $clipWarnings += "[CLIPPING WARNING] $($s.Name)[$f]: raw sprite touches grid border (x=$($bounds.X)..$($bounds.X+$bounds.W-1), y=$($bounds.Y)..$($bounds.Y+$bounds.H-1) in ${cw}x${ch})"
            }

            $scale = $clipScale
            if (($bounds.W * $scale) -gt $cellW -or ($bounds.H * $scale) -gt $cellH) {
                $clipWarnings += "[CLIPPING WARNING] $($s.Name)[$f]: scaled size $([math]::Round($bounds.W*$scale))x$([math]::Round($bounds.H*$scale)) exceeds cell ${cellW}x${cellH} (auto-clamped)"
                $scale = [math]::Min($cellW / [double]$bounds.W, $cellH / [double]$bounds.H)
            }
            $dw = [math]::Max(1, [int]([math]::Round($bounds.W * $scale)))
            $dh = [math]::Max(1, [int]([math]::Round($bounds.H * $scale)))

            if ($useBodyCenterX) {
                $bodyOffsetX = [int]([math]::Round(($bounds.MainCenterX - $bounds.X) * $scale))
                $localX = $pivotX - $bodyOffsetX
            } else {
                $localX = $pivotX - [int]([math]::Floor($dw / 2))
            }

            if ($localX -lt 0 -or ($localX + $dw) -gt $cellW) {
                $clipWarnings += "[CLIPPING WARNING] $($s.Name)[$f]: horizontal overflow (x=$localX..$($localX+$dw) vs cellW=$cellW) — widen cell_width or adjust pivot_x"
            }
            $localX = [math]::Max(0, [math]::Min($cellW - $dw, $localX))
            $drawX = $destX + $localX

            if ($alignMode -eq "center") {
                $centerTargetY = $pivotY - [int]([math]::Round($TargetIdleHeightPx / 2.0))
                $localY = $centerTargetY - [int]([math]::Floor($dh / 2))
            } elseif ($useMainBaseline) {
                $bodyBottomScaled = [int]([math]::Round(($bounds.MainBottomY - $bounds.Y + 1) * $scale))
                $localY = $pivotY - $bodyBottomScaled
            } else {
                $localY = $pivotY - $dh
            }
            $localY = [math]::Max(0, [math]::Min($cellH - $dh, $localY))
            $drawY = $destY + $localY

            if (-not $VerifyOnly) {
                $ag.DrawImage($cell, (New-Object System.Drawing.Rectangle $drawX, $drawY, $dw, $dh), $bounds.X, $bounds.Y, $bounds.W, $bounds.H, [System.Drawing.GraphicsUnit]::Pixel)
            }
            $rawHeights += $bounds.H
            $finalHeights += $dh
        }

        $cell.Dispose()
        $frameEntries += [ordered]@{ index = $nextIndex; ticks = [int]$s.Ticks[$f] }
        $clipIndices += $nextIndex
        $nextIndex++
    }
    for ($extra = $s.Frames; $extra -lt $clipCells.Length; $extra++) { $clipCells[$extra].Dispose() }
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

Write-Host ""
Write-Host "=== Scale Calibration Report ($CharacterId) — Total Cells: $nextIndex / $atlasMaxFrames ==="
$reportRows | Format-Table -AutoSize
if ($missing.Count -gt 0) {
    Write-Host "Missing clips ($($missing.Count)): $(($missing | ForEach-Object { $_.File }) -join ', ')"
}
if ($clipWarnings.Count -gt 0) {
    Write-Host ""
    foreach ($w in $clipWarnings) { Write-Host $w -ForegroundColor Yellow }
}

if ($VerifyOnly) {
    Write-Host "[VerifyOnly] No atlas/manifest files written."
    exit 0
}

$atlas.Save($outPng, [System.Drawing.Imaging.ImageFormat]::Png)

if ($genPreview -and $previewClips.Count -gt 0) {
    $maxCols = ($previewClips | ForEach-Object { $_.Indices.Count } | Measure-Object -Maximum).Maximum
    $labelW = 148; $pCellW = 104; $pCellH = [int][math]::Round($pCellW * ($cellH / [double]$cellW))
    $pw = $labelW + $maxCols * $pCellW + 8
    $ph = $previewClips.Count * $pCellH + 8
    $prev = New-Object System.Drawing.Bitmap $pw, $ph, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $pg = [System.Drawing.Graphics]::FromImage($prev)
    $pg.Clear([System.Drawing.Color]::FromArgb(255, 18, 24, 36))
    $pg.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
    $pg.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::Half
    $borderPen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(80, 70, 90, 120)), 1
    $basePen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(140, 60, 210, 240)), 1
    $pivotPen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(110, 240, 190, 60)), 1
    $font = New-Object System.Drawing.Font "Consolas", 8.5, ([System.Drawing.FontStyle]::Regular)
    $textBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(230, 220, 232, 240))

    $pivotPrevOffX = [int][math]::Round(($pivotX / [double]$cellW) * ($pCellW - 2))
    for ($r = 0; $r -lt $previewClips.Count; $r++) {
        $pc = $previewClips[$r]
        $ry = 4 + $r * $pCellH
        $pg.DrawString("$($pc.Name)`n$($pc.Indices.Count)f | $($pc.Ticks)t | $($pc.Align)", $font, $textBrush, 8, ($ry + [int]($pCellH * 0.3)))
        for ($c = 0; $c -lt $pc.Indices.Count; $c++) {
            $idx = $pc.Indices[$c]
            $sx = ($idx % $atlasColsX) * $cellW
            $sy = [math]::Floor($idx / $atlasColsX) * $cellH
            $dx = $labelW + $c * $pCellW
            $pg.DrawRectangle($borderPen, $dx, $ry, $pCellW - 2, $pCellH - 2)
            $pg.DrawLine($basePen, $dx + 2, $ry + $pCellH - 4, $dx + $pCellW - 4, $ry + $pCellH - 4)
            $pg.DrawLine($pivotPen, $dx + $pivotPrevOffX, $ry + 2, $dx + $pivotPrevOffX, $ry + $pCellH - 4)
            $pg.DrawImage($atlas, (New-Object System.Drawing.Rectangle $dx, $ry, ($pCellW - 2), ($pCellH - 2)), $sx, $sy, $cellW, $cellH, [System.Drawing.GraphicsUnit]::Pixel)
        }
    }
    $prev.Save($prevPng, [System.Drawing.Imaging.ImageFormat]::Png)
    $font.Dispose(); $textBrush.Dispose(); $borderPen.Dispose(); $basePen.Dispose(); $pivotPen.Dispose(); $pg.Dispose(); $prev.Dispose()
    Write-Host "Wrote dark preview: $prevPng ($pw x $ph)"
}

$ag.Dispose()
$atlas.Dispose()

$manifest = [ordered]@{
    sprite_sheet = "visual_pack/$CharacterId.png"
    cell_width   = $cellW
    cell_height  = $cellH
    pivot_x      = $pivotX
    pivot_y      = $pivotY
    frame_size   = [ordered]@{ w = $cellW; h = $cellH }
    pivot        = [ordered]@{ x = $pivotX; y = $pivotY }
    render_scale = $RenderScale
    animations   = $animationsObj
}
$manifest | ConvertTo-Json -Depth 6 | Set-Content -Path $outJson -Encoding UTF8

Write-Host "Packed $nextIndex frames into $outPng ($AtlasSize x $AtlasSize)"
Write-Host "Wrote manifest: $outJson"
