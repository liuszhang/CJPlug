using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using CJ.Plug.AppPublishApi.Contracts;
using CJ.Plug.Models.AppPublish;
using CJ.Plug.Models.DbContexts;
using CJ.Plug.Models.Plug;
using CJ.Plug.Models.Shared;
using CJ.Plug.PlugBaseCore.Contracts;
using CJ.Plug.PlugBaseCore.Services;
using CJCore.Modules.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Process = CJ.Plug.Models.PlugProcess.Process;
// 「Plug」在本命名空间下会被解析成命名空间 CJ.Plug，故实体用别名。
using PlugEntity = CJ.Plug.Models.Plug.Plug;
using StationEntity = CJ.Plug.Models.Station.Station;
using ToolEntity = CJ.Plug.Models.Station.Tool;

namespace CJ.Plug.AppPublishApi.Services
{
    /// <summary>
    /// 独立应用发布服务 —— M1：轻量包（lite）。
    /// <para>《（进行中）CJPlug流程发布独立应用方案-20261231》：D1=A 纯瘦客户端、D3=A1 登录走服务端、
    /// D8=H1 列表按钮出 zip、D9=I1 轻量包跟随服务端（清单只记 serviceUrl + processDefinitionId）。</para>
    /// <para>轻量包组成 = <c>CJ.Plug.ExecuteApp</c> 壳载荷 + <c>app.manifest.json</c>，**不含** CJPlug.Server / 插件 / 库。</para>
    /// <para>⚠ 完整包（full，B2 闭包裁剪 + 应用模式装配 + 种子 + 许可）属 M2~M4，本阶段返回明确失败，不产出残缺包。</para>
    /// </summary>
    public class AppPublishService : IAppPublishService
    {
        private const string ExecuteAppExeName = "CJ.Plug.ExecuteApp.exe";
        private const string StationExeName = "CJ.Plug.StationApiServer.exe";
        private const string ManifestFileName = "app.manifest.json";
        private const string ReadmeFileName = "使用说明.txt";

        private static readonly JsonSerializerOptions ManifestJsonOptions = new()
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };

