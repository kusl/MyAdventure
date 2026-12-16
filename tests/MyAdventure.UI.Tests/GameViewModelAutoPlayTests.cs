using Microsoft.Extensions.Logging.Abstractions;
using MyAdventure.Core.Numerics;
using MyAdventure.Core.Services;
using MyAdventure.Shared.Feedback;
using MyAdventure.Shared.Services;
using MyAdventure.Shared.ViewModels;
using NSubstitute;
using Shouldly;

namespace MyAdventure.UI.Tests;

public class GameViewModelAutoPlayTests : IAsyncLifetime
{
    private readonly ManualTimeProvider _clock = new();
    private readonly InMemoryGameStateRepository _repository = new();
    private readonly IFeedbackService _feedback = Substitute.For<IFeedbackService>();
    private readonly IKeepAwake _keepAwake = Substitute.For<IKeepAwake>();
    private readonly ToastService _toasts;
    private readonly GameEngine _engine;
    private readonly AutoPlayer _auto;
    private readonly GameViewModel _vm;

    public GameViewModelAutoPlayTests()
    {
        _toasts = new ToastService(_clock);
        _engine = Ui.CreateEngine(_clock, _repository);
        _auto = new AutoPlayer(_engine, NullLogger<AutoPlayer>.Instance, _clock);
        _vm = Ui.CreateGame(_engine, _clock, _toasts, _feedback, auto: _auto, keepAwake: _keepAwake);
    }

    public async ValueTask InitializeAsync()
    {
        await _vm.InitializeAsync();
        _feedback.ClearReceivedCalls();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private void Frame(TimeSpan? by = null)
    {
        _clock.Advance(by ?? AutoPlayer.StepInterval);
        _vm.OnTick();
    }

    [Fact]
    public void ToggleAuto_TurnsOnAndKeepsTheDeviceAwake()
    {
        _vm.ToggleAutoCommand.Execute(null);

        _vm.IsAutoPlaying.ShouldBeTrue();
        _auto.IsEnabled.ShouldBeTrue();
        _vm.AutoStatusText.ShouldNotBeNullOrWhiteSpace();
        _keepAwake.Received(1).SetActive(true);
        _feedback.Received(1).Play(FeedbackCue.Tap);
        _toasts.ActiveToasts.ShouldContain(t => t.Message.StartsWith("Auto play on", StringComparison.Ordinal));
    }

    [Fact]
    public void ToggleAuto_Twice_TurnsOffAndReleasesTheDevice()
    {
        _vm.ToggleAutoCommand.Execute(null);
        _vm.ToggleAutoCommand.Execute(null);

        _vm.IsAutoPlaying.ShouldBeFalse();
        _auto.IsEnabled.ShouldBeFalse();
        _vm.AutoStatusText.ShouldBeEmpty();
        _keepAwake.Received(1).SetActive(false);
    }

    [Fact]
    public void ToggleAuto_RaisesPropertyChangedForTheButton()
    {
        var changed = new List<string?>();
        _vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        _vm.ToggleAutoCommand.Execute(null);

        changed.ShouldContain(nameof(GameViewModel.IsAutoPlaying));
        changed.ShouldContain(nameof(GameViewModel.AutoStatusText));
    }

    [Fact]
    public void OnTick_WithAutoOn_PlaysTheGameAndDescribesTheNextGoal()
    {
        _vm.ToggleAutoCommand.Execute(null);

        Frame();

        _engine.Businesses.First(b => b.Id == "lemonade").Owned.ShouldBe(1);
        _vm.Businesses.First(b => b.Id == "lemonade").Owned.ShouldBe(1);
        _vm.AutoStatusText.ShouldStartWith("Next: ");
        _vm.AutoStatusText.ShouldContain("Lemonade Stand");
    }

    [Fact]
    public void OnTick_WithAutoOff_DoesNotPlay()
    {
        Frame();

        _engine.Businesses.All(b => b.Owned == 0).ShouldBeTrue();
    }

    [Fact]
    public void OnTick_AutoPurchases_StayQuietUnlessSomethingNotableHappens()
    {
        _vm.ToggleAutoCommand.Execute(null);
        _feedback.ClearReceivedCalls();

        Frame();

        _feedback.DidNotReceive().Play(FeedbackCue.Purchase);
        _feedback.DidNotReceive().Play(FeedbackCue.Tap);
    }

    [Fact]
    public void OnTick_AutoHiringAManager_PlaysManagerCue()
    {
        _engine.Cash = new BigDouble(1.0, 6);
        _engine.BuyMultiple("lemonade", 24);
        _vm.ToggleAutoCommand.Execute(null);
        _feedback.ClearReceivedCalls();

        for (var i = 0; i < 40 && !_engine.Businesses.Any(b => b.HasManager); i++) Frame();

        _engine.Businesses.Any(b => b.HasManager).ShouldBeTrue();
        _feedback.Received().Play(FeedbackCue.Manager);
    }

    [Fact]
    public void OnTick_AutoPrestige_RebuildsCardsSavesAndCelebrates()
    {
        _engine.LifetimeEarnings = new BigDouble(1e16);
        _engine.Cash = new BigDouble(1.0, 9);
        _engine.BuyMultiple("lemonade", 30);
        _vm.ToggleAutoCommand.Execute(null);
        var cardsBefore = _vm.Businesses.ToList();
        var savesBefore = _repository.Saved.Count;

        Frame();

        _engine.PrestigeCount.ShouldBe(1);
        _vm.PrestigeCount.ShouldBe(1);
        _vm.Businesses.Count.ShouldBe(6);
        _vm.Businesses.ShouldAllBe(card => !cardsBefore.Contains(card));
        _vm.Businesses.Select(card => card.Model).ToList().ShouldBe(_engine.Businesses.ToList());
        _repository.Saved.Count.ShouldBeGreaterThan(savesBefore);
        _feedback.Received(1).Play(FeedbackCue.Prestige);
        _toasts.ActiveToasts.ShouldContain(t => t.Message.StartsWith("Auto prestige!", StringComparison.Ordinal));
    }

    [Fact]
    public void ManualPlay_StillWorksWhileAutoIsOn()
    {
        _engine.Cash = new BigDouble(100);
        _vm.ToggleAutoCommand.Execute(null);

        _vm.Businesses.First(b => b.Id == "newspaper").BuyBusinessCommand.Execute(null);

        _engine.Businesses.First(b => b.Id == "newspaper").Owned.ShouldBe(1);
    }
}
