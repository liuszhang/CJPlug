using CJCore.Agent.Abstractions;
using CJCore.Modules.Data;
using CJ.Plug.HostWebServer.Agent.Config;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CJ.Plug.HostWebServer.Agent.Approval;

/// <summary>
/// D3=B 待审批调用持久化（<see cref="IPendingApprovalStore"/>）+ 精确续跑触发。
/// 落 PlugPendingApprovals 表，重启不丢审计；不用内存实现。
/// </summary>
public sealed class PlugPendingApprovalStore : IPendingApprovalStore
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<PlugPendingApprovalStore> _logger;

    public PlugPendingApprovalStore(
        IServiceScopeFactory scopes, ILogger<PlugPendingApprovalStore> logger)
    {
        _scopes = scopes;
        _logger = logger;
    }

    public async Task<string> DefineAsync(
        string toolName, string argsJson, string userId, string? evidenceBundleJson = null)
    {
        var id = Guid.NewGuid().ToString("N");
        await using (var scope = _scopes.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DataDbContext>();
            db.Add(new PlugPendingApprovalEntity
            {
                ApprovalId = id, AgentKey = string.Empty, ToolName = toolName,
                ArgsJson = argsJson, UserId = string.IsNullOrWhiteSpace(userId) ? "anonymous" : userId,
                Status = PlugApprovalStatuses.Pending, ResumeContextJson = evidenceBundleJson,
                CreatedAt = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }
        _logger.LogInformation("[PlugApproval] 已登记待执行调用 ApprovalId={Id}, Tool={Tool}, User={User}",
            id, toolName, userId);

        // D3=B：实时确认已同意（内核仅在 ConfirmAsync=true 时调 DefineAsync），
        //   落库后立即触发「精确续跑该条工具调用」，不整轮重跑 Agent。
        try
        {
            await using var scope = _scopes.CreateAsyncScope();
            var resume = scope.ServiceProvider.GetRequiredService<PlugApprovalResumeService>();
            await resume.ResumeAsync(id);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[PlugApproval] 精确续跑失败 ApprovalId={Id}", id);
        }
        return id;
    }

    public async Task<PendingApproval?> ApproveAsync(string approvalId)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DataDbContext>();
        var row = await db.Set<PlugPendingApprovalEntity>().FirstOrDefaultAsync(x => x.ApprovalId == approvalId);
        if (row is null || row.Status != PlugApprovalStatuses.Pending) return null;
        row.Status = PlugApprovalStatuses.Approved;
        row.HandledAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return new PendingApproval
        {
            ApprovalId = row.ApprovalId, ToolName = row.ToolName, ArgsJson = row.ArgsJson,
            UserId = row.UserId, Status = row.Status, EvidenceBundleJson = row.ResumeContextJson
        };
    }

    public async Task RejectAsync(string approvalId)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DataDbContext>();
        var row = await db.Set<PlugPendingApprovalEntity>().FirstOrDefaultAsync(x => x.ApprovalId == approvalId);
        if (row is null) return;
        row.Status = PlugApprovalStatuses.Rejected;
        row.HandledAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
    }

    public async Task<IReadOnlyList<PendingApproval>> GetAllAsync()
    {
        await using var scope = _scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DataDbContext>();
        var rows = await db.Set<PlugPendingApprovalEntity>().AsNoTracking()
            .OrderByDescending(x => x.CreatedAt).Take(100).ToListAsync();
        return rows.Select(r => new PendingApproval
        {
            ApprovalId = r.ApprovalId, ToolName = r.ToolName, ArgsJson = r.ArgsJson,
            UserId = r.UserId, Status = r.Status, EvidenceBundleJson = r.ResumeContextJson
        }).ToList();
    }
}
