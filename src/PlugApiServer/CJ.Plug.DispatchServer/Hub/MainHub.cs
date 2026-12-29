
using CJ.Plug.DispatchServer.Contracts;
using CJ.Plug.Models.EventAggregator;
using CJ.Plug.Models.LogModels;
using CJ.Plug.Models.Shared;
using CJ.Plug.Models.Station;
using Microsoft.AspNetCore.SignalR;
using System.Threading;


//Hub广播消息的方法类
//需要保证方法名称和事件名称一致
public class MainHub(IStationService stationService):Hub
{
    public async Task TellMeStatus()
    {
        //Console.WriteLine("except ToolAgent status");
        await Clients.All.SendAsync("TellMeStatus");
    }

    public async Task SendStationStatus(string ip, string status, string toolsRootPath = "")
    {
        Console.WriteLine($"Prepare to Send Station Status:{ip} is {status}, ToolsRootPath: {toolsRootPath}");
        //将状态新增或更新到持久化存储中
        string encodedIp = Uri.EscapeDataString(ip);
        var host = await stationService.GetApiServer();
        // P5.8 C2：裸 HttpClient 不受 IHttpClientFactory 管控，必须走 CreateClient 才带内部密钥
        // （目标端口不是 5066 时会自动不加头，故对工位机直连无影响）。
        var httpClient = InternalApiKey.CreateClient();
        httpClient.BaseAddress = new Uri(host);
        var isOnline = string.Equals(status, "running", StringComparison.OrdinalIgnoreCase);
        var exist = await httpClient.GetFromJsonAsync<Station?>($"api/Station/GetStationByIp/{encodedIp}");
        if (exist != null)
        {
            exist.UpdateTime = DateTime.Now.ToString();
            exist.StationStatus = status;
            exist.IsStarted = isOnline;
            exist.IsOnline = isOnline;
            if (!string.IsNullOrEmpty(toolsRootPath))
                exist.StationBasePath = toolsRootPath;
            await httpClient.PutAsJsonAsync("api/Station/UpdateStation", exist);
            Console.WriteLine($"Update {ip} Status To {status}, BasePath: {exist.StationBasePath}");
        }
        else
        {
            exist = new Station();
            exist.UpdateTime = DateTime.Now.ToString();
            exist.StationIp = ip;
            exist.StationStatus = status;
            exist.IsStarted = isOnline;
            exist.IsOnline = isOnline;
            if (!string.IsNullOrEmpty(toolsRootPath))
                exist.StationBasePath = toolsRootPath;
            await httpClient.PostAsJsonAsync("api/Station/CreateStation", exist);
            Console.WriteLine($"Create {ip}({status}), BasePath: {exist.StationBasePath}");
        }
        await Clients.All.SendAsync("StatusInfo", ip, status, toolsRootPath);

    }

    //public async Task SendLog(string log)
    //{
    //    //Console.WriteLine("获取ToolAgent状态：" + ip + ":" + status);
    //    await Clients.All.SendAsync("ReceiveLog", log);
    //    //Console.WriteLine("end send ToolAgent status---" + ip + ":" + status);
    //}

    public async Task CommonLog(string context,string log)
    {
        // 历史日志先入有界内存队列（log 已是 LogModel JSON），供 ExecuteLogs 首渲染恢复；
        // 与实时广播 100% 同口径，且覆盖站服经 Hub 上报的日志。
        GlobalLogCollector.AddMessage(log);
        //var eventName = (HubEventNameEnum.CommonLog.ToString() + context).Trim();
        //await Clients.All.SendAsync(eventName, log);
        await Clients.All.SendAsync(LogTypeEnum.CommonLog.ToString(),context, log);
    }

    public async Task ActivityStatusNow(string PDZId,string DefinitionId,string status)
    {
        await Clients.All.SendAsync(LogTypeEnum.ActivityStatusNow.ToString()+PDZId, PDZId, DefinitionId, status);
    }

    public async Task SendResumeElsaProcess(string bookmarkInfo)
    {
        await Clients.All.SendAsync("ResumeElsaProcess", bookmarkInfo);
    }

    public async Task CompleteActivityContext(string activityContext)
    {
        Console.WriteLine($"prepare to log CompleteActivityContext 2:{activityContext}");
        await Clients.All.SendAsync("CompleteActivityContext", activityContext);
    }
    
    public async Task PDZUpdatedInfo(string PDZId)
    {
        Console.WriteLine($"prepare to log PDZUpdatedInfo:{PDZId}");
        await Clients.All.SendAsync("PDZUpdatedInfo", PDZId);
    }

    public async Task PlugUpdated(string PlugDefiniitonId)
    {
        Console.WriteLine($"prepare to log PlugUpdated:{PlugDefiniitonId}");
        await Clients.All.SendAsync(LogTypeEnum.PlugUpdated.ToString(), PlugDefiniitonId);
    }

        public async Task JobStatusUpdated(string JobCorrelationId)
        {
            await Clients.All.SendAsync(LogTypeEnum.JobStatusUpdated.ToString(), JobCorrelationId);
        }

        /// <summary>
        /// 图站开始执行通知 (用于触发 Guacamole 远程桌面)
        /// </summary>
        public async Task StationExecuting(string PDZId, string PlugDefinitionId, string StationIp, string Protocol = "vnc", string? ProcessName = null)
        {
            Console.WriteLine($"StationExecuting: {PlugDefinitionId} on {StationIp} protocol={Protocol} processName={ProcessName}");
            await Clients.All.SendAsync(LogTypeEnum.StationExecuting.ToString(), PDZId, PlugDefinitionId, StationIp, Protocol, ProcessName);
        }

        /// <summary>
        /// MCP Tool 更新通知（发布、删除、启用/禁用时触发）
        /// </summary>
        public async Task MCPToolUpdated(string toolId, string action = "updated")
        {
            Console.WriteLine($"MCP Tool {action}: {toolId}");
            await Clients.All.SendAsync("MCPToolUpdated", toolId, action);
        }

        /// <summary>
        /// 单窗口 VNC 目标进程已退出：广播通知前端自动关闭可视化窗口
        /// </summary>
        public async Task VncWindowClosed(string stationIp, string? sessionKey = null)
        {
            Console.WriteLine($"VncWindowClosed: station={stationIp} sessionKey={sessionKey}");
            await Clients.All.SendAsync(LogTypeEnum.VncWindowClosed.ToString(), stationIp, sessionKey);
        }

        /// <summary>
        /// 单窗口 VNC 目标 PID 已就绪：广播通知前端此时再打开可视化页面（URL 带 pid）
        /// </summary>
        public async Task VncPidReady(string stationIp, int? pid, string? processName = null, string? sessionKey = null)
        {
            Console.WriteLine($"VncPidReady: station={stationIp} pid={pid} processName={processName}");
            await Clients.All.SendAsync(LogTypeEnum.VncPidReady.ToString(), stationIp, pid, processName, sessionKey);
        }
    }

