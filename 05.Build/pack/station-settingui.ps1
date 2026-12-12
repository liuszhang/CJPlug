<#
.SYNOPSIS
    组件打包脚本：station-settingui（图站三件套 Agent + ApiServer + SettingUI）。

.DESCRIPTION
    《（已评审）CJPlug组件拆分与打包链路简化方案-20261212》D4 = A / §4.2：
    图站是**独立机器的独立部署**（install.dir = D:\Program Files\CJ\CJPlugStation），
    故与主服务器的 `cjplug-station` **保留两份独立载荷**，不复用、不 dependsOn。

    载荷树（相对 -OutputDir）：

        Agent\ 、ApiServer\ 、SettingUI\   ← 三个工程各自 publish 到平级目录

.NOTES
    契约 v1：打包器以 `pwsh -NoProfile -File station-settingui.ps1 -ComponentId … -OutputDir … …` 拉起。
    退出码：0 = 成功；非 0 = 失败。不提交 git、不申请提权、不写 -OutputDir 之外的路径。
#>
[CmdletBinding()]
param(
    [string]$ComponentId = 'station-settingui',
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

Write-PackHeader $ComponentId $staging

if (-not $SkipPublish) {
    Write-Step '打包 station-settingui：publish Agent → ApiServer → SettingUI'
    Reset-OutputDir $staging | Out-Null
    Invoke-Publish 'publish station agent' $proj.StationAgent (Join-Path $staging 'Agent')
    Invoke-Publish 'publish station api'   $proj.StationApi   (Join-Path $staging 'ApiServer')
    Invoke-Publish 'publish station ui'    $proj.StationUi    (Join-Path $staging 'SettingUI')
}
else {
    Write-Host '  （-SkipPublish：跳过 publish，仅重组装/断言）' -ForegroundColor Yellow
}

Remove-ExcludedDirs $staging
Remove-DebugSymbols $staging
Remove-ForeignRuntimeAssets $staging

Assert-Paths $staging @(
    'Agent\CJ.Plug.StationAgent.exe',
    'ApiServer\CJ.Plug.StationApiServer.exe',
    'SettingUI\StationSettingUI.exe'
)
# API 侧的专属配置由发布侧 target 生成（Agent/SettingUI 无同级同名配置冲突）
Assert-Paths $staging @('ApiServer\appsettings.CJ.Plug.StationApiServer.json')
Assert-Absent $staging @('ApiServer\CJ.Plug.AIChat.exe') '图站载荷不得混入库组件 exe（CJ.Plug.AIChat 已类库化）'
Assert-Clean $staging

Write-PackFooter $ComponentId $staging
exit 0
