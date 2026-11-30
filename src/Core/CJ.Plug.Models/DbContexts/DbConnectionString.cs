using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace CJ.Plug.Models.DbContexts
{
    public class DbConnectionString
    {
        private static string? _connectionString;
        private static string? _dbType;

        public static string ConnectionString
        {
            get
            {
                if (_connectionString != null)
                    return _connectionString;

                _connectionString = ReadFromConfig();
                return _connectionString;
            }
        }

        public static string DbType
        {
            get
            {
                if (_dbType != null)
                    return _dbType;

                _dbType = ReadDbTypeFromConfig();
                return _dbType;
            }
        }

        private static string? FindConfigPath()
        {
            // 2026-11-30（统一默认生成目录，D3=B）：appsettings.json 由构建复制到 BaseDirectory，
            // 优先读执行目录下这一份（唯一真源）。旧的「必须同时存在 src + 02.Publish 才认仓库根」
            // 判据与上溯三级的发布包候选全部退役 —— 默认 bin 形态下它们永远不命中，只会静默
            // 回落到硬编码默认连接串。保留「上溯找 src 源码目录」作为 VS 调试兜底。
            var baseDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var localPath = Path.Combine(baseDir, "appsettings.json");
            if (File.Exists(localPath)) return localPath;

            var dir = Path.GetFullPath(baseDir);
            while (dir != null)
            {
                if (Directory.Exists(Path.Combine(dir, "src")))
                {
                    var srcPath = Path.Combine(dir, "src", "PlugApiServer", "CJ.Plug.ApiServer", "appsettings.json");
                    if (File.Exists(srcPath)) return srcPath;
                }
                var parent = Path.GetDirectoryName(dir);
                if (parent == dir) break;
                dir = parent;
            }
            return null;
        }

        private static string ReadFromConfig()
        {
            // D4 = C（2026-11-30）：appsettings 里连接串只写**裸文件名**，由 PlugDataRoot
            // 统一重定位到 Data:Root 数据根（未配置回落 AppContext.BaseDirectory）。
            // 返回值已是绝对路径，WebHostStartup 不得再对 "Data Source=" 做二次拼接
            // （旧实现正是二次拼 BaseDirectory + ../../ 把库落到 CJPlug.Server/bin/）。
            const string fallback = "Data Source=main.db;Cache=Shared;";
            try
            {
                var configPath = FindConfigPath();
                if (configPath == null || !File.Exists(configPath))
                    return PlugDataRoot.Relocate(fallback);

                var json = File.ReadAllText(configPath);
                using var doc = JsonDocument.Parse(json);

                if (doc.RootElement.TryGetProperty("ConnectionStrings", out var connStr) &&
                    connStr.TryGetProperty("PlugDb", out var plugDb))
                {
                    var val = plugDb.GetString();
                    if (!string.IsNullOrWhiteSpace(val))
                        return PlugDataRoot.Relocate(val);
                }
            }
            catch
            {
                // fall through to default
            }

            return PlugDataRoot.Relocate(fallback);
        }

        private static string ReadDbTypeFromConfig()
        {
            try
            {
                var configPath = FindConfigPath();
                if (configPath == null || !File.Exists(configPath))
                    return "SQLite";

                var json = File.ReadAllText(configPath);
                using var doc = JsonDocument.Parse(json);

                if (doc.RootElement.TryGetProperty("DatabaseConfig", out var dbConfig) &&
                    dbConfig.TryGetProperty("DbType", out var dbTypeElem))
                {
                    var val = dbTypeElem.GetString();
                    if (!string.IsNullOrWhiteSpace(val))
                        return val;
                }
            }
            catch
            {
                // fall through to default
            }

            return "SQLite";
        }
    }
}
