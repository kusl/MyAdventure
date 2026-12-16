using MyAdventure.Core.Entities;
using MyAdventure.Core.Numerics;

namespace MyAdventure.Core.Services;

public sealed record AutoPlayPlan(string BusinessId, long Count, bool HireManager, BigDouble Cost, double Score);

public sealed record AutoPlayAssessment(bool Managed, BigDouble Income, AutoPlayPlan? Plan);

public readonly record struct AutoPlayOutcome(long Bought, bool ManagerHired)
{
    public bool Acted => Bought > 0 || ManagerHired;
}

public static class AutoPlayStrategy
{
    public const double ClickIntervalSeconds = 1.0;
    public const double DefaultPrestigeIncomeMultiplier = 2.0;

    public static bool ShouldPrestige(GameEngine engine, double incomeMultiplier = DefaultPrestigeIncomeMultiplier)
    {
        ArgumentNullException.ThrowIfNull(engine);
        return incomeMultiplier > 0
            && engine.PotentialAngels >= BigDouble.One
            && engine.PrestigeIncomeMultiplier >= new BigDouble(incomeMultiplier);
    }

    public static AutoPlayAssessment Assess(GameEngine engine)
    {
        ArgumentNullException.ThrowIfNull(engine);

        var businesses = engine.Businesses;
        var managed = businesses.Any(b => b.HasManager);
        var income = managed ? engine.IncomePerSecond : ClickIncome(businesses);
        return new AutoPlayAssessment(managed, income, Choose(businesses, engine.Cash, engine.AngelBonus, income, managed));
    }

    public static AutoPlayOutcome Apply(GameEngine engine, AutoPlayPlan plan)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(plan);

        var bought = 0L;
        if (plan.Count > 0)
        {
            bought = engine.BuyMultiple(plan.BusinessId, plan.Count);
            if (bought < plan.Count) return new AutoPlayOutcome(bought, false);
        }

        return new AutoPlayOutcome(bought, plan.HireManager && engine.BuyManager(plan.BusinessId));
    }

    public static BigDouble ClickRate(Business business)
    {
        ArgumentNullException.ThrowIfNull(business);
        if (business.Owned <= 0) return BigDouble.Zero;
        return business.Revenue / new BigDouble(Math.Max(business.CycleTimeSeconds, ClickIntervalSeconds));
    }

    public static BigDouble ClickIncome(IReadOnlyList<Business> businesses)
    {
        ArgumentNullException.ThrowIfNull(businesses);
        var total = BigDouble.Zero;
        foreach (var b in businesses) total += ClickRate(b);
        return total;
    }

    public static IEnumerable<long> Targets(Business business, long minOwned)
    {
        ArgumentNullException.ThrowIfNull(business);

        var owned = business.Owned;
        var doubling = Math.Max(1L, (long)Math.Round(Math.Log(2.0) / Math.Log(business.CostMultiplier)));
        yield return owned < 25 ? owned + 1 : owned + doubling;
        if (Milestone.NextMilestone(owned) is { } revenue) yield return revenue.Threshold;
        if (SpeedMilestone.NextSpeedMilestone(owned) is { } speed) yield return speed.Threshold;
        if (owned == minOwned && CrossBusinessSpeedBonus.NextThreshold(minOwned) is { } cross) yield return cross;
    }

    private static AutoPlayPlan? Choose(IReadOnlyList<Business> businesses, BigDouble cash, BigDouble angelBonus, BigDouble income, bool managed)
    {
        var minOwned = businesses.Count == 0 ? 0L : Math.Max(0L, businesses.Min(b => b.Owned));
        var cross = CrossBusinessSpeedBonus.CalculateSpeedMultiplier(minOwned);
        var baseSum = BigDouble.Zero;
        foreach (var b in businesses)
            baseSum += managed ? (b.HasManager && b.Owned > 0 ? b.RevenuePerSecond : BigDouble.Zero) : ClickRate(b);

        AutoPlayPlan? best = null;

        foreach (var b in businesses)
        {
            foreach (var target in Targets(b, minOwned))
            {
                var count = target - b.Owned;
                if (count <= 0) continue;

                var cost = b.CostOf(count);
                var after = b with { Owned = target };
                var newMin = businesses.Min(x => x.Id == b.Id ? target : x.Owned);
                var newCross = CrossBusinessSpeedBonus.CalculateSpeedMultiplier(newMin);
                var withManager = managed && !b.HasManager;
                if (withManager) cost += GameBalance.ManagerCost(b);

                var before = managed ? (b.HasManager ? b.RevenuePerSecond : BigDouble.Zero) : ClickRate(b);
                var gained = managed ? after.RevenuePerSecond : ClickRate(after);
                var newIncome = (baseSum - before + gained) * newCross * angelBonus;
                Consider(ref best, cost, newIncome - income, income, cash, b.Id, count, withManager);
            }

            if (!b.HasManager && b.Owned > 0)
            {
                var gain = (managed ? b.RevenuePerSecond : b.RevenuePerSecond - ClickRate(b)) * cross * angelBonus;
                Consider(ref best, GameBalance.ManagerCost(b), gain, income, cash, b.Id, 0, true);
            }
        }

        return best;
    }

    private static void Consider(ref AutoPlayPlan? best, BigDouble cost, BigDouble gain, BigDouble income, BigDouble cash, string id, long count, bool manager)
    {
        if (gain.Sign <= 0) return;

        var payback = (cost / gain).ToDouble();
        var wait = cash >= cost ? 0.0 : income.Sign > 0 ? ((cost - cash) / income).ToDouble() : double.PositiveInfinity;
        var score = wait + payback;
        if (!double.IsFinite(score)) return;
        if (best is null || score < best.Score) best = new AutoPlayPlan(id, count, manager, cost, score);
    }
}
