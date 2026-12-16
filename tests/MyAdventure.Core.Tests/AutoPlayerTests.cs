using Microsoft.Extensions.Logging.Abstractions;
using MyAdventure.Core.Entities;
using MyAdventure.Core.Numerics;
using MyAdventure.Core.Services;
using Shouldly;

namespace MyAdventure.Core.Tests;

public class AutoPlayerTests : IAsyncLifetime
{
    private readonly ManualTimeProvider _clock = new();
    private readonly GameEngine _engine;
    private readonly AutoPlayer _auto;

    public AutoPlayerTests()
    {
        _engine = new GameEngine(new InMemoryGameStateRepository(), NullLogger<GameEngine>.Instance, _clock);
        _auto = new AutoPlayer(_engine, NullLogger<AutoPlayer>.Instance, _clock);
    }

    public async ValueTask InitializeAsync() => await _engine.LoadAsync(TestContext.Current.CancellationToken);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private Business Lemonade => _engine.Businesses.First(b => b.Id == "lemonade");

    [Fact]
    public void Update_WhenDisabled_DoesNothing()
    {
        _auto.Update().ShouldBeNull();

        Lemonade.Owned.ShouldBe(0);
        _engine.Cash.ShouldBe(new BigDouble(5));
    }

    [Fact]
    public void EnableAndDisable_ReportStateChangesOnce()
    {
        _auto.Enable().ShouldBeTrue();
        _auto.Enable().ShouldBeFalse();
        _auto.IsEnabled.ShouldBeTrue();

        _auto.Disable().ShouldBeTrue();
        _auto.Disable().ShouldBeFalse();
        _auto.IsEnabled.ShouldBeFalse();
        _auto.LastStep.ShouldBeNull();
    }

    [Fact]
    public void FirstUpdate_OnFreshGame_BuysAndRunsTheFirstLemonadeStand()
    {
        _auto.Enable();

        var step = _auto.Update();

        step.ShouldNotBeNull();
        step.BusinessId.ShouldBe("lemonade");
        step.Bought.ShouldBe(1);
        step.Started.ShouldBe(1);
        Lemonade.Owned.ShouldBe(1);
        Lemonade.IsRunning.ShouldBeTrue();
        _engine.Cash.ToDouble().ShouldBe(1.0, tolerance: 1e-9);
    }

    [Fact]
    public void Update_IsThrottledToTheStepInterval()
    {
        _auto.Enable();
        _auto.Update().ShouldNotBeNull();

        _clock.Advance(AutoPlayer.StepInterval - TimeSpan.FromMilliseconds(1));
        _auto.Update().ShouldBeNull();

        _clock.Advance(TimeSpan.FromMilliseconds(1));
        _auto.Update().ShouldNotBeNull();
    }

    [Fact]
    public void Update_ReportsTheNextGoalWithAnEta()
    {
        _auto.Enable();

        var step = _auto.Update();

        step.ShouldNotBeNull();
        step.Goal.ShouldNotBeNull();
        step.Goal.Cost.Sign.ShouldBeGreaterThan(0);
        double.IsFinite(step.GoalEtaSeconds).ShouldBeTrue();
        step.GoalEtaSeconds.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void Step_RestartsIdleUnmanagedBusinesses()
    {
        _engine.Cash = new BigDouble(4);
        _engine.BuyBusiness("lemonade");
        Lemonade.IsRunning = false;
        _engine.Cash = BigDouble.Zero;

        var step = _auto.Step();

        step.Started.ShouldBe(1);
        step.Purchased.ShouldBeFalse();
        Lemonade.IsRunning.ShouldBeTrue();
    }

    [Fact]
    public void Step_WhenPrestigeDoublesIncome_Prestiges()
    {
        _engine.LifetimeEarnings = new BigDouble(1e16);

        var step = _auto.Step();

        step.Prestiged.ShouldBeTrue();
        step.PrestigeAngels.Sign.ShouldBeGreaterThan(0);
        _engine.PrestigeCount.ShouldBe(1);
        _engine.Businesses.All(b => b.Owned == 0).ShouldBeTrue();
    }

    [Fact]
    public void Step_WhenPrestigeIsWorthLittle_KeepsBuilding()
    {
        _engine.AngelInvestors = new BigDouble(1000);
        _engine.LifetimeEarnings = new BigDouble(4.6e15);

        _engine.PotentialAngels.ShouldBeGreaterThanOrEqualTo(BigDouble.One);
        AutoPlayStrategy.ShouldPrestige(_engine).ShouldBeFalse();

        var step = _auto.Step();

        step.Prestiged.ShouldBeFalse();
        _engine.PrestigeCount.ShouldBe(0);
    }

    [Fact]
    public void Step_CrossingAMilestone_IsReported()
    {
        _engine.Cash = new BigDouble(1.0, 30);
        Lemonade.Owned = 24;
        Lemonade.HasManager = true;

        var step = _auto.Step();

        step.Purchased.ShouldBeTrue();
        step.BusinessId.ShouldBe("lemonade");
        step.MilestoneReached.ShouldBeTrue();
    }

    [Fact]
    public void Step_NeverOverdraws()
    {
        _auto.Enable();
        for (var i = 0; i < 2_000; i++)
        {
            _clock.Advance(AutoPlayer.StepInterval);
            _engine.Tick(AutoPlayer.StepInterval.TotalSeconds);
            _auto.Update();
            _engine.Cash.Sign.ShouldBeGreaterThanOrEqualTo(0);
        }
    }

    [Fact]
    public void PlayingLive_ForTwoMinutes_HiresAManagerAndGrowsIncome()
    {
        _auto.Enable();
        var frame = TimeSpan.FromMilliseconds(50);

        for (var elapsed = TimeSpan.Zero; elapsed < TimeSpan.FromMinutes(2); elapsed += frame)
        {
            _clock.Advance(frame);
            _engine.Tick(frame.TotalSeconds);
            _auto.Update();
        }

        _engine.Businesses.Any(b => b.HasManager).ShouldBeTrue();
        _engine.Businesses.Count(b => b.Owned > 0).ShouldBeGreaterThan(1);
        _engine.LifetimeEarnings.ShouldBeGreaterThan(new BigDouble(1_000));
    }

    [Fact]
    public void Strategy_AndAutoPlayer_PickTheSameMove()
    {
        _engine.Cash = new BigDouble(1.0, 6);
        var plan = AutoPlayStrategy.Assess(_engine).Plan;
        plan.ShouldNotBeNull();

        var step = _auto.Step();

        step.BusinessId.ShouldBe(plan.BusinessId);
    }
}
