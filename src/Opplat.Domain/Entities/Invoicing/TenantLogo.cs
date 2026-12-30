namespace Opplat.Domain.Entities.Invoicing;

/// <summary>
/// Business logo, kept in the tenant database so it is isolated and backed up with the rest of the profile.
/// </summary>
public sealed class TenantLogo : BaseEntity
{
    public required byte[] Content { get; set; }

    public required string ContentType { get; set; }
}
