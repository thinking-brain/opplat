namespace Opplat.Application.Features.Store;

public enum StoreErrorKind
{
    None,
    NotFound,
    Validation,
    Conflict,
    PaymentFailed,
    NotEntitled,
    LimitReached,
    Unauthorized
}

public sealed record StoreResult<T>(bool Succeeded, string Message, StoreErrorKind Error, T? Data)
{
    public static StoreResult<T> Ok(T data, string message = "OK") => new(true, message, StoreErrorKind.None, data);

    public static StoreResult<T> Fail(StoreErrorKind error, string message) => new(false, message, error, default);

    public static StoreResult<T> NotFound(string message = "Entity not found.") => Fail(StoreErrorKind.NotFound, message);

    public static StoreResult<T> Invalid(string message) => Fail(StoreErrorKind.Validation, message);

    public static StoreResult<T> Conflict(string message) => Fail(StoreErrorKind.Conflict, message);

    public static StoreResult<T> PaymentFailed(string message) => Fail(StoreErrorKind.PaymentFailed, message);

    public static StoreResult<T> NotEntitled(string message = "The online store is not active for this account.") =>
        Fail(StoreErrorKind.NotEntitled, message);

    public static StoreResult<T> LimitReached(string message) => Fail(StoreErrorKind.LimitReached, message);

    public static StoreResult<T> Unauthorized(string message = "Sign in to continue.") => Fail(StoreErrorKind.Unauthorized, message);
}

public sealed record Empty
{
    public static readonly Empty Value = new();
}

// ---- Billing / add-on DTOs ----

public sealed record StoreTrafficPlanDto(
    Guid Id,
    string Code,
    string Name,
    string? Description,
    decimal MonthlyPrice,
    string Currency,
    long MaxMonthlyPageViews,
    int MaxMonthlyOrders,
    decimal MaxImageStorageGb,
    bool HardCap,
    int OverageBlockViews,
    decimal OverageBlockPrice,
    bool ShowPoweredByBadge);

public sealed record StoreDomainDto(
    Guid Id,
    string Host,
    string Mode,
    string Status,
    bool IsPrimary,
    DateTime? ExpiresAt,
    decimal ClientYearlyPrice,
    string Currency);

public sealed record StoreUsageDto(DateTime CycleStart, long PageViews, long PageViewLimit, int Orders, int OrderLimit);

public sealed record StorePricingDto(
    decimal CustomDomainMonthlyFee,
    decimal DomainMarkupPercent,
    decimal DomainHandlingFee,
    string SubdomainRoot,
    string StorefrontTargetHost);

public sealed record OnlineStoreOverviewDto(
    bool Enabled,
    string? Status,
    bool CancelAtCycleEnd,
    StoreTrafficPlanDto? CurrentPlan,
    StoreTrafficPlanDto? PendingPlan,
    DateTime? NextChargeDate,
    decimal EstimatedMonthlyTotal,
    decimal PendingCharges,
    StoreUsageDto? Usage,
    IReadOnlyList<StoreDomainDto> Domains,
    IReadOnlyList<StoreTrafficPlanDto> AvailablePlans,
    StorePricingDto Pricing);

public sealed record StoreDomainOfferDto(string Domain, bool Available, decimal RegistrarYearlyCost, decimal ClientYearlyPrice, string Currency);

public sealed record StoreHostDto(string TenantIdentifier);
