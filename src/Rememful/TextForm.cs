using System.Globalization;
using System.Text.RegularExpressions;

namespace Rememful;

/// <summary>Another form in which a text can be pasted. The item in the list stays as it is.</summary>
public sealed partial record TextForm(string Name, Func<string, string> Apply)
{
    private const int MostToCompare = 100_000;

    // Upper and lower case follow the user's language: in Turkish "i" becomes "İ".
    /// <summary>Each name shows what the form looks like.</summary>
    public static readonly TextForm[] All =
    [
        new("UPPERCASE", t => t.ToUpper(CultureInfo.CurrentCulture)),
        new("lowercase", t => t.ToLower(CultureInfo.CurrentCulture)),
        new("Sentence case", Sentences),
        new("Capitalize Each Word", t => CultureInfo.CurrentCulture.TextInfo.ToTitleCase(t.ToLower(CultureInfo.CurrentCulture))),
        new("On one line", t => LineBreaks().Replace(t.Trim(), " ")),
        new("Without extra spaces", WithoutExtraSpaces),
    ];

    /// <summary>Those that would change this item. Links and colours are not for reading, so they have none.</summary>
    public static IEnumerable<TextForm> For(ClipItem item) =>
        item is not { Kind: ClipKind.Text, Text: { } text, Link: null, HexColour: null } ? []
        : text.Length > MostToCompare ? All // comparing would delay the menu
        : All.Where(f => f.Apply(text) != text);

    /// <summary>A sentence begins at the start of a line, and after a full stop with a space: not inside "3.5" or "example.com".</summary>
    private static string Sentences(string text) =>
        SentenceStart().Replace(text.ToLower(CultureInfo.CurrentCulture), m => m.Value.ToUpper(CultureInfo.CurrentCulture));

    /// <summary>One space between words, none at the ends of lines, and at most one empty line in a row.</summary>
    private static string WithoutExtraSpaces(string text)
    {
        var lines = text.ReplaceLineEndings("\n").Split('\n').Select(l => Spaces().Replace(l, " ").Trim());
        return EmptyLines().Replace(string.Join('\n', lines), "\n\n").Trim().ReplaceLineEndings();
    }

    [GeneratedRegex(@"[^\S\r\n]*[\r\n]\s*")] private static partial Regex LineBreaks();
    [GeneratedRegex(@"(?:^|[.!?…]\s)[^\p{L}\p{N}\r\n]*\p{L}", RegexOptions.Multiline)] private static partial Regex SentenceStart();
    [GeneratedRegex(@"\s+")] private static partial Regex Spaces();
    [GeneratedRegex(@"\n{3,}")] private static partial Regex EmptyLines();
}
