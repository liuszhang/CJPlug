using CJ.Plug.Models.AppPublish;

namespace CJ.Plug.AppPublishApi.Contracts
{
    /// <summary>独立应用发布服务（方案 §4）。</summary>
    public interface IAppPublishService
    {
        /// <summary>按请求出包，返回 zip 路径；业务失败以 Success=false + Message 返回，不抛异常。</summary>
        Task<AppPublishResult> PublishAsync(AppPublishRequest request, CancellationToken ct = default);

        /// <summary>
        /// 闭包校验预览（M2-A）：按设计 PDZ 收集并校验，只返回清单 + 错误/警告，不写 zip。
        /// </summary>
        Task<AppClosurePreview> PreviewAsync(AppPublishRequest request, CancellationToken ct = default);
    }
}
