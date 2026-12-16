using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FamilyHome.Client.Resources;
using FamilyHome.Client.Sync;
using FamilyHome.Client.ViewModels;

namespace FamilyHome.Client.Features.More;

public partial class MoreViewModel(SyncEngine sync) : ViewModelBase
{
    [ObservableProperty]
    public partial string SyncStatus { get; set; } = Strings.SyncNotConnected;

    [RelayCommand]
    private async Task SyncNowAsync()
    {
        SyncStatus = "…";
        await sync.SyncNowAsync();
        SyncStatus = sync.Status switch
        {
            Sync.SyncStatus.NotConnected => Strings.SyncNotConnected,
            Sync.SyncStatus.Synced => Strings.SyncSucceeded,
            _ => Strings.SyncFailed,
        };
    }
}
