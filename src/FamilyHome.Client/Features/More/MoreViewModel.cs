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
        try
        {
            SyncStatus = await sync.SyncNowAsync() ? Strings.SyncSucceeded : Strings.SyncFailed;
        }
        catch (NotImplementedException)
        {
            SyncStatus = Strings.SyncFailed;
        }
    }
}
