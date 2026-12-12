<#
.SYNOPSIS
    组件打包脚本：cjplug（唯一宿主 CJPlug.Server + PlugConfig 权威真源）。

.DESCRIPTION
    《（已评审）CJPlug组件拆分与打包链路简化方案-20261212》§4.2（D2=B / D3=A / D7=A / D8=A）。
    载荷树（相对 -OutputDir）：

        Services\<Cfg>\net10.0\            ← publish CJPlug.Server（关 SDK 预压缩）
        Services\<Cfg>\net10.0\PlugConfig\ ← CJPlug\PlugConfig 权威真源（D5.1=A / D5.2=A）

    工位机与执行器**不在本组件载荷内**（已拆为 cjplug-station / cjplug-execute）；
    下面有负向断言防止它们回潮到宿主目录。

.NOTES
    契约 v1：打包器以 `pwsh -NoProfile -File cjplug.ps1 -ComponentId … -OutputDir … -Configuration … -Runtime … -Version …` 拉起。
    退出码：0 = 成功；非 0 = 失败（打包器按非 0 中止出包）。不提交 git、不申请提权、不写 -OutputDir 之外的路径。
#>
[CmdletBinding()]
param(
    [string]$ComponentId = 'cjplug',
    [string]$OutputDir,
    [string]$Configuration = 'Release',
    # 目标 RID：只用于**裁剪 runtimes/**（保留本 RID 与 RID 图中更宽的 win/unix 回退目录）。
    # ⚠ 不把 -r 传给 publish：传了会把 RID 传染给整条工程图，net48 的桥接工程
    #   （DotnetCoreBridgeToDotnetFramework，被 CSharpPlug 引用）会因 RID 与自身 win-x86 默认值不符
    #   直接 NETSDK1047 失败。故发布走 RID-less，落地后再裁掉其它平台的运行期原生库。
    [string]$Runtime = 'win-x64',
    [string]$Version,
    [string]$AssetDir,
    # 只重组装、不 publish（排障用；要求载荷根下已有上次产物）
    [switch]$SkipPublish
)

. (Join-Path $PSScriptRoot 'pack-common.ps1')

$staging = Resolve-OutputDir
$services = Join-Path $staging "Services\$Configuration\net10.0"

Write-PackHeader $ComponentId $staging

if (-not $SkipPublish) {
    Write-Step '打包 cjplug（唯一宿主）：publish CJPlug.Server'
    Reset-OutputDir $staging | Out-Null
    # ⚠ 宿主必须关掉 SDK 的预压缩（`EnableDefaultCompressionFormats=false`），理由是一次实测到的启动硬故障：
    #   宿主把 Blazor 运行时资产（`wwwroot/_framework/blazor*.js`，见该目录 README）当普通静态资产参与
    #   publish 压缩协商，与框架自带的那份 `.br/.gz` 路由撞车 ⇒ 启动即
    #   `InvalidOperationException: The static asset '_framework/blazor.server.js.br' is already mapped to
    #   _framework/blazor.server.<hash>.js.br`（IHost 直接起不来，不是"有外观无事件"而是"根本起不来"）。
    #   关掉预压缩后：`_framework/blazor.web.js` 实测 200 / 200645B / text/javascript，首页 200。
    #   代价：载荷内不再有 `.gz/.br` 预压缩副本（改由响应压缩/Kestrel 实时压缩），体积与传输特性略变。
    Invoke-Publish 'publish host' $proj.Host $services -extraArgs @('-p:EnableDefaultCompressionFormats=false')

    Write-Step '打包 cjplug：拷贝 PlugConfig（D5.2=A 落到 BaseDirectory/PlugConfig）'
    # publish 会带过来 PlugsBundle 的开发期最小集（UserPlugs.xml 154B）。
    # Copy-Tree 用 robocopy /E（不删目标多余文件），故先清掉再拷，确保交付态单一真源、无开发期残留。
    $svcPlugConfig = Join-Path $services 'PlugConfig'
    if (Test-Path -LiteralPath $svcPlugConfig) { Remove-Item -LiteralPath $svcPlugConfig -Recurse -Force }
    Copy-Tree $plugConfigSrc $svcPlugConfig
}
else {
    Write-Host '  （-SkipPublish：跳过 publish，仅重组装/断言）' -ForegroundColor Yellow
}

Remove-ExcludedDirs $staging
Remove-DebugSymbols $staging
Remove-ForeignRuntimeAssets $staging

