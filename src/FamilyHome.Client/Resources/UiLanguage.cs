using System.Globalization;

namespace FamilyHome.Client.Resources;

/// <summary>
/// The app has German (neutral) and English texts. For any other system language the texts fall back to German, so
/// dates and other formatted values have to be German as well; otherwise a screen mixes two languages.
/// </summary>
public static class UiLanguage
{
    private static readonly CultureInfo Fallback = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>The system culture if the app has texts for its language, otherwise German.</summary>
    public static CultureInfo Resolve(CultureInfo system) =>
        system.TwoLetterISOLanguageName is "de" or "en" ? system : Fallback;

    /// <summary>Sets the UI culture of the app; call before any view is loaded.</summary>
    public static void Apply()
    {
        var culture = Resolve(CultureInfo.CurrentUICulture);
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentUICulture = culture;
    }
}
