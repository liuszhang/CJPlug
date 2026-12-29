using CJ.Plug.Models.Contracts;
using Microsoft.EntityFrameworkCore;

namespace CJ.Plug.ModuleConfig;

/// <summary>
/// 旧 <c>Licenses</c> 表**纯建模登记**（冻结只读，不含任何授权业务逻辑）。
/// <para>
/// CJPlug 单独授权功能已全部删除，设备许可唯一真源 = CJCore 非对称 .lic 体系。
/// 此处仅保留 <c>IModuleBusinessDbConfig</c> 模型声明，避免自动迁移把历史表判为
/// 「模型删表」并触发 <c>MASS-ARCHIVE-BLOCKED</c> / 自动归档；不读写该表，不搬迁数据。
/// </para>
/// </summary>
public sealed class LegacyLicenseTableDbConfig : IModuleBusinessDbConfig
{
    public void AddDbSets(ModelBuilder modelBuilder)
        => modelBuilder.Entity<LegacyLicenseEntity>(entity => entity.ToTable("Licenses"));

    public void ConfigEntities(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<LegacyLicenseEntity>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.LicenseKey).IsRequired();
            entity.Property(e => e.Licensee).HasMaxLength(256);
        });
    }
}

/// <summary>历史 Licenses 行只读投影（字段与旧表一致，仅供 EF 模型快照比对）。</summary>
public sealed class LegacyLicenseEntity
{
    public int Id { get; set; }
    public string LicenseKey { get; set; } = string.Empty;
    public DateTime IssuedAt { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public string Licensee { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
