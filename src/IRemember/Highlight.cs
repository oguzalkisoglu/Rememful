using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace IRemember;

/// <summary>A text and the searched words to mark in it; an empty query marks nothing.</summary>
public sealed record MarkedText(string Text, string Query)
{
    private const int MaxMatches = 500; // one letter in a long text would otherwise be thousands of pieces

    /// <summary>Ignores capitals and accents: "dusus" finds "Düşüş". Used for searching and for marking.</summary>
    public static (int Start, int Length)? Find(string text, string query, int from = 0)
    {
        if (query.Length == 0) return null;
        int index = CultureInfo.CurrentCulture.CompareInfo.IndexOf(text.AsSpan(from), query,
            CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace, out int length);
        return index < 0 || length == 0 ? null : (from + index, length);
    }

    public static IEnumerable<(int Start, int Length)> FindAll(string text, string query)
    {
        int position = 0;
        for (int i = 0; i < MaxMatches && Find(text, query, position) is { } match; i++)
        {
            yield return match;
            position = match.Start + match.Length;
        }
    }

    /// <summary>The whole text in order, cut into marked and unmarked pieces.</summary>
    public IEnumerable<(string Text, bool Marked)> Pieces()
    {
        int position = 0;
        foreach (var match in FindAll(Text, Query))
        {
            if (match.Start > position) yield return (Text[position..match.Start], false);
            yield return (Text.Substring(match.Start, match.Length), true);
            position = match.Start + match.Length;
        }
        if (position < Text.Length) yield return (Text[position..], false);
    }

    /// <summary>Leaves out the beginning, so that the text starts shortly before <paramref name="index"/>.</summary>
    public static string StartingNear(string text, int index, int before)
    {
        int start = index - before;
        if (start <= 0) return text;
        // Start with a whole line if one begins there, otherwise with a whole word.
        int line = text.IndexOf('\n', start, before);
        int space = text.IndexOfAny([' ', '\t'], start, before);
        if (line >= 0) return "…\n" + text[(line + 1)..];
        return "…" + text[(space >= 0 ? space + 1 : start)..];
    }
}

/// <summary>Lets a TextBlock show a <see cref="MarkedText"/>.</summary>
public static class Highlight
{
    public static readonly DependencyProperty ContentProperty = DependencyProperty.RegisterAttached(
        "Content", typeof(MarkedText), typeof(Highlight), new PropertyMetadata(null, (d, e) => Show((TextBlock)d, (MarkedText?)e.NewValue)));

    public static MarkedText? GetContent(DependencyObject d) => (MarkedText?)d.GetValue(ContentProperty);
    public static void SetContent(DependencyObject d, MarkedText? value) => d.SetValue(ContentProperty, value);

    private static void Show(TextBlock block, MarkedText? content)
    {
        // Never through block.Text: it does not notice changes to Inlines, so old pieces could stay.
        block.Inlines.Clear();
        if (content == null) return;
        foreach (var (text, marked) in content.Pieces())
        {
            var run = new Run(text);
            if (marked)
            {
                run.SetResourceReference(TextElement.BackgroundProperty, "AccentFillColorDefaultBrush");
                run.SetResourceReference(TextElement.ForegroundProperty, "TextOnAccentFillColorPrimaryBrush");
            }
            block.Inlines.Add(run);
        }
    }
}
