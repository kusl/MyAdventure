using System.Diagnostics.Metrics;
using Microsoft.Extensions.Logging;
using MyAdventure.Core.Numerics;

namespace MyAdventure.Core.Services;

public sealed record AutoPlayStep
{
    public BigDouble PrestigeAngels { get; init; }
    public string? BusinessId { get; init; }
    public long Bought { get; init; }
    public bool ManagerHired { get; init; }
    public bool MilestoneReached { get; init; }
    public int Started { get; init; }
    public AutoPlayPlan? Goal { get; init; }
    public double GoalEtaSeconds { get; init; } = double.PositiveInfinity;

    public bool Prestiged => PrestigeAngels.Sign > 0;

    public bool Purchased => Bought > 0 || ManagerHired;
}

public sealed partial class AutoPlayer
{
    public const string TelemetryName = "MyAdventure.AutoPlay";

    private static readonly Meter AutoMeter = new(TelemetryName);
    private static readonly Counter<long> ActionCounter = AutoMeter.CreateCounter<long>("autoplay.actions");

    private readonly GameEngine _engine;
    private readonly ILogger<AutoPlayer> _logger;
    private readonly TimeProvider _time;
    private DateTimeOffset? _nextStepAt;

    public AutoPlayer(GameEngine engine, ILogger<AutoPlayer> logger, TimeProvider? timeProvider = null)
    {
        _engine = engine;
        _logger = logger;
        _time = timeProvider ?? TimeProvider.System;
    }

    public static TimeSpan StepInterval { get; } = TimeSpan.FromMilliseconds(250);

    public bool IsEnabled { get; private set; }

    public AutoPlayStep? LastStep { get; private set; }

    public bool Enable()
    {
        if (IsEnabled) return false;
        IsEnabled = true;
        _nextStepAt = null;
        LastStep = null;
        LogEnabled();
        return true;
    }

    public bool Disable()
    {
        if (!IsEnabled) return false;
        IsEnabled = false;
        LastStep = null;
        LogDisabled();
        return true;
    }

    public AutoPlayStep? Update()
    {
        if (!IsEnabled) return null;

        var now = _time.GetUtcNow();
        if (_nextStepAt is { } next && now < next) return null;
        _nextStepAt = now + StepInterval;

        return LastStep = Step();
    }

    public AutoPlayStep Step()
    {
        if (AutoPlayStrategy.ShouldPrestige(_engine))
        {
            var (angels, success) = _engine.Prestige();
            if (success)
            {
                Record("prestige", 1);
                LogPrestiged(angels.ToCanonicalString());
                return WithGoal(new AutoPlayStep { PrestigeAngels = angels });
            }
        }

        var step = new AutoPlayStep();
        if (AutoPlayStrategy.Assess(_engine).Plan is { } plan && _engine.Cash >= plan.Cost)
        {
            step = Purchase(plan);
        }

        return WithGoal(step with { Started = StartIdleBusinesses() });
    }

    private AutoPlayStep Purchase(AutoPlayPlan plan)
    {
        var business = _engine.Businesses.First(b => b.Id == plan.BusinessId);
        var milestoneBefore = business.MilestoneMultiplier;
        var speedBefore = business.SpeedMultiplier;

        var outcome = AutoPlayStrategy.Apply(_engine, plan);
        if (!outcome.Acted) return new AutoPlayStep();

        if (outcome.Bought > 0) Record("buy", outcome.Bought);
        if (outcome.ManagerHired) Record("manager", 1);
        LogPurchased(outcome.Bought, business.Name, outcome.ManagerHired);

        return new AutoPlayStep
        {
            BusinessId = plan.BusinessId,
            Bought = outcome.Bought,
            ManagerHired = outcome.ManagerHired,
            MilestoneReached = business.MilestoneMultiplier > milestoneBefore || business.SpeedMultiplier > speedBefore,
        };
    }

    private int StartIdleBusinesses()
    {
        var started = 0;
        foreach (var business in _engine.Businesses)
        {
            if (business is { Owned: > 0, IsRunning: false } && _engine.StartBusiness(business.Id)) started++;
        }

        if (started > 0) Record("start", started);
        return started;
    }

    private AutoPlayStep WithGoal(AutoPlayStep step)
    {
        var assessment = AutoPlayStrategy.Assess(_engine);
        if (assessment.Plan is not { } goal) return step with { Goal = null };

        var cash = _engine.Cash;
        var eta = cash >= goal.Cost ? 0.0
            : assessment.Income.Sign > 0 ? ((goal.Cost - cash) / assessment.Income).ToDouble()
            : double.PositiveInfinity;

        return step with { Goal = goal, GoalEtaSeconds = double.IsNaN(eta) ? double.PositiveInfinity : eta };
    }

    private static void Record(string kind, long count) =>
        ActionCounter.Add(count, new KeyValuePair<string, object?>("kind", kind));

    [LoggerMessage(LogLevel.Information, "Auto-play enabled")]
    private partial void LogEnabled();

    [LoggerMessage(LogLevel.Information, "Auto-play disabled")]
    private partial void LogDisabled();

    [LoggerMessage(LogLevel.Information, "Auto-play prestiged for {Angels} angels")]
    private partial void LogPrestiged(string angels);

    [LoggerMessage(LogLevel.Debug, "Auto-play bought {Count} {Business} (manager: {Manager})")]
    private partial void LogPurchased(long count, string business, bool manager);
}
