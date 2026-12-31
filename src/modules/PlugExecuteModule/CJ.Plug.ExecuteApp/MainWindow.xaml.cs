using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Text.Json;
using System.Windows;
using Microsoft.Web.WebView2.Core;

namespace CJ.Plug.ExecuteApp;

/// <summary>
/// 插头执行独立窗口 —— 通过 WebView2 加载 PlugExecuteStandalone 页面。
///
/// <para><b>用法</b>：<c>CJ.Plug.ExecuteApp.exe [baseUrl] &lt;PlugDefinitionId&gt; [JobDefinitionId] [--ticket=code]</c></para>
/// <list type="bullet">
/// <item>例 1（主入口）：<c>CJ.Plug.ExecuteApp.exe "http://host:5066" P100 --ticket=AbC…</c></item>
/// <item>例 2（手工调试）：<c>CJ.Plug.ExecuteApp.exe http://localhost:5066 P100</c> —— 无票据，落到登录页手工登录</item>
/// </list>
///
/// <para><b>为什么需要 --ticket（P5.9 / D-P5-7）</b>：WebView2 是**空白 cookie 容器**，不像用户浏览器带着
/// 登录态，直接 Navigate 到 <c>/process/{id}/execute</c> 必然 302 登录页。服务端用 CJCore 的一次性换票码
/// （<c>CJCoreEmbedTicketStore</c>，60 秒 / 单次 / 192 位随机）把当前用户的 AT 换成一个短码，本进程先导航到
/// <c>/{prefix}/embed-cookie?code=…</c>——该端点验码后签发 <c>.ThreeRole.Auth</c> + <c>.ThreeRole.Token</c>
/// 两枚 Cookie 并 302 到目标页，页面即带完整身份渲染。</para>
///
/// <para><b>为什么不在本进程手工注入 Cookie</b>：<c>.ThreeRole.Auth</c> 是 ASP.NET Core **加密票据**，
/// 客户端无从构造合法值；<c>CookieManager.CreateCookie</c> 也设不了 HttpOnly/SameSite/过期语义。
/// 换票码让服务端按 <c>HttpContext</c> 正确判定 Secure 等属性，是唯一正解。</para>
/// </summary>
public partial class MainWindow : Window
{
    /// <summary>CJCore 认证基座的端点组前缀（= CJCoreAuthOptions.GroupPrefix）。</summary>
    private const string AuthEndpointPrefix = "api/three-role/account";

    private string? _baseUrl;
    private string? _plugDefinitionId;
    private string? _jobDefinitionId;
    private string? _appName;

    /// <summary>完整包（mode=full）：壳负责拉起同包内的本机宿主 CJPlug.Server（5066）。</summary>
    private bool _isFullMode;
    private int _port = 5066;
    private string _dataRoot = "Data";
    private Process? _hostProcess;

    /// <summary>完整包清单 closure.needsStation=true ⇒ 先拉起同机工位（7660）。</summary>
    private bool _needsStation;
    private Process? _stationProcess;

    /// <summary>一次性换票码（服务端签发，60 秒内单次有效）。缺失时降级为直连执行页（→ 登录页）。</summary>
    private string? _ticket;

