<#
.SYNOPSIS
    组件打包脚本：cjplug-execute（独立执行器 CJ.Plug.ExecuteApp，桌面执行窗口）。

.DESCRIPTION
    《（已评审）CJPlug组件拆分与打包链路简化方案-20261212》D3 = A：
    执行器是 130 行的 WPF + WebView2 壳（net10.0-windows），零业务耦合 ⇒ 独立成组件。

    载荷树（相对 -OutputDir）—— D11 = A：一组件一目录、目录名 = 程序集名：

        CJ.Plug.ExecuteApp\   ← publish CJ.Plug.ExecuteApp

    运行期契约：宿主按候选⓪ `hostDir\..\CJ.Plug.ExecuteApp\CJ.Plug.ExecuteApp.exe` 定位
    （PlugExecuteApi.cs，2026-12-12 D11 = A 新增，排在历史候选之前）；
    `StandaloneExecute:AppPath` 照旧兼容（配置根下的平铺 / 直指执行器目录两种写法都认）。

.NOTES
    契约 v1：打包器以 `pwsh -NoProfile -File cjplug-execute.ps1 -ComponentId … -OutputDir … …` 拉起。
    退出码：0 = 成功；非 0 = 失败。不提交 git、不申请提权、不写 -OutputDir 之外的路径。
#>
[CmdletBinding()]
param(
    [string]$ComponentId = 'cjplug-execute',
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
$executeOut = Join-Path $staging 'CJ.Plug.ExecuteApp'

Write-PackHeader $ComponentId $staging

if (-not $SkipPublish) {
    Write-Step '打包 cjplug-execute：publish CJ.Plug.ExecuteApp'
    Reset-OutputDir $staging | Out-Null
    Invoke-Publish 'publish executeapp' $proj.ExecuteApp $executeOut
}
else {
    Write-Host '  （-SkipPublish：跳过 publish，仅重组装/断言）' -ForegroundColor Yellow
}

Remove-ExcludedDirs $staging
Remove-DebugSymbols $staging
Remove-ForeignRuntimeAssets $staging

# ── 正向断言：只列本组件入口 ──
Assert-Paths $staging @(
    "CJ.Plug.ExecuteApp\CJ.Plug.ExecuteApp.exe"
)

# ── 负向断言：不得混进宿主 / 工位机（防写错 OutputDir 或载荷回潮）──
Assert-Absent $staging @(
    "CJ.Plug.ExecuteApp\CJPlug.Server.dll",
    "CJ.Plug.ExecuteApp\CJ.Plug.StationApiServer.dll"
) '执行器载荷不得混入宿主 / 工位机'

Assert-Clean $staging

Write-PackFooter $ComponentId $staging
exit 0
