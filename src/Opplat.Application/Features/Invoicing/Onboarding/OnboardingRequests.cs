using Microsoft.EntityFrameworkCore;
using Opplat.Application.Abstractions.Messaging;
using Opplat.Domain.Entities.Invoicing;
using Opplat.Domain.Services;
using Opplat.Infrastructure.Persistance.Data;

namespace Opplat.Application.Features.Invoicing.Onboarding;

public static class OnboardingSteps
{
    public const string LegalType = "legal-type";
    public const string TaxId = "tax-id";
    public const string Address = "address";
    public const string Vat = "vat";
    public const string Irpf = "irpf";
    public const string Series = "series";
    public const string Logo = "logo";
    public const string Bank = "bank";

    /// <summary>All steps in wizard order.</summary>
    public static readonly IReadOnlyList<string> All = [LegalType, TaxId, Address, Vat, Irpf, Series, Logo, Bank];
}

public sealed record OnboardingStepDto(string Key, bool Completed, bool Optional);

public sealed record OnboardingStatusDto(
    IReadOnlyList<OnboardingStepDto> Steps,
    int CompletedCount,
    int TotalCount,
    bool IsComplete,
    string? CurrentStep);

public static class OnboardingProgress
{
    /// <summary>
    /// A step backed by profile data is done when the data exists, so businesses that filled the
    /// settings page before the wizard keep their progress. The stored state covers the rest:
    /// confirming a VAT regime that has a default, and skipping optional steps.
    /// </summary>
    public static OnboardingStatusDto Evaluate(TenantFiscalSettings? settings, TenantOnboardingState? state)
    {
        var recorded = state?.CompletedSteps ?? [];
        var steps = OnboardingSteps.All
            .Where(step => step != OnboardingSteps.Irpf || settings?.CompanyType != CompanyType.SociedadLimitada)
            .Select(step => new OnboardingStepDto(
                step,
                IsCompleted(step, settings, recorded),
                step is OnboardingSteps.Logo or OnboardingSteps.Bank))
            .ToList();
        var completed = steps.Count(step => step.Completed);

        return new OnboardingStatusDto(
            steps,
            completed,
            steps.Count,
            completed == steps.Count,
            steps.FirstOrDefault(step => !step.Completed)?.Key);
    }

    private static bool IsCompleted(string step, TenantFiscalSettings? settings, List<string> recorded) => step switch
    {
        OnboardingSteps.LegalType => settings?.CompanyType is not null,
        OnboardingSteps.TaxId => !string.IsNullOrWhiteSpace(settings?.LegalName) && !string.IsNullOrWhiteSpace(settings.TaxId),
        OnboardingSteps.Address => !string.IsNullOrWhiteSpace(settings?.FiscalAddress),
        OnboardingSteps.Vat => recorded.Contains(step),
        OnboardingSteps.Irpf => settings?.IrpfMethod is not null,
        OnboardingSteps.Series => !string.IsNullOrWhiteSpace(settings?.DefaultSeries),
        OnboardingSteps.Logo => settings?.LogoFileId is not null || recorded.Contains(step),
        OnboardingSteps.Bank => !string.IsNullOrWhiteSpace(settings?.Iban) || recorded.Contains(step),
        _ => false
    };
}

/// <summary>Data of a wizard step; each step reads only its own fields.</summary>
public sealed record OnboardingStepData(
    CompanyType? CompanyType = null,
    string? LegalName = null,
    string? TaxId = null,
    string? FiscalAddress = null,
    string? Country = null,
    VatRegime? VatRegime = null,
    TaxPeriodicity? TaxPeriodicity = null,
    IrpfMethod? IrpfMethod = null,
    string? DefaultSeries = null,
    string? Iban = null);

public sealed record GetOnboardingQuery() : IQuery<OnboardingStatusDto>;

public sealed class GetOnboardingQueryHandler(OpplatDbContext dbContext)
    : IQueryHandler<GetOnboardingQuery, OnboardingStatusDto>
{
    public async Task<OnboardingStatusDto> Handle(GetOnboardingQuery request, CancellationToken cancellationToken)
        => OnboardingProgress.Evaluate(
            await dbContext.TenantFiscalSettings.FirstOrDefaultAsync(cancellationToken),
            await dbContext.TenantOnboardingStates.FirstOrDefaultAsync(cancellationToken));
}

