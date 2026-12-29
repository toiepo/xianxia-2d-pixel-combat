# Multi-stage asset packer for Immortal Blade Duel.
# Reads raw 1344x756 sheets from Assets/Raw/Stages/<stage_id>/ and writes crisp runtime
# assets into Assets/Stages/<stage_id>/ plus slice_preview.png into Assets/Raw/Stages/<stage_id>/.
# Uses ONLY built-in .NET Framework classes (no external dependencies).

param(
    [string]$StageId = "",
    [switch]$All,
    [switch]$VerifyOnly
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

Add-Type -AssemblyName System.Drawing

if (-not ([System.Management.Automation.PSTypeName]'StageAssetProcessor').Type) {
    Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

public static class StageAssetProcessor
{
    private class CompInfo
    {
        public int Id;
        public int Area;
        public long SumX;
        public int MinX, MinY, MaxX, MaxY;
        public double CenterX { get { return SumX / (double)Math.Max(1, Area); } }
    }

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

    public static Bitmap ResizeExact(Bitmap src, int dstW, int dstH, bool nearest)
    {
        var dst = new Bitmap(dstW, dstH, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(dst))
        {
            g.Clear(Color.Transparent);
            g.CompositingMode = CompositingMode.SourceCopy;
            g.InterpolationMode = nearest ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = nearest ? PixelOffsetMode.Half : PixelOffsetMode.HighQuality;
            using (var attrs = new ImageAttributes())
            {
                attrs.SetWrapMode(WrapMode.TileFlipXY);
                g.DrawImage(src, new Rectangle(0, 0, dstW, dstH), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, attrs);
            }
        }
        return dst;
    }

    public static Bitmap ScaleAndCropAspect(Bitmap src, int dstW, int dstH, bool alignBottom, bool nearest)
    {
        // Scale width to dstW preserving 1:1 aspect ratio, then crop vertically to dstH.
        int scaledH = Math.Max(dstH, (int)Math.Round(src.Height * (dstW / (double)src.Width)));
        using (var scaled = ResizeExact(src, dstW, scaledH, nearest))
        {
            int cropY = alignBottom ? (scaledH - dstH) : ((scaledH - dstH) / 2);
            var outBmp = new Bitmap(dstW, dstH, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(outBmp))
            {
                g.Clear(Color.Transparent);
                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImage(scaled, new Rectangle(0, 0, dstW, dstH), 0, cropY, dstW, dstH, GraphicsUnit.Pixel);
            }
            return outBmp;
        }
    }

    public static void RemoveWhiteBgFloodFill(Bitmap bmp, int tolerance, int maxSat, bool removeInteriorPockets, bool defringe)
    {
        int w = bmp.Width, h = bmp.Height;
        var rect = new Rectangle(0, 0, w, h);
        var data = bmp.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        int stride = data.Stride;
        byte[] buf = new byte[stride * h];
        Marshal.Copy(data.Scan0, buf, 0, buf.Length);

        bool[] visited = new bool[w * h];
        var q = new Queue<int>(w * 2 + h * 2);

        Action<int, int> tryEnqueue = (x, y) =>
        {
            int id = y * w + x;
            if (visited[id]) return;
            int p = y * stride + x * 4;
            int r = buf[p + 2], g = buf[p + 1], b = buf[p];
            int maxC = Math.Max(r, Math.Max(g, b));
            int minC = Math.Min(r, Math.Min(g, b));
            bool isWhite = maxC >= (255 - tolerance) && minC >= (255 - tolerance - 12) && (maxC - minC) <= maxSat;
            if (isWhite)
            {
                visited[id] = true;
                q.Enqueue(id);
            }
        };

        for (int x = 0; x < w; x++) { tryEnqueue(x, 0); tryEnqueue(x, h - 1); }
        for (int y = 0; y < h; y++) { tryEnqueue(0, y); tryEnqueue(w - 1, y); }

        while (q.Count > 0)
        {
            int id = q.Dequeue();
            int x = id % w, y = id / w;
            buf[y * stride + x * 4 + 3] = 0;
            if (x > 0) tryEnqueue(x - 1, y);
            if (x + 1 < w) tryEnqueue(x + 1, y);
            if (y > 0) tryEnqueue(x, y - 1);
            if (y + 1 < h) tryEnqueue(x, y + 1);
        }

        // Remove trapped pure-white sky pockets (bamboo leaves, chains, shrine arches) while keeping warm lights/stones.
        if (removeInteriorPockets)
        {
            for (int y = 0; y < h; y++)
            {
                int row = y * stride;
                for (int x = 0; x < w; x++)
                {
                    int id = y * w + x;
                    if (visited[id]) continue;
                    int p = row + x * 4;
                    int r = buf[p + 2], g = buf[p + 1], b = buf[p];
                    int maxC = Math.Max(r, Math.Max(g, b));
                    int minC = Math.Min(r, Math.Min(g, b));
                    if (r >= 244 && g >= 244 && b >= 244 && (maxC - minC) <= 10)
                    {
                        visited[id] = true;
                        buf[p + 3] = 0;
                    }
                }
            }
        }

        // Defringe strictly the 1px halo directly adjacent to removed background.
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
                    bool touchesBg =
                        (x > 0 && visited[id - 1]) || (x + 1 < w && visited[id + 1]) ||
                        (y > 0 && visited[id - w]) || (y + 1 < h && visited[id + w]);
                    if (!touchesBg) continue;
                    int r = buf[p + 2], g = buf[p + 1], b = buf[p];
                    int maxC = Math.Max(r, Math.Max(g, b));
                    int minC = Math.Min(r, Math.Min(g, b));
                    if (minC >= 205 && (maxC - minC) <= (maxSat + 10))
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

    public static int[] FindFloorBandGap(Bitmap deck)
    {
        int w = deck.Width, h = deck.Height;
        var data = deck.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        int stride = data.Stride;
        byte[] buf = new byte[stride * h];
        Marshal.Copy(data.Scan0, buf, 0, buf.Length);
        deck.UnlockBits(data);

        int gapStart = -1;
        int gapEnd = -1;
        int yFrom = (int)(h * 0.45);
        int yTo = (int)(h * 0.85);
        for (int y = yFrom; y <= yTo; y++)
        {
            bool rowEmpty = true;
            int row = y * stride;
            for (int x = 0; x < w; x++)
            {
                if (buf[row + x * 4 + 3] > 16) { rowEmpty = false; break; }
            }
            if (rowEmpty)
            {
                if (gapStart < 0) gapStart = y;
                gapEnd = y;
            }
            else if (gapStart >= 0 && (gapEnd - gapStart) >= 6)
            {
                return new[] { gapStart, y };
            }
            else
            {
                gapStart = -1;
                gapEnd = -1;
            }
        }
        return new[] { (int)(h * 0.68), (int)(h * 0.72) };
    }

    public static Rectangle[] FindUpperTwoComponents(Bitmap deck, int maxYExclusive)
    {
        int w = deck.Width, h = maxYExclusive;
        var data = deck.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        int stride = data.Stride;
        byte[] buf = new byte[stride * h];
        Marshal.Copy(data.Scan0, buf, 0, buf.Length);
        deck.UnlockBits(data);

        int[] labels = new int[w * h];
        var comps = new List<CompInfo>();
        var q = new Queue<int>();
        int nextLbl = 1;

        for (int y = 0; y < h; y++)
        {
            int row = y * stride;
            for (int x = 0; x < w; x++)
            {
                int idx = y * w + x;
                if (labels[idx] != 0 || buf[row + x * 4 + 3] <= 16) continue;
                var ci = new CompInfo { Id = nextLbl, MinX = x, MaxX = x, MinY = y, MaxY = y };
                labels[idx] = nextLbl;
                q.Enqueue(idx);
                while (q.Count > 0)
                {
                    int cur = q.Dequeue();
                    int cx = cur % w, cy = cur / w;
                    ci.Area++;
                    ci.SumX += cx;
                    if (cx < ci.MinX) ci.MinX = cx;
                    if (cx > ci.MaxX) ci.MaxX = cx;
                    if (cy < ci.MinY) ci.MinY = cy;
                    if (cy > ci.MaxY) ci.MaxY = cy;
                    for (int dy = -2; dy <= 2; dy++)
                    {
                        int ny = cy + dy; if (ny < 0 || ny >= h) continue;
                        for (int dx = -2; dx <= 2; dx++)
                        {
                            int nx = cx + dx; if (nx < 0 || nx >= w) continue;
                            int n = ny * w + nx;
                            if (labels[n] != 0 || buf[ny * stride + nx * 4 + 3] <= 16) continue;
                            labels[n] = nextLbl;
                            q.Enqueue(n);
                        }
                    }
                }
                if (ci.Area > 800) comps.Add(ci);
                nextLbl++;
            }
        }

        comps.Sort((a, b) => b.Area.CompareTo(a.Area));
        int take = Math.Min(2, comps.Count);
        var top = comps.GetRange(0, take);
        top.Sort((a, b) => a.CenterX.CompareTo(b.CenterX));

        var rects = new Rectangle[take];
        for (int i = 0; i < take; i++)
        {
            var c = top[i];
            rects[i] = new Rectangle(c.MinX, c.MinY, c.MaxX - c.MinX + 1, c.MaxY - c.MinY + 1);
        }
        return rects;
    }

    public static Bitmap CropRect(Bitmap src, Rectangle r)
    {
        var outBmp = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(outBmp))
        {
            g.Clear(Color.Transparent);
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImage(src, new Rectangle(0, 0, r.Width, r.Height), r, GraphicsUnit.Pixel);
        }
        return outBmp;
    }

    public static int FindFlatWalkableTopY(Bitmap crop)
    {
        // Skip tiny overhanging grass/leaves; find first row where >= 35% of width is opaque.
        int w = crop.Width, h = crop.Height;
        var data = crop.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        int stride = data.Stride;
        byte[] buf = new byte[stride * h];
        Marshal.Copy(data.Scan0, buf, 0, buf.Length);
        crop.UnlockBits(data);
        int threshold = Math.Max(10, (int)(w * 0.35));
        for (int y = 0; y < h; y++)
        {
            int solid = 0;
            int row = y * stride;
            for (int x = 0; x < w; x++) if (buf[row + x * 4 + 3] > 200) solid++;
            if (solid >= threshold) return y;
        }
        return 0;
    }
}
"@
}

$repoRoot = Split-Path -Parent $PSScriptRoot
$rawStagesRoot = Join-Path $repoRoot "Assets\Raw\Stages"
$outStagesRoot = Join-Path $repoRoot "Assets\Stages"

$specs = [ordered]@{
    "bamboo_grove_01" = @{ HasPlatform = $false; PlatTargetW = 0;   PropScaleH = 74; FloorTargetH = 54; BgFarAlignBottom = $false }
    "thunder_peak_01" = @{ HasPlatform = $true;  PlatTargetW = 112; PropScaleH = 82; FloorTargetH = 50; BgFarAlignBottom = $false }
    "lotus_shrine_01" = @{ HasPlatform = $true;  PlatTargetW = 96;  PropScaleH = 78; FloorTargetH = 58; BgFarAlignBottom = $false; BgMidAlignBottom = $false }
    "sword_tomb_01"   = @{ HasPlatform = $true;  PlatTargetW = 88;  PropScaleH = 76; FloorTargetH = 50; BgFarAlignBottom = $false }
}

$targets = if ($All) { @($specs.Keys) } elseif ($StageId -and $specs.Contains($StageId)) { @($StageId) } else { throw "Specify -All or valid -StageId ($($specs.Keys -join ', '))" }

foreach ($id in $targets) {
    $sp = $specs[$id]
    $rawDir = Join-Path $rawStagesRoot $id
    $outDir = Join-Path $outStagesRoot $id
    $bgFarPath = Join-Path $rawDir "bg_far.png"
    $bgMidPath = Join-Path $rawDir "bg_mid.png"
    $deckPath  = Join-Path $rawDir "floor_deck.png"

    foreach ($p in @($bgFarPath, $bgMidPath, $deckPath)) {
        if (-not (Test-Path $p)) { throw "Missing raw file: $p" }
    }

    $bgFarSrc = [System.Drawing.Bitmap]::FromFile($bgFarPath)
    $bgMidSrc = [System.Drawing.Bitmap]::FromFile($bgMidPath)
    $deckSrc  = [System.Drawing.Bitmap]::FromFile($deckPath)
    $bgFarRaw = [StageAssetProcessor]::ToArgb32($bgFarSrc)
    $bgMidRaw = [StageAssetProcessor]::ToArgb32($bgMidSrc)
    $deckRaw  = [StageAssetProcessor]::ToArgb32($deckSrc)
    $bgFarSrc.Dispose(); $bgMidSrc.Dispose(); $deckSrc.Dispose()

    [StageAssetProcessor]::RemoveWhiteBgFloodFill($bgMidRaw, 28, 20, $true, $true)
    [StageAssetProcessor]::RemoveWhiteBgFloodFill($deckRaw, 24, 22, $false, $true)

    $gap = [StageAssetProcessor]::FindFloorBandGap($deckRaw)
    $gapY = $gap[0]; $floorTopY = $gap[1]
    $upperRects = [StageAssetProcessor]::FindUpperTwoComponents($deckRaw, $gapY)
    $floorRect = New-Object System.Drawing.Rectangle 0, $floorTopY, $deckRaw.Width, ($deckRaw.Height - $floorTopY)

    Write-Host ("=== Stage: {0} | FloorY={1}..{2} (h={3}) | UpperComps={4} ===" -f $id, $floorTopY, $deckRaw.Height, $floorRect.Height, $upperRects.Length)
    for ($i = 0; $i -lt $upperRects.Length; $i++) {
        $ur = $upperRects[$i]
        Write-Host ("  Upper[{0}]: x={1}..{2}, y={3}..{4} ({5}x{6})" -f $i, $ur.X, ($ur.X+$ur.Width), $ur.Y, ($ur.Y+$ur.Height), $ur.Width, $ur.Height)
    }

    if (-not $VerifyOnly) {
        New-Item -ItemType Directory -Force -Path $outDir | Out-Null

        # 1. bg_far.png (640x270 undistorted 16:9 crop)
        $bgFarOut = [StageAssetProcessor]::ScaleAndCropAspect($bgFarRaw, 640, 270, $sp.BgFarAlignBottom, $false)
        $bgFarOut.Save((Join-Path $outDir "bg_far.png"), [System.Drawing.Imaging.ImageFormat]::Png)

        # 2. bg_mid.png (640x270; bottom-aligned by default, centered for tall statues like lotus_shrine_01)
        $midAlignBot = if ($sp.ContainsKey("BgMidAlignBottom")) { [bool]$sp.BgMidAlignBottom } else { $true }
        $bgMidOut = [StageAssetProcessor]::ScaleAndCropAspect($bgMidRaw, 640, 270, $midAlignBot, $false)
        $bgMidOut.Save((Join-Path $outDir "bg_mid.png"), [System.Drawing.Imaging.ImageFormat]::Png)

        # 3. floor_strip.png (trim top edge slightly to exact solid walkable row)
        $floorCrop = [StageAssetProcessor]::CropRect($deckRaw, $floorRect)
        $walkTop = [StageAssetProcessor]::FindFlatWalkableTopY($floorCrop)
        $floorTrim = if ($walkTop -gt 0 -and $walkTop -lt ($floorCrop.Height - 10)) {
            [StageAssetProcessor]::CropRect($floorCrop, (New-Object System.Drawing.Rectangle 0, $walkTop, $floorCrop.Width, ($floorCrop.Height - $walkTop)))
        } else { $floorCrop }
        $floorScale = $sp.FloorTargetH / [double]$floorTrim.Height
        $floorOutW = [int][math]::Max(64, [math]::Round($floorTrim.Width * $floorScale))
        $floorOut = [StageAssetProcessor]::ResizeExact($floorTrim, $floorOutW, $sp.FloorTargetH, $false)
        $floorOut.Save((Join-Path $outDir "floor_strip.png"), [System.Drawing.Imaging.ImageFormat]::Png)

        # 4. Upper components -> platform_oneway.png / prop_left.png / prop_right.png
        if ($upperRects.Length -ge 2) {
            if ($sp.HasPlatform) {
                $platCrop = [StageAssetProcessor]::CropRect($deckRaw, $upperRects[0])
                $pWalk = [StageAssetProcessor]::FindFlatWalkableTopY($platCrop)
                $platTrim = if ($pWalk -gt 0 -and $pWalk -lt ($platCrop.Height - 10)) {
                    [StageAssetProcessor]::CropRect($platCrop, (New-Object System.Drawing.Rectangle 0, $pWalk, $platCrop.Width, ($platCrop.Height - $pWalk)))
                } else { $platCrop }
                $platH = [int][math]::Max(8, [math]::Round($platTrim.Height * ($sp.PlatTargetW / [double]$platTrim.Width)))
                $platOut = [StageAssetProcessor]::ResizeExact($platTrim, $sp.PlatTargetW, $platH, $false)
                $platOut.Save((Join-Path $outDir "platform_oneway.png"), [System.Drawing.Imaging.ImageFormat]::Png)
                $platOut.Dispose(); if ($platTrim -ne $platCrop) { $platTrim.Dispose() }; $platCrop.Dispose()
            } else {
                $plCrop = [StageAssetProcessor]::CropRect($deckRaw, $upperRects[0])
                $plW = [int][math]::Max(8, [math]::Round($plCrop.Width * ($sp.PropScaleH / [double]$plCrop.Height)))
                $plOut = [StageAssetProcessor]::ResizeExact($plCrop, $plW, $sp.PropScaleH, $false)
                $plOut.Save((Join-Path $outDir "prop_left.png"), [System.Drawing.Imaging.ImageFormat]::Png)
                $plOut.Dispose(); $plCrop.Dispose()
            }

            $prCrop = [StageAssetProcessor]::CropRect($deckRaw, $upperRects[1])
            $prW = [int][math]::Max(8, [math]::Round($prCrop.Width * ($sp.PropScaleH / [double]$prCrop.Height)))
            $prOut = [StageAssetProcessor]::ResizeExact($prCrop, $prW, $sp.PropScaleH, $false)
            $prOut.Save((Join-Path $outDir "prop_right.png"), [System.Drawing.Imaging.ImageFormat]::Png)
            $prOut.Dispose(); $prCrop.Dispose()
        }

        # 5. thumb.png (88x48 composite)
        $thumb = New-Object System.Drawing.Bitmap 88, 48, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $tg = [System.Drawing.Graphics]::FromImage($thumb)
        $tg.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $tg.DrawImage($bgFarOut, (New-Object System.Drawing.Rectangle 0, 0, 88, 48), 80, 0, 480, 270, [System.Drawing.GraphicsUnit]::Pixel)
        $tg.DrawImage($bgMidOut, (New-Object System.Drawing.Rectangle 0, 0, 88, 48), 80, 0, 480, 270, [System.Drawing.GraphicsUnit]::Pixel)
        $tg.DrawImage($floorOut, (New-Object System.Drawing.Rectangle 0, 39, 88, 9), 0, 0, $floorOut.Width, $floorOut.Height, [System.Drawing.GraphicsUnit]::Pixel)
        $thumb.Save((Join-Path $outDir "thumb.png"), [System.Drawing.Imaging.ImageFormat]::Png)
        $tg.Dispose()

        # 6. slice_preview.png in Assets/Raw/Stages/<id>/
        $prev = New-Object System.Drawing.Bitmap 960, 310, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $pg = [System.Drawing.Graphics]::FromImage($prev)
        $pg.Clear([System.Drawing.Color]::FromArgb(255, 16, 20, 30))
        $pg.DrawImage($bgFarOut, (New-Object System.Drawing.Rectangle 8, 8, 464, 196))
        $pg.DrawImage($bgMidOut, (New-Object System.Drawing.Rectangle 8, 8, 464, 196))
        $pg.DrawImage($thumb, (New-Object System.Drawing.Rectangle 8, 212, 176, 96))
        $deckRect = New-Object System.Drawing.Rectangle 482, 8, 468, 263
        $pg.DrawImage($deckRaw, $deckRect)
        $sx = 468.0 / $deckRaw.Width; $sy = 263.0 / $deckRaw.Height
        $penFloor = New-Object System.Drawing.Pen ([System.Drawing.Color]::Lime), 2
        $penProp = New-Object System.Drawing.Pen ([System.Drawing.Color]::Cyan), 2
        $penPlat = New-Object System.Drawing.Pen ([System.Drawing.Color]::Gold), 2
        $pg.DrawRectangle($penFloor, [int](482 + $floorRect.X * $sx), [int](8 + $floorRect.Y * $sy), [int]($floorRect.Width * $sx), [int]($floorRect.Height * $sy))
        for ($i = 0; $i -lt $upperRects.Length; $i++) {
            $ur = $upperRects[$i]
            $pen = if ($i -eq 0 -and $sp.HasPlatform) { $penPlat } else { $penProp }
            $pg.DrawRectangle($pen, [int](482 + $ur.X * $sx), [int](8 + $ur.Y * $sy), [int]($ur.Width * $sx), [int]($ur.Height * $sy))
        }
        $prev.Save((Join-Path $rawDir "slice_preview.png"), [System.Drawing.Imaging.ImageFormat]::Png)
        $penFloor.Dispose(); $penProp.Dispose(); $penPlat.Dispose(); $pg.Dispose(); $prev.Dispose()

        $thumb.Dispose(); $floorOut.Dispose()
        if ($floorTrim -ne $floorCrop) { $floorTrim.Dispose() }; $floorCrop.Dispose()
        $bgMidOut.Dispose(); $bgFarOut.Dispose()
        Write-Host "  Wrote runtime assets -> $outDir + slice_preview.png"
    }

    $bgFarRaw.Dispose(); $bgMidRaw.Dispose(); $deckRaw.Dispose()
}

# Also ensure cloud_pavilion_01 has an 88x48 thumb.png
$cpDir = Join-Path $outStagesRoot "cloud_pavilion_01"
$cpPrev = Join-Path $cpDir "stage_composite_preview.png"
$cpThumb = Join-Path $cpDir "thumb.png"
if (-not $VerifyOnly -and (Test-Path $cpPrev)) {
    $src = [System.Drawing.Bitmap]::FromFile($cpPrev)
    $out = [StageAssetProcessor]::ResizeExact($src, 88, 48, $false)
    $out.Save($cpThumb, [System.Drawing.Imaging.ImageFormat]::Png)
    $out.Dispose(); $src.Dispose()
    Write-Host "Wrote cloud_pavilion_01/thumb.png (88x48)"
}
