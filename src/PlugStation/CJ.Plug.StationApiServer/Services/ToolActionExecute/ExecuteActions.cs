using CJ.Plug.Models.Job;
using CJ.Plug.Models.LogModels;
using CJ.Plug.Models.Plug;
using Serilog;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;

namespace CJ.Plug_Aspire.StationApiService.Services.ToolActionExecute
{
    public class ExecuteActions
    {
        /// <summary>
        /// 异步方式调用StationAgent执行命令
        /// </summary>
        /// <param name="stationExecutionRequest"></param>
        /// <returns></returns>
        public static async Task<int> InvokeStationAgentAsync(PlugExecutionRequest stationExecutionRequest)
        {

            var workDirectory = string.IsNullOrEmpty(stationExecutionRequest.ToolFullPath) ? null : new FileInfo(stationExecutionRequest.ToolFullPath).DirectoryName;
            //Log.Information("WorkingDirectory:" + workDirectory);
            //编码为 Base64 字符串，以解决命令行参数中引号的冲突问题
            var args = JsonSerializer.Serialize(stationExecutionRequest);
            string base64Json = Convert.ToBase64String(Encoding.UTF8.GetBytes(args));

            string targetExePath = ResolveStationAgentExecutable();
            // 创建 ProcessStartInfo 对象
            var startInfo = new ProcessStartInfo
            {
                FileName = targetExePath,
                Arguments = base64Json, // 工具的命令行参数                                                                          
                //WorkingDirectory = workDirectory, // 设置工作目录，可根据实际情况修改
                //RedirectStandardOutput = true,
                //RedirectStandardError = true,
                //UseShellExecute = false,
                //CreateNoWindow = false // 不创建窗口
            };
            try
            {
                using (var process = new Process { StartInfo = startInfo })
                {
                    process.Start();
                    return process.Id;
                }
            }
            catch (Exception e)
            {
                CLog.Error(e.Message);
                return 0;
            }
        }

        /// <summary>
        /// 同步方式调用StationAgent，等待结束并获取结果
        /// </summary>
        /// <param name="stationExecutionRequest"></param>
        /// <returns></returns>
        public static async Task<ExecuteResultData> InvokeStationAgent(PlugExecutionRequest stationExecutionRequest)
        {
            string ResultString = "";
            var workDirectory = string.IsNullOrEmpty(stationExecutionRequest.ToolFullPath) ? null : new FileInfo(stationExecutionRequest.ToolFullPath).DirectoryName;
            //编码为 Base64 字符串，以解决命令行参数中引号的冲突问题
            var args = JsonSerializer.Serialize(stationExecutionRequest);
            string base64Json = Convert.ToBase64String(Encoding.UTF8.GetBytes(args));

            string targetExePath = ResolveStationAgentExecutable();
            // 创建 ProcessStartInfo 对象
            var startInfo = new ProcessStartInfo
            {
                FileName = targetExePath,
                Arguments = base64Json, // 工具的命令行参数                                                                          
                //WorkingDirectory = workDirectory, // 设置工作目录，可根据实际情况修改
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                //UseShellExecute = false,
                //CreateNoWindow = false // 不创建窗口
            };
            try
            {
                // 创建 Process 对象
                using (var process = new Process { StartInfo = startInfo })
                {
                    // 订阅输出数据接收事件
                    process.OutputDataReceived += async (sender, args) =>
                    {
                        if (!string.IsNullOrEmpty(args.Data))
                        {
                            ResultString += args.Data + "\n";
                        }
                    };

                    // 启动进程
                    process.Start();

                    // 开始异步读取输出和错误流
                    process.BeginOutputReadLine();
                    process.BeginErrorReadLine();

                    process.WaitForExit();
                }
            }
            catch (Exception e)
            {
                CLog.Error(e.Message);
            }

            var erd = new ExecuteResultData()
            {
                ResultString = ResultString,
                ExecuteSubStatus = JobSubStatus.已完成,
                ExecuteStatus = JobStatus.完成
            };
            return erd;
        }

        /// <summary>
        /// 解析 StationAgent 可执行文件位置（兼容 SDK 同目录输出与 InstallService 的 Agent/ 兄弟目录布局）。
        /// 优先级：显式环境变量 → 同目录 → ../Agent/ → ../StationAgent/ → 开发仓兄弟工程输出；环境变量命中但文件不存在时直接报错，不静默回落。
        /// </summary>
        private static string ResolveStationAgentExecutable()
        {
            const string exeName = "CJ.Plug.StationAgent.exe";
            const string envName = "CJPLUG_STATIONAGENT_EXE";

            var envPath = Environment.GetEnvironmentVariable(envName);
            if (!string.IsNullOrWhiteSpace(envPath))
            {
                if (File.Exists(envPath)) return Path.GetFullPath(envPath);
                throw new FileNotFoundException($"环境变量 {envName} 指向的 StationAgent 不存在: {envPath}");
            }

            var baseDirectory = AppDomain.CurrentDomain.BaseDirectory;
            var candidates = new List<string>
            {
                Path.Combine(baseDirectory, exeName),
                Path.GetFullPath(Path.Combine(baseDirectory, "..", "Agent", exeName)),
                Path.GetFullPath(Path.Combine(baseDirectory, "..", "StationAgent", exeName))
            };
            // 4) 开发仓回退（2026-12-31）：本机开发态从 .../CJ.Plug.StationApiServer/bin/<Cfg>/<tfm>/ 直接启动时，
            //    输出目录旁没有 Agent/ 或 StationAgent/；逐级向上探测兄弟工程输出。
            candidates.AddRange(BuildDevRepoCandidates(baseDirectory, exeName));

            foreach (var candidate in candidates)
            {
                if (File.Exists(candidate)) return candidate;
            }

            throw new FileNotFoundException(
                $"找不到 StationAgent 可执行文件 ({exeName})，已探测: {string.Join(" | ", candidates)}");
        }

        /// <summary>
        /// 开发仓回退候选：自 <paramref name="baseDirectory"/> 逐级向上，在祖先目录探测兄弟工程输出
        /// <c>&lt;祖先&gt;\CJ.Plug.StationAgent\bin\&lt;Cfg&gt;\&lt;tfm&gt;\CJ.Plug.StationAgent.exe</c>。
        /// 当前输出目录符合 <c>bin\&lt;Cfg&gt;\&lt;tfm&gt;</c> 约定时只试当前 Cfg；否则 Release / Debug 各试一次。
        /// 仅作生产三级探测（env → 同目录 → ../Agent → ../StationAgent）全部落空后的最后兜底，不参与部署布局。
        /// </summary>
        private static IEnumerable<string> BuildDevRepoCandidates(string baseDirectory, string exeName)
        {
            var dir = new DirectoryInfo(
                Path.GetFullPath(baseDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            var tfm = dir.Name;

            var binDir = dir.Parent?.Parent;
            var configs = binDir != null && binDir.Name.Equals("bin", StringComparison.OrdinalIgnoreCase)
                ? new[] { dir.Parent!.Name }
                : new[] { "Release", "Debug" };

            const int maxAncestorLevels = 8;
            var level = 0;
            for (var ancestor = dir.Parent; ancestor != null && level < maxAncestorLevels; ancestor = ancestor.Parent, level++)
            {
                foreach (var cfg in configs)
                {
                    yield return Path.GetFullPath(
                        Path.Combine(ancestor.FullName, "CJ.Plug.StationAgent", "bin", cfg, tfm, exeName));
                }
            }
        }
    }
}
