using System.Text;
using System.Text.RegularExpressions;

namespace Rememful;

/// <summary>A part of a text that others should not see, and what the list shows instead.</summary>
public sealed record Secret(string Label, int Start, int Length, string Cover);

/// <summary>
/// Finds card numbers, IBANs and the secret keys of well-known services. Each has a form or a checksum that ordinary
/// text does not have by accident. A normal password has neither, so only the user can hide that.
/// </summary>
public static partial class Secrets
{
    public const string Dots = "••••••••";
    private const string Group = "••••";

    /// <summary>In the order of the text, without overlaps.</summary>
    public static List<Secret> Find(string text)
    {
        var found = Keys(text).ToList();
        AddNew(Ibans(text)); // before the cards: a part of an IBAN can look like one
        AddNew(Cards(text));
        return [.. found.OrderBy(s => s.Start)];

        void AddNew(IEnumerable<Secret> more)
        {
            foreach (var secret in more.ToList())
                if (!found.Exists(s => s.Start < secret.Start + secret.Length && secret.Start < s.Start + s.Length)) found.Add(secret);
        }
    }

    public static string Cover(string text, IReadOnlyList<Secret> secrets)
    {
        var covered = new StringBuilder();
        int position = 0;
        foreach (var secret in secrets)
        {
            covered.Append(text, position, secret.Start - position).Append(secret.Cover);
            position = secret.Start + secret.Length;
        }
        return covered.Append(text, position, text.Length - position).ToString();
    }

    private static IEnumerable<Secret> Keys(string text)
    {
        foreach (Match m in PrivateKey().Matches(text)) yield return new("Secret key", m.Index, m.Length, Dots);
        foreach (Match m in ServiceKey().Matches(text)) yield return new("Secret key", m.Index, m.Length, Dots + m.Value[^4..]);
    }

    private static IEnumerable<Secret> Cards(string text)
    {
        foreach (Match m in CardNumber().Matches(text))
        {
            string digits = string.Concat(m.Value.Where(char.IsAsciiDigit));
            if (IsCard(digits)) yield return new("Card number", m.Index, m.Length, $"{Group} {Group} {Group} {digits[^4..]}");
        }
    }

    private static bool IsCard(string digits)
    {
        int two = int.Parse(digits[..2]), four = int.Parse(digits[..4]);
        // Visa, Mastercard, American Express, Discover, JCB, UnionPay, Maestro and Troy.
        if (!(digits[0] == '4' || two is (>= 50 and <= 59) or 34 or 37 or 35 or 62 or 63 or 64 or 65 or 67 || four is (>= 2221 and <= 2720) or 6011 or 9792)) return false;
        int sum = 0;
        for (int i = 0; i < digits.Length; i++)
        {
            int digit = digits[^(i + 1)] - '0';
            if (i % 2 == 1) digit = digit > 4 ? 2 * digit - 9 : 2 * digit;
            sum += digit;
        }
        return sum % 10 == 0;
    }

    private static IEnumerable<Secret> Ibans(string text)
    {
        foreach (Match m in IbanStart().Matches(text))
        {
            if (!IbanLengths.TryGetValue(m.Value[..2].ToUpperInvariant(), out int length)) continue;
            var iban = new StringBuilder(length);
            int end = m.Index;
            while (end < text.Length && iban.Length < length)
            {
                char c = text[end];
                bool space = c is ' ' or '\u00A0' && text[end - 1] is not (' ' or '\u00A0');
                if (char.IsAsciiLetterOrDigit(c)) iban.Append(char.ToUpperInvariant(c));
                else if (!space) break;
                end++;
            }
            if (iban.Length < length || end < text.Length && char.IsLetterOrDigit(text[end])) continue;
            string all = iban.ToString();
            int rest = 0;
            foreach (char c in all[4..] + all[..4]) rest = char.IsAsciiDigit(c) ? (rest * 10 + c - '0') % 97 : (rest * 100 + c - 'A' + 10) % 97;
            if (rest == 1) yield return new("IBAN", m.Index, end - m.Index, $"{all[..4]} {Group} {Group} {all[^4..]}");
        }
    }

    private static readonly Dictionary<string, int> IbanLengths = (
        "AD24 AE23 AL28 AT20 AZ28 BA20 BE16 BG22 BH22 BR29 BY28 CH21 CR22 CY28 CZ24 DE22 DK18 DO28 EE20 EG29 ES24 FI18 FO18 FR27 " +
        "GB22 GE22 GI23 GL18 GR27 GT28 HR21 HU28 IE22 IL23 IQ23 IS26 IT27 JO30 KW30 KZ20 LB28 LC32 LI21 LT20 LU20 LV21 LY25 MC27 MD24 ME22 " +
        "MK19 MR27 MT31 MU30 NL18 NO15 PK24 PL28 PS29 PT25 QA29 RO24 RS22 SA24 SC31 SE24 SI19 SK24 SM27 ST25 SV28 TL23 TN24 TR26 UA29 VA22 VG24 XK20")
        .Split(' ').ToDictionary(c => c[..2], c => int.Parse(c[2..]));

    [GeneratedRegex(@"(?<!\w)[A-Z]{2}[0-9]{2}(?=[ \u00A0]?[A-Z0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex IbanStart();

    [GeneratedRegex(@"(?<![\w.,/-])(?:[0-9]{4}([ \u00A0-]?)[0-9]{4}\1[0-9]{4}\1[0-9]{4}|3[47][0-9]{2}([ \u00A0-]?)[0-9]{6}\2[0-9]{5})(?![\w-]|[.,][0-9])")]
    private static partial Regex CardNumber();

    [GeneratedRegex(@"-----BEGIN [A-Z ]{0,30}PRIVATE KEY(?: BLOCK)?-----.*?(?:-----END [A-Z ]{0,30}PRIVATE KEY(?: BLOCK)?-----|\z)", RegexOptions.Singleline)]
    private static partial Regex PrivateKey();

    // OpenAI and Anthropic, Stripe, GitHub, GitLab, Slack, Amazon, Google, npm, Hugging Face, SendGrid, and sign-in tokens (JWT).
    [GeneratedRegex(@"(?<![A-Za-z0-9_-])(?:sk-(?=[A-Za-z_-]*[0-9])[A-Za-z0-9_-]{20,}|[sr]k_(?:live|test)_[A-Za-z0-9]{16,}|gh[pousr]_[A-Za-z0-9]{30,}"
        + @"|github_pat_[A-Za-z0-9_]{30,}|glpat-[A-Za-z0-9_-]{20,}|xox[abeoprs]-[A-Za-z0-9-]{10,}|A[KS]IA[A-Z0-9]{16}(?![A-Za-z0-9])|AIza[A-Za-z0-9_-]{35}"
        + @"|npm_[A-Za-z0-9]{36}|hf_[A-Za-z0-9]{30,}|SG\.[A-Za-z0-9_-]{16,}\.[A-Za-z0-9_-]{16,}"
        + @"|eyJ[A-Za-z0-9_-]{8,}\.eyJ[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{16,})")]
    private static partial Regex ServiceKey();
}
