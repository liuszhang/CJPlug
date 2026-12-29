using System.Text;
using CJCore.Modules.License.Abstractions;

namespace CJ.Plug.HostWebServer.Licensing;

/// <summary>
/// CJPlug 产品许可画像（<c>license-profiles/cjplug.json</c>，单一真源）。
///
/// <para>
/// 2026-12-29《CJPlug-CJCore重复能力逐模块收敛方案》S1（A）：CJPlug 许可校验切 CJCore 非对称体系。
/// 画像 JSON 以 <c>EmbeddedResource</c> 打进宿主程序集，同时由 CJSuite.Pack 与
/// CJCore.LicenseCenter.Web 链接同一文件，避免"打包工具 / 签发中心 / 运行时"三处预置漂移。
/// 装载失败直接抛（fail fast），错误文案带资源名，便于现场定位。
/// </para>
///
/// <para>
/// 当前 <c>full</c> 档为<strong>等价迁移基线</strong>：全模块、场景包空、容量空（按 CJCore 语义 = 不限），
/// 与现场旧永久授权实测范围一致；商务档位与容量限制由产品侧给真源后在 JSON 中追加 <c>editions</c>。
/// </para>
/// </summary>
internal sealed class PlugLicenseProfile : ILicenseProductProfile
{
    public const string ProductCodeValue = "cjplug";

    public const string ResourceName =
        "CJ.Plug.HostWebServer.Licensing.license-profiles.cjplug.json";

    private static readonly Lazy<LicenseProductProfile> ProfileDocument =
        new(Load, LazyThreadSafetyMode.ExecutionAndPublication);

    public string ProductCode => ProductCodeValue;

    public IReadOnlyCollection<string> AllModules { get; } = ProfileDocument.Value.ModuleCodes;

    public IReadOnlyCollection<string> AllScenePacks { get; } = ProfileDocument.Value.ScenePackCodes;

    public IReadOnlyDictionary<string, LicenseEditionPreset> Editions { get; } =
        ProfileDocument.Value.Editions.ToDictionary(
            edition => edition.Code,
            edition => new LicenseEditionPreset(
                edition.Code,
                edition.Modules,
                edition.ScenePacks,
                edition.Limits),
            StringComparer.Ordinal);

    private static LicenseProductProfile Load()
    {
        var assembly = typeof(PlugLicenseProfile).Assembly;

        using var stream = assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException(
                $"许可画像资源缺失：{ResourceName}。请确认 CJ.Plug.HostWebServer.csproj 的 EmbeddedResource 条目存在。");

        using var reader = new StreamReader(stream, Encoding.UTF8);
        var document = LicenseProductProfileJson.Parse(reader.ReadToEnd());

        if (!string.Equals(document.Product, ProductCodeValue, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"许可画像的 product“{document.Product}”与本产品“{ProductCodeValue}”不一致");
        }

        return document;
    }
}
