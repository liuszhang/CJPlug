using System.Text.Json;
using CJ.Plug.Models.DbContexts;
using CJCore.Modules.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Process = CJ.Plug.Models.PlugProcess.Process;
using StationEntity = CJ.Plug.Models.Station.Station;
using ToolEntity = CJ.Plug.Models.Station.Tool;

namespace CJ.Plug.HostWebServer.AppPublish
{
    /// <summary>
    /// 独立应用「完整包」种子导入（M3）：首次启动把 <c>&lt;DataRoot&gt;/_seed/seed.json</c> 写进独立库。
    /// <para>《（进行中）CJPlug流程发布独立应用方案-20261231》§4.3/§5.2：种子 = Process（含 PlugVariables）
    /// + 设计 <c>PlugDataZone</c> + <c>PlugDatas</c>（节点配置）+ <c>PDZVariable</c>（参数模板）
    /// （Tools/文件资产 M3 后半补齐）。Elsa 定义不入种子（执行前由 Plug.ToActivityJson() 重建，Q3 关闭）。</para>
    /// <para>开关：环境变量 <c>CJPLUG_APP_MODE=full</c>（壳拉起完整包宿主时注入）；普通站点不执行任何逻辑。</para>
    /// <para>幂等：<c>_seed/.applied</c> 存在 或 库里已有同 DefinitionId 的流程 ⇒ 跳过并补写标记。
    /// 失败：异常抛回 InitAction ⇒ 宿主启动中止（不留"半可用"库；种子在单事务里，失败整批回滚）。</para>
    /// </summary>
    public static class AppSeedImporter
    {
        private const string ModeEnvName = "CJPLUG_APP_MODE";
        private const string SeedDirName = "_seed";
        private const string SeedFileName = "seed.json";
        private const string AppliedFileName = ".applied";

        private static readonly JsonSerializerOptions ReadOptions = new()
        {
            PropertyNameCaseInsensitive = true,
        };

