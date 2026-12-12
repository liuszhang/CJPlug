<#
.SYNOPSIS
    CJPlug 组件打包脚本的**公共模块**（dot-source 引入，不是可执行入口）。

.DESCRIPTION
    《（已评审）CJPlug组件拆分与打包链路简化方案-20261212》§4.2（D7 = A / D8 = A）：
    495 行的 `05.Build\assemble-release.ps1` 拆成「公共模块 + 每组件一个薄脚本」，
    公共 helper **只在这里存在一份**，薄脚本用 `. (Join-Path $PSScriptRoot 'pack-common.ps1')` 引入 ——
    **严禁把公共 helper 复制进每个薄脚本**（复制即重演"一个脚本四处差异"，后面修一处漏五处）。

    本文件**不声明 param()**：它由薄脚本 dot-source 进调用方作用域，
    因此下面用到的 $ComponentId / $OutputDir / $Configuration / $Runtime / $Version / $SkipPublish
    必须已由薄脚本的 param 块定义（契约 v1 的具名参数，见 §4.1）。

    契约 v1（打包器侧）：
      · 打包器用 `pwsh -NoProfile -File <componentId>.ps1` + **具名参数**拉起（不经 cmd 拼串）；
      · 载荷树必须**完整落在 -OutputDir 内**，层级由脚本自建（D6 = A：清单不加落点子目录字段）；
      · 脚本必须自钉 UTF-8（下方"控制台输出编码"段，2026-10-07 实测，勿删）；
      · 非 0 退出 / 超时即中止本次出包；脚本**不得** git commit、不得申请提权、不得写 OutputDir 之外的路径；
      · 门禁在打包器侧（verify-entry / 出包后归档回抽 / sha256），脚本不得自称通过。
#>

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

# ── 控制台输出编码：钉死 UTF-8（2026-10-07 实测，勿删） ────────────────────────────────
# 本脚本常被打包器以「重定向 stdout（进程无控制台）」的方式拉起；此时 PowerShell 会按系统 OEM
# 代码页（本机 936/GBK）写中文，而调用方按 UTF-8 解码 ⇒ 中文全变 U+FFFD。
# （只设环境变量 DOTNET_SYSTEM_CONSOLE_DEFAULT_ENCODING **无效**，见 PreBuild.cs:82-89。）
try { [Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false) } catch { }

# ── 路径 ─────────────────────────────────────────────────────────────────────────────
# 公共模块在 05.Build\pack\ 下，仓根 = 上溯两级。
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$stagingRoot = Join-Path $repoRoot '06.Staging'
$setupRoot = Join-Path (Split-Path $repoRoot -Parent) 'CJSetup'

$proj = @{
    Host         = Join-Path $repoRoot 'src\Server\CJPlug.Server\CJPlug.Server.csproj'
    StationApi   = Join-Path $repoRoot 'src\PlugStation\CJ.Plug.StationApiServer\CJ.Plug.StationApiServer.csproj'
    ExecuteApp   = Join-Path $repoRoot 'src\modules\PlugExecuteModule\CJ.Plug.ExecuteApp\CJ.Plug.ExecuteApp.csproj'
    Desktop      = Join-Path $repoRoot 'src\WebHost\CJ.Plug.Desktop\CJ.Plug.Desktop.csproj'
    StationAgent = Join-Path $repoRoot 'src\PlugStation\CJ.Plug.StationAgent\CJ.Plug.StationAgent.csproj'
    StationUi    = Join-Path $repoRoot 'src\PlugStation\StationSettingUI\StationSettingUI.csproj'
}
# 跨仓（CJCore）：编排壳与管理壳的源码已迁出 CJPlug（2026-10-29/30），路径按兄弟目录相对定位。
$proj.AppHost = Join-Path $repoRoot '..\CJCore\src\Apps\CJCore.AspireHost.AppHost\CJCore.AspireHost.AppHost.csproj'
$proj.Manager = Join-Path $repoRoot '..\CJCore\src\Apps\CJCore.AppHost.Manager\CJCore.AppHost.Manager.csproj'

# D5.1=A：权威真源 = CJPlug/PlugConfig/（17 文件进 git）。
$plugConfigSrc = Join-Path $repoRoot 'PlugConfig'

# ── 运行期残留 / 调试符号黑名单（沿用 2026-10-07 起的既有口径，勿松） ────────────────────
$excludeFilePatterns = @(
    '*.db', '*.db-shm', '*.db-wal', '*.log', 'elsa-signing.key*', 'window-state.json',
    'apphost.user.json',   # 编排壳的用户覆盖配置：含开发机绝对路径
    'services.user.json'   # 管理壳的服务清单覆盖：同上（2026-10-31 起纳入）
)
$excludeDirNames = @('StationLogs', 'Logs', 'App_Data', '.vs', 'obj', 'bin',
    'CJ.Plug.Desktop.exe.WebView2', 'CJCore.AppHost.Manager.exe.WebView2', 'DshRuntime')