# ── 正向断言：只列**本组件**的入口（拆包后工位机/执行器已不在同目录，混列会直接打包失败）──
Assert-Paths $staging @(
    "Services\$Configuration\net10.0\CJPlug.Server.dll",
    "Services\$Configuration\net10.0\CJPlug.Server.exe",
    "Services\$Configuration\net10.0\appsettings.json",
    # Blazor 运行时资产：由 BlazorFrameworkAssetsEndpoints 从物理 wwwroot/_framework 吐出。
    # SDK 不产出它们（清单里 _framework 条目数为 0），必须靠源码随包（见该目录 README）；
    # 缺了下场就是"整站有外观、无事件"，所以钉成硬断言。
    "Services\$Configuration\net10.0\wwwroot\_framework\blazor.web.js",
    "Services\$Configuration\net10.0\wwwroot\_framework\blazor.server.js",
    "Services\$Configuration\net10.0\PlugConfig\UserPlugs.xml"
)

# ── 负向断言 ①：回退形态 / UI 组件 exe 不得回潮（P9 之后它们只是类库）──
Assert-Absent $staging @(
    "Services\$Configuration\net10.0\CJ.Plug.ApiServer.exe",
    "Services\$Configuration\net10.0\CJ.Plug.DispatchServer.exe",
    "Services\$Configuration\net10.0\CJ.Plug.McpServer.exe",
    "Services\$Configuration\net10.0\CJ.Plug.HostWebServer.exe",
    "Services\$Configuration\net10.0\CJ.Plug.AIChat.exe"
) '回退形态 / UI 组件 exe 应已全部下线'

# ── 负向断言 ②：配置归一 —— 类库化项目不应再有专属配置 ──
Assert-Absent $staging @(
    "Services\$Configuration\net10.0\appsettings.CJ.Plug.ApiServer.json",
    "Services\$Configuration\net10.0\appsettings.CJ.Plug.DispatchServer.json",
    "Services\$Configuration\net10.0\appsettings.CJ.Plug.McpServer.json",
    "Services\$Configuration\net10.0\appsettings.CJ.Plug.HostWebServer.json",
    "Services\$Configuration\net10.0\appsettings.CJPlug.Server.json"
) '配置归一后不应再出现类库项目的专属配置'

# ── 负向断言 ③（D2=B / D3=A）：工位机与执行器已拆成独立组件，不得回潮到宿主载荷 ──
Assert-Absent $staging @(
    "Services\$Configuration\net10.0\CJ.Plug.StationApiServer.dll",
    "Services\$Configuration\net10.0\CJ.Plug.StationApiServer.exe",
    "Services\$Configuration\net10.0\appsettings.CJ.Plug.StationApiServer.json",
    "Services\$Configuration\net10.0-windows\CJ.Plug.ExecuteApp.exe"
) '工位机 / 执行器已拆为独立组件（cjplug-station / cjplug-execute），不应出现在宿主载荷里'

# D5.2=A 硬断言：交付态 PlugConfig 必须覆盖 publish 带过来的开发期最小集。
# publish 产物 UserPlugs.xml 是 154B 且时间戳更新，robocopy 可能因时间戳判定跳过覆盖，
# 故必须按内容自证，不能信日志（同「DropTable 预演日志 ≠ 已落库」判据坑）。
$srcPlugCfg = Join-Path $plugConfigSrc 'UserPlugs.xml'
$dstPlugCfg = Join-Path $services 'PlugConfig\UserPlugs.xml'
$srcPlugSha = Get-Sha256 $srcPlugCfg
$dstPlugSha = Get-Sha256 $dstPlugCfg
if (-not $srcPlugSha -or -not $dstPlugSha -or $srcPlugSha -ne $dstPlugSha) {
    throw "组装后断言失败（PlugConfig\UserPlugs.xml 不是权威真源那份：src=$srcPlugSha / payload=$dstPlugSha）—— 检查 Copy-Tree 是否被时间戳跳过。"
}
$dstPlugs = Join-Path $services 'PlugConfig\Plugs'
$plugsCount = @(Get-ChildItem -LiteralPath $dstPlugs -File -Recurse -ErrorAction SilentlyContinue).Count
if ($plugsCount -ne 16) {
    throw "组装后断言失败（PlugConfig\Plugs 文件数=$plugsCount，期望 16）—— 权威真源未完整落地或残留开发期文件。"
}

Assert-Clean $staging

# 关键断言：落地的根配置必须是宿主源码那份。
# （拆包前它防的是"后发的工位机配置盖掉主配置"；拆包后已无同目录竞争，
#   语义降级为"防 publish 侧 target 回归"，仍保留 —— 历史上主服务连错库且无任何报错就是这类静默故障。）
$srcCfg = Join-Path $repoRoot 'src\Server\CJPlug.Server\appsettings.json'
$dstCfg = Join-Path $services 'appsettings.json'
$srcSha = Get-Sha256 $srcCfg
$dstSha = Get-Sha256 $dstCfg
if ($srcSha -and $dstSha -and $srcSha -ne $dstSha) {
    throw "组装后断言失败（appsettings.json 不是宿主那份：src=$srcSha / payload=$dstSha）—— 检查发布侧 target。"
}

Write-PackFooter $ComponentId $staging
exit 0
