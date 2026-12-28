namespace Rememful;

/// <summary>
/// The parts of a web address that only tell a site where its visitors come from. The page is the same without them.
/// Only names that are used for nothing else are on the list: a link must never stop working.
/// </summary>
public static class Tracking
{
    private static readonly string[] Beginnings = ["utm_", "mtm_", "pk_campaign", "pk_kwd", "pk_source", "pk_medium"];

    private static readonly HashSet<string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        "fbclid", "gclid", "gclsrc", "gbraid", "wbraid", "dclid", "srsltid", "msclkid", "yclid", "ttclid", "twclid", "li_fat_id",
        "igshid", "igsh", "mc_cid", "mc_eid", "mkt_tok", "_hsenc", "_hsmi", "vero_id", "oly_anon_id", "oly_enc_id", "_openstat",
    };

    // Too short a name to be sure of it on other sites.
    private static readonly string[] SitesWithSi = ["youtube.com", "youtu.be", "spotify.com"];

    /// <summary>The rest of the address stays exactly as it was written.</summary>
    public static string Remove(string address, string host)
    {
        int query = address.IndexOf('?'), end = address.IndexOf('#');
        if (end < 0) end = address.Length;
        if (query < 0 || query > end) return address;
        var parts = address[(query + 1)..end].Split('&');
        var kept = parts.Where(p => !IsTracking(p.Split('=')[0], host)).ToList();
        if (kept.Count == parts.Length) return address;
        return address[..query] + (kept.Count > 0 ? "?" + string.Join('&', kept) : "") + address[end..];
    }

    private static bool IsTracking(string name, string host) =>
        Names.Contains(name) || Beginnings.Any(b => name.StartsWith(b, StringComparison.OrdinalIgnoreCase))
        || name == "si" && SitesWithSi.Any(s => host == s || host.EndsWith("." + s));
}
