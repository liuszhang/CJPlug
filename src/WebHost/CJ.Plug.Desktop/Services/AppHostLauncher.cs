using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using Microsoft.Extensions.Logging;

namespace CJ.Plug.Desktop.Services;

public class AppHostLauncher : IDisposable
{
    private const string DashboardUrl = "http://localhost:15288";
    // 2026-10-29《Aspire 编排壳迁移 CJCore》：项目已迁至 CJCore/src/Apps，程序集随之改名。
    private const string DllName = "CJCore.AspireHost.AppHost.dll";
    private const int ReadyTimeoutSeconds = 30;

    // ── AppHost DLL 定位（2026-12-12 D10 = B 重写）──────────────────────────────────────
    // 桌面端载荷已压平为 <安装根>\CJ.Plug.Desktop\，不能再写死"上溯三级"。
    // 现按「显式覆盖 → 逐级向上探测安装根 → 开发仓回退」三档定位，层级再变也不会失效。
    private const string AppHostDirName = "CJCore.AspireHost.AppHost";
    private const string AppHostTfm = "net10.0";
    private const string ExplicitPathEnvVar = "CJPLUG_APPHOST_DLL";
    private const int MaxInstallRootProbeLevels = 6;
    private const int MaxRepoRootProbeLevels = 12;
    private static readonly string[] ProbeConfigurations = { "Release", "Debug" };

    private readonly ILogger<AppHostLauncher> _logger;
    private readonly StringBuilder _outputBuffer = new();
    private Process? _process;
    private bool _ownsProcess;
    private bool _disposed;

    /// <summary>AppHost 进程输出一行时触发（stdout 或 stderr）。</summary>
    public event Action<string>? OutputReceived;

    /// <summary>AppHost 进程是否正在运行（包括外部已有实例）。</summary>
    public bool IsRunning => (_process != null && !_process.HasExited) || _externalInstanceDetected;

    /// <summary>当前 AppHost 是否为本程序启动（false 表示是外部已有实例）。</summary>
    public bool OwnsProcess => _ownsProcess;

    private volatile bool _externalInstanceDetected;

    public AppHostLauncher(ILogger<AppHostLauncher> logger)
    {
        _logger = logger;
    }

    /// <summary>
    /// 启动 AppHost 子进程并等待 Dashboard 就绪。
    /// 如果外部已有 AppHost 实例在运行，则跳过启动，直接复用。
    /// </summary>
    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        // 先清除陈旧的外部实例标记，再重新检测
        _externalInstanceDetected = false;

        // 检查是否已有外部 AppHost 在运行（避免端口冲突）
        if (await IsDashboardReachableAsync(cancellationToken))
        {
            _logger.LogInformation("检测到 AppHost 已在运行 ({Url})，跳过启动", DashboardUrl);
            _externalInstanceDetected = true;
            _ownsProcess = false;
            OutputReceived?.Invoke("[INFO] 检测到 AppHost 服务已在运行，直接复用现有实例。");
            return;
        }

        var dllPath = FindAppHostDll();
        if (dllPath == null)
        {
            _logger.LogError("未能找到 {DllName}，请确认 AppHost 已随包安装（或已编译）", DllName);
            throw new FileNotFoundException(
                $"找不到 {DllName}。已按「{ExplicitPathEnvVar} 环境变量 → 自 {AppDomain.CurrentDomain.BaseDirectory} 逐级向上探测 " +
                $"{AppHostDirName}\\（平铺）与 {AppHostDirName}\\<Cfg>\\{AppHostTfm}\\（历史） → " +
                $"开发仓 CJCore\\src\\Apps\\...\\bin\\<Cfg>\\{AppHostTfm}\\」三档查找均未命中。");
        }

        _logger.LogInformation("启动 AppHost 进程: {DllPath}", dllPath);

        var psi = new ProcessStartInfo
        {
            FileName = "dotnet",
            Arguments = $"\"{dllPath}\" --no-elevate",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        _process = Process.Start(psi);
        if (_process == null)
        {
            _logger.LogError("无法启动 AppHost 进程");
            throw new InvalidOperationException("无法启动 AppHost 进程。");
        }

        _ownsProcess = true;

        // 后台读取输出流，避免子进程输出缓冲区满导致阻塞
        _ = Task.Run(() => ReadOutputStream(_process.StandardOutput), cancellationToken);
        _ = Task.Run(() => ReadErrorStream(_process.StandardError), cancellationToken);

        await WaitForAppHostReady(cancellationToken);
    }

