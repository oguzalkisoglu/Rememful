using System.Globalization;
using System.Text;

namespace IRemember;

/// <summary>Finds words despite the mistakes of text recognition, such as "SMULATOR" for "simulator".</summary>
public static class Misreading
{
    /// <summary>Wrong, missing or extra letters to accept. Short words get none: too many other words are that close.</summary>
    private static int Tolerance(int length) => length < 6 ? 0 : length < 10 ? 1 : 2;

    /// <summary>The positions of the words that are probably meant; empty unless every word of the query is found.</summary>
    public static HashSet<int> Find(string[] words, string query)
    {
        var found = new HashSet<int>();
        var wanted = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(Simplify).ToList();
        if (!wanted.Exists(w => Tolerance(w.Length) > 0)) return found; // the exact search has done all there is
        var simple = words.Select(Simplify).ToArray();
        foreach (var want in wanted)
        {
            int tolerance = Tolerance(want.Length);
            bool any = false;
            for (int i = 0; i < simple.Length; i++)
            {
                if (!(tolerance == 0 ? simple[i].Contains(want, StringComparison.Ordinal) : StartsLike(simple[i], want, tolerance))) continue;
                found.Add(i);
                any = true;
            }
            if (!any) return [];
        }
        return found;
    }

    /// <summary>Whether the word begins with something close to the wanted one, so it also works while typing.</summary>
    private static bool StartsLike(string word, string want, int tolerance)
    {
        if (word.Length < want.Length - tolerance) return false;
        int length = Math.Min(word.Length, want.Length + tolerance);
        // Edit distance, one row per wanted letter.
        Span<int> row = stackalloc int[length + 1];
        for (int j = 0; j <= length; j++) row[j] = j;
        foreach (char letter in want)
        {
            int diagonal = row[0]++, best = row[0];
            for (int j = 1; j <= length; j++)
            {
                int cost = Math.Min(diagonal + (word[j - 1] == letter ? 0 : 1), Math.Min(row[j], row[j - 1]) + 1);
                (diagonal, row[j]) = (row[j], cost);
                best = Math.Min(best, cost);
            }
            if (best > tolerance) return false;
        }
        foreach (int distance in row) if (distance <= tolerance) return true;
        return false;
    }

    /// <summary>Capitals without accents.</summary>
    private static string Simplify(string word)
    {
        word = word.ToUpperInvariant();
        return Ascii.IsValid(word) ? word : string.Concat(word.Normalize(NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark));
    }
}
