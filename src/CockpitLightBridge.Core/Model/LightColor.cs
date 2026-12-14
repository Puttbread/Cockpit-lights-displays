namespace CockpitLightBridge.Core.Model;

/// <summary>The colour a cockpit light shows when lit. Used for the on-screen preview
/// and later as a hint for RGB outputs.</summary>
public enum LightColor
{
    Amber,
    Red,
    Green,
    Yellow,
    White,
    Blue,
}

public static class LightColorGuesser
{
    /// <summary>
    /// Works out a light's colour. An explicit colour from the data source wins; otherwise
    /// the identifier and description are searched for colour words, then for common
    /// annunciator naming conventions.
    /// </summary>
    public static LightColor Guess(string? explicitColor, string identifier, string? description)
    {
        if (TryParse(explicitColor, out var c)) return c;

        var text = $"{identifier} {description}".ToUpperInvariant();

        // An explicit colour word in the text, e.g. "LOCK (green)" or "GEAR_GREEN_LT".
        foreach (var (word, color) in ColorWords)
        {
            if (ContainsWord(text, word)) return color;
        }

        if (ContainsAny(text, "FIRE", "WARN", "MASTER_WARNING", "MASTER WARNING", "STALL", "UNSAFE", "DANGER", "FAIL"))
            return LightColor.Red;
        if (ContainsAny(text, "CAUTION", "LOW", "OFF", "HOT", "CHIP", "OVERHEAT", "PRESS"))
            return LightColor.Amber;
        if (ContainsAny(text, "ADVISORY", "DOWN", "LOCKED", "READY", "ON_IND", "ARMED", "GO"))
            return LightColor.Green;
        if (ContainsAny(text, "BACKLIGHT", "FLOOD", "CONSOLE", "PANEL", "INSTRUMENT", "BRIGHT", "BRT", "DIM"))
            return LightColor.White;

        return LightColor.Amber;
    }

    public static bool TryParse(string? value, out LightColor color)
    {
        color = LightColor.Amber;
        if (string.IsNullOrWhiteSpace(value)) return false;
        switch (value.Trim().ToLowerInvariant())
        {
            case "amber": case "orange": color = LightColor.Amber; return true;
            case "red": color = LightColor.Red; return true;
            case "green": color = LightColor.Green; return true;
            case "yellow": color = LightColor.Yellow; return true;
            case "white": color = LightColor.White; return true;
            case "blue": case "cyan": color = LightColor.Blue; return true;
            default: return Enum.TryParse(value, ignoreCase: true, out color);
        }
    }

    private static readonly (string Word, LightColor Color)[] ColorWords =
    {
        ("GREEN", LightColor.Green), ("GRN", LightColor.Green),
        ("RED", LightColor.Red),
        ("AMBER", LightColor.Amber), ("AMB", LightColor.Amber), ("ORANGE", LightColor.Amber),
        ("YELLOW", LightColor.Yellow), ("YEL", LightColor.Yellow),
        ("BLUE", LightColor.Blue), ("CYAN", LightColor.Blue),
        ("WHITE", LightColor.White), ("WHT", LightColor.White),
    };

    private static bool ContainsAny(string text, params string[] words) => words.Any(w => ContainsWord(text, w));

    /// <summary>True if <paramref name="word"/> appears with no letter directly before or after it,
    /// so "RED" matches "GEAR_RED_LT" and "(red)" but not "REDUNDANT".</summary>
    private static bool ContainsWord(string text, string word)
    {
        var start = 0;
        while (true)
        {
            var i = text.IndexOf(word, start, StringComparison.Ordinal);
            if (i < 0) return false;
            var before = i == 0 ? ' ' : text[i - 1];
            var afterIndex = i + word.Length;
            var after = afterIndex >= text.Length ? ' ' : text[afterIndex];
            if (!char.IsLetter(before) && !char.IsLetter(after)) return true;
            start = i + 1;
        }
    }
}