    /// <summary>
    /// 快速 ping Dashboard URL，检查是否已有 AppHost 实例在运行。
    /// </summary>
    private static async Task<bool> IsDashboardReachableAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
            var response = await httpClient.GetAsync(DashboardUrl, cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// 轮询 Dashboard URL 直到返回 200，超时 30 秒。
    /// </summary>
    private async Task WaitForAppHostReady(CancellationToken cancellationToken)
    {
        using var httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
        var sw = Stopwatch.StartNew();
        var timeout = TimeSpan.FromSeconds(ReadyTimeoutSeconds);
        bool processExitedClean = false;

        while (sw.Elapsed < timeout)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!processExitedClean && _process?.HasExited == true)
            {
                if (_process.ExitCode == 0)
                {
                    // 进程以退出码 0 退出，可能是 UAC 提权后启动了新进程。
                    // 不立即报错，继续轮询 Dashboard 看新进程是否启动成功。
                    _logger.LogWarning("AppHost 进程以退出码 0 退出（可能是 UAC 提权），继续等待 Dashboard...");
                    processExitedClean = true;
                }
                else
                {
                    _logger.LogError("AppHost 进程已退出，退出码: {ExitCode}", _process.ExitCode);
                    throw new InvalidOperationException($"AppHost 进程意外退出，退出码: {_process.ExitCode}");
                }
            }

            try
            {
                var response = await httpClient.GetAsync(DashboardUrl, cancellationToken);
                if (response.IsSuccessStatusCode)
                {
                    _logger.LogInformation("AppHost Dashboard 已就绪 (耗时 {Elapsed}ms)", sw.ElapsedMilliseconds);
                    if (processExitedClean)
                    {
                        // UAC 提权场景：原进程已退出，Dashboard 由新进程提供，标记为外部实例
                        _externalInstanceDetected = true;
                        _ownsProcess = false;
                        OutputReceived?.Invoke("[INFO] AppHost 已通过 UAC 提权启动，复用提权后的实例。");
                    }
                    return;
                }
            }
            catch
            {
                // 忽略连接失败，继续轮询
            }

            await Task.Delay(500, cancellationToken);
        }

        if (processExitedClean)
        {
            throw new InvalidOperationException(
                "AppHost 进程退出后 Dashboard 未能启动。请以管理员身份运行本程序，或确认 AppHost 能正常启动。");
        }

