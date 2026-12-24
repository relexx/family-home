using System.Xml.Linq;
using FamilyHome.Shared.Holidays;
using FamilyHome.Shared.Model;

namespace FamilyHome.Shared.Tests;

public class GermanHolidaysTests
{
    [Theory]
    [InlineData(2024, 3, 31)]
    [InlineData(2025, 4, 20)]
    [InlineData(2026, 4, 5)]
    [InlineData(2027, 3, 28)]
    public void EasterSunday_IsCorrect(int year, int month, int day) =>
        Assert.Equal(new DateOnly(year, month, day), GermanHolidays.EasterSunday(year));

    [Fact]
    public void Bavaria2026_HasTwelveHolidays()
    {
        // Without Assumption Day (in BY it applies only in municipalities with a mostly Catholic population)
        var holidays = GermanHolidays.For(2026, FederalState.BY);
        Assert.Equal(12, holidays.Count);
        Assert.Contains(holidays, h => string.Equals(h.Key, "corpus-christi", StringComparison.Ordinal) && h.Date == new DateOnly(2026, 6, 4));
    }

    [Fact]
    public void Saxony_HasRepentanceDayOnWednesdayBeforeNov23()
    {
        var day = Assert.Single(GermanHolidays.For(2026, FederalState.SN), h => string.Equals(h.Key, "repentance-day", StringComparison.Ordinal));
        Assert.Equal(new DateOnly(2026, 11, 18), day.Date);
    }

    [Fact]
    public void For_ReturnsOnlyKnownKeys()
    {
        for (var year = 2015; year <= 2035; year++)
        {
            foreach (var state in Enum.GetValues<FederalState>())
            {
                foreach (var holiday in GermanHolidays.For(year, state))
                {
                    Assert.True(GermanHolidays.AllKeys.Contains(holiday.Key, StringComparer.Ordinal), $"{year} {state}: unknown key {holiday.Key}");
                }
            }
        }
    }

    [Fact]
    public void ResourceName_ReplacesDashes() =>
        Assert.Equal("Holiday_new_year", GermanHolidays.ResourceName("new-year"));

    [Theory]
    [InlineData("Strings.resx")]
    [InlineData("Strings.en.resx")]
    public void EveryKey_HasADisplayName(string file)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "ClientResources", file);
        var values = XDocument.Load(path).Root!.Elements("data")
            .ToDictionary(d => (string)d.Attribute("name")!, d => (string?)d.Element("value"), StringComparer.Ordinal);

        var missing = GermanHolidays.AllKeys
            .Where(key => !values.TryGetValue(GermanHolidays.ResourceName(key), out var value) || string.IsNullOrWhiteSpace(value))
            .Select(key => $"{file}: {key}")
            .ToList();

        Assert.True(missing.Count == 0, "No display name for: " + string.Join(", ", missing));
    }
}
