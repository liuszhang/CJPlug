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
        /// 优先级：显式环境变量 → 同目录 → ../Agent/ → ../StationAgent/；环境变量命中但文件不存在时直接报错，不静默回落。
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
            var candidates = new[]
            {
                Path.Combine(baseDirectory, exeName),
                Path.GetFullPath(Path.Combine(baseDirectory, "..", "Agent", exeName)),
                Path.GetFullPath(Path.Combine(baseDirectory, "..", "StationAgent", exeName))
            };

            foreach (var candidate in candidates)
            {
                if (File.Exists(candidate)) return candidate;
            }

            throw new FileNotFoundException(
                $"找不到 StationAgent 可执行文件 ({exeName})，已探测: {string.Join(" | ", candidates)}");
        }
    }
}
