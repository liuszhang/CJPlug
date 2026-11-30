using System;
using System.IO;

namespace CJ.Plug.Models.DbContexts
{
    /// <summary>
    /// D4 = C（2026-11-30）：CJPlug 业务库「数据根」解析与 SQLite 连接串重定位。
    /// </summary>
    /// <remarks>
    /// <para>旧口径把 <c>../../main.db</c> 写死在 appsettings.json 的连接串里，再由
    /// <c>WebHostStartup</c> 把 <c>AppContext.BaseDirectory</c> 拼到 <c>Data Source=</c> 前面：
    /// 相对上溯 + cwd 双重依赖。默认 bin 形态下（cwd = bin/Release/net10.0）库落到
    /// <c>CJPlug.Server/bin/</c> —— 新建一整套空库，现场数据「看起来全没了」；
    /// Windows SCM 服务态 cwd = %SystemRoot%\System32 时更会落 <c>C:\main.db</c>（10-31 方案 §390）。</para>
    /// <para>新口径：连接串只写<b>裸文件名</b>（main.db / main-elsa.db），由本类统一重定位到
    /// 绝对路径的数据根。数据根来源 <c>Data:Root</c>（环境变量 <c>Data__Root</c>），
    /// 未配置时默认 <c>AppContext.BaseDirectory</c>（产物目录，绝对路径，消除 cwd 漂移）。</para>
    /// <para>⚠ 面向用户的数据路径必须显式决策：代码<b>不</b>自动指向 02.Publish、<b>不</b>搬库、
    /// <b>不</b> checkpoint。要复用现场旧库，由用户显式填 Data:Root 或注入 Data__Root。
    /// 口径照搬 CJOntology.Web/Startup/DataRootRelocator.RelocateSqliteConnectionString，
    /// 差异见《统一默认生成目录与废弃 Publish 布局方案》§10.2。</para>
    /// </remarks>
    public static class PlugDataRoot
    {
        /// <summary>配置键：数据根。</summary>
        public const string ConfigKey = "Data:Root";

        private const string EnvKey = "Data__Root";
        private const string DataSourcePrefix = "Data Source=";

        private static string? _injected;

        /// <summary>
        /// 由唯一宿主在 <c>WebApplication.CreateBuilder</c> + <c>AddServiceDefaults</c> 之后、
        /// 任何 DI 注册之前注入已合并全部 provider 的 <c>Data:Root</c> 值（可为 null/空）。
        /// 这样走 IConfiguration 的链与走静态文件读取的 <see cref="DbConnectionString"/> 链拿到同一个根。
        /// </summary>
        public static void Set(string? root) => _injected = root;

        /// <summary>解析数据根绝对路径：宿主注入 &gt; 环境变量 &gt; AppContext.BaseDirectory。</summary>
        public static string Resolve()
        {
            var raw = !string.IsNullOrWhiteSpace(_injected)
                ? _injected
                : Environment.GetEnvironmentVariable(EnvKey);

            if (string.IsNullOrWhiteSpace(raw))
                return AppContext.BaseDirectory.TrimEnd(
                    Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            // 支持 %ProgramData% / %LOCALAPPDATA% 等安装器惯用写法
            var expanded = Environment.ExpandEnvironmentVariables(raw.Trim());
            // 相对值也基于 AppContext.BaseDirectory 解析，不依赖 cwd（消除服务态 cwd 漂移）
            return Path.IsPathRooted(expanded)
                ? Path.GetFullPath(expanded)
                : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, expanded));
        }

        /// <summary>
        /// 把 SQLite 连接串 <c>Data Source=</c> 后的相对文件名拼到数据根下。
        /// 已是绝对路径、内存库（:memory:）或非 SQLite 串（PG / SqlServer）原样返回。
        /// </summary>
        public static string Relocate(string? connectionString)
        {
            if (string.IsNullOrWhiteSpace(connectionString)) return connectionString ?? string.Empty;

            var idx = connectionString.IndexOf(DataSourcePrefix, StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return connectionString;

            var valueStart = idx + DataSourcePrefix.Length;
            var semi = connectionString.IndexOf(';', valueStart);
            var value = (semi < 0 ? connectionString[valueStart..] : connectionString[valueStart..semi]).Trim();

            if (value.Length == 0
                || value.StartsWith(":", StringComparison.Ordinal)   // :memory: / file: URI
                || Path.IsPathRooted(value))
                return connectionString;

            var absolute = Path.Combine(Resolve(), value);
            var tail = semi < 0 ? string.Empty : connectionString[semi..];
            return connectionString[..valueStart] + absolute + tail;
        }
    }
}
