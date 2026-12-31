using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

/// <summary>
/// M2-C（2026-12-31 已确认方案）：独立应用「完整包」的**应用模式路由白名单**（C1 只留执行面）。
/// <para>《（进行中）CJPlug流程发布独立应用方案-20261231》§5.6：不做 DI 模块裁剪（20+ 处硬编码装配链，风险高），
/// 改在宿主管道单点拦截——白名单外页面/API 一律 404（不是 403，不暴露"存在但无权"）。</para>
/// <para>开关 = 环境变量 <c>CJPLUG_APP_MODE=full</c>（壳启动本机宿主时注入）；未设/其它值 ⇒ 不挂载、零行为改变。
/// 去掉该环境变量即回到全量站，可回退。</para>
/// <para>⚠ 白名单口径按「路径前缀」而非「路由端点」——独立应用不需精确到端点级；
/// 细粒度（例如 /api/plug 同时承载 执行/管理/市场 三个 Tag）留待冒烟后按 Q1 收紧。</para>
/// </summary>
internal static class AppModeRouteGate
{
    /// <summary>允许的路径前缀（命中规则：等于该前缀，或以 `前缀/` 开头；不含尾斜杠）。</summary>
    private static readonly string[] AllowedPrefixes =
    {
        // 身份与登录（三员）
        "/three-role",
        "/api/three-role",
        // 执行面页面（/process/{DefinitionId}/execute[/{JobDefinitionId}]）
        "/process",
        // 执行链所需业务 API（按现有 MapGroup 前缀）
        "/api/plug",       // 插头执行（executePlug / report / systemConfig）
        "/api/pdz",        // 数据区（PDZ）
        "/api/job",        // 作业记录
        "/api/process",    // 流程只读（getWorkflows / getWorkflow / getWorkflowJson）
        "/api/file",       // 文件
        "/api/audit",      // 审计写入（业务侧 AuditLogHelper 299 处依赖，拦掉会刷告警）
        "/api/app-publish",// 本模块端点（无害保留）
        // Elsa 引擎 + 调度 Hub + Blazor 运行时
        "/elsa/api",
        "/mainHub",
        "/_blazor",
        "/_framework",
        "/_content",
        // 运维面（许可 M4 / 探活）
        "/license",
        "/api/license",
        "/health",
    };

    private static readonly string[] ExactAllowed =
    {
        "/favicon.ico",
    };

    public static IApplicationBuilder UseAppModeRouteGate(this IApplicationBuilder app, string? mode, ILogger logger)
    {
        if (!string.Equals(mode?.Trim(), "full", StringComparison.OrdinalIgnoreCase))
            return app;

        logger.LogInformation("[AppModeRouteGate] CJPLUG_APP_MODE=full ⇒ 启用执行面路由白名单（{Count} 个前缀；其余一律 404）",
            AllowedPrefixes.Length);

        return app.Use(async (ctx, next) =>
        {
            if (IsAllowed(ctx.Request.Path))
            {
                await next();
                return;
            }

            logger.LogWarning("[AppModeRouteGate] 拦截非执行面路径：{Method} {Path}", ctx.Request.Method, ctx.Request.Path);
            ctx.Response.StatusCode = StatusCodes.Status404NotFound;
            ctx.Response.ContentType = "text/plain; charset=utf-8";
            await ctx.Response.WriteAsync("404 - 应用模式仅开放流程执行面");
        });
    }

    internal static bool IsAllowed(PathString path)
    {
        var p = (path.Value ?? "/").TrimEnd('/');
        if (p.Length == 0) p = "/";

        foreach (var exact in ExactAllowed)
        {
            if (string.Equals(p, exact, StringComparison.OrdinalIgnoreCase)) return true;
        }
        foreach (var prefix in AllowedPrefixes)
        {
            if (p.Equals(prefix, StringComparison.OrdinalIgnoreCase)) return true;
            if (p.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }
}
