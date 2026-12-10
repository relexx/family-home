using System.Globalization;
using Avalonia.Data.Converters;
using FamilyHome.Client.Resources;

namespace FamilyHome.Client.Features.Calendar;

/// <summary>Display name of a <see cref="CalendarMode"/> from the string resources.</summary>
public sealed class CalendarModeNameConverter : IValueConverter
{
    public static readonly CalendarModeNameConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is CalendarMode mode ? Name(mode) : null;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();

    public static string Name(CalendarMode mode) => mode switch
    {
        CalendarMode.Month => Strings.CalendarModeMonth,
        CalendarMode.Week => Strings.CalendarModeWeek,
        CalendarMode.ThreeDays => Strings.CalendarModeThreeDays,
        CalendarMode.Day => Strings.CalendarModeDay,
        CalendarMode.Agenda => Strings.CalendarModeAgenda,
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, null),
    };
}