        /// <summary>种子 JSON：camelCase + 不转义中文 + 容忍循环引用（实体快照直出）。</summary>
        private static readonly JsonSerializerOptions SeedJsonOptions = new()
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles,
        };

        /// <summary>完整包固定本机端口（GlobalData.ServerPort 常量契约，见方案 §5.7）。</summary>
        private const int FullPackagePort = 5066;

        private readonly DataDbContext _dbContext;
        private readonly IConfiguration _configuration;
        private readonly IPlugExecuteHandlerService? _plugExecuteHandlerService;

        public AppPublishService(DataDbContext dbContext, IConfiguration configuration, IPlugExecuteHandlerService? plugExecuteHandlerService = null)
        {
            _dbContext = dbContext;
            _configuration = configuration;
            _plugExecuteHandlerService = plugExecuteHandlerService;
        }

        public async Task<AppPublishResult> PublishAsync(AppPublishRequest request, CancellationToken ct = default)
        {
            var result = new AppPublishResult();
            string? staging = null;
            try
            {
                if (request == null)
                {
                    result.Message = "发布请求为空";
                    return result;
                }

                var mode = (request.Mode ?? string.Empty).Trim().ToLowerInvariant();
                if (mode == AppPackageModes.Full)
                {
                    return await PublishFullAsync(request, result, ct);
                }
                if (mode != AppPackageModes.Lite)
                {
                    result.Message = $"未知包型：{request.Mode}（仅支持 {AppPackageModes.Lite} / {AppPackageModes.Full}）";
                    return result;
                }

                // 1. 流程存在且已画流程图
                var process = await _dbContext.Set<Process>().AsNoTracking()
                    .FirstOrDefaultAsync(p => p.Id == request.ProcessId, ct);
                if (process == null)
                {
                    result.Message = $"未找到流程（Id={request.ProcessId}）";
                    return result;
                }
                if (string.IsNullOrWhiteSpace(process.ActivityJsonData))
                {
                    result.Message = $"流程「{process.Name}」为空（尚未保存流程图）";
                    return result;
                }
                if (string.IsNullOrWhiteSpace(process.DefinitionId))
                {
                    result.Message = $"流程「{process.Name}」缺少 DefinitionId";
                    return result;
                }

                // 2. 参数归一
                var appName = string.IsNullOrWhiteSpace(request.AppName) ? (process.Name ?? "应用") : request.AppName.Trim();
                var version = NormalizeVersion(request.Version);

                var serviceUrlRaw = FirstNonEmpty(
                    request.ServiceUrl,
                    _configuration.GetValue<string>("ApiBaseUrl"),
                    GlobalData.MainApiServer)!.Trim().TrimEnd('/');
                if (!serviceUrlRaw.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                    && !serviceUrlRaw.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                {
                    result.Message = $"服务端地址必须以 http:// 或 https:// 开头：{serviceUrlRaw}";
                    return result;
                }

                var outputDir = ResolveOutputDir(request.OutputDir);
                var (executeAppDir, searched) = LocateExecuteAppDir();
                if (executeAppDir == null)
                {
                    result.Message = "找不到执行器目录（需含 " + ExecuteAppExeName + "）。已搜索：\n"
                        + string.Join("\n", searched);
                    return result;
                }

                // 3. 应用清单（轻量包：不记版本 / 不记快照哈希 —— D9=I1）
                var manifest = new AppManifest
                {
                    ManifestVersion = 1,
                    Mode = AppPackageModes.Lite,
                    AppId = "app-" + process.DefinitionId,
                    AppName = appName,
                    Version = null,
                    ProcessDefinitionId = process.DefinitionId,
                    ServiceUrl = serviceUrlRaw,
                    PublishedAt = DateTimeOffset.Now.ToString("yyyy-MM-ddTHH:mm:sszzz"),
                    PublishedBy = string.IsNullOrWhiteSpace(request.PublishedBy) ? "system" : request.PublishedBy.Trim(),
                };

                // 4. 暂存目录：壳载荷 + 清单 + 运行说明
                staging = Path.Combine(Path.GetTempPath(), "cjplug-apppublish-" + Guid.NewGuid().ToString("N"));
                CopyDirectory(executeAppDir, staging);
                var manifestJson = JsonSerializer.Serialize(manifest, ManifestJsonOptions);
                await File.WriteAllTextAsync(Path.Combine(staging, ManifestFileName), manifestJson, new UTF8Encoding(false), ct);
                await File.WriteAllTextAsync(Path.Combine(staging, ReadmeFileName),
                    BuildReadme(appName, serviceUrlRaw), new UTF8Encoding(false), ct);

                // 5. 出 zip（同名先删再写，避免 ZipFile 追加进旧包）
                Directory.CreateDirectory(outputDir);
                var zipName = $"{SanitizeFileToken(appName)}-{SanitizeFileToken(version)}-{AppPackageModes.Lite}.zip";
                var zipPath = Path.Combine(outputDir, zipName);
                if (File.Exists(zipPath)) File.Delete(zipPath);
                ZipFile.CreateFromDirectory(staging, zipPath, CompressionLevel.Optimal, includeBaseDirectory: false);

                result.Success = true;
                result.ZipPath = zipPath;
                result.SizeBytes = new FileInfo(zipPath).Length;
                result.Sha256 = ComputeSha256(zipPath);
                result.Message = $"发布成功：{zipPath}";
                result.Warnings.Add("轻量包为纯瘦客户端（D1=A）：流程与插件均在服务端执行，本机无法断网使用。");
                // Q7 = A（2026-12-31）：沿用仓内框架依赖发布，不含 .NET 运行时；缺运行时会由 .NET apphost 弹出安装提示。
                result.Warnings.Add("框架依赖发布（Q7=A）：目标机需已装 .NET 10 Desktop Runtime；缺失时 .NET 会弹出安装提示。");
                return result;
            }
            catch (Exception ex)
            {
                result.Success = false;
                result.Message = "发布失败：" + ex.Message;
                return result;
            }
            finally
            {
                if (staging != null)
                {
                    try { if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true); } catch { /* 临时目录清理失败不影响结果 */ }
                }
            }
        }

        /// <summary>
        /// 闭包校验预览（M2-A）：只收集 + 校验，不出包。
        /// 口径（方案 §11「M2 前置勘察」）：流程节点配置在 Design PDZ（<c>PlugDataZones.Type=Desi</c>）的
        /// <c>PlugDatas</c> / <c>PDZVariable</c> 里，不在 <c>Plugs</c> 表；<c>Plugs</c> 表只有流程行 + 系统插头模板。
        /// </summary>
        public async Task<AppClosurePreview> PreviewAsync(AppPublishRequest request, CancellationToken ct = default)
        {
            var preview = new AppClosurePreview();
            try
            {
                if (request == null)
                {
                    preview.Errors.Add("发布请求为空");
                    return preview;
                }

                var process = await _dbContext.Set<Process>().AsNoTracking()
                    .FirstOrDefaultAsync(p => p.Id == request.ProcessId, ct);
                if (process == null)
                {
                    preview.Errors.Add($"未找到流程（Id={request.ProcessId}）");
                    return preview;
                }
                preview.ProcessDefinitionId = process.DefinitionId;
                preview.ProcessName = process.Name;

                if (string.IsNullOrWhiteSpace(process.DefinitionId))
                {
                    preview.Errors.Add($"流程「{process.Name}」缺少 DefinitionId");
                    return preview;
                }
                if (string.IsNullOrWhiteSpace(process.ActivityJsonData))
                {
                    preview.Errors.Add($"流程「{process.Name}」为空（尚未保存流程图）");
                    return preview;
                }

                // 1. 流程图节点：activities[].PlugDefinitionId / type
                var nodes = new List<(string Id, string? Type)>();
                try
                {
                    using var doc = JsonDocument.Parse(process.ActivityJsonData);
                    if (!doc.RootElement.TryGetProperty("activities", out var activities) || activities.ValueKind != JsonValueKind.Array)
                    {
                        preview.Errors.Add("流程图 JSON 缺少 activities 数组");
                        return preview;
                    }
                    foreach (var activity in activities.EnumerateArray())
                    {
                        string? id = null;
                        string? type = null;
                        if (activity.TryGetProperty("PlugDefinitionId", out var idProp) && idProp.ValueKind == JsonValueKind.String)
                            id = idProp.GetString();
                        else if (activity.TryGetProperty("definitionId", out var defProp) && defProp.ValueKind == JsonValueKind.String)
                            id = defProp.GetString();
                        if (activity.TryGetProperty("type", out var typeProp) && typeProp.ValueKind == JsonValueKind.String)
                            type = typeProp.GetString();
                        if (!string.IsNullOrWhiteSpace(id)) nodes.Add((id!, type));
                    }
                }
                catch (JsonException ex)
                {
                    preview.Errors.Add("流程图 JSON 解析失败：" + ex.Message);
                    return preview;
                }
                preview.NodeCount = nodes.Count;
                if (nodes.Count == 0) preview.Errors.Add("流程图没有节点");

                // 2. 设计 PDZ（按流程 DefinitionId + Type=Desi 查；优先发布人自己的那份）
                var desiType = PDZTypeEnum.Desi.ToString();
                var zones = await _dbContext.Set<PlugDataZone>().AsNoTracking()
                    .Where(z => z.PlugDefinitionId == process.DefinitionId && z.Type == desiType)
                    .ToListAsync(ct);
                if (zones.Count == 0)
                {
                    preview.Errors.Add($"未找到流程的设计 PDZ（PlugDataZones: PlugDefinitionId={process.DefinitionId}, Type={desiType}）");
                    return preview;
                }
                var publisher = request.PublishedBy;
                var zone = zones.FirstOrDefault(z => !string.IsNullOrWhiteSpace(publisher) && z.UserName == publisher) ?? zones[0];
                preview.DesignPdzId = zone.PDZId;

                // 3. 设计 PDZ 的数据（节点配置 + 参数模板）
                var plugDatas = await _dbContext.Set<PlugData>().AsNoTracking()
                    .Where(p => p.PlugDataZoneId == zone.Id).ToListAsync(ct);
                preview.PlugDataCount = plugDatas.Count;
                preview.PdzVariableCount = await _dbContext.Set<PDZVariable>().AsNoTracking()
                    .CountAsync(v => v.PlugDataZoneId == zone.Id, ct);
                preview.ProcessVariableCount = process.Id.HasValue
                    ? await _dbContext.Set<PlugVariable>().AsNoTracking()
                        .CountAsync(v => v.PlugId == process.Id.Value, ct)
                    : 0;

                // 4. 闸门：流程图节点 ↔ Design PDZ 的 PlugDatas
                var plugDataIds = new HashSet<string>(
                    plugDatas.Where(p => !string.IsNullOrWhiteSpace(p.PlugDefinitionId)).Select(p => p.PlugDefinitionId!),
                    StringComparer.Ordinal);
                preview.MissingNodePlugDatas = nodes
                    .Where(n => !plugDataIds.Contains(n.Id))
                    .Select(n => n.Id)
                    .Distinct()
                    .ToList();

                // 5. 闸门：节点类型是否已知（Plugs 表含系统插头模板行；查不到即报未知类型）
                preview.PlugTypes = nodes
                    .Where(n => !string.IsNullOrWhiteSpace(n.Type))
                    .Select(n => n.Type!)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(t => t)
                    .ToList();
                var knownTypes = await _dbContext.Set<PlugEntity>().AsNoTracking()
                    .Where(p => p.PlugTypeKey != null)
                    .Select(p => p.PlugTypeKey!)
                    .Distinct()
                    .ToListAsync(ct);
                var knownSet = new HashSet<string>(knownTypes, StringComparer.OrdinalIgnoreCase);
                preview.UnknownPlugTypes = preview.PlugTypes.Where(t => !knownSet.Contains(t)).ToList();

                var untyped = nodes.Where(n => string.IsNullOrWhiteSpace(n.Type)).Select(n => n.Id).Distinct().ToList();
                if (untyped.Count > 0) preview.Warnings.Add($"有 {untyped.Count} 个节点缺 type 字段：{string.Join(", ", untyped)}");

                // 5b. 图站判定 + 工具闭包（M3-2）：按 PlugTypeKey 经已注册处理器解析。
                //     handler 是 StationPlugExecuteService ⇒ needsStation；GetToolInfo() → Tools 表。
                var (needsStation, tools) = await ResolveStationToolsAsync(preview.PlugTypes, ct);
                preview.NeedsStation = needsStation;
                preview.ToolNames = tools.Select(t => $"{t.ToolName}@{t.ToolVersion}").ToList();
                if (needsStation && tools.Count == 0)
                    preview.Warnings.Add("含图站类插件，但 Tools 表未命中对应工具（ToolName@ToolVersion）—— 需人工核对工具定义。");

                // 6. 汇总
                if (preview.MissingNodePlugDatas.Count > 0)
                    preview.Errors.Add($"流程图节点在 Design PDZ 的 PlugDatas 中不存在：{string.Join(", ", preview.MissingNodePlugDatas)}");
                if (preview.UnknownPlugTypes.Count > 0)
                    preview.Errors.Add($"未知插件类型（Plugs 表查不到 PlugTypeKey）：{string.Join(", ", preview.UnknownPlugTypes)}");

                preview.Warnings.Add("预览只做闭包校验（节点/类型/图站/Tools），不含文件资产拷贝与出包。");
                preview.Success = preview.Errors.Count == 0;
                preview.Message = preview.Success ? "闭包校验通过（预览，未出包）" : "闭包校验未通过";
                return preview;
            }
            catch (Exception ex)
            {
                preview.Errors.Add("预览异常：" + ex.Message);
                return preview;
            }
        }

        /// <summary>
        /// 完整包出包（M2-B）：闭包校验 → 壳载荷 + CJPlug.Server 载荷 + appsettings 改写（Data:Root=../Data）
        /// + Data/_seed/seed.json → `<应用名>-<版本>-full.zip`。
        /// 尚未实现（M3~M4，出包结果里会带 Warnings）：种子导入、应用模式路由白名单、同机工位、许可。
        /// </summary>
        private async Task<AppPublishResult> PublishFullAsync(AppPublishRequest request, AppPublishResult result, CancellationToken ct)
        {
            string? staging = null;
            try
            {
                // 1. 闭包校验闸门（M2-A）
                var preview = await PreviewAsync(request, ct);
                if (!preview.Success)
                {
                    result.Message = "闭包校验未通过：" + string.Join("；", preview.Errors);
                    return result;
                }

                // 2. 种子数据（与 Preview 同口径，按 PDZ 收）
                var process = await _dbContext.Set<Process>().AsNoTracking()
                    .Include(p => p.PlugVariables)
                    .FirstOrDefaultAsync(p => p.Id == request.ProcessId, ct);
                if (process == null)
                {
                    result.Message = $"未找到流程（Id={request.ProcessId}）";
                    return result;
                }
                if (string.IsNullOrWhiteSpace(process.DefinitionId))
                {
                    result.Message = $"流程「{process.Name}」缺少 DefinitionId";
                    return result;
                }

                var zone = await _dbContext.Set<PlugDataZone>().AsNoTracking()
                    .FirstOrDefaultAsync(z => z.PDZId == preview.DesignPdzId, ct);
                if (zone == null)
                {
                    result.Message = $"未找到设计 PDZ（PDZId={preview.DesignPdzId}）";
                    return result;
                }
                var plugDatas = await _dbContext.Set<PlugData>().AsNoTracking()
                    .Where(p => p.PlugDataZoneId == zone.Id).OrderBy(p => p.Id).ToListAsync(ct);
                var pdzVariables = await _dbContext.Set<PDZVariable>().AsNoTracking()
                    .Where(v => v.PlugDataZoneId == zone.Id).OrderBy(v => v.Id).ToListAsync(ct);

                var appName = string.IsNullOrWhiteSpace(request.AppName) ? (process.Name ?? "应用") : request.AppName.Trim();
                var version = NormalizeVersion(request.Version);
                var appId = "app-" + process.DefinitionId;
                // M4 遗留补齐：完整包的初始管理员密码必须由发布人提供（不沿用源站 Admin@2026 等口令）
                var adminPassword = (request.InitialAdminPassword ?? string.Empty).Trim();
                if (!IsAdminPasswordValid(adminPassword))
                {
                    result.Message = "完整包必须提供初始管理员密码（至少 8 位，且同时含大写、小写、数字）。";
                    return result;
                }

                // 图站判定 + 工具闭包（M3-2）
                var (needsStation, toolRows) = await ResolveStationToolsAsync(preview.PlugTypes, ct);

                // 3. 定位壳 + 宿主载荷
                var (executeAppDir, searchedApp) = LocateExecuteAppDir();
                if (executeAppDir == null)
                {
                    result.Message = "找不到执行器目录（需含 " + ExecuteAppExeName + "）。已搜索：\n" + string.Join("\n", searchedApp);
                    return result;
                }
                var (hostPayloadDir, searchedHost) = LocateServerPayloadDir();
                if (hostPayloadDir == null)
                {
                    result.Message = "找不到宿主载荷目录（需含 CJPlug.Server.dll）。已搜索：\n" + string.Join("\n", searchedHost);
                    return result;
                }

                // 同机工位载荷（M3-3）：needsStation=true ⇒ 必须带 CJ.Plug.StationApiServer\
                string? stationPayloadDir = null;
                if (needsStation)
                {
                    var (foundStationDir, searchedStation) = LocateStationPayloadDir();
                    if (foundStationDir == null)
                    {
                        result.Message = "流程含图站类插件，需要同机工位载荷（含 " + StationExeName + "），但找不到。已搜索：\n"
                            + string.Join("\n", searchedStation);
                        return result;
                    }
                    stationPayloadDir = foundStationDir;
                }

                // 4. 暂存目录
                staging = Path.Combine(Path.GetTempPath(), "cjplug-apppublish-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(staging);

                // 4.1 壳载荷
                CopyDirectory(executeAppDir, staging);

                // 4.2 宿主载荷（跳过 Data/logs/pdb 等运行期与调试产物）
                var hostOut = Path.Combine(staging, "CJPlug.Server");
                CopyDirectoryFiltered(hostPayloadDir, hostOut);

                // 4.2b 同机工位载荷（仅 needsStation=true；目录名 = 程序集名，壳按 <根>\CJ.Plug.StationApiServer 拉起）
                if (stationPayloadDir != null)
                {
                    CopyDirectoryFiltered(stationPayloadDir, Path.Combine(staging, "CJ.Plug.StationApiServer"));
                }

                // 4.3 改写宿主 appsettings：Data:Root = ../Data（相对 CJPlug.Server\ 的 BaseDirectory），
                //     使数据根落在包根 Data\（与壳注入的 Data__Root 指向同一处）
                RewriteHostAppSettings(Path.Combine(hostOut, "appsettings.json"), adminPassword);

                // 4.3b 文件资产闭包（M3-4）：设计 PDZ 工作目录（<文件根>/PDZs/<PDZWorkPath>/**）+ FileInformations 行
                var pdzWorkPath = zone.PDZWorkPath; // 形如 admin\adminG8zBDesi（相对文件根 PDZs\）
                var fileRows = new List<FileInformation>();
                var copiedFileAssets = 0;
                if (!string.IsNullOrWhiteSpace(pdzWorkPath))
                {
                    var prefix = pdzWorkPath!.TrimEnd('\\') + "\\";
                    fileRows = await _dbContext.Set<FileInformation>().AsNoTracking()
                        .Where(f => f.FileUploadPath != null && f.FileUploadPath.StartsWith(prefix))
                        .OrderBy(f => f.Id).ToListAsync(ct);

                    var srcPdzDir = Path.Combine(GlobalData.MainFileServerPathRoot, "PDZs", pdzWorkPath);
                    if (Directory.Exists(srcPdzDir))
                    {
                        copiedFileAssets = CopyDirectoryCount(srcPdzDir,
                            Path.Combine(staging, "Data", "FileServer", "PDZs", pdzWorkPath));
                    }
                }

                // 4.4 种子（Data/_seed/seed.json）
                var seedDir = Path.Combine(staging, "Data", "_seed");
                Directory.CreateDirectory(seedDir);
                var seed = new AppSeed
                {
                    SeedVersion = 1,
                    AppId = appId,
                    AppName = appName,
                    Version = version,
                    ProcessDefinitionId = process.DefinitionId,
                    DesignPdzId = zone.PDZId,
                    CreatedAt = DateTimeOffset.Now.ToString("yyyy-MM-ddTHH:mm:sszzz"),
                    Process = process,
                    DesignZone = zone,
                    PlugDatas = plugDatas.Cast<object>().ToList(),
                    PdzVariables = pdzVariables.Cast<object>().ToList(),
                    Tools = toolRows.Cast<object>().ToList(),
                    Stations = needsStation ? new List<object> { BuildLocalStationRow() } : new List<object>(),
                    Files = fileRows.Cast<object>().ToList(),
                    PlugTypes = preview.PlugTypes,
                };
                var seedJson = JsonSerializer.Serialize(seed, SeedJsonOptions);
                var snapshotHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(seedJson))).ToLowerInvariant();
                seed.SnapshotHash = snapshotHash;
                seedJson = JsonSerializer.Serialize(seed, SeedJsonOptions);
                await File.WriteAllTextAsync(Path.Combine(seedDir, "seed.json"), seedJson, new UTF8Encoding(false), ct);

                // 4.5 应用清单（full：钉死快照哈希 / 端口 / 数据根 / 闭包摘要）
                var manifest = new AppManifest
                {
                    ManifestVersion = 1,
                    Mode = AppPackageModes.Full,
                    AppId = appId,
                    AppName = appName,
                    Version = version,
                    ProcessDefinitionId = process.DefinitionId,
                    ProcessSnapshotHash = snapshotHash,
                    Port = FullPackagePort,
                    DataRoot = "Data",
                    PublishedAt = DateTimeOffset.Now.ToString("yyyy-MM-ddTHH:mm:sszzz"),
                    PublishedBy = string.IsNullOrWhiteSpace(request.PublishedBy) ? "system" : request.PublishedBy.Trim(),
                    Closure = new AppClosureSummary
                    {
                        PlugCount = preview.PlugDataCount,
                        ToolCount = toolRows.Count,
                        FileCount = fileRows.Count,
                        NeedsStation = needsStation,
                        PlugTypes = preview.PlugTypes.ToArray(),
                    },
                };
                await File.WriteAllTextAsync(Path.Combine(staging, ManifestFileName),
                    JsonSerializer.Serialize(manifest, ManifestJsonOptions), new UTF8Encoding(false), ct);
                await File.WriteAllTextAsync(Path.Combine(staging, ReadmeFileName),
                    BuildFullReadme(appName, version), new UTF8Encoding(false), ct);

                // 4.6 出 zip
                var outputDir = ResolveOutputDir(request.OutputDir);
                Directory.CreateDirectory(outputDir);
                var zipName = $"{SanitizeFileToken(appName)}-{SanitizeFileToken(version)}-{AppPackageModes.Full}.zip";
                var zipPath = Path.Combine(outputDir, zipName);
                if (File.Exists(zipPath)) File.Delete(zipPath);
                ZipFile.CreateFromDirectory(staging, zipPath, CompressionLevel.Optimal, includeBaseDirectory: false);

                result.Success = true;
                result.ZipPath = zipPath;
                result.SizeBytes = new FileInfo(zipPath).Length;
                result.Sha256 = ComputeSha256(zipPath);
                result.Message = $"发布成功：{zipPath}";
                result.Warnings.Add("完整包：壳 + CJPlug.Server 载荷 + PlugConfig + Data/_seed/seed.json（+ 同机工位/文件资产按闭包）；"
                    + "种子导入 / 应用模式路由白名单 / 本地文件许可（RefuseStart）已实现。未做真机冒烟验证（需授权启动 5066）。");
                result.Warnings.Add("框架依赖发布（Q7=A）：目标机需已装 .NET 10 Runtime（Desktop + ASP.NET Core）；"
                    + "缺运行时时 .NET 会弹出安装提示。");
                result.Warnings.Add($"文件资产闭包（M3-4）：FileInformations {fileRows.Count} 条、设计 PDZ 工作目录文件 {copiedFileAssets} 个已入包；"
                    + "文件根由壳注入 CJPLUG_FILE_ROOT=<包根>\\Data\\FileServer。");
                if (needsStation)
                    result.Warnings.Add($"流程含图站类插件（Tool: {string.Join(", ", toolRows.Select(t => t.ToolName))}）："
                        + "已随包附带同机工位载荷（CJ.Plug.StationApiServer\\）并种入本机工位行（http://127.0.0.1:7660）；壳启动时会先拉起工位端口 7660。");
                return result;
            }
            catch (Exception ex)
            {
                result.Success = false;
                result.Message = "发布失败：" + ex.Message;
                return result;
            }
            finally
            {
                if (staging != null)
                {
                    try { if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true); } catch { /* 临时目录清理失败不影响结果 */ }
                }
            }
        }

        /// <summary>
        /// 图站判定 + 工具闭包（M3-2）：按节点 PlugTypeKey 经已注册的 <see cref="IPlugExecuteHandlerService"/> 解析；
        /// 处理器为 <see cref="StationPlugExecuteService"/> ⇒ <c>needsStation=true</c>，并用 <c>GetToolInfo()</c>
        /// 的 ToolName/ToolVersion 去 <c>Tools</c> 表取对应行（命名口径与现网执行一致）。
        /// </summary>
        private async Task<(bool needsStation, List<ToolEntity> tools)> ResolveStationToolsAsync(List<string> plugTypes, CancellationToken ct)
        {
            var tools = new List<ToolEntity>();
            if (_plugExecuteHandlerService == null || plugTypes.Count == 0) return (false, tools);

            var needsStation = false;
            var wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase); // "ToolName|ToolVersion"
            foreach (var type in plugTypes)
            {
                var handler = _plugExecuteHandlerService.GetExecuteHandler(type);
                if (handler is not StationPlugExecuteService stationHandler) continue;
                needsStation = true;
                var (toolName, toolVersion) = stationHandler.GetToolInfo();
                if (!string.IsNullOrWhiteSpace(toolName))
                    wanted.Add($"{toolName}|{toolVersion ?? string.Empty}");
            }
            if (wanted.Count == 0) return (needsStation, tools);

            var names = wanted.Select(w => w.Split('|')[0]).Distinct().ToList();
            var candidates = await _dbContext.Set<ToolEntity>().AsNoTracking()
                .Where(t => t.ToolName != null && names.Contains(t.ToolName))
                .ToListAsync(ct);
            foreach (var key in wanted)
            {
                var parts = key.Split('|');
                var name = parts[0];
                var version = parts.Length > 1 ? parts[1] : string.Empty;
                var hit = candidates.FirstOrDefault(t =>
                    string.Equals(t.ToolName, name, StringComparison.OrdinalIgnoreCase)
                    && (string.IsNullOrWhiteSpace(version) || string.Equals(t.ToolVersion, version, StringComparison.OrdinalIgnoreCase)));
                if (hit != null) tools.Add(hit);
            }
            return (needsStation, tools);
        }

        /// <summary>
        /// 同机工位行（M3-3）：包内 StationApiServer 跑在 7660，StationIp 就填它自己的 HTTP 地址
        /// （与现网 `Stations.StationIp` 口径一致，如 `http://192.168.3.196:7660`）。
        /// 在线状态由工位连上 `/mainHub` 后经 `api/dispatch/GetAllOnlineStation` 提供，DB 的 IsOnline 仅作展示初值。
        /// </summary>
        private static StationEntity BuildLocalStationRow()
        {
            return new StationEntity
            {
                StationIp = "http://127.0.0.1:7660",
                StationName = "本机工位",
                StationCategory = "Windows",
                IsStarted = true,
                IsOnline = true,
                UpdateTime = DateTimeOffset.Now.ToString("yyyy-MM-ddTHH:mm:sszzz"),
            };
        }

        /// <summary>
        /// 同机工位载荷目录（含 CJ.Plug.StationApiServer.exe）：配置 AppPublish:StationPayloadDir →
        /// 平铺交付布局（宿主目录同级 CJ.Plug.StationApiServer）→ 开发仓回退（src/PlugStation/.../bin/&lt;Cfg&gt;/net10.0）。
        /// </summary>
        private (string? dir, List<string> searched) LocateStationPayloadDir()
        {
            var searched = new List<string>();
            var hostDir = AppContext.BaseDirectory;
            var candidates = new List<string>();

            var configured = _configuration.GetValue<string>("AppPublish:StationPayloadDir");
            if (!string.IsNullOrWhiteSpace(configured)) candidates.Add(configured.Trim());

            candidates.Add(Path.Combine(hostDir, "..", "CJ.Plug.StationApiServer"));

            foreach (var config in new[] { "Release", "Debug" })
            {
                candidates.Add(Path.Combine(hostDir, "..", "..", "..", "..", "..", "PlugStation",
                    "CJ.Plug.StationApiServer", "bin", config, "net10.0"));
            }

            foreach (var candidate in candidates)
            {
                string dir;
                try { dir = Path.GetFullPath(candidate); } catch { continue; }
                searched.Add(dir);
                if (File.Exists(Path.Combine(dir, StationExeName))) return (dir, searched);
            }
            return (null, searched);
        }

        /// <summary>宿主载荷目录（含 CJPlug.Server.dll）：配置 AppPublish:ServerPayloadDir → 当前进程 BaseDirectory。</summary>
        private (string? dir, List<string> searched) LocateServerPayloadDir()
        {
            var searched = new List<string>();
            var candidates = new List<string>();
            var configured = _configuration.GetValue<string>("AppPublish:ServerPayloadDir");
            if (!string.IsNullOrWhiteSpace(configured)) candidates.Add(configured.Trim());
            candidates.Add(AppContext.BaseDirectory);

            foreach (var candidate in candidates)
            {
                string dir;
                try { dir = Path.GetFullPath(candidate); } catch { continue; }
                searched.Add(dir);
                if (File.Exists(Path.Combine(dir, "CJPlug.Server.dll"))) return (dir, searched);
            }
            return (null, searched);
        }

        /// <summary>
        /// 拷贝宿主载荷到完整包：跳过运行期/调试产物（Data、logs、*.pdb、appsettings.Development.json）。
        /// 宿主自己的 PlugConfig 随宿主目录一起拷（B2 结论：系统级 PlugConfig 全带；自定义插头裁剪待 M3 评估）。
        /// </summary>
        private static void CopyDirectoryFiltered(string sourceDir, string targetDir)
        {
            Directory.CreateDirectory(targetDir);
            foreach (var file in Directory.EnumerateFiles(sourceDir))
            {
                var name = Path.GetFileName(file);
                if (name.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase)) continue;
                if (string.Equals(name, "appsettings.Development.json", StringComparison.OrdinalIgnoreCase)) continue;
                File.Copy(file, Path.Combine(targetDir, name), overwrite: true);
            }
            foreach (var dir in Directory.EnumerateDirectories(sourceDir))
            {
                var name = Path.GetFileName(dir);
                // Data / logs：运行期数据与日志，不入包（数据根由壳注入 Data__Root 指向包根 Data\）
                if (string.Equals(name, "Data", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(name, "logs", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(name, ".git", StringComparison.OrdinalIgnoreCase))
                    continue;
                CopyDirectoryFiltered(dir, Path.Combine(targetDir, name));
            }
        }

        /// <summary>管理员密码口径：与三员种子默认策略一致（>=8 位 + 大写 + 小写 + 数字）。</summary>
        private static bool IsAdminPasswordValid(string password)
            => password.Length >= 8
               && password.Any(char.IsUpper)
               && password.Any(char.IsLower)
               && password.Any(char.IsDigit);

        /// <summary>
        /// 改写打包后宿主 appsettings.json：
        /// ① <c>Data:Root</c> → <c>../Data</c>（相对 CJPlug.Server 的 BaseDirectory）；
        /// ② <c>ThreeRoleAdmin:AdminPassword</c> / <c>DefaultPassword</c> → 发布人提供的初始管理员密码
        ///    （不沿用源站口令；其余三员种子账号也用同一初始口令，登录后请自行修改）。
        /// </summary>
        private static void RewriteHostAppSettings(string appSettingsPath, string adminPassword)
        {
            if (!File.Exists(appSettingsPath)) return;
            try
            {
                var node = JsonNode.Parse(File.ReadAllText(appSettingsPath, Encoding.UTF8)) as JsonObject;
                if (node == null) return;
                if (node["Data"] is not JsonObject data)
                {
                    data = new JsonObject();
                    node["Data"] = data;
                }
                data["Root"] = "../Data";

                if (node["ThreeRoleAdmin"] is not JsonObject threeRole)
                {
                    threeRole = new JsonObject();
                    node["ThreeRoleAdmin"] = threeRole;
                }
                threeRole["AdminPassword"] = adminPassword;
                threeRole["DefaultPassword"] = adminPassword;

                File.WriteAllText(appSettingsPath, node.ToJsonString(new JsonSerializerOptions
                {
                    WriteIndented = true,
                    Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
                }), new UTF8Encoding(false));
            }
            catch
            {
                // 改写失败不吞成"成功"——抛出由上层返回可读失败信息（appsettings 写坏会造成包不可用）
                throw new InvalidOperationException("改写打包后的 appsettings.json 失败：" + appSettingsPath);
            }
        }

        private static string BuildFullReadme(string appName, string version)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"{appName}（独立应用 · 完整包 v{version}）");
            sb.AppendLine();
            sb.AppendLine("运行要求");
            sb.AppendLine("- Windows x64");
            sb.AppendLine("- .NET 10 Runtime（Desktop + ASP.NET Core，框架依赖发布；缺失时 .NET 会弹出安装提示）");
            sb.AppendLine("- WebView2 Runtime（Windows 10/11 通常已自带）");
            sb.AppendLine();
            sb.AppendLine("使用");
            sb.AppendLine("- 双击 CJ.Plug.ExecuteApp.exe → 启动本机服务（5066）→ 登录 → 进入流程执行页。");
            sb.AppendLine("- 登录账号：admin（三员管理账号）；初始密码 = 发布时设定的初始管理员密码，请登录后尽快修改。");
            sb.AppendLine("- 数据落在包内 Data\\ 目录（绿色，不写注册表）。");
            sb.AppendLine();
            sb.AppendLine("许可（本机文件许可，未授权拒绝业务访问）");
            sb.AppendLine("- 首次启动未授权时会跳到 /license 页：把页面上的「请求码（机器码）」发给发布方；");
            sb.AppendLine("  发布方签发后把 license.lic 发回，在本机 /license 页「导入许可」即可（默认绑定本机 UUID + 安装实例）。");
            sb.AppendLine("- 许可文件位置：包内 Data\\license\\ （无需手工挪放，导入会落到这里）。");
            sb.AppendLine("- 换机/重装会改变机器码，需重新签发许可。");
            return sb.ToString();
        }

        private static string BuildReadme(string appName, string serviceUrl)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"{appName}（独立应用 · 轻量包）");
            sb.AppendLine();
            sb.AppendLine("运行要求");
            sb.AppendLine("- Windows x64");
            sb.AppendLine("- .NET 10 Desktop Runtime（框架依赖发布，本包不含运行时；缺失时双击 exe 会由 .NET 弹出安装提示，");
            sb.AppendLine("  也可到 https://dotnet.microsoft.com/download/dotnet/10.0 安装 Desktop Runtime）");
            sb.AppendLine("- WebView2 Runtime（Windows 10/11 通常已自带；缺失时请安装 Microsoft Edge WebView2 Runtime）");
            sb.AppendLine();
            sb.AppendLine("使用");
            sb.AppendLine("- 双击 CJ.Plug.ExecuteApp.exe → 打开服务端登录页 → 登录 → 进入流程执行页。");
            sb.AppendLine($"- 服务端地址：{serviceUrl}");
            sb.AppendLine("- 流程与插件都在服务端执行，本应用只负责显示；断网/服务端不可用时无法使用。");
            return sb.ToString();
        }

        private string ResolveOutputDir(string? requested)
        {
            var configured = _configuration.GetValue<string>("AppPublish:OutputDir");
            var dir = FirstNonEmpty(requested, configured);
            if (string.IsNullOrWhiteSpace(dir))
                return Path.Combine(PlugDataRoot.Resolve(), "AppPublish");
            return Path.GetFullPath(Environment.ExpandEnvironmentVariables(dir.Trim()));
        }

        /// <summary>
        /// 定位执行器目录（含 CJ.Plug.ExecuteApp.exe）。候选顺序与 PlugExecuteApi 的定位口径一致：
        /// ⓪ 配置 AppPublish:ExecuteAppDir → ① 平铺交付布局（宿主目录的同级 CJ.Plug.ExecuteApp）→
        /// ② StandaloneExecute:AppPath 兼容 → ③ 开发仓回退（src/modules/PlugExecuteModule/.../bin/&lt;Cfg&gt;/net10.0-windows）。
        /// </summary>
        private (string? dir, List<string> searched) LocateExecuteAppDir()
        {
            var searched = new List<string>();
            var hostDir = AppContext.BaseDirectory;
            var candidates = new List<string>();

            var configured = _configuration.GetValue<string>("AppPublish:ExecuteAppDir");
            if (!string.IsNullOrWhiteSpace(configured)) candidates.Add(configured.Trim());

            candidates.Add(Path.Combine(hostDir, "..", "CJ.Plug.ExecuteApp"));

            var standalone = _configuration.GetValue<string>("StandaloneExecute:AppPath");
            if (!string.IsNullOrWhiteSpace(standalone))
            {
                candidates.Add(standalone.Trim());
                candidates.Add(Path.Combine(standalone.Trim(), "CJ.Plug.ExecuteApp"));
            }

            foreach (var config in new[] { "Release", "Debug" })
            {
                candidates.Add(Path.Combine(hostDir, "..", "..", "..", "..", "..", "modules", "PlugExecuteModule",
                    "CJ.Plug.ExecuteApp", "bin", config, "net10.0-windows"));
            }

            foreach (var candidate in candidates)
            {
                string dir;
                try { dir = Path.GetFullPath(candidate); } catch { continue; }
                searched.Add(dir);
                if (File.Exists(Path.Combine(dir, ExecuteAppExeName))) return (dir, searched);
            }

            return (null, searched);
        }

        /// <summary>递归复制目录并返回复制的文件数（M3-4 文件资产）。</summary>
        private static int CopyDirectoryCount(string sourceDir, string targetDir)
        {
            Directory.CreateDirectory(targetDir);
            var count = 0;
            foreach (var file in Directory.EnumerateFiles(sourceDir))
            {
                File.Copy(file, Path.Combine(targetDir, Path.GetFileName(file)), overwrite: true);
                count++;
            }
            foreach (var dir in Directory.EnumerateDirectories(sourceDir))
            {
                count += CopyDirectoryCount(dir, Path.Combine(targetDir, Path.GetFileName(dir)));
            }
            return count;
        }

        private static void CopyDirectory(string sourceDir, string targetDir)
        {
            Directory.CreateDirectory(targetDir);
            foreach (var file in Directory.EnumerateFiles(sourceDir))
            {
                File.Copy(file, Path.Combine(targetDir, Path.GetFileName(file)), overwrite: true);
            }
            foreach (var dir in Directory.EnumerateDirectories(sourceDir))
            {
                CopyDirectory(dir, Path.Combine(targetDir, Path.GetFileName(dir)));
            }
        }

        private static string ComputeSha256(string path)
        {
            using var stream = File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
        }

        private static string NormalizeVersion(string? version)
        {
            var v = string.IsNullOrWhiteSpace(version) ? "1.0.0" : version.Trim();
            foreach (var ch in Path.GetInvalidFileNameChars()) v = v.Replace(ch, '_');
            return v;
        }

        private static string SanitizeFileToken(string text)
        {
            var trimmed = (text ?? string.Empty).Trim();
            if (trimmed.Length == 0) trimmed = "app";
            var sb = new StringBuilder(trimmed.Length);
            foreach (var ch in trimmed)
            {
                sb.Append(Path.GetInvalidFileNameChars().Contains(ch) || ch == ' ' ? '_' : ch);
            }
            var token = sb.ToString().Trim('_');
            return token.Length == 0 ? "app" : token;
        }

        private static string? FirstNonEmpty(params string?[] values)
            => values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
    }
}
