using System.Collections.Concurrent;

namespace CJ.Plug.HostWebServer.Agent.Approval;

public sealed record PlugApprovalRequest(
    string ConfirmationId, string ToolName, string ArgsJson, string UserId,
    DateTime CreatedAt, int TimeoutSeconds);

/// <summary>
/// D3=B 浏览器同步确认桥：Blazor Server 自身即 SignalR 双向通道，
/// 全局审批弹窗轮询本服务，用户点「同意/拒绝」后完成 <see cref="TaskCompletionSource{TResult}"/>。
/// 无在线管理会话 / 超时 ⇒ 自动 false（fail-closed）。
/// </summary>
public sealed class PlugApprovalPromptService
{
    private readonly ConcurrentDictionary<string, PendingPrompt> _pending = new(StringComparer.OrdinalIgnoreCase);
    private int _onlineSessions;

    private sealed class PendingPrompt
    {
        public required PlugApprovalRequest Request { get; init; }
        public required TaskCompletionSource<bool> Tcs { get; init; }
    }

    public void SessionConnected() => Interlocked.Increment(ref _onlineSessions);
    public void SessionDisconnected() => Interlocked.Decrement(ref _onlineSessions);
    public bool HasOnlineSession => Volatile.Read(ref _onlineSessions) > 0;

    public IReadOnlyList<PlugApprovalRequest> Pending =>
        _pending.Values.Select(p => p.Request).OrderBy(p => p.CreatedAt).ToList();

    public async Task<bool> RequestAsync(string toolName, string argsJson, string userId, int timeoutSeconds)
    {
        if (!HasOnlineSession) return false;   // 无在线管理端 ⇒ fail-closed
        var id = Guid.NewGuid().ToString("N");
        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[id] = new PendingPrompt
        {
            Request = new PlugApprovalRequest(id, toolName, argsJson, userId, DateTime.UtcNow, timeoutSeconds),
            Tcs = tcs
        };
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(Math.Max(1, timeoutSeconds)));
            var completed = await Task.WhenAny(tcs.Task, Task.Delay(Timeout.Infinite, cts.Token));
            return completed == tcs.Task && await tcs.Task;
        }
        catch (OperationCanceledException) { return false; }   // 超时自动拒绝
        finally { _pending.TryRemove(id, out _); }
    }

    /// <summary>裁决一条待确认请求；返回是否命中未决请求。</summary>
    public bool Decide(string confirmationId, bool approve)
        => _pending.TryGetValue(confirmationId, out var p) && p.Tcs.TrySetResult(approve);
}
