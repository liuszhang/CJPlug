using CJCore.Agent.Abstractions;
using CJCore.AgentTool.MCPTools;
using CJ.Plug.HostWebServer.Agent.Config;
using CJCore.Modules.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CJ.Plug.HostWebServer.Agent.Approval;

/// <summary>
/// D3=B 批准后精确续跑：只执行已批准的那一条工具调用，绝不整轮重跑 Agent
/// （重跑会再次调 LLM，可能改选工具或参数，引入不可预期的二次副作用）。
/// </summary>
public sealed class PlugApprovalResumeService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly IToolRegistry _tools;
    private readonly ILogger<PlugApprovalResumeService> _logger;

    public PlugApprovalResumeService(
        IServiceScopeFactory scopes, IToolRegistry tools, ILogger<PlugApprovalResumeService> logger)
    {
        _scopes = scopes;
        _tools = tools;
        _logger = logger;
    }

    public async Task ResumeAsync(string approvalId)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DataDbContext>();
        var row = await db.Set<PlugPendingApprovalEntity>()
            .FirstOrDefaultAsync(x => x.ApprovalId == approvalId);
        if (row is null || row.Status != PlugApprovalStatuses.Pending) return;

        var executor = _tools.Resolve(row.ToolName);
        if (executor is null)
        {
            row.Status = PlugApprovalStatuses.Failed;
            row.ResultSummary = $"工具 '{row.ToolName}' 未启用或不存在";
            row.HandledAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return;
        }

        try
        {
            var execCtx = new ToolExecutionContext
            {
                Scope = scope,
                OperatorId = row.UserId,
                CancellationToken = CancellationToken.None,
                AgentLog = new AgentLog(row.AgentKey)
            };
            var result = (await executor.ExecuteAsync(row.ArgsJson, execCtx))?.ToString();
            row.Status = PlugApprovalStatuses.Executed;
            row.ResultSummary = string.IsNullOrEmpty(result) ? "执行返回空" :
                (result.Length > 1000 ? result[..1000] : result);
            _logger.LogInformation("[PlugApproval] 精确续跑成功 ApprovalId={Id}, Tool={Tool}, User={User}",
                approvalId, row.ToolName, row.UserId);
        }
        catch (Exception ex)
        {
            row.Status = PlugApprovalStatuses.Failed;
            row.ResultSummary = $"{ex.GetType().Name}: {ex.Message}";
            _logger.LogError(ex, "[PlugApproval] 精确续跑异常 ApprovalId={Id}, Tool={Tool}",
                approvalId, row.ToolName);
        }
        row.HandledAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
    }
}
