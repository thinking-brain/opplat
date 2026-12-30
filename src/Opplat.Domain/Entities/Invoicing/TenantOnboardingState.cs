namespace Opplat.Domain.Entities.Invoicing;

public sealed class TenantOnboardingState : BaseEntity
{
    public List<string> CompletedSteps { get; set; } = [];
}
