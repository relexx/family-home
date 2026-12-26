using Android.App;
using Android.Runtime;
using Avalonia;
using Avalonia.Android;
using FamilyHome.Client.Data;

namespace FamilyHome.Client.Droid;

[Application]
public class Application : AvaloniaAndroidApplication<App>
{
    protected Application(nint javaReference, JniHandleOwnership transfer) : base(javaReference, transfer)
    {
    }

    public override void OnCreate()
    {
        LocalDbContext.DatabasePath = System.IO.Path.Combine(FilesDir!.AbsolutePath, "familyhome.db");
#if DEBUG
        // Development connection: files copied with "adb exec-in run-as app.familyhome" (README)
        FamilyHome.Client.Sync.DevSyncConnection.CertificatePath = System.IO.Path.Combine(FilesDir.AbsolutePath, "dev-device.p12");
        FamilyHome.Client.Sync.DevSyncConnection.RootPath = System.IO.Path.Combine(FilesDir.AbsolutePath, "caddy-root.crt");
#endif
        base.OnCreate();
    }

    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder) =>
        base.CustomizeAppBuilder(builder).WithInterFont();
}
