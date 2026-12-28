using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FamilyHome.Client.Resources;
using FamilyHome.Client.Sync;
using FamilyHome.Client.ViewModels;

namespace FamilyHome.Client.Features.More;

/// <summary>
/// The "More" tab: the sync status and "Sync now". The status follows <see cref="SyncEngine.StatusChanged"/>, so it
/// shows the result of the sync at startup and of every later run, not only of a run started here.
/// </summary>
public partial class MoreViewModel : ViewModelBase
{
    private readonly SyncEngine _sync;
    private readonly SynchronizationContext? _ui;

    public MoreViewModel(SyncEngine sync)
    {
        _sync = sync;
        _ui = SynchronizationContext.Current; // the UI thread in the app; none in plain unit tests
        // Subscribe before reading: the engine may already run (Android creates this view model after the engine
        // started), and a change between the two would otherwise be missed. The event comes on the sync's thread.
        sync.StatusChanged += (_, _) => OnUiThread(() => SyncStatus = Describe(_sync.Status));
        SyncStatus = Describe(sync.Status);
    }

    [ObservableProperty]
    public partial string SyncStatus { get; set; }

    [RelayCommand]
    private Task SyncNowAsync() => _sync.SyncNowAsync();

    internal static string Describe(SyncStatus status) => status switch
    {
        Sync.SyncStatus.NotConnected => Strings.SyncNotConnected,
        Sync.SyncStatus.Syncing => Strings.SyncRunning,
        Sync.SyncStatus.Synced => Strings.SyncSucceeded,
        Sync.SyncStatus.Offline => Strings.SyncOffline,
        _ => Strings.SyncFailed,
    };

    private void OnUiThread(Action apply)
    {
        if (_ui is null) apply();
        else _ui.Post(_ => apply(), null);
    }
}
