using Microsoft.Extensions.Logging.Abstractions;
using MyAdventure.Core.Entities;
using MyAdventure.Core.Numerics;
using MyAdventure.Core.Saves;
using MyAdventure.Core.Services;

namespace MyAdventure.Core.Tests.Balance;

public sealed record PrestigeEvent(int Number, double AtSeconds, double RunSeconds, double AngelsLog10, double LifetimeLog10);

public sealed record BalanceReport(
    double? FirstManagerSeconds,
    IReadOnlyList<PrestigeEvent> Prestiges,
    IReadOnlyList<(double AtSeconds, double IncomeLog10)> IncomeSamples,
    double EndSeconds,
    int Steps);

public sealed class BalanceBot
{
    private const double MinimumJumpSeconds = 1.01;
    private readonly GameEngine _engine;
    private readonly double _prestigeAtIncomeMultiplier;
    private double _now;
    private double _runStart;
    private double? _firstManager;
    private int _steps;
    private readonly List<PrestigeEvent> _prestiges = [];
    private readonly List<(double, double)> _samples = [];

    public BalanceBot(double prestigeAtIncomeMultiplier = 2.0, double seedLifetimeLog10 = double.NaN)
    {
        _prestigeAtIncomeMultiplier = prestigeAtIncomeMultiplier;
        _engine = new GameEngine(new InMemoryGameStateRepository(), NullLogger<GameEngine>.Instance);
        _engine.LoadAsync().GetAwaiter().GetResult();
        if (double.IsFinite(seedLifetimeLog10)) Seed(seedLifetimeLog10);
    }

    private void Seed(double lifetimeLog10)
    {
        var lifetime = new BigDouble(10.0).Pow(lifetimeLog10);
        var angels = GameEngine.CalculateAngels(lifetime);
        _engine.Restore(new GameSnapshot
        {
            Cash = new BigDouble(GameBalance.StartingCash),
            LifetimeEarnings = lifetime,
            AngelInvestors = angels,
            PrestigeCount = 1,
        });
    }

    public GameEngine Engine => _engine;

    public BalanceReport Play(double horizonSeconds, int maxPrestiges = int.MaxValue, int maxSteps = 200_000, IReadOnlyList<double>? sampleAt = null)
    {
        var samples = new Queue<double>(sampleAt ?? []);
        while (_now < horizonSeconds && _prestiges.Count < maxPrestiges && _steps < maxSteps)
        {
            _steps++;
            while (samples.Count > 0 && samples.Peek() <= _now)
            {
                samples.Dequeue();
                _samples.Add((_now, Log10(_engine.IncomePerSecond)));
            }

            if (AutoPlayStrategy.ShouldPrestige(_engine, _prestigeAtIncomeMultiplier))
            {
                var (_, ok) = _engine.Prestige();
                if (ok)
                {
                    _prestiges.Add(new PrestigeEvent(_engine.PrestigeCount, _now, _now - _runStart,
                        Log10(_engine.AngelInvestors), Log10(_engine.LifetimeEarnings)));
                    _runStart = _now;
                    continue;
                }
            }

            var (managed, income, choice) = AutoPlayStrategy.Assess(_engine);

            if (!managed)
            {
                if (choice is not null && _engine.Cash >= choice.Cost)
                {
                    Execute(choice);
                    continue;
                }
                foreach (var b in _engine.Businesses) _engine.StartBusiness(b.Id);
                _engine.Tick(AutoPlayStrategy.ClickIntervalSeconds);
                _now += AutoPlayStrategy.ClickIntervalSeconds;
                continue;
            }

            if (choice is null)
            {
                Advance(horizonSeconds - _now);
                break;
            }

            var cost = choice.Cost;
            if (_engine.Cash < cost)
            {
                var wait = ((cost - _engine.Cash) / income).ToDouble();
                if (!double.IsFinite(wait) || _now + wait > horizonSeconds)
                {
                    Advance(horizonSeconds - _now);
                    break;
                }
                Advance(Math.Max(wait * 1.000001, MinimumJumpSeconds));
                if (_engine.Cash < cost) continue;
            }
            Execute(choice);
        }

        while (samples.Count > 0 && samples.Peek() <= _now)
        {
            samples.Dequeue();
            _samples.Add((_now, Log10(_engine.IncomePerSecond)));
        }

        return new BalanceReport(_firstManager, _prestiges.ToList(), _samples.ToList(), _now, _steps);
    }

    private void Advance(double seconds)
    {
        if (seconds <= 0) return;
        if (seconds >= MinimumJumpSeconds) _engine.ApplyOfflineEarnings(TimeSpan.FromSeconds(seconds));
        _now += seconds;
    }

    private void Execute(AutoPlayPlan choice)
    {
        if (AutoPlayStrategy.Apply(_engine, choice).ManagerHired) _firstManager ??= _now;
    }

    private static double Log10(BigDouble value) => value.Sign > 0 ? value.Log10() : double.NegativeInfinity;
}
