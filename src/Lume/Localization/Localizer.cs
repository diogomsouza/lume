using System.Collections;
using System.Globalization;
using System.Resources;
using System.Windows;
using System.Windows.Markup;

namespace Lume.Localization;

internal static class Localizer
{
    internal static readonly (string Code, string Name)[] Languages =
    [
        ("en", "English"), ("pt", "Português"), ("es", "Español"), ("de", "Deutsch"),
        ("it", "Italiano"), ("fr", "Français"), ("ja", "日本語"), ("zh", "简体中文")
    ];

    // Capture the Windows display language before a user override changes the UI culture.
    private static readonly string windowsLanguage = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
    private static readonly ResourceManager manager = new("Lume.Localization.Strings", typeof(Localizer).Assembly);
    private static CultureInfo culture = CultureInfo.GetCultureInfo("en");
    private static ResourceDictionary? resources;

    internal static string? Preference { get; private set; }

    internal static string Active => culture.TwoLetterISOLanguageName;

    internal static XmlLanguage LanguageTag(string code) => XmlLanguage.GetLanguage(code switch
    {
        "pt" => "pt-BR",
        "zh" => "zh-Hans",
        _ => code
    });

    internal static string T(string key, params object[] args)
    {
        string value = manager.GetString(key, culture) ?? key;

        return args.Length == 0 ? value : string.Format(CultureInfo.CurrentCulture, value, args);
    }

    internal static void Select(string? code)
    {
        Preference = Languages.Any(item => item.Code == code) ? code : null;
        string selected = Preference ?? windowsLanguage;
        culture = CultureInfo.GetCultureInfo(Languages.Any(item => item.Code == selected) ? selected : "en");
        CultureInfo.CurrentUICulture = culture;

        if (Application.Current is { } app)
        {
            var dictionary = new ResourceDictionary { ["Lang.Culture"] = LanguageTag(Active) };

            foreach (DictionaryEntry entry in manager.GetResourceSet(CultureInfo.InvariantCulture, true, false)!)
            {
                string key = (string)entry.Key;
                dictionary["Lang." + key] = T(key);
            }

            var merged = app.Resources.MergedDictionaries;

            merged.Add(dictionary);

            if (resources != null)
            {
                merged.Remove(resources);
            }

            resources = dictionary;
        }
    }
}