        /// <summary>由 CJCore Data 引擎的 InitAction 在「结构就绪 → 种子（SeedDataRunner）」之后调用。</summary>
        public static async Task TryImportAsync(IServiceProvider scopedServices, CancellationToken ct)
        {
            var mode = Environment.GetEnvironmentVariable(ModeEnvName);
            if (!string.Equals(mode?.Trim(), "full", StringComparison.OrdinalIgnoreCase)) return;

            var dataRoot = PlugDataRoot.Resolve();
            var seedDir = Path.Combine(dataRoot, SeedDirName);
            var seedPath = Path.Combine(seedDir, SeedFileName);
            var appliedPath = Path.Combine(seedDir, AppliedFileName);

            var logger = scopedServices.GetService<ILoggerFactory>()?.CreateLogger("AppSeedImporter");

            if (!File.Exists(seedPath))
            {
                logger?.LogInformation("[AppSeedImporter] 未发现种子文件（{SeedPath}），跳过导入。", seedPath);
                return;
            }
            if (File.Exists(appliedPath))
            {
                logger?.LogInformation("[AppSeedImporter] 种子已导入过（{AppliedPath} 存在），跳过。", appliedPath);
                return;
            }

            logger?.LogInformation("[AppSeedImporter] 开始导入种子：{SeedPath}", seedPath);

            var json = await File.ReadAllTextAsync(seedPath, ct);
            SeedFile? seed;
            try
            {
                seed = JsonSerializer.Deserialize<SeedFile>(json, ReadOptions);
            }
            catch (JsonException ex)
            {
                throw new InvalidOperationException($"[AppSeedImporter] 种子文件解析失败：{seedPath}：{ex.Message}", ex);
            }
            if (seed == null || seed.Process.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
            {
                throw new InvalidOperationException($"[AppSeedImporter] 种子文件缺少 process 段：{seedPath}");
            }

            var process = seed.Process.Deserialize<Process>(ReadOptions)
                ?? throw new InvalidOperationException("[AppSeedImporter] process 反序列化为空");
            var zone = seed.DesignZone.Deserialize<PlugDataZone>(ReadOptions)
                ?? throw new InvalidOperationException("[AppSeedImporter] designZone 反序列化为空");
            var plugDatas = ReadList<PlugData>(seed.PlugDatas);
            var pdzVariables = ReadList<PDZVariable>(seed.PdzVariables);
            var tools = ReadList<ToolEntity>(seed.Tools);
            var stations = ReadList<StationEntity>(seed.Stations);
            var files = ReadList<CJ.Plug.Models.Shared.FileInformation>(seed.Files);

            if (string.IsNullOrWhiteSpace(process.DefinitionId))
                throw new InvalidOperationException("[AppSeedImporter] 种子 process 缺少 DefinitionId");

            var db = scopedServices.GetRequiredService<DataDbContext>();

            // 幂等守卫：库里已有同 DefinitionId 的流程 ⇒ 视为已导入（上次提交了但标记没写成）
            var existing = await db.Set<Process>().AnyAsync(p => p.DefinitionId == process.DefinitionId, ct);
            if (existing)
            {
                await WriteAppliedAsync(seedDir, seed, logger);
                logger?.LogWarning("[AppSeedImporter] 库里已有流程 {DefId}，跳过导入并补写 .applied。", process.DefinitionId);
                return;
            }

            await using var tx = await db.Database.BeginTransactionAsync(ct);

            // 1) 流程行（含 PlugVariables —— EF 按关系导航自动补 PlugId；Id 重置由库分配）
            process.Id = null;
            if (process.PlugVariables is { Count: > 0 })
            {
                foreach (var v in process.PlugVariables)
                {
                    v.Id = null;
                    v.PlugId = null;
                }
            }
            db.Set<Process>().Add(process);
            await db.SaveChangesAsync(ct);

            // 2) 设计 PDZ（Id 重置；其子集合由下列两张表显式写入，避免重复挂接）
            zone.Id = 0;
            zone.PlugDatas = null;
            zone.PDZVariables = null;
            zone.PlugVariableDatas = null;
            zone.PlugStatusDatas = null;
            zone.ActionDatas = null;
            zone.ActionVariableDatas = null;
            zone.DataFlowDatas = null;
            db.Set<PlugDataZone>().Add(zone);
            await db.SaveChangesAsync(ct);

            // 3) 节点配置 + 参数模板（挂到新 zone.Id；主键重置为 null 由库分配 —— 可空主键的哨兵是 null，不是 0）
            foreach (var pd in plugDatas)
            {
                pd.Id = null;
                pd.PlugDataZoneId = zone.Id;
                pd.PlugDataZone = null;
                db.Set<PlugData>().Add(pd);
            }
            foreach (var v in pdzVariables)
            {
                v.Id = null;
                v.PlugDataZoneId = zone.Id;
                v.PlugDataZone = null;
                db.Set<PDZVariable>().Add(v);
            }

            // 4) Tools（M3-2）+ 同机工位行（M3-3）：主键重置由库分配
            foreach (var t in tools)
            {
                t.Id = null;
                db.Set<ToolEntity>().Add(t);
            }
            foreach (var s in stations)
            {
                s.Id = null;
                db.Set<StationEntity>().Add(s);
            }

            // 5) 文件资产登记行（M3-4）：FileInformation.Id 是非空 int 主键 ⇒ 0 = 由库分配
            foreach (var f in files)
            {
                f.Id = 0;
                db.Set<CJ.Plug.Models.Shared.FileInformation>().Add(f);
            }
            await db.SaveChangesAsync(ct);

            await tx.CommitAsync(ct);
            await WriteAppliedAsync(seedDir, seed, logger);

            logger?.LogInformation("[AppSeedImporter] 导入完成：流程 {DefId}（{Name}），设计 PDZ {Pdz}（Id={ZoneId}），PlugDatas {Pd}，PDZVariable {Pv}，Tools {Tools}，Stations {Stations}。",
                process.DefinitionId, process.Name, zone.PDZId, zone.Id, plugDatas.Count, pdzVariables.Count, tools.Count, stations.Count);
        }

        private static List<T> ReadList<T>(JsonElement element)
            => element.ValueKind == JsonValueKind.Array
                ? element.Deserialize<List<T>>(ReadOptions) ?? new List<T>()
                : new List<T>();

        private static async Task WriteAppliedAsync(string seedDir, SeedFile seed, ILogger? logger)
        {
            try
            {
                var text = $"appliedAt={DateTimeOffset.Now:yyyy-MM-ddTHH:mm:sszzz};appId={seed.AppId};processDefinitionId={seed.ProcessDefinitionId}";
                await File.WriteAllTextAsync(Path.Combine(seedDir, AppliedFileName), text);
            }
            catch (Exception ex)
            {
                // 标记写失败不退已提交的数据；下次启动靠「库里已有同 DefinitionId 流程」幂等守卫兜住
                logger?.LogWarning(ex, "[AppSeedImporter] 写 .applied 标记失败（数据已入库，重启后会按幂等守卫跳过）。");
            }
        }

        /// <summary>seed.json 的读取壳（Process/DesignZone/PlugDatas/PdzVariables 按 JsonElement 分段落反序列化）。</summary>
        private sealed class SeedFile
        {
            public int SeedVersion { get; set; }
            public string? AppId { get; set; }
            public string? AppName { get; set; }
            public string? Version { get; set; }
            public string? ProcessDefinitionId { get; set; }
            public string? DesignPdzId { get; set; }
            public string? SnapshotHash { get; set; }
            public JsonElement Process { get; set; }
            public JsonElement DesignZone { get; set; }
            public JsonElement PlugDatas { get; set; }
            public JsonElement PdzVariables { get; set; }
            public JsonElement Tools { get; set; }
            public JsonElement Stations { get; set; }
            public JsonElement Files { get; set; }
        }
    }
}