    public MainWindow()
    {
        InitializeComponent();
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        ParseCommandLineArgs();
        ApplyManifest();

        if (string.IsNullOrEmpty(_plugDefinitionId))
        {
            MessageBox.Show(
                "缺少必要参数 PlugDefinitionId（命令行或同目录 app.manifest.json 均未提供）。\n" +
                "用法: CJ.Plug.ExecuteApp.exe [baseUrl] <PlugDefinitionId> [JobDefinitionId] [--ticket=code]",
                "参数错误",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Application.Current.Shutdown();
            return;
        }

        // 完整包（M2-C）：先拉起本机宿主（5066，应用模式），就绪后再开 WebView。
        if (_isFullMode && !await TryStartLocalHostAsync())
        {
            Application.Current.Shutdown();
            return;
        }

        await InitializeWebViewAsync();
    }

    private void ParseCommandLineArgs()
    {
        var args = Environment.GetCommandLineArgs();

        // ⚠ 必须先摘具名参数（--xxx=yyy）再做位置解析：否则 --ticket=xxx 会被当成 PlugDefinitionId 或
        //    JobDefinitionId 吞掉，表现为「窗口打开的是登录页」而看不出参数错在哪。
        var userArgs = new List<string>();
        foreach (var raw in args.Skip(1))
        {
            if (raw.StartsWith("--ticket=", StringComparison.OrdinalIgnoreCase))
            {
                _ticket = raw["--ticket=".Length..];
            }
            else if (raw.StartsWith("--", StringComparison.Ordinal))
            {
                // 未知具名参数：忽略，不参与位置解析
            }
            else
            {
                userArgs.Add(raw);
            }
        }

        // 尝试自动检测 baseUrl（如果第一个位置参数看起来像 URL）
        if (userArgs.Count >= 1 && IsUrl(userArgs[0]))
        {
            _baseUrl = userArgs[0].TrimEnd('/');
            userArgs.RemoveAt(0);
        }

        if (userArgs.Count >= 1)
            _plugDefinitionId = userArgs[0];

        if (userArgs.Count >= 2)
            _jobDefinitionId = userArgs[1];
    }

    private static bool IsUrl(string input)
        => input.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
        || input.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 读取同目录 <c>app.manifest.json</c>（「发布为独立应用」产物；《（进行中）CJPlug流程发布独立应用方案-20261231》§3.2）。
    /// 轻量包（mode=lite）双击即用：由清单向 serviceUrl / processDefinitionId 取值。
    /// 命令行参数优先（先解析、清单只补缺），故原有 <c>exe baseUrl id --ticket=</c> 用法不受影响。
    /// 清单损坏或缺字段时静默回退命令行路径（由上面的参数校验兜底报错）。
    /// </summary>
    private void ApplyManifest()
    {
        try
        {
            var manifestPath = Path.Combine(AppContext.BaseDirectory, "app.manifest.json");
            if (!File.Exists(manifestPath)) return;

            using var doc = JsonDocument.Parse(File.ReadAllText(manifestPath));
            var root = doc.RootElement;

            string? GetString(string name) =>
                root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
                    ? value.GetString()
                    : null;

            int? GetInt(string name) =>
                root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)
                    ? number
                    : null;

            var appName = GetString("appName");
            if (!string.IsNullOrWhiteSpace(appName)) _appName = appName;

            var mode = GetString("mode") ?? string.Empty;

            // 完整包（mode=full，M2-C）：端口 / 数据根由清单给；baseUrl 指本机。
            if (string.Equals(mode, "full", StringComparison.OrdinalIgnoreCase))
            {
                _isFullMode = true;
                var port = GetInt("port");
                if (port is > 0) _port = port.Value;
                var dataRoot = GetString("dataRoot");
                if (!string.IsNullOrWhiteSpace(dataRoot)) _dataRoot = dataRoot!.Trim();

                var fullDefinitionId = GetString("processDefinitionId");
                if (string.IsNullOrWhiteSpace(_plugDefinitionId) && !string.IsNullOrWhiteSpace(fullDefinitionId))
                    _plugDefinitionId = fullDefinitionId;

                if (root.TryGetProperty("closure", out var closure) && closure.ValueKind == JsonValueKind.Object
                    && closure.TryGetProperty("needsStation", out var needsStation)
                    && needsStation.ValueKind == JsonValueKind.True)
                {
                    _needsStation = true;
                }

                if (string.IsNullOrWhiteSpace(_baseUrl)) _baseUrl = $"http://localhost:{_port}";
                return;
            }

            if (!string.Equals(mode, "lite", StringComparison.OrdinalIgnoreCase)) return;

            var serviceUrl = GetString("serviceUrl");
            if (string.IsNullOrWhiteSpace(_baseUrl) && !string.IsNullOrWhiteSpace(serviceUrl))
                _baseUrl = serviceUrl.TrimEnd('/');

            var definitionId = GetString("processDefinitionId");
            if (string.IsNullOrWhiteSpace(_plugDefinitionId) && !string.IsNullOrWhiteSpace(definitionId))
                _plugDefinitionId = definitionId;
        }
        catch
        {
            // 清单不可解析：按无清单处理，命令行路径仍可工作。
        }
    }

