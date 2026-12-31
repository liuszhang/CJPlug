using CJ.Plug.AppPublishApi.Apis;
using CJ.Plug.AppPublishApi.Contracts;
using CJ.Plug.AppPublishApi.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

/// <summary>
/// 应用发布模块装配入口。挂接点：<c>CJ.Plug.ModuleConfig.ModuleConfig</c>
/// （ConfigModuleApiServices / ConfigModuleApis 各加一行）。
/// </summary>
public static class AppPublishServiceCollectionExtensions
{
    /// <summary>注册应用发布服务（发布 API 的依赖）。</summary>
    public static IServiceCollection AddAppPublishModuleApiServices(this IServiceCollection services)
    {
        services.AddScoped<IAppPublishService, AppPublishService>();
        return services;
    }

    /// <summary>映射应用发布端点（/api/app-publish）。</summary>
    public static IApplicationBuilder AddAppPublishModuleApi(this IApplicationBuilder app)
    {
        return app.UseEndpoints(endpoints =>
        {
            endpoints.MapAppPublishApi();
        });
    }
}
