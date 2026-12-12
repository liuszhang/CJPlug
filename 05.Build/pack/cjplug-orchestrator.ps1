<#
.SYNOPSIS
    组件打包脚本：cjplug-orchestrator（AppHost 编排器 + WPF 服务管理壳）。

.DESCRIPTION
    《（已评审）CJPlug组件拆分与打包链路简化方案-20261212》D9 = A / D2 = B：
    本组件仍需**两个 csproj**（AppHost + 管理壳，天生多目录），故不在"一组件一 csproj"的简化范围内，
    只是从大脚本拆成独立薄脚本并改挂 packScript。

    载荷树（相对 -OutputDir）：

        CJCore.AspireHost.AppHost\<Cfg>\net10.0\          ← publish AppHost（含 aspire\dcp、aspire\dashboard）
        CJCore.AppHost.Manager\<Cfg>\net10.0-windows\     ← publish 服务管理壳

    **出厂配置显式化（D9 = A）**：打包期把随包那份 `appsettings.json` 的 `ServicesDirectory` 与
    `Resources[stationapi].workingDirectory` 写成显式相对路径，让安装布局从"隐式推导公式"变成"一行配置"。
    ⚠ 只改**随包那份**，不改 CJCore 源码里的出厂配置 —— 源码那份仍留空走推导，
      否则 Debug 开发态会被钉死在 Release 的服务目录上。

.NOTES
    契约 v1：打包器以 `pwsh -NoProfile -File cjplug-orchestrator.ps1 -ComponentId … -OutputDir … …` 拉起。
    退出码：0 = 成功；非 0 = 失败。不提交 git、不申请提权、不写 -OutputDir 之外的路径。
#>
[CmdletBinding()]
param(
    [string]$ComponentId = 'cjplug-orchestrator',
    [string]$OutputDir,
    [string]$Configuration = 'Release',
    # 只用于裁剪 runtimes/；**不**传给 publish（理由见 pack-common.ps1 的 Invoke-Publish）。
    [string]$Runtime = 'win-x64',
    [string]$Version,
    [string]$AssetDir,
    [switch]$SkipPublish
)

. (Join-Path $PSScriptRoot 'pack-common.ps1')

$staging = Resolve-OutputDir
$appHostOut = Join-Path $staging "CJCore.AspireHost.AppHost\$Configuration\net10.0"
$managerOut = Join-Path $staging "CJCore.AppHost.Manager\$Configuration\net10.0-windows"

Write-PackHeader $ComponentId $staging

if (-not $SkipPublish) {
    Write-Step '打包 cjplug-orchestrator：publish AppHost → 管理壳'
    Reset-OutputDir $staging | Out-Null
    # ⚠ Aspire AppHost 的 SDK 把 `IsPublishable` 默认设为 false（它是"运行器"，官方发布口径是
    #   `aspire publish`，不是 `dotnet publish`）⇒ 不加下面这个开关，publish 只跑我们补的
    #   aspire 拷贝目标、**不产 App 本体**（实测输出目录里只有 aspire\ 一个子目录）。
    #   本组件要的是"可整树拷贝的运行目录"，故显式打开；deps.json/runtimeconfig 由普通
    #   Exe 发布管线生成，与手动 `dotnet` 拉起无关（AppHost 自己的 exe 也一并产出）。
    Invoke-Publish 'publish apphost' $proj.AppHost $appHostOut -extraArgs @('-p:IsPublishable=true')
    Invoke-Publish 'publish manager' $proj.Manager $managerOut
}
else {
    Write-Host '  （-SkipPublish：跳过 publish，仅重组装/断言）' -ForegroundColor Yellow
}

# ── 出厂配置显式化（D9 = A / D2 = B）：只改随包那份 appsettings.json ──────────────────
# 布局（安装根下）：
#   <root>\CJCore.AspireHost.AppHost\<Cfg>\net10.0\          ← AppHost 目录（相对路径基准）
#   <root>\Services\<Cfg>\net10.0\                           ← 宿主（ServicesDirectory）
#   <root>\Services\<Cfg>\net10.0-station\                   ← 工位机（Resources[stationapi].workingDirectory）
# 相对 AppHost 目录都是上溯三级（net10.0 → <Cfg> → CJCore.AspireHost.AppHost → <root>）。
$factoryConfigPath = Join-Path $appHostOut 'appsettings.json'
if (Test-Path -LiteralPath $factoryConfigPath) {
    $servicesRel = "..\..\..\Services\$Configuration\net10.0"
    $stationRel = "..\..\..\Services\$Configuration\net10.0-station"

    $json = Get-Content -LiteralPath $factoryConfigPath -Raw -Encoding UTF8 | ConvertFrom-Json
    $json.ServicesDirectory = $servicesRel

    $station = $json.Resources | Where-Object { $_.Name -eq 'stationapi' } | Select-Object -First 1
    if ($null -eq $station) {
        throw "出厂配置缺少 Resources[stationapi]，无法写入 workingDirectory：$factoryConfigPath"
    }
    $station | Add-Member -NotePropertyName 'WorkingDirectory' -NotePropertyValue $stationRel -Force

    $text = $json | ConvertTo-Json -Depth 10
    [System.IO.File]::WriteAllText($factoryConfigPath, $text + "`n", [System.Text.UTF8Encoding]::new($false))
    Write-Host "  [config] ServicesDirectory = $servicesRel" -ForegroundColor DarkGray
    Write-Host "  [config] Resources[stationapi].WorkingDirectory = $stationRel" -ForegroundColor DarkGray

    # 回读自证：写完必须真的生效（ConvertTo-Json 静默丢字段是这类脚本最常见的假成功）。
    $verify = Get-Content -LiteralPath $factoryConfigPath -Raw -Encoding UTF8 | ConvertFrom-Json
    $verifyStation = $verify.Resources | Where-Object { $_.Name -eq 'stationapi' } | Select-Object -First 1
    if ($verify.ServicesDirectory -ne $servicesRel) {
        throw "出厂配置回读失败：ServicesDirectory=$($verify.ServicesDirectory)，期望 $servicesRel"
    }
    if ($null -eq $verifyStation -or $verifyStation.WorkingDirectory -ne $stationRel) {
        throw "出厂配置回读失败：Resources[stationapi].WorkingDirectory=$($verifyStation.WorkingDirectory)，期望 $stationRel"
    }
}
else {
    throw "随包出厂配置缺失：$factoryConfigPath（缺了 AppHost 能起来但没有服务）"
}

Remove-ExcludedDirs $staging
Remove-DebugSymbols $staging
Remove-ForeignRuntimeAssets $staging

Assert-Paths $staging @(
    "CJCore.AspireHost.AppHost\$Configuration\net10.0\CJCore.AspireHost.AppHost.dll",
    "CJCore.AspireHost.AppHost\$Configuration\net10.0\CJCore.AspireHost.AppHost.exe",
    "CJCore.AspireHost.AppHost\$Configuration\net10.0\aspire\dcp\dcp.exe",
    "CJCore.AspireHost.AppHost\$Configuration\net10.0\aspire\dashboard\Aspire.Dashboard.exe",
    "CJCore.AppHost.Manager\$Configuration\net10.0-windows\CJCore.AppHost.Manager.exe"
)
# 编排壳出厂配置：含 Resources[] 与端口契约，缺了 AppHost 起来但"没有服务"
Assert-Paths $staging @("CJCore.AspireHost.AppHost\$Configuration\net10.0\appsettings.json")
Assert-Clean $staging

Write-PackFooter $ComponentId $staging
exit 0
