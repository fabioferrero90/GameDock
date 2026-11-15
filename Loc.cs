using System;
using System.Globalization;

namespace GameDock;

/// <summary>
/// Lingua dell'interfaccia (italiano/inglese). I testi sono scritti in coppia nel codice con
/// <c>Loc.Tr("italiano", "english")</c>: i menu e le finestre vengono ricreati a ogni apertura,
/// quindi il cambio di lingua ha effetto subito.
/// </summary>
public static class Loc
{
    public const string Italian = "it", English = "en";

    public static string Language { get; set; } = SystemDefault;

    public static bool IsItalian => Language == Italian;

    /// <summary>Italiano se Windows è in italiano, altrimenti inglese.</summary>
    public static string SystemDefault =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("it", StringComparison.OrdinalIgnoreCase) ? Italian : English;

    public static string Normalize(string? language) =>
        language == Italian || language == English ? language : SystemDefault;

    public static string Tr(string italian, string english) => IsItalian ? italian : english;

    // Parametri per le API di Steam (lingua dei testi e paese per prezzi/disponibilità)
    public static string SteamLanguage => IsItalian ? "italian" : "english";
    public static string SteamCountry => IsItalian ? "it" : "us";

    public static CultureInfo Culture => CultureInfo.GetCultureInfo(IsItalian ? "it-IT" : "en-US");
}
