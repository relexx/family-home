using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using FamilyHome.Client.Data;
using FamilyHome.Client.Features.Calendar;
using FamilyHome.Client.Features.Lists;
using FamilyHome.Client.Features.More;
using FamilyHome.Client.Features.Today;
using FamilyHome.Client.Platform;
using FamilyHome.Client.Resources;
using FamilyHome.Client.Sync;
using FamilyHome.Client.ViewModels;
using FamilyHome.Client.Views;
using Microsoft.Extensions.DependencyInjection;

namespace FamilyHome.Client;

public partial class App : Application
{
    /// <summary>
    /// Set by the head project before start-up to register platform services (Android: AlarmManager,
    /// notifications …). Without a registration the desktop fallbacks are used.
    /// </summary>
    public static Action<IServiceCollection>? ConfigurePlatformServices { get; set; }

    public static IServiceProvider Services { get; private set; } = null!;

    public override void Initialize()
    {
        UiLanguage.Apply(); // before XAML loads, which reads the string resources
        AvaloniaXamlLoader.Load(this);
#if DEBUG
        this.AttachDeveloperTools();
#endif
    }

    public override void OnFrameworkInitializationCompleted()
    {
        Services = BuildServices();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new MainWindow { DataContext = Services.GetRequiredService<MainViewModel>() };
        }
        else if (ApplicationLifetime is IActivityApplicationLifetime activity)
        {
            activity.MainViewFactory = () => new PageNavigationHost
            {
                Page = new MainView { DataContext = Services.GetRequiredService<MainViewModel>() },
            };
        }
        else if (ApplicationLifetime is ISingleViewApplicationLifetime singleView)
        {
            singleView.MainView = new PageNavigationHost
            {
                Page = new MainView { DataContext = Services.GetRequiredService<MainViewModel>() },
            };
        }

        base.OnFrameworkInitializationCompleted();

        // Not awaited: the UI never waits for the network; failures end up in the sync status
        if (Services.GetService<ISyncConnection>() is not null) _ = Services.GetRequiredService<SyncEngine>().StartAsync();
    }

    private static ServiceProvider BuildServices()
    {
        var services = new ServiceCollection();

        services.AddSingleton<IPlatformServices, DesktopPlatformServices>();
        ConfigurePlatformServices?.Invoke(services); // a later registration replaces the fallback

        services.AddDbContext<LocalDbContext>(ServiceLifetime.Transient);
        services.AddSingleton<Func<LocalDbContext>>(sp => () => sp.GetRequiredService<LocalDbContext>());
        services.AddSingleton<LocalStore>();
#if DEBUG
        // Development connection with the dev-device certificate; release builds have none until enrollment
        if (DevSyncConnection.TryLoad() is { } devConnection) services.AddSingleton<ISyncConnection>(devConnection);
#endif
        services.AddSingleton<SyncEngine>();

        services.AddSingleton<MainViewModel>();
        services.AddTransient<TodayViewModel>();
        services.AddTransient<CalendarViewModel>();
        services.AddTransient<ListsViewModel>();
        services.AddTransient<MoreViewModel>();

        return services.BuildServiceProvider();
    }
}
