using FamilyHome.Shared.Model;

namespace FamilyHome.Shared.Holidays;

/// <summary>A public holiday. <see cref="Key"/> is stable; the client looks up the display name in its resx files
/// (<see cref="GermanHolidays.ResourceName"/>).</summary>
public sealed record Holiday(DateOnly Date, string Key);

/// <summary>
/// Gesetzliche Feiertage in Deutschland pro Bundesland, lokal berechnet (keine externe Abhängigkeit).
/// Feiertage, die nur in Teilen eines Landes gelten (Fronleichnam in Teilen von SN/TH,
/// Mariä Himmelfahrt in Teilen von BY, Augsburger Friedensfest), sind bewusst nicht enthalten.
/// </summary>
public static class GermanHolidays
{
    /// <summary>All keys that <see cref="For"/> can return.</summary>
    public static IReadOnlyList<string> AllKeys { get; } =
    [
        "new-year", "epiphany", "womens-day", "good-friday", "easter-sunday", "easter-monday", "labour-day",
        "ascension", "whit-sunday", "whit-monday", "corpus-christi", "assumption", "childrens-day", "unity-day",
        "reformation-day", "all-saints", "repentance-day", "christmas-1", "christmas-2",
    ];

    /// <summary>Name of the resx entry with the display name of a holiday, e.g. <c>Holiday_new_year</c>.</summary>
    public static string ResourceName(string key) => "Holiday_" + key.Replace('-', '_');

    public static IReadOnlyList<Holiday> For(int year, FederalState state)
    {
        var easter = EasterSunday(year);
        var list = new List<Holiday>
        {
            new(new DateOnly(year, 1, 1), "new-year"),
            new(easter.AddDays(-2), "good-friday"),
            new(easter.AddDays(1), "easter-monday"),
            new(new DateOnly(year, 5, 1), "labour-day"),
            new(easter.AddDays(39), "ascension"),
            new(easter.AddDays(50), "whit-monday"),
            new(new DateOnly(year, 10, 3), "unity-day"),
            new(new DateOnly(year, 12, 25), "christmas-1"),
            new(new DateOnly(year, 12, 26), "christmas-2"),
        };

        void AddIf(bool condition, DateOnly date, string key)
        {
            if (condition) list.Add(new Holiday(date, key));
        }

        AddIf(state is FederalState.BW or FederalState.BY or FederalState.ST,
            new DateOnly(year, 1, 6), "epiphany");
        AddIf((state == FederalState.BE && year >= 2019) || (state == FederalState.MV && year >= 2023),
            new DateOnly(year, 3, 8), "womens-day");
        AddIf(state == FederalState.BB, easter, "easter-sunday");
        AddIf(state == FederalState.BB, easter.AddDays(49), "whit-sunday");
        AddIf(state is FederalState.BW or FederalState.BY or FederalState.HE or FederalState.NW or FederalState.RP or FederalState.SL,
            easter.AddDays(60), "corpus-christi");
        AddIf(state == FederalState.SL, new DateOnly(year, 8, 15), "assumption");
        AddIf(state == FederalState.TH && year >= 2019, new DateOnly(year, 9, 20), "childrens-day");
        AddIf(IsReformationDayState(state, year) || year == 2017,
            new DateOnly(year, 10, 31), "reformation-day");
        AddIf(state is FederalState.BW or FederalState.BY or FederalState.NW or FederalState.RP or FederalState.SL,
            new DateOnly(year, 11, 1), "all-saints");
        AddIf(state == FederalState.SN, RepentanceDay(year), "repentance-day");

        list.Sort((a, b) => a.Date.CompareTo(b.Date));
        return list;
    }

    /// <summary>Ostersonntag nach der anonymen gregorianischen Osterformel (Meeus/Jones/Butcher).</summary>
    public static DateOnly EasterSunday(int year)
    {
        int a = year % 19, b = year / 100, c = year % 100;
        int d = b / 4, e = b % 4, f = (b + 8) / 25, g = (b - f + 1) / 3;
        int h = (19 * a + b - d - g + 15) % 30;
        int i = c / 4, k = c % 4;
        int l = (32 + 2 * e + 2 * i - h - k) % 7;
        int m = (a + 11 * h + 22 * l) / 451;
        int month = (h + l - 7 * m + 114) / 31;
        int day = (h + l - 7 * m + 114) % 31 + 1;
        return new DateOnly(year, month, day);
    }

    /// <summary>Mittwoch vor dem 23. November.</summary>
    private static DateOnly RepentanceDay(int year)
    {
        var date = new DateOnly(year, 11, 22);
        while (date.DayOfWeek != DayOfWeek.Wednesday) date = date.AddDays(-1);
        return date;
    }

    private static bool IsReformationDayState(FederalState state, int year) => state switch
    {
        FederalState.BB or FederalState.MV or FederalState.SN or FederalState.ST or FederalState.TH => true,
        FederalState.HB or FederalState.HH or FederalState.NI or FederalState.SH => year >= 2018,
        _ => false,
    };
}