        throw new TimeoutException($"等待 AppHost Dashboard 就绪超时 ({ReadyTimeoutSeconds} 秒)。");
    }

    /// <summary>
    /// 返回自 AppHostLauncher 创建以来缓冲的全部控制台输出文本。
    /// </summary>
    public string GetBufferedOutput() => _outputBuffer.ToString();

    /// <summary>
    /// 重启 AppHost 进程：先 Stop 再 Start。
    /// </summary>
    public async Task RestartAsync(CancellationToken cancellationToken = default)
    {
        await StopAsync();
        await StartAsync(cancellationToken);
    }

    /// <summary>
    /// 停止 AppHost 进程（本程序启动的或外部已有实例）。
    /// </summary>
    public async Task StopAsync()
    {
        if (_process != null && !_process.HasExited)
        {
            _logger.LogInformation("正在关闭 AppHost 进程树 (PID: {Pid})...", _process.Id);
            try
            {
                _process.Kill(entireProcessTree: true);
                await Task.Run(() => _process.WaitForExit(10000));
                _logger.LogInformation(_process.HasExited
                    ? "AppHost 进程树已终止"
                    : "AppHost 进程树终止等待超时");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "终止 AppHost 进程树时发生错误");
            }
            finally
            {
                _process?.Dispose();
                _process = null;
            }
        }
        else if (_externalInstanceDetected)
        {
            // 外部实例：通过端口反查进程 PID 并终止
            _logger.LogInformation("正在终止外部 AppHost 实例 (端口 {Port})...", 15288);
            try
            {
                await KillProcessByPortAsync(15288);
                OutputReceived?.Invoke("[INFO] 外部 AppHost 实例已停止。");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "终止外部 AppHost 实例时发生错误");
                OutputReceived?.Invoke($"[ERROR] 终止外部 AppHost 失败: {ex.Message}");
            }
        }

        _externalInstanceDetected = false;
        _ownsProcess = false;
    }

    /// <summary>
    /// 强制停止所有 CJPlug 服务端口上的残留进程。
    /// 遍历 AppHost 中定义的全部服务端口，逐一反查并终止占用进程。
    /// </summary>
    public async Task ForceStopAllPortsAsync()
    {
        // AppHost.cs 中定义的所有服务端口。
        // 2026-10-29 第一轮：8686 / 8687 / 5001 / 3001 由 apiservice **一个进程**监听，端口集合不变。
        // 2026-10-29 第二轮（C 档 + 单端口）：主服务端只剩 5066，上面四个端口不再被监听。
        //   ⚠ 刻意**保留**旧端口在探测清单里：本清单用于清理「升级残留的旧版进程」，
        //     客户机从旧版本升级时，旧的 apiservice 可能还占着 8686/8687/5001/3001，
        //     不清理会导致 5066 起来了但旧进程继续抢库。清完即止，不影响新版本。
        int[] allPorts = [15288, 19275, 19276, 8686, 8687, 7660, 5001, 5066, 3001, 6274];

        foreach (var port in allPorts)
        {
            try
            {
                await KillProcessByPortAsync(port);
                OutputReceived?.Invoke($"[INFO] 端口 {port} 残留进程已强制终止。");
            }
            catch (InvalidOperationException)
            {
                // 该端口无残留进程，跳过
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "强制终止端口 {Port} 进程时发生错误", port);
                OutputReceived?.Invoke($"[WARN] 端口 {port} 终止失败: {ex.Message}");
            }
        }

        _externalInstanceDetected = false;
        _ownsProcess = false;
    }

    /// <summary>
    /// 根据端口号反查占用进程并强制终止（Windows: netstat）。
    /// </summary>
    private static async Task KillProcessByPortAsync(int port)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = $"/c netstat -ano | findstr :{port}",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            StandardOutputEncoding = Encoding.UTF8
        };

        using var netstatProc = Process.Start(psi);
        if (netstatProc == null)
            throw new InvalidOperationException("无法启动 netstat 查询进程。");

        var output = await netstatProc.StandardOutput.ReadToEndAsync();
        await netstatProc.WaitForExitAsync();

        if (string.IsNullOrWhiteSpace(output))
            throw new InvalidOperationException($"未找到占用端口 {port} 的进程。");

        // 解析 netstat 输出: "  TCP    0.0.0.0:15288    ...    LISTENING       12345"
        var lines = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        foreach (var line in lines)
        {
            if (!line.Contains("LISTENING"))
                continue;

            var parts = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 5)
                continue;

            var pidStr = parts[^1]; // 最后一列是 PID
            if (int.TryParse(pidStr, out var pid) && pid > 0)
            {
                try
                {
                    using var targetProc = Process.GetProcessById(pid);
                    targetProc.Kill(entireProcessTree: true);
                    await Task.Run(() => targetProc.WaitForExit(10000));
                    return; // 找到并终止后退出
                }
                catch (ArgumentException)
                {
                    // 进程已退出，继续检查下一行
                    continue;
                }
            }
        }

        throw new InvalidOperationException($"未能终止占用端口 {port} 的进程。");
    }

    /// <summary>
    /// 按优先级自动探测 AppHost DLL 路径。
    /// ① <b>显式覆盖</b>：环境变量 <c>CJPLUG_APPHOST_DLL</c> 指向 dll（绝对路径）—— 非标布局/现场排障用；
    ///    指向不存在的文件时只告警并继续自动探测（不静默失败）。
    /// ② <b>安装形态</b>（2026-12-12 D10 = B / D11 = A）：自 <see cref="AppDomain.CurrentDomain.BaseDirectory"/>
    ///    逐级向上（最多 <see cref="MaxInstallRootProbeLevels"/> 级）探测两种形状，最近的祖先优先：
    ///    · 平铺（D11 = A）：<c>&lt;dir&gt;\CJCore.AspireHost.AppHost\CJCore.AspireHost.AppHost.dll</c>
    ///    · 历史：<c>&lt;dir&gt;\CJCore.AspireHost.AppHost\&lt;Cfg&gt;\net10.0\CJCore.AspireHost.AppHost.dll</c>
    ///    桌面端载荷已压平为 <c>&lt;根&gt;\CJ.Plug.Desktop\</c>（上溯 1 级即根），
    ///    旧实现写死"上溯三级"，压平后必然找不到 AppHost ⇒ 直接抛「找不到 dll，请先编译」。
    ///    改为逐级探测后，载荷层级再变（压平/加深）都不需要再改这里。
    /// ③ <b>开发仓回退</b>：向上找同时含 <c>CJCore</c> 与 <c>CJPlug</c> 的多仓根，
    ///    取 <c>CJCore\src\Apps\CJCore.AspireHost.AppHost\bin\&lt;Cfg&gt;\net10.0\</c>。
    ///    （旧实现以「同时存在 src 与 02.Publish」为项目根标志，02.Publish 已于 2026-11-30 删除 ⇒ 该标志恒不成立，
    ///     开发态 <c>dotnet run</c> 同样会落到错误的兜底目录，故一并换掉。）
    /// </summary>
    private string? FindAppHostDll()
    {
        var baseDir = AppDomain.CurrentDomain.BaseDirectory;

        // ① 显式覆盖
        var explicitPath = Environment.GetEnvironmentVariable(ExplicitPathEnvVar);
        if (!string.IsNullOrWhiteSpace(explicitPath))
        {
            var full = Path.GetFullPath(explicitPath.Trim().Trim('"'));
            if (File.Exists(full))
            {
                _logger.LogInformation("按 {EnvVar} 指定 AppHost DLL: {Path}", ExplicitPathEnvVar, full);
                return full;
            }
            _logger.LogWarning("{EnvVar} 指向的文件不存在，继续自动探测：{Path}", ExplicitPathEnvVar, full);
        }

        // ② 安装形态：逐级向上探测安装根（最近的祖先优先；每级先试平铺、再试历史 <Cfg>\net10.0）
        foreach (var root in EnumerateAncestors(baseDir, MaxInstallRootProbeLevels))
        {
            var candidates = new List<string>
            {
                // 平铺（D11 = A）：<根>\CJCore.AspireHost.AppHost\<dll>
                Path.GetFullPath(Path.Combine(root, AppHostDirName, DllName)),
            };
            // 历史形态：<根>\CJCore.AspireHost.AppHost\<Cfg>\net10.0\<dll>
            candidates.AddRange(ProbeConfigurations.Select(cfg =>
                Path.GetFullPath(Path.Combine(root, AppHostDirName, cfg, AppHostTfm, DllName))));

            foreach (var candidate in candidates)
            {
                _logger.LogDebug("探测 AppHost DLL（安装形态）: {Path}", candidate);
                if (File.Exists(candidate))
                {
                    _logger.LogInformation("找到 AppHost DLL（安装形态）: {Path}", candidate);
                    return candidate;
                }
            }
        }

        // ③ 开发仓回退（跨仓：<多仓根>/CJCore/src/Apps/...）
        var repoRoot = FindMultiRepoRoot(baseDir);
        if (repoRoot != null)
        {
            foreach (var cfg in ProbeConfigurations)
            {
                var candidate = Path.GetFullPath(Path.Combine(
                    repoRoot, "CJCore", "src", "Apps", AppHostDirName, "bin", cfg, AppHostTfm, DllName));
                _logger.LogDebug("探测 AppHost DLL（开发仓）: {Path}", candidate);
                if (File.Exists(candidate))
                {
                    _logger.LogInformation("找到 AppHost DLL（开发仓）: {Path}", candidate);
                    return candidate;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// 自 <paramref name="startDir"/> 起逐级向上枚举祖先目录（含起点本身），最多 <paramref name="maxLevels"/> 级。
    /// 到达盘根/UNC 根即停。
    /// </summary>
    private static IEnumerable<string> EnumerateAncestors(string startDir, int maxLevels)
    {
        var dir = Path.GetFullPath(startDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));

        for (var level = 0; level <= maxLevels && !string.IsNullOrEmpty(dir); level++)
        {
            yield return dir;

            var parent = Path.GetDirectoryName(dir);
            if (string.IsNullOrEmpty(parent) || string.Equals(parent, dir, StringComparison.OrdinalIgnoreCase))
            {
                yield break;
            }

            dir = parent;
        }
    }

    /// <summary>
    /// 向上查找多仓根（同时存在 CJCore 与 CJPlug 子目录）。
    /// 找不到返回 null —— 调用方按"非开发仓"处理，不得拿兜底目录充数（旧实现正是这么错的）。
    /// </summary>
    private static string? FindMultiRepoRoot(string startDir)
    {
        foreach (var dir in EnumerateAncestors(startDir, MaxRepoRootProbeLevels))
        {
            if (Directory.Exists(Path.Combine(dir, "CJCore")) &&
                Directory.Exists(Path.Combine(dir, "CJPlug")))
            {
                return dir;
            }
        }

        return null;
    }

        
    

    private void ReadOutputStream(StreamReader reader)
    {
        try
        {
            while (reader.ReadLine() is { } line)
            {
                _logger.LogInformation("[AppHost] {Line}", line);
                _outputBuffer.AppendLine(line);
                OutputReceived?.Invoke(line);
            }
        }
        catch (ObjectDisposedException) { }
        catch (IOException) { }
    }

    private void ReadErrorStream(StreamReader reader)
    {
        try
        {
            while (reader.ReadLine() is { } line)
            {
                _logger.LogError("[AppHost:ERR] {Line}", line);
                _outputBuffer.AppendLine(line);
                OutputReceived?.Invoke(line);
            }
        }
        catch (ObjectDisposedException) { }
        catch (IOException) { }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        try
        {
            if (_process is { HasExited: false })
            {
                _logger.LogInformation("Dispose 中终止 AppHost 进程树 (PID: {Pid})", _process.Id);
                _process.Kill(entireProcessTree: true);
                _process.WaitForExit(5000);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Dispose 中终止 AppHost 进程树时发生错误");
        }

        _process?.Dispose();
        _process = null;
    }
}
