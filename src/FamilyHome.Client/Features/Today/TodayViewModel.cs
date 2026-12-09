using System.Globalization;
using FamilyHome.Client.Resources;
using FamilyHome.Client.ViewModels;
using FamilyHome.Shared.Holidays;
using FamilyHome.Shared.Model;

namespace FamilyHome.Client.Features.Today;

public partial class TodayViewModel : ViewModelBase
{
    public TodayViewModel()
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        Title = today.ToString(Strings.TodayTitleFormat, CultureInfo.CurrentUICulture);
        // TODO(backlog): federal state from the family settings
        var holiday = GermanHolidays.For(today.Year, FederalState.BY).FirstOrDefault(h => h.Date == today);
        HolidayText = holiday is null
            ? null
            : Strings.ResourceManager.GetString(GermanHolidays.ResourceName(holiday.Key), CultureInfo.CurrentUICulture);
    }

    public string Title { get; }
    public string? HolidayText { get; }
}
