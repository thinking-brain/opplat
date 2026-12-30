using Opplat.Domain.Entities.Administration;

namespace Opplat.Domain.Services;

/// <summary>Pure pricing rules of the online-store add-on (see docs/ONLINE-STORE-PLAN-CHARGES.md).</summary>
public static class OnlineStoreCharges
{
    public static decimal Round(decimal amount) => Math.Round(amount, 2, MidpointRounding.AwayFromZero);

    /// <summary>Price the client pays per year for a domain Opplat registers on their behalf.</summary>
    public static decimal DomainClientPrice(decimal registrarYearlyCost, decimal markupPercent, decimal handlingFee) =>
        Round(registrarYearlyCost * (1m + markupPercent / 100m) + handlingFee);

    /// <summary>Overage owed for a cycle; always zero for hard-capped plans and capped at a multiple of the plan fee.</summary>
    public static decimal TrafficOverage(StoreTrafficPlan plan, long pageViews)
    {
        if (plan.HardCap || plan.OverageBlockViews <= 0 || plan.OverageBlockPrice <= 0 || pageViews <= plan.MaxMonthlyPageViews)
        {
            return 0m;
        }

        var excess = pageViews - plan.MaxMonthlyPageViews;
        var blocks = (decimal)Math.Ceiling(excess / (double)plan.OverageBlockViews);
        var amount = blocks * plan.OverageBlockPrice;
        var cap = plan.MonthlyPrice * plan.OverageCapMultiplier;
        return Round(cap > 0 ? Math.Min(amount, cap) : amount);
    }

    /// <summary>Amount due now when moving to a more expensive plan part-way through a cycle.</summary>
    public static decimal UpgradeProration(decimal oldMonthlyFee, decimal newMonthlyFee, DateTime now, DateTime cycleStart, DateTime cycleEnd)
    {
        var difference = newMonthlyFee - oldMonthlyFee;
        if (difference <= 0 || cycleEnd <= cycleStart)
        {
            return 0m;
        }

        var totalDays = (cycleEnd - cycleStart).TotalDays;
        var remainingDays = Math.Clamp((cycleEnd - now).TotalDays, 0d, totalDays);
        return Round(difference * (decimal)(remainingDays / totalDays));
    }

    /// <summary>Whether a monthly traffic counter has crossed the given share (0-1) of the plan's page-view limit.</summary>
    public static bool ReachedShareOfLimit(StoreTrafficPlan plan, long pageViews, decimal share) =>
        plan.MaxMonthlyPageViews > 0 && pageViews >= plan.MaxMonthlyPageViews * share;

    public static DateTime NextCycleEnd(DateTime cycleStart) => cycleStart.AddMonths(1);
}
