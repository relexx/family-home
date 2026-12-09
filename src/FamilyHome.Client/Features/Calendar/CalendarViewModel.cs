using CommunityToolkit.Mvvm.ComponentModel;
using FamilyHome.Client.ViewModels;

namespace FamilyHome.Client.Features.Calendar;

public partial class CalendarViewModel : ViewModelBase
{
    public IReadOnlyList<CalendarMode> Modes { get; } = Enum.GetValues<CalendarMode>();

    [ObservableProperty]
    public partial CalendarMode Mode { get; set; } = CalendarMode.Month;
}