$stripFilePatterns = @('*.pdb')

function Write-Step([string]$msg) {
    Write-Host ''
    Write-Host "=== $msg ===" -ForegroundColor Cyan
}

function Resolve-Version {
    # 优先级：-Version > CJSUITE_VERSION（打包器注入）> CJSetup\packages.json 的 suite.version
    if (-not [string]::IsNullOrWhiteSpace($Version)) { return $Version.Trim() }
    $fromEnv = [string]$env:CJSUITE_VERSION
    if (-not [string]::IsNullOrWhiteSpace($fromEnv)) { return $fromEnv.Trim() }
    $manifest = Join-Path $setupRoot 'packages.json'
    if (Test-Path -LiteralPath $manifest) {
        try {
            $json = Get-Content -LiteralPath $manifest -Raw -Encoding UTF8 | ConvertFrom-Json
            if ($json.suite -and -not [string]::IsNullOrWhiteSpace($json.suite.version)) { return ([string]$json.suite.version).Trim() }
        } catch { }
    }
    return ''
}

$Version = Resolve-Version

function Resolve-OutputDir {
    # 载荷根：打包器经 -OutputDir 显式下发（= 该组件解析后的资产路径，与 7z 取源同一口径）；
    # 未下发时回落 06.Staging\<ComponentId>（手工跑脚本时的默认值）。
    if (-not [string]::IsNullOrWhiteSpace($OutputDir)) { return [System.IO.Path]::GetFullPath($OutputDir) }
    if ([string]::IsNullOrWhiteSpace($ComponentId)) { throw '缺少 -ComponentId（或 -OutputDir），无法确定载荷根。' }
    return [System.IO.Path]::GetFullPath((Join-Path $stagingRoot $ComponentId))
}

