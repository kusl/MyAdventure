using Android.App;
using Android.Content.PM;
using Android.OS;
using Avalonia.Android;

namespace MyAdventure.Android;

[Activity(
    Label = "MyAdventure",
    Theme = "@style/MyTheme.NoActionBar",
    Icon = "@drawable/icon",
    MainLauncher = true,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode)]
public sealed class MainActivity : AvaloniaMainActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        AndroidKeepAwake.Instance.Attach(this);
    }

    protected override void OnDestroy()
    {
        AndroidKeepAwake.Instance.Detach(this);
        base.OnDestroy();
    }
}