public sealed record OnboardingStepResult(string? Error, OnboardingStatusDto? Status);

public sealed record CompleteOnboardingStepCommand(string Step, OnboardingStepData Data) : ICommand<OnboardingStepResult>;

public sealed class CompleteOnboardingStepCommandHandler(OpplatDbContext dbContext)
    : ICommandHandler<CompleteOnboardingStepCommand, OnboardingStepResult>
{
    public async Task<OnboardingStepResult> Handle(CompleteOnboardingStepCommand request, CancellationToken cancellationToken)
    {
        var existing = await dbContext.TenantFiscalSettings.FirstOrDefaultAsync(cancellationToken);
        var settings = existing ?? TenantFiscalSettings.CreateEmpty();

        var error = Apply(request.Step, request.Data, settings);
        if (error is not null)
        {
            return new OnboardingStepResult(error, null);
        }

        if (existing is null)
        {
            dbContext.TenantFiscalSettings.Add(settings);
        }

        var state = await dbContext.TenantOnboardingStates.FirstOrDefaultAsync(cancellationToken);
        if (state is null)
        {
            state = new TenantOnboardingState();
            dbContext.TenantOnboardingStates.Add(state);
        }

        if (!state.CompletedSteps.Contains(request.Step))
        {
            state.CompletedSteps = [.. state.CompletedSteps, request.Step];
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return new OnboardingStepResult(null, OnboardingProgress.Evaluate(settings, state));
    }

    /// <summary>Writes the step data to the profile, or returns why it cannot be accepted.</summary>
    private static string? Apply(string step, OnboardingStepData data, TenantFiscalSettings settings)
    {
        switch (step)
        {
            case OnboardingSteps.LegalType:
                if (data.CompanyType is not { } companyType)
                {
                    return "Choose the legal type.";
                }

                settings.CompanyType = companyType;
                if (companyType == CompanyType.SociedadLimitada)
                {
                    settings.IrpfMethod = null;
                }

                return null;

            case OnboardingSteps.TaxId:
                if (string.IsNullOrWhiteSpace(data.LegalName) || string.IsNullOrWhiteSpace(data.TaxId))
                {
                    return "Legal name and NIF are required.";
                }

                settings.LegalName = data.LegalName.Trim();
                settings.TaxId = data.TaxId.Trim().ToUpperInvariant();
                return null;

            case OnboardingSteps.Address:
                if (string.IsNullOrWhiteSpace(data.FiscalAddress))
                {
                    return "The fiscal address is required.";
                }

                settings.FiscalAddress = data.FiscalAddress.Trim();
                settings.Country = string.IsNullOrWhiteSpace(data.Country) ? "ES" : data.Country.Trim().ToUpperInvariant();
                return null;

            case OnboardingSteps.Vat:
                if (data.VatRegime is not { } regime || data.TaxPeriodicity is not { } periodicity)
                {
                    return "Choose the VAT regime and the tax periodicity.";
                }

                settings.VatRegime = regime;
                settings.TaxPeriodicity = periodicity;
                return null;

            case OnboardingSteps.Irpf:
                if (settings.CompanyType == CompanyType.SociedadLimitada)
                {
                    return "The IRPF method does not apply to a company.";
                }

                if (data.IrpfMethod is not { } method)
                {
                    return "Choose the IRPF method.";
                }

                settings.IrpfMethod = method;
                return null;

            case OnboardingSteps.Series:
                var series = data.DefaultSeries?.Trim().ToUpperInvariant();
                if (string.IsNullOrEmpty(series) || series.Length > 10)
                {
                    return "The series is required and can have up to 10 characters.";
                }

                settings.DefaultSeries = series;
                return null;

            case OnboardingSteps.Logo:
                return null;

            case OnboardingSteps.Bank:
                // Blank means "skip": it must not erase an IBAN saved earlier.
                if (Iban.Normalize(data.Iban) is not { } iban)
                {
                    return null;
                }

                if (!Iban.IsValid(iban))
                {
                    return "The IBAN is not valid.";
                }

                settings.Iban = iban;
                return null;

            default:
                return "Unknown onboarding step.";
        }
    }
}
