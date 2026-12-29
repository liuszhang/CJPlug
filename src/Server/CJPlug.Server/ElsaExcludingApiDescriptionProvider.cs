using Microsoft.AspNetCore.Mvc.ApiExplorer;

namespace CJPlug.Server;

/// <summary>
/// NSwag/OpenAPI 文档生成期的 Elsa 端点排除器（2026-12-29 全链路测试修复）。
///
/// <para>
/// <b>症状</b>：<c>GET /swagger/v1/swagger.json</c> 恒 500，Swagger UI 打不开，
/// 主服日志 <c>fail: Microsoft.AspNetCore.Server.Kestrel[13]</c> 报
/// <c>System.InvalidOperationException: The method 'get' on path '/elsa/api/workflow-instances/journal'
/// is registered multiple times for actions .../{id}/journal, .../{workflowInstanceId}/journal/{activityId}</c>。
/// </para>
/// <para>
/// <b>根因</b>：NSwag 14.7 的 <c>AspNetCoreOpenApiDocumentGenerator.AddOperationDescriptionsToDocument</c>
/// 无法区分 Elsa 3.9 两条 Minimal API 端点不同的路由参数名，把两者折叠成同一 path 后判定重复注册。
/// Elsa 端点注册在第三方包内部，宿主无法改其路由或 <c>ExcludeFromDescription</c>。
/// </para>
/// <para>
/// <b>修法</b>：装饰 <see cref="IApiDescriptionGroupCollectionProvider"/>，仅在 OpenAPI 文档生成链路
/// 剔除 <c>elsa/api/**</c> 的 ApiDescription；<b>不触碰运行期路由、Elsa REST API 或其独立认证</b>。
/// Elsa 自身契约由 <c>/elsa/api/identity/login</c> + Elsa JWT 通道保障（已实测 200 / 7 条工作流定义）。
/// </para>
/// <para><b>注册位置</b>：<c>Program.cs</c> 中 <c>AddEndpointsApiExplorer()</c> 之后覆盖默认 Provider。</para>
/// </summary>
public sealed class ElsaExcludingApiDescriptionProvider : IApiDescriptionGroupCollectionProvider
{
    private const string ElsaApiRelativePathPrefix = "elsa/api";

    private readonly IApiDescriptionGroupCollectionProvider _inner;

    public ElsaExcludingApiDescriptionProvider(IApiDescriptionGroupCollectionProvider inner)
    {
        _inner = inner;
    }

    public ApiDescriptionGroupCollection ApiDescriptionGroups
    {
        get
        {
            var source = _inner.ApiDescriptionGroups;
            var filtered = source.Items
                .Select(group => new ApiDescriptionGroup(
                    group.GroupName,
                    group.Items.Where(item => !IsElsaApi(item)).ToList()))
                .Where(group => group.Items.Count > 0)
                .ToList();
            return new ApiDescriptionGroupCollection(filtered, source.Version);
        }
    }

    private static bool IsElsaApi(ApiDescription description)
    {
        var path = description.RelativePath;
        return !string.IsNullOrEmpty(path)
            && path.StartsWith(ElsaApiRelativePathPrefix, StringComparison.OrdinalIgnoreCase)
            && (path.Length == ElsaApiRelativePathPrefix.Length || path[ElsaApiRelativePathPrefix.Length] == '/');
    }
}
