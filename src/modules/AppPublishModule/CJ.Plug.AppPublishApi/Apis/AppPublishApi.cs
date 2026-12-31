using CJ.Plug.AppPublishApi.Contracts;
using CJ.Plug.Models.AppPublish;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace CJ.Plug.AppPublishApi.Apis
{
    /// <summary>独立应用发布端点（H1：流程管理列表「发布为独立应用」→ 服务端出 zip）。</summary>
    public static class AppPublishApi
    {
        public static IEndpointRouteBuilder MapAppPublishApi(this IEndpointRouteBuilder app)
        {
            var api = app.MapGroup("api/app-publish").WithTags("应用发布");

            api.MapPost("", async (IAppPublishService service, [FromBody] AppPublishRequest request, HttpContext context, CancellationToken ct) =>
            {
                if (string.IsNullOrWhiteSpace(request.PublishedBy))
                {
                    request.PublishedBy = context.User?.Identity?.Name ?? "system";
                }
                var result = await service.PublishAsync(request, ct);
                return Results.Ok(result);
            });

            // M2-A：闭包校验预览（只收集 + 校验，不出包）。
            api.MapPost("/preview", async (IAppPublishService service, [FromBody] AppPublishRequest request, HttpContext context, CancellationToken ct) =>
            {
                if (string.IsNullOrWhiteSpace(request.PublishedBy))
                {
                    request.PublishedBy = context.User?.Identity?.Name ?? "system";
                }
                var result = await service.PreviewAsync(request, ct);
                return Results.Ok(result);
            });

            return app;
        }
    }
}
