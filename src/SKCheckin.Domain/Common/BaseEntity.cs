using System.ComponentModel.DataAnnotations;

namespace SKCheckin.Domain.Common;

public abstract class BaseEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();

    // Audit fields below are populated automatically by AuditingInterceptor on save.
    // Services should NOT set these manually — the interceptor pulls user identity
    // from ICurrentUserService and stamps timestamps in UTC.
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public string? UpdatedBy { get; set; }

    public bool IsDeleted { get; set; }
    public DateTime? DeletedAt { get; set; }
    public string? DeletedBy { get; set; }

    [Timestamp]
    public uint RowVersion { get; set; }
}
