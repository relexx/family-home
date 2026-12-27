using Android.App;
using Android.Content.PM;
using Avalonia.Android;

namespace FamilyHome.Client.Droid;

[Activity(
    Label = "FamilyHome",
    Theme = "@style/MyTheme.NoActionBar",
    Icon = "@drawable/icon",
    MainLauncher = true,
    LaunchMode = LaunchMode.SingleTop,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode)]
public class MainActivity : AvaloniaMainActivity
{
}
