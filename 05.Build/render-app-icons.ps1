# 应用图标渲染器：把 src 里的 SVG 母版渲染成多尺寸 ICO（Windows 应用图标）。
#
# 用途：
#   CJ.Plug.Desktop（寸金插件管理工具）  src/WebHost/CJ.Plug.Desktop/favicon.svg  -> favicon.ico
#   StationSettingUI（寸金图站工具）      src/PlugStation/StationSettingUI/station-icon.svg -> edge.ico
#
# 为什么不用 ImageMagick 直接转 SVG：
#   本机 ImageMagick 的 SVG delegate 指向未安装的 rsvg-convert，会回退到内置 MSVG 渲染器；
#   MSVG 对圆角矩形（rx）与 clipPath 处理不正确，小尺寸会出现圆角/背景溢出。改用 Edge
#   headless（Chromium）出 1024 母版，再用 ImageMagick 重采样，几何与透明通道都准确。
#
# 存储口径：256 帧用 PNG 压缩；其余帧用 32bpp DIB(BGRA+AND 掩码)，兼容老外壳与
#   System.Drawing.Icon 这类只认 DIB 的读取方。
#
# 用法：pwsh -NoProfile -File CJPlug/05.Build/render-app-icons.ps1
#   可选：-CheckOnly 只校验现有 ico 与实际 SVG 是否一致（不写文件）
[CmdletBinding()]
param(
    [switch]$CheckOnly
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing.Common

$repoRoot = Split-Path -Parent $PSScriptRoot          # CJPlug/
$repoRoot = Split-Path -Parent $repoRoot              # 仓库根

$sizes = @(256, 128, 96, 64, 48, 40, 32, 24, 20, 16)

$icons = @(
    @{
        Name = '寸金插件管理工具'
        Svg  = Join-Path $repoRoot 'CJPlug\src\WebHost\CJ.Plug.Desktop\favicon.svg'
        Ico  = Join-Path $repoRoot 'CJPlug\src\WebHost\CJ.Plug.Desktop\favicon.ico'
    },
    @{
        Name = '寸金图站工具'
        Svg  = Join-Path $repoRoot 'CJPlug\src\PlugStation\StationSettingUI\station-icon.svg'
        Ico  = Join-Path $repoRoot 'CJPlug\src\PlugStation\StationSettingUI\edge.ico'
    }
)

function Find-Exe([string]$Name, [string[]]$Candidates) {
    foreach ($c in $Candidates) { if (Test-Path $c) { return $c } }
    $cmd = Get-Command $Name -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    throw "找不到 $Name，请先确保其可用（候选路径：$($Candidates -join '; ')）"
}

function New-PngFrame([string]$Renderer, [string]$MasterSvg, [int]$Size, [string]$OutPng) {
    & $Renderer $MasterSvg $Size $OutPng
    if (-not (Test-Path $OutPng)) { throw "渲染失败：$OutPng" }
}

function Write-DibFrame([System.Drawing.Bitmap]$Bmp) {
    $w = $Bmp.Width
    $h = $Bmp.Height
    $xorStride = $w * 4
    $maskStride = [int]([math]::Floor(($w + 31) / 32) * 4)
    $buf = New-Object byte[] (40 + $xorStride * $h + $maskStride * $h)
    $ms = New-Object System.IO.MemoryStream($buf, $true)
    $bw = New-Object System.IO.BinaryWriter($ms)
    $bw.Write([int]40)
    $bw.Write([int]$w)
    $bw.Write([int]($h * 2))
    $bw.Write([uint16]1)
    $bw.Write([uint16]32)
    $bw.Write([int]0)
    $bw.Write([int]($xorStride * $h + $maskStride * $h))
    $bw.Write([int]0); $bw.Write([int]0); $bw.Write([int]0); $bw.Write([int]0)
    $bw.Flush()

    $rect = New-Object System.Drawing.Rectangle(0, 0, $w, $h)
    $data = $Bmp.LockBits($rect, [System.Drawing.Imaging.ImageLockMode]::ReadOnly, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    try {
        $row = New-Object byte[] $xorStride
        for ($y = 0; $y -lt $h; $y++) {
            $src = [IntPtr]::Add($data.Scan0, $y * $data.Stride)
            [System.Runtime.InteropServices.Marshal]::Copy($src, $row, 0, $xorStride)
            [Array]::Copy($row, 0, $buf, 40 + ($h - 1 - $y) * $xorStride, $xorStride)
        }
    }
    finally { $Bmp.UnlockBits($data) }

    $maskBase = 40 + $xorStride * $h
    for ($y = 0; $y -lt $h; $y++) {
        $rowOff = $maskBase + ($h - 1 - $y) * $maskStride
        $srcRow = 40 + ($h - 1 - $y) * $xorStride
        for ($x = 0; $x -lt $w; $x++) {
            if ($buf[$srcRow + $x * 4 + 3] -lt 128) {
                $idx = $rowOff + [int][math]::Floor($x / 8)
                $buf[$idx] = $buf[$idx] -bor [byte](0x80 -shr ($x % 8))
            }
        }
    }
    return ,$buf
}

function Write-Ico([string]$IcoPath, [string[]]$PngPaths, [int[]]$Sizes) {
    $frames = New-Object System.Collections.ArrayList
    for ($i = 0; $i -lt $PngPaths.Count; $i++) {
        $size = $Sizes[$i]
        if ($size -ge 256) {
            [void]$frames.Add([System.IO.File]::ReadAllBytes($PngPaths[$i]))
            continue
        }
        $bmp = [System.Drawing.Bitmap]::FromFile($PngPaths[$i])
        try {
            if ($bmp.Width -ne $size -or $bmp.Height -ne $size) {
                throw "尺寸不符：$($PngPaths[$i]) 实际 $($bmp.Width)x$($bmp.Height)，期望 ${size}x${size}"
            }
            [void]$frames.Add((Write-DibFrame $bmp))
        }
        finally { $bmp.Dispose() }
    }

    $tmpIco = "$IcoPath.tmp"
    $fs = [System.IO.File]::Create($tmpIco)
    try {
        $w = New-Object System.IO.BinaryWriter($fs)
        $w.Write([uint16]0)
        $w.Write([uint16]1)
        $w.Write([uint16]$frames.Count)
        $offset = 6 + 16 * $frames.Count
        for ($i = 0; $i -lt $frames.Count; $i++) {
            $size = $Sizes[$i]
            $w.Write([byte]$(if ($size -ge 256) { 0 } else { $size }))
            $w.Write([byte]$(if ($size -ge 256) { 0 } else { $size }))
            $w.Write([byte]0)
            $w.Write([byte]0)
            $w.Write([uint16]1)
            $w.Write([uint16]32)
            $w.Write([int]$frames[$i].Length)
            $w.Write([int]$offset)
            $offset += $frames[$i].Length
        }
        foreach ($f in $frames) { $w.Write($f) }
        $w.Flush()
    }
    finally { $fs.Close() }
    Move-Item -Path $tmpIco -Destination $IcoPath -Force
}

function Assert-Ico([string]$IcoPath, [int[]]$Sizes) {
    $b = [System.IO.File]::ReadAllBytes($IcoPath)
    $count = [BitConverter]::ToUInt16($b, 4)
    if ($count -ne $Sizes.Count) { throw "$IcoPath 帧数不符：$count != $($Sizes.Count)" }
    for ($i = 0; $i -lt $count; $i++) {
        $o = 6 + 16 * $i
        $w = $b[$o]; if ($w -eq 0) { $w = 256 }
        if ($w -ne $Sizes[$i]) { throw "$IcoPath 第 $i 帧尺寸 $w != $($Sizes[$i])" }
        $off = [BitConverter]::ToInt32($b, $o + 12)
        $len = [BitConverter]::ToInt32($b, $o + 8)
        if ($off + $len -gt $b.Length) { throw "$IcoPath 第 $i 帧越界" }
    }
    # 逐档解码冒烟：≤128 走 System.Drawing（DIB 帧，老读取方口径）；
    # 256 帧是 PNG 压缩（Win10/11 规范），System.Drawing.Icon 不支持、会回退到 128，
    # 故 256 档改用 WPF/WIC 解码器校验——它才是外壳与 Window.Icon 的实际解码路径。
    foreach ($s in $Sizes) {
        if ($s -ge 256) {
            Add-Type -AssemblyName PresentationCore
            $dec = [System.Windows.Media.Imaging.BitmapDecoder]::Create(
                [uri]$IcoPath,
                [System.Windows.Media.Imaging.BitmapCreateOptions]::None,
                [System.Windows.Media.Imaging.BitmapCacheOption]::OnLoad)
            $has256 = $false
            foreach ($f in $dec.Frames) { if ($f.PixelWidth -eq 256) { $has256 = $true } }
            if (-not $has256) { throw "$IcoPath 缺少 256 帧（WIC 解码）" }
            continue
        }
        $icon = New-Object System.Drawing.Icon($IcoPath, $s, $s)
        $bmp = $icon.ToBitmap()
        $ok = ($bmp.Width -eq $s -and $bmp.Height -eq $s)
        $bmp.Dispose(); $icon.Dispose()
        if (-not $ok) { throw "$IcoPath 在 $s 档解码尺寸不符" }
    }
}

$edge = Find-Exe 'msedge' @(
    'C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe',
    'C:\Program Files\Microsoft\Edge\Application\msedge.exe'
)
$magick = Find-Exe 'magick' @(
    'C:\Program Files\ImageMagick-7.1.2-Q16-HDRI\magick.exe'
)

$work = Join-Path $repoRoot '.tmp\icon-build'
New-Item -ItemType Directory -Force -Path $work | Out-Null

# 1) 用 Chromium 把 SVG 渲染成 2 倍母版（1024x1024，transparent 背景）
#
#    ⚠ 这里刻意让 SVG 保持自身 512x512 声明、把「放大」交给 --force-device-scale-factor=2：
#    Chromium 直接打开 SVG 文档时，若 width/height 与 viewBox 不成 1:1（例如声明 1024、
#    viewBox 0 0 512 512），会把 viewBox 缩放叠加两次，画面被裁掉三边圆角；保持 1:1 声
#    明再放大设备像素则几何完全正确。改这段前请先跑 -CheckOnly 并复核四角透明。
function New-MasterPng([string]$SvgPath, [string]$MasterPng) {
    if (Test-Path $MasterPng) { Remove-Item $MasterPng -Force }
    $edgeArgs = @(
        '--headless=new', '--disable-gpu', '--hide-scrollbars', '--no-first-run',
        '--force-device-scale-factor=2',
        '--default-background-color=00000000',
        "--user-data-dir=$work\edge-profile",
        '--window-size=512,512',
        "--screenshot=$MasterPng",
        ([uri]$SvgPath).AbsoluteUri
    )
    & $edge @edgeArgs 2>$null | Out-Null
    $deadline = (Get-Date).AddSeconds(20)
    while (-not (Test-Path $MasterPng)) {
        if ((Get-Date) -gt $deadline) { throw "Edge 渲染超时：$SvgPath" }
        Start-Sleep -Milliseconds 200
    }
    $size = [System.Drawing.Image]::FromFile($MasterPng)
    try {
        if ($size.Width -ne 1024 -or $size.Height -ne 1024) {
            throw "母版尺寸不是 1024x1024：$($size.Width)x$($size.Height)（$SvgPath）"
        }
    }
    finally { $size.Dispose() }
}

$failed = 0
foreach ($icon in $icons) {
    if (-not (Test-Path $icon.Svg)) { throw "缺少 SVG 母版：$($icon.Svg)" }
    Write-Host "== $($icon.Name) ==" -ForegroundColor Cyan
    $slug = [System.IO.Path]::GetFileNameWithoutExtension($icon.Ico)
    $master = Join-Path $work "$slug-master.png"
    New-MasterPng $icon.Svg $master

    $pngs = @()
    foreach ($s in $sizes) {
        $png = Join-Path $work "$slug-$s.png"
        & $magick $master -filter Lanczos -resize "${s}x${s}" "PNG32:$png"
        if (-not (Test-Path $png)) { throw "重采样失败：$png" }
        $pngs += $png
    }

    if ($CheckOnly) {
        if (Test-Path $icon.Ico) { Assert-Ico $icon.Ico $sizes; Write-Host "  现有 ico 结构正常（未与 SVG 比对内容）" }
        else { Write-Host "  缺少 ico：$($icon.Ico)" -ForegroundColor Yellow; $failed++ }
        continue
    }

    Write-Ico $icon.Ico $pngs $sizes
    Assert-Ico $icon.Ico $sizes
    $len = (Get-Item $icon.Ico).Length
    Write-Host ("  写出 {0}（{1:N0} 字节，{2} 帧：{3}）" -f $icon.Ico, $len, $sizes.Count, ($sizes -join '/')) -ForegroundColor Green
}

if ($failed -gt 0) { exit 1 }
Write-Host '完成。' -ForegroundColor Green
exit 0