function Reset-OutputDir([string]$path) {
    # 防误删（第 1 层）：只允许清理 ① 06.Staging 之下的目录，或 ② 打包器经 -OutputDir 显式下发的那个目录。
    # 两者都不命中 ⇒ 拒绝（绝不因为一个写错的参数去删别处的树）。
    $full = [System.IO.Path]::GetFullPath($path)
    $rootFull = [System.IO.Path]::GetFullPath($stagingRoot)
    $allowed = $full.StartsWith($rootFull, [System.StringComparison]::OrdinalIgnoreCase)
    if (-not $allowed -and -not [string]::IsNullOrWhiteSpace($OutputDir)) {
        $declared = [System.IO.Path]::GetFullPath($OutputDir)
        $allowed = [string]::Equals($full, $declared, [System.StringComparison]::OrdinalIgnoreCase)
    }
    if (-not $allowed) { throw "拒绝清理非发布根下的目录：$full（既不在 $rootFull 之下，也不是 -OutputDir 指定的目录）" }

    # 防误删（第 2 层，2026-12-12 冒烟后补）：② 这条豁免是**打包器资产路径表**给的，
    # 而那张表可以把 -OutputDir 指到任意目录 —— 配错一行就是递归删源码树。
    # 旧 assemble-release.ps1 的 Reset-Staging 只有第 1 层（硬边界 06.Staging），拆薄时放宽必须同时补这一层。
    $repoFull = [System.IO.Path]::GetFullPath($repoRoot)
    $srcFull = [System.IO.Path]::GetFullPath((Join-Path $repoRoot 'src'))
    $pathRoot = [System.IO.Path]::GetPathRoot($full)
    $forbidden = @(
        $pathRoot,                                   # 盘根 / UNC 根
        $repoFull,                                   # 仓库根
        [System.IO.Path]::GetFullPath((Split-Path $repoFull -Parent))  # 多仓父目录（ CJ.Plug.Github ）
    )
    foreach ($f in $forbidden) {
        if ([string]::Equals($full.TrimEnd('\'), $f.TrimEnd('\'), [System.StringComparison]::OrdinalIgnoreCase)) {
            throw "拒绝清理：$full 是根/仓库级目录，不是载荷根。"
        }
    }
    if ($full.StartsWith($srcFull + '\', [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "拒绝清理：$full 位于源码树（$srcFull）之下 —— 载荷根不可能是源码目录。"
    }
    if (Test-Path -LiteralPath $full) {
        # 源码树特征：载荷树里不会有 sln/csproj，也不会有 .git。
        # ⚠ 不用 `-Include`：它与 -LiteralPath 同用会被忽略（必须配通配路径或 -Recurse），
        #   那样这层守卫等于没写 —— 2026-12-12 自查发现，改为显式按扩展名过滤。
        $srcMarker = Get-ChildItem -LiteralPath $full -File -ErrorAction SilentlyContinue |
            Where-Object { $_.Extension -in @('.sln', '.csproj') } | Select-Object -First 1
        if ($srcMarker) {
            throw "拒绝清理：$full 内含 $($srcMarker.Name)，看起来是源码树而不是载荷树。"
        }
        if (Test-Path -LiteralPath (Join-Path $full '.git')) {
            throw "拒绝清理：$full 内含 .git，看起来是仓库工作区而不是载荷树。"
        }
        Remove-Item -LiteralPath $full -Recurse -Force
    }
    New-Item -ItemType Directory -Force -Path $full | Out-Null
}

function Assert-Proj([string]$path) {
    if (-not (Test-Path -LiteralPath $path)) { throw "未找到工程文件：$path" }
}

function Invoke-Publish([string]$desc, [string]$csproj, [string]$outDir, [string[]]$extraArgs = @()) {
    Assert-Proj $csproj
    New-Item -ItemType Directory -Force -Path $outDir | Out-Null
    # RID-less 的**框架依赖发布**（D3 = 全线框架依赖）：
    #   · 不带 -r：避免 RID 传染给整条工程图（net48 桥接工程 DotnetCoreBridgeToDotnetFramework 会 NETSDK1047）；
    #   · DisableBuildCompression=true：RID-less 发布时 SDK 的 ApplyCompressionNegotiation 会在
    #     CJ.Plug.ApiServer（Sdk.Web 类库）上抛 "Endpoints not found for compressed asset"（MSB4018）。
    #     关掉 build 侧压缩不影响载荷 —— publish 侧仍按 PublishCompressionFormats 产出 .gz/.br。
    $args = @('publish', $csproj, '-c', $Configuration, '--self-contained=false',
        '-p:DisableBuildCompression=true', '--nologo', '-o', $outDir)
    if (-not [string]::IsNullOrWhiteSpace($Version)) {
        $args += "-p:Version=$Version"
        # ⚠ 必须同时把 AssemblyVersion 钉回 1.0.0.0（2026-10-31 实测）：
        #   `CJPlug\Directory.Build.props` 只在 CJPlug 根生效，而 `CJPlug\src\Directory.Build.props`
        #   没 Import 父级（MSBuild 只取**最近**一份）⇒ src 下的工程从来拿不到根 props 里的
        #   `<AssemblyVersion>1.0.0.0</AssemblyVersion>`。一旦注入发布号，AssemblyVersion 就跟着变成
        #   0.7.0.0 —— 违反《CJSuite程序集版本与发布版本解耦方案-20261022》，且 PlugConfig\Plugs\* 里那些
        #   **预编译**演示插件是按 1.0.0.0 引用的。FileVersion/ProductVersion 仍是发布号，装配版本恒 1.0.0.0。
        $args += '-p:AssemblyVersion=1.0.0.0'
        # 同理 `<FileVersion>$(Version)</FileVersion>` 也只写在根 props 里、src 工程吃不到
        #   ⇒ 不显式注入就会退成 AssemblyVersion（1.0.0.0），运维按文件属性查现场会看到"全是 1.0.0.0"。
        $args += "-p:FileVersion=$Version"
    }
    if ($extraArgs.Count -gt 0) { $args += $extraArgs }
    Write-Host "[$desc] dotnet $($args -join ' ')" -ForegroundColor DarkGray
    & dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "$desc 失败（exit=$LASTEXITCODE）：dotnet $($args -join ' ')" }
}

function Remove-ForeignRuntimeAssets([string]$root) {
    # 裁剪 runtimes/：只保留本 RID、RID 图中的更宽目录（win / unix）与 any。
    # 依据：载荷只面向 win-x64 部署；不裁会把 win-arm64/win-x86/linux*/osx*/android*/ios* 全带上
    # （实测宿主载荷 runtimes 412.9MB，其中 win-arm64 104.3MB + win-x86 110.1MB 纯浪费）。
    $keep = @('win', $Runtime, 'unix', 'any')
    $removed = 0; $removedMb = 0.0
    Get-ChildItem -LiteralPath $root -Directory -Recurse -Force -ErrorAction SilentlyContinue |
        Where-Object { $_.Parent -and $_.Parent.Name -eq 'runtimes' } |
        Where-Object { $keep -notcontains $_.Name } |
        ForEach-Object {
            $mb = (Get-ChildItem -LiteralPath $_.FullName -Recurse -File -ErrorAction SilentlyContinue |
                    Measure-Object -Property Length -Sum).Sum
            $removedMb += ($mb / 1MB)
            Remove-Item -LiteralPath $_.FullName -Recurse -Force -ErrorAction SilentlyContinue
            $removed++
        }
    if ($removed -gt 0) {
        Write-Host ("  [strip] 已裁剪非 {0} 的 runtimes 目录 {1} 个（约 {2} MB）" -f $Runtime, $removed, [math]::Round($removedMb, 1))
    }
}

function Copy-Tree([string]$src, [string]$dst) {
    if (-not (Test-Path -LiteralPath $src)) { throw "源目录不存在：$src" }
    New-Item -ItemType Directory -Force -Path $dst | Out-Null
    # robocopy 退出码 0..7 均为成功（位标志），>=8 才是失败；黑名单走源头排除（省一次整拷）。
    $rcArgs = @($src, $dst, '/E', '/R:1', '/W:1', '/NFL', '/NDL', '/NJH', '/NJS', '/NP',
        '/XD') + $excludeDirNames + @('/XF') + $excludeFilePatterns
    & robocopy @rcArgs | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "robocopy 失败（exit=$LASTEXITCODE）：$src → $dst" }
    $global:LASTEXITCODE = 0
}

function Remove-ExcludedDirs([string]$root) {
    foreach ($name in $excludeDirNames) {
        Get-ChildItem -LiteralPath $root -Directory -Recurse -Force -ErrorAction SilentlyContinue |
            Where-Object { $_.Name -eq $name } |
            ForEach-Object { Remove-Item -LiteralPath $_.FullName -Recurse -Force -ErrorAction SilentlyContinue }
    }
}

function Remove-DebugSymbols([string]$root) {
    $removed = 0
    foreach ($pat in $stripFilePatterns) {
        Get-ChildItem -LiteralPath $root -File -Recurse -Force -Filter $pat -ErrorAction SilentlyContinue |
            ForEach-Object {
                Remove-Item -LiteralPath $_.FullName -Force -ErrorAction SilentlyContinue
                $removed++
            }
    }
    if ($removed -gt 0) { Write-Host "  [strip] 已剔除调试符号 $removed 个（$($stripFilePatterns -join ', ')）" }
}

function Assert-Paths([string]$root, [string[]]$relativePaths) {
    $missing = @()
    foreach ($rel in $relativePaths) {
        $full = Join-Path $root $rel
        if (-not (Test-Path -LiteralPath $full)) { $missing += $rel }
    }
    if ($missing.Count -gt 0) {
        throw "组装后断言失败（关键入口缺失）：`n  - $(($missing -join "`n  - "))`n（载荷根: $root）"
    }
}

function Assert-Absent([string]$root, [string[]]$relativePaths, [string]$reason) {
    $found = @()
    foreach ($rel in $relativePaths) {
        $full = Join-Path $root $rel
        if (Test-Path -LiteralPath $full) { $found += $rel }
    }
    if ($found.Count -gt 0) {
        throw "组装后断言失败（$reason，不应出现 $($found.Count) 项）：`n  - $(($found -join "`n  - "))`n（载荷根: $root）"
    }
}

function Assert-Clean([string]$root) {
    $bad = @()
    foreach ($pat in ($excludeFilePatterns + $stripFilePatterns)) {
        $bad += Get-ChildItem -LiteralPath $root -File -Recurse -Force -Filter $pat -ErrorAction SilentlyContinue
    }
    foreach ($name in $excludeDirNames) {
        $bad += Get-ChildItem -LiteralPath $root -Directory -Recurse -Force -ErrorAction SilentlyContinue |
            Where-Object { $_.Name -eq $name }
    }
    if ($bad.Count -gt 0) {
        $list = ($bad | Select-Object -First 20 | ForEach-Object { $_.FullName }) -join "`n  - "
        throw "组装后断言失败（载荷不洁净，出现黑名单命中 $($bad.Count) 项）：`n  - $list"
    }
}

function Get-Sha256([string]$path) {
    if (-not (Test-Path -LiteralPath $path)) { return '' }
    return (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
}

function Get-TreeSizeMB([string]$path) {
    if (-not (Test-Path -LiteralPath $path)) { return 0 }
    $sum = (Get-ChildItem -LiteralPath $path -File -Recurse -Force -ErrorAction SilentlyContinue |
            Measure-Object -Property Length -Sum).Sum
    return [math]::Round($sum / 1MB, 1)
}

function Write-PackHeader([string]$componentId, [string]$outputDir) {
    Write-Host "CJPlug 组件打包：$componentId" -ForegroundColor Green
    Write-Host "  CJPlug 根 : $repoRoot"
    Write-Host "  载荷根    : $outputDir"
    Write-Host "  配置      : $Configuration"
    Write-Host "  RID（裁剪）: $Runtime"
    Write-Host "  版本      : $(if ($Version) { $Version } else { '（未指定，publish 不带 -p:Version）' })"
}

function Write-PackFooter([string]$componentId, [string]$outputDir) {
    Write-Host ''
    Write-Host ("  {0}\ : {1} MB" -f $componentId, (Get-TreeSizeMB $outputDir)) -ForegroundColor Green
    Write-Host "组件打包完成：$outputDir" -ForegroundColor Green
}
