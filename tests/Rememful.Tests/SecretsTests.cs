namespace Rememful.Tests;

/// <summary>The numbers are the public examples of banks and card companies. Keys are put together here, so that nobody takes them for real ones.</summary>
public class SecretsTests
{
    private const string Iban = "TR33 0006 1005 1978 6457 8413 26";
    private static readonly string Key = "gh" + "p_" + string.Concat(Enumerable.Repeat("a1B2c3", 6));

    private static string Shown(string text) => ClipItem.FromText(text).ShownText(true)!;

    [Theory]
    [InlineData("4111 1111 1111 1111", "•••• •••• •••• 1111")]
    [InlineData("5555-5555-5555-4444", "•••• •••• •••• 4444")]
    [InlineData("378282246310005", "•••• •••• •••• 0005")]
    [InlineData("3782 822463 10005", "•••• •••• •••• 0005")]
    [InlineData("pay with 4111111111111111 12/29 123, thanks", "pay with •••• •••• •••• 1111 12/29 123, thanks")]
    [InlineData(Iban, "TR33 •••• •••• 1326")]
    [InlineData("tr330006100519786457841326", "TR33 •••• •••• 1326")]
    [InlineData("IBAN: DE89 3704 0044 0532 0130 00 bank", "IBAN: DE89 •••• •••• 3000 bank")]
    [InlineData("BE68 5390 0754 7034 this one\nGB82WEST12345698765432.", "BE68 •••• •••• 7034 this one\nGB82 •••• •••• 5432.")]
    public void Cards_and_ibans_are_covered(string text, string expected) => Assert.Equal(expected, Shown(text));

    [Theory]
    [InlineData("4111 1111 1111 1112")] // wrong check digit
    [InlineData("1234 5678 9012 3452")] // no card starts like that
    [InlineData("order 41111111111111110")]
    [InlineData("0.4111111111111111")]
    [InlineData("https://example.com/item/4111111111111111")]
    [InlineData("TR33 0006 1005 1978 6457 8413 27")]
    [InlineData("TR33 0006 1005 1978 6457 8413 261")]
    [InlineData("ZZ33 0006 1005 1978 6457 8413 26")]
    [InlineData("+90 532 123 45 67")]
    [InlineData("sk-circle-loading-animation-container")]
    [InlineData("mavi1234")]
    [InlineData("")]
    public void Ordinary_text_stays(string text) => Assert.Equal(text, Shown(text));

    [Fact]
    public void Keys_are_covered()
    {
        Assert.Equal("token=••••••••B2c3", Shown("token=" + Key));
        foreach (string key in new[] { "sk" + "-proj-abcdefgh12345678ijkl", "AK" + "IAIOSFODNN7EXAMPLE", "sk" + "_live_abcdefgh12345678", "ey" + "JhbGciOiJI.ey" + "JzdWIiOiIx.abcdefgh12345678" })
            Assert.Equal(Secrets.Dots + key[^4..], Shown(key));
        string block = "-----BEGIN RSA PRIVATE" + " KEY-----\nabc\ndef\n-----END RSA PRIVATE" + " KEY-----";
        Assert.Equal($"a\n{Secrets.Dots}\nb", Shown($"a\n{block}\nb"));
        Assert.Equal(Secrets.Dots, Shown(block[..45])); // cut off
    }

    [Fact]
    public void Long_texts_take_no_time()
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        foreach (string piece in new[] { "1", "1 ", "4111 ", "TR33 ", "aa11", "eyJaaaaaaaa.", "sk-aaaa", "-----BEGIN PRIVATE", "word " })
            Secrets.Find(string.Concat(Enumerable.Repeat(piece, 1_000_000 / piece.Length)));
        Assert.True(clock.ElapsedMilliseconds < 5000, $"{clock.ElapsedMilliseconds} ms");
    }

    [Fact]
    public void The_row_says_what_it_is_but_not_the_rest()
    {
        var row = new ClipRow(ClipItem.FromText(Iban));
        Assert.Equal(("IBAN", ContentKind.Hidden.Glyph), (row.KindLabel, row.Glyph));
        string everything = string.Join('|', row.Details.Select(d => d.Value)) + row.Detail + row.SpokenName + row.Preview;
        Assert.DoesNotContain("0006", everything);
        Assert.Equal("Text", new ClipRow(ClipItem.FromText("mine is " + Iban)).KindLabel);
        Assert.Equal(Iban, new ClipRow(ClipItem.FromText(Iban), hideSecrets: false).Preview);
    }

    [Fact]
    public void Any_text_can_be_hidden_by_hand()
    {
        var item = ClipItem.FromText("https://example.com/mavi1234");
        item.SetHidden(true, hideSecrets: true);
        var row = new ClipRow(item, stressName: true);
        Assert.Equal((Secrets.Dots, "Hidden text"), (row.Preview, row.KindLabel));
        Assert.Null(row.Link);
        Assert.DoesNotContain(row.Details, d => d.Name is "Length" or "Click");
        Assert.True(new ClipRow(item, hideSecrets: false).Preview == Secrets.Dots, "also with the automatic hiding turned off");
        item.SetHidden(false, true);
        Assert.Contains("mavi1234", new ClipRow(item).Preview);
    }

    [Fact]
    public void Showing_and_hiding_a_found_secret()
    {
        var item = ClipItem.FromText("mine is " + Iban);
        item.SetHidden(false, true);
        Assert.Equal(item.Text, item.ShownText(true));
        item.SetHidden(true, true);
        Assert.Equal("mine is TR33 •••• •••• 1326", item.ShownText(true)); // only the secret, as before
        item.SetHidden(true, false);
        Assert.Equal(Secrets.Dots, item.ShownText(false));
    }

    [Fact]
    public void Searching_does_not_tell_what_is_covered()
    {
        var item = ClipItem.FromText(Iban);
        Assert.False(item.Matches("0006"));
        Assert.True(item.Matches("0006", hideSecrets: false));
        foreach (string query in new[] { "1326", "iban", "hidden" }) Assert.True(item.Matches(query), query);
        Assert.False(ClipItem.FromText("plain").Matches("hidden"));
    }

    [Fact]
    public void Old_covered_items_are_deleted_and_the_choice_is_kept()
    {
        string dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var store = new HistoryStore(dir, persist: true, maxItems: 10);
            ClipItem Old(string text) { var i = store.Add(ClipItem.FromText(text)); i.LastUsedUtc = DateTime.UtcNow.AddHours(-2); return i; }
            Old("plain"); Old(Iban); Old("mavi1234").Hidden = true; Old("4111 1111 1111 1111").Pinned = true; Old("378282246310005").Hidden = false;
            store.Add(ClipItem.FromText(Key));
            store.DeleteCovered(DateTime.UtcNow.AddHours(-1), hideSecrets: true);
            Assert.Equal([Key, "378282246310005", "4111 1111 1111 1111", "plain"], store.Items.Select(i => i.Text));
            store.Save();
            var again = new HistoryStore(dir, persist: true, maxItems: 10);
            again.Load();
            Assert.Equal([null, false, null, null], again.Items.Select(i => i.Hidden));
        }
        finally { Directory.Delete(dir, true); }
    }
}
