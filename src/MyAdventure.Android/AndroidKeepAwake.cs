using Android.App;
using Android.Views;
using MyAdventure.Shared.Services;

namespace MyAdventure.Android;

public sealed class AndroidKeepAwake : IKeepAwake
{
    private readonly Lock _gate = new();
    private Activity? _activity;
    private bool _active;

    private AndroidKeepAwake()
    {
    }

    public static AndroidKeepAwake Instance { get; } = new();

    public void Attach(Activity activity)
    {
        ArgumentNullException.ThrowIfNull(activity);
        bool active;
        lock (_gate)
        {
            _activity = activity;
            active = _active;
        }
        Apply(activity, active);
    }

    public void Detach(Activity activity)
    {
        lock (_gate)
        {
            if (ReferenceEquals(_activity, activity)) _activity = null;
        }
    }

    public void SetActive(bool active)
    {
        Activity? activity;
        lock (_gate)
        {
            _active = active;
            activity = _activity;
        }
        if (activity is not null) Apply(activity, active);
    }

    private static void Apply(Activity activity, bool active) =>
        activity.RunOnUiThread(() =>
        {
            if (active) activity.Window?.AddFlags(WindowManagerFlags.KeepScreenOn);
            else activity.Window?.ClearFlags(WindowManagerFlags.KeepScreenOn);
        });
}
