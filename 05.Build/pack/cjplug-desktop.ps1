<#
.SYNOPSIS
    组件打包脚本：cjplug-desktop（桌面端 CJ.Plug.Desktop）。

.DESCRIPTION
    《（已评审）CJPlug组件拆分与打包链路简化方案-20261212》§4.2（D7 = A / D8 = A / D10 = B / D11 = A）：
    本组件本来就是单工程，只是从大脚本拆成独立薄脚本并改挂 packScript。

    载荷树（相对 -OutputDir）—— D11 = A：一组件一目录、目录名 = 程序集名：

        CJ.Plug.Desktop\   ← publish CJ.Plug.Desktop

    ⚠ 压平后桌面端不能再"上溯三级"找 AppHost —— AppHostLauncher.FindAppHostDll 已改为
      「CJPLUG_APPHOST_DLL 环境变量 → 逐级向上探测安装根（平铺/历史两种形状）→ 开发仓回退」。

.NOTES
    契约 v1：打包器以 `pwsh -NoProfile -File cjplug-desktop.ps1 -ComponentId … -OutputDir … …` 拉起。
    退出码：0 = 成功；非 0 = 失败。不提交 git、不申请提权、不写 -OutputDir 之外的路径。
#>
[CmdletBinding()]
param(
    [string]$ComponentId = 'cjplug-desktop',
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
$desktopOut = Join-Path $staging 'CJ.Plug.Desktop'

Write-PackHeader $ComponentId $staging

if (-not $SkipPublish) {
    Write-Step '打包 cjplug-desktop：publish CJ.Plug.Desktop'
    Reset-OutputDir $staging | Out-Null
    Invoke-Publish 'publish desktop' $proj.Desktop $desktopOut
}
else {
    Write-Host '  （-SkipPublish：跳过 publish，仅重组装/断言）' -ForegroundColor Yellow
}

Remove-ExcludedDirs $staging
Remove-DebugSymbols $staging
Remove-ForeignRuntimeAssets $staging

Assert-Paths $staging @("CJ.Plug.Desktop\CJ.Plug.Desktop.exe")
Assert-Clean $staging

Write-PackFooter $ComponentId $staging
exit 0
