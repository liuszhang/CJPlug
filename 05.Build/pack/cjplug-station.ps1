<#
.SYNOPSIS
    组件打包脚本：cjplug-station（本机工位机 CJ.Plug.StationApiServer，独立子目录）。

.DESCRIPTION
    《（已评审）CJPlug组件拆分与打包链路简化方案-20261212》D2 = B：
    工位机从 cjplug 载荷拆出，落**独立子目录**，不再与宿主同目录 ——
    由此消掉「两个工程 publish 到同一目录」的同名 dll 版本覆盖顺序与同名 appsettings.json 胜出顺序两个隐式契约。

    载荷树（相对 -OutputDir）：

        Services\<Cfg>\net10.0-station\   ← publish CJ.Plug.StationApiServer

    运行期契约：AppHost `Resources[stationapi].workingDirectory` 指向本目录（出厂配置由
    `cjplug-orchestrator.ps1` 写入；`ServiceRuntime.Resolve` 已支持该字段，AppHost 代码零改）。

.NOTES
    契约 v1：打包器以 `pwsh -NoProfile -File cjplug-station.ps1 -ComponentId … -OutputDir … …` 拉起。
    退出码：0 = 成功；非 0 = 失败。不提交 git、不申请提权、不写 -OutputDir 之外的路径。
#>
[CmdletBinding()]
param(
    [string]$ComponentId = 'cjplug-station',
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
$stationOut = Join-Path $staging "Services\$Configuration\net10.0-station"

Write-PackHeader $ComponentId $staging

if (-not $SkipPublish) {
    Write-Step '打包 cjplug-station：publish CJ.Plug.StationApiServer（独立子目录）'
    Reset-OutputDir $staging | Out-Null
    # 专属配置 appsettings.CJ.Plug.StationApiServer.json 由发布侧 target 生成
    # （Directory.Build.targets 的 CopyAppSettingsWithProjectNameOnPublish），端口 7660 契约不变。
    Invoke-Publish 'publish stationapi' $proj.StationApi $stationOut
}
else {
    Write-Host '  （-SkipPublish：跳过 publish，仅重组装/断言）' -ForegroundColor Yellow
}

Remove-ExcludedDirs $staging
Remove-DebugSymbols $staging
Remove-ForeignRuntimeAssets $staging

# ── 正向断言：只列本组件入口 ──
Assert-Paths $staging @(
    "Services\$Configuration\net10.0-station\CJ.Plug.StationApiServer.dll",
    "Services\$Configuration\net10.0-station\CJ.Plug.StationApiServer.exe",
    "Services\$Configuration\net10.0-station\appsettings.CJ.Plug.StationApiServer.json"
)

# ── 负向断言：不得混进宿主 / 执行器 / 已类库化的 UI 组件（防写错 OutputDir 或载荷回潮）──
Assert-Absent $staging @(
    "Services\$Configuration\net10.0-station\CJPlug.Server.dll",
    "Services\$Configuration\net10.0-station\CJ.Plug.ExecuteApp.exe",
    "Services\$Configuration\net10.0-station\CJ.Plug.AIChat.exe"
) '工位机载荷不得混入宿主 / 执行器 / 已类库化的 UI 组件'

# ⚠ 根 appsettings.json 是否会被 publish 带出，**至今未实测**（方案 §6 待验证 V1）。
#   拆到独立子目录后它即便存在也无害（不会再覆盖宿主配置），故这里只提示、不断言 ——
#   不把未验证的事实写成硬断言（同「假 200 不当判活依据」的纪律）。
$strayRootConfig = Join-Path $stationOut 'appsettings.json'
if (Test-Path -LiteralPath $strayRootConfig) {
    Write-Host "  [提示] 工位机目录里存在根 appsettings.json（$strayRootConfig）—— 独立子目录下无害；" -ForegroundColor Yellow
    Write-Host '         若将来改回与宿主同目录，它会覆盖宿主配置（历史上"主服务连错库且无任何报错"的根因）。' -ForegroundColor Yellow
}

Assert-Clean $staging

Write-PackFooter $ComponentId $staging
exit 0
