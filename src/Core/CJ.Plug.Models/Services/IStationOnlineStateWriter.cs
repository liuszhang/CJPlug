/// <summary>
/// 图站在线状态写入抽象（由 StationManageService 实现）。
/// 供 HubConnectionManagerService 的 StatusInfo 回调在独立 Scope 内调用，
/// 避免 Core 层反向依赖业务模块，也禁止捕获请求期 Scoped DbContext。
/// </summary>
public interface IStationOnlineStateWriter
{
    Task UpsertOnlineStationAsync(string stationIp, string status, string toolsRootPath, CancellationToken cancellationToken = default);
}