    /// <summary>
    /// 完整包启动编排（M2-C）：拉起同包 <c>CJPlug.Server\CJPlug.Server.exe</c>（回退 <c>dotnet CJPlug.Server.dll</c>），
    /// 注入 <c>Data__Root</c>（包根 &lt;dataRoot&gt;）与 <c>CJPLUG_APP_MODE=full</c>（应用模式路由白名单），
    /// 等端口就绪再放行导航。端口已被占用 / 宿主缺失 → 明确弹窗并返回 false（不白屏、不半启动）。
    /// </summary>
    private async Task<bool> TryStartLocalHostAsync()
    {
        var hostDir = Path.Combine(AppContext.BaseDirectory, "CJPlug.Server");
        var hostExe = Path.Combine(hostDir, "CJPlug.Server.exe");
        var hostDll = Path.Combine(hostDir, "CJPlug.Server.dll");

        if (IsPortListening(_port))
        {
            MessageBox.Show(
                $"端口 {_port} 已被占用，无法启动本机服务。\n请关闭占用该端口的程序后重试。",
                "启动失败",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return false;
        }

        try
        {
            // 同机工位（M3-3）：needsStation=true 时先起 7660 工位服务（连本机 5066 主服务 /mainHub）。
            if (_needsStation && !await TryStartStationAsync())
            {
                return false;
            }

            var dataRootFull = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, _dataRoot));

            ProcessStartInfo psi;
            if (File.Exists(hostExe))
            {
                psi = new ProcessStartInfo { FileName = hostExe, WorkingDirectory = hostDir, UseShellExecute = false };
            }
            else if (File.Exists(hostDll))
            {
                psi = new ProcessStartInfo { FileName = "dotnet", Arguments = $"\"{hostDll}\"", WorkingDirectory = hostDir, UseShellExecute = false };
            }
            else
            {
                MessageBox.Show(
                    $"未找到本机服务端（{hostDir}）。\n完整包应包含 CJPlug.Server\\CJPlug.Server.exe，请确认 zip 解压完整。",
                    "启动失败",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                return false;
            }

            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.Environment["Data__Root"] = dataRootFull;
            psi.Environment["CJPLUG_APP_MODE"] = "full";
            // M3-4：文件资产根（PDZs 等）指向包内 Data\FileServer，与随包文件资产对上
            psi.Environment["CJPLUG_FILE_ROOT"] = Path.Combine(dataRootFull, "FileServer");

            _hostProcess = Process.Start(psi);
            if (_hostProcess == null)
            {
                MessageBox.Show("启动本机服务失败（进程未创建）。", "启动失败", MessageBoxButton.OK, MessageBoxImage.Error);
                return false;
            }

            // 等 5066 进入监听（最长 90 秒；宿主进程提前退出则立即失败）。
            var deadline = DateTime.UtcNow.AddSeconds(90);
            while (DateTime.UtcNow < deadline)
            {
                if (_hostProcess.HasExited)
                {
                    MessageBox.Show(
                        $"本机服务启动失败（退出码 {_hostProcess.ExitCode}）。\n日志目录：{Path.Combine(dataRootFull, "logs")}",
                        "启动失败",
                        MessageBoxButton.OK,
                        MessageBoxImage.Error);
                    return false;
                }
                if (IsPortListening(_port)) return true;
                await Task.Delay(300);
            }

            MessageBox.Show(
                $"等待本机服务启动超时（端口 {_port}）。\n日志目录：{Path.Combine(dataRootFull, "logs")}",
                "启动失败",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            return false;
        }
        catch (Exception ex)
        {
            MessageBox.Show("启动本机服务异常：" + ex.Message, "启动失败", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
    }

    /// <summary>本机工位端口（与 StationApiServer 默认契约 7660 一致）。</summary>
    private const int StationPort = 7660;

    /// <summary>
    /// 拉起同机工位（M3-3）：<c>&lt;包根&gt;\CJ.Plug.StationApiServer\CJ.Plug.StationApiServer.exe --port 7660</c>
    /// （回退 <c>dotnet …dll</c>），注入 <c>MAIN_SERVER_HOST=http://localhost:{_port}</c> 让工位连本机主服务的 /mainHub。
    /// 端口被占 / 载荷缺失 / 启动失败 ⇒ 弹窗并返回 false。
    /// </summary>
    private async Task<bool> TryStartStationAsync()
    {
        var stationDir = Path.Combine(AppContext.BaseDirectory, "CJ.Plug.StationApiServer");
        var stationExe = Path.Combine(stationDir, "CJ.Plug.StationApiServer.exe");
        var stationDll = Path.Combine(stationDir, "CJ.Plug.StationApiServer.dll");

        if (IsPortListening(StationPort))
        {
            MessageBox.Show(
                $"端口 {StationPort}（本机工位）已被占用，无法启动。\n请关闭占用该端口的程序后重试。",
                "启动失败",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return false;
        }

        try
        {
            ProcessStartInfo psi;
            if (File.Exists(stationExe))
            {
                psi = new ProcessStartInfo { FileName = stationExe, Arguments = $"--port {StationPort}", WorkingDirectory = stationDir };
            }
            else if (File.Exists(stationDll))
            {
                psi = new ProcessStartInfo { FileName = "dotnet", Arguments = $"\"{stationDll}\" --port {StationPort}", WorkingDirectory = stationDir };
            }
            else
            {
                MessageBox.Show(
                    $"未找到同机工位（{stationDir}）。\n本流程含图站类插件，完整包应包含 CJ.Plug.StationApiServer\\，请确认 zip 解压完整。",
                    "启动失败",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                return false;
            }

            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.Environment["MAIN_SERVER_HOST"] = $"http://localhost:{_port}";

            _stationProcess = Process.Start(psi);
            if (_stationProcess == null)
            {
                MessageBox.Show("启动同机工位失败（进程未创建）。", "启动失败", MessageBoxButton.OK, MessageBoxImage.Error);
                return false;
            }

            var deadline = DateTime.UtcNow.AddSeconds(60);
            while (DateTime.UtcNow < deadline)
            {
                if (_stationProcess.HasExited)
                {
                    MessageBox.Show(
                        $"同机工位启动失败（退出码 {_stationProcess.ExitCode}）。\n日志：{Path.Combine(stationDir, "StationLogs", "log.txt")}",
                        "启动失败",
                        MessageBoxButton.OK,
                        MessageBoxImage.Error);
                    return false;
                }
                if (IsPortListening(StationPort)) return true;
                await Task.Delay(300);
            }

            MessageBox.Show(
                $"等待同机工位启动超时（端口 {StationPort}）。\n日志：{Path.Combine(stationDir, "StationLogs", "log.txt")}",
                "启动失败",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            return false;
        }
        catch (Exception ex)
        {
            MessageBox.Show("启动同机工位异常：" + ex.Message, "启动失败", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
    }

    private static bool IsPortListening(int port)
    {
        try
        {
            using var client = new TcpClient();
            var task = client.ConnectAsync("127.0.0.1", port);
            return task.Wait(TimeSpan.FromMilliseconds(500)) && client.Connected;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>窗口关闭 ⇒ 回收本机宿主（含子进程树），避免残留 5066 服务。</summary>
    protected override void OnClosed(EventArgs e)
    {
        try
        {
            if (_hostProcess is { HasExited: false })
            {
                _hostProcess.Kill(entireProcessTree: true);
            }
        }
        catch
        {
            // 回收失败不影响退出
        }
        try
        {
            if (_stationProcess is { HasExited: false })
            {
                _stationProcess.Kill(entireProcessTree: true);
            }
        }
        catch
        {
            // 回收失败不影响退出
        }
        base.OnClosed(e);
    }

    private async Task InitializeWebViewAsync()
    {
        var env = await CoreWebView2Environment.CreateAsync();
        await WebView.EnsureCoreWebView2Async(env);

        // 禁止 WebView2 右键菜单和开发者工具
        WebView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
        WebView.CoreWebView2.Settings.AreDevToolsEnabled = Debugger.IsAttached;

        // 目标页，格式对应 PlugExecuteStandalone.razor 的路由:
        // /process/{PlugDefinitionId}/execute/{JobDefinitionId?}
        var targetPath = string.IsNullOrEmpty(_jobDefinitionId)
            ? $"/process/{_plugDefinitionId}/execute"
            : $"/process/{_plugDefinitionId}/execute/{_jobDefinitionId}";

        Title = string.IsNullOrWhiteSpace(_appName) ? $"插头执行 - {_plugDefinitionId}" : _appName;

        // 有票据 → 先经过认证基座落地 Cookie，再由它 302 到目标页（一次导航，用户无感）。
        // 无票据 → 直连目标页（[Authorize] 会 302 到登录页，人工登录后可继续用）。
        var startUrl = string.IsNullOrEmpty(_ticket)
            ? $"{_baseUrl}{targetPath}"
            : $"{_baseUrl}/{AuthEndpointPrefix}/embed-cookie" +
              $"?code={Uri.EscapeDataString(_ticket)}" +
              $"&returnUrl={Uri.EscapeDataString(targetPath)}";

        WebView.CoreWebView2.Navigate(startUrl);
    }
}
