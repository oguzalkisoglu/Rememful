using System.Globalization;

namespace Rememful.Tests;

public class TextFormTests
{
    private static string In(string form, string text, string culture = "en-US")
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new(culture);
        try { return TextForm.All.Single(f => f.Name == form).Apply(text); }
        finally { CultureInfo.CurrentCulture = before; }
    }

    [Theory]
    [InlineData("UPPERCASE", "Straße 5", "STRAßE 5")]
    [InlineData("lowercase", "HELLO World", "hello world")]
    [InlineData("Sentence case", "HELLO THERE. see example.com, IT costs 3.5 euros! \"ok?\" yes\nnew line", "Hello there. See example.com, it costs 3.5 euros! \"Ok?\" yes\nNew line")]
    [InlineData("Sentence case", "3 apples. 4 pears", "3 apples. 4 pears")]
    [InlineData("Capitalize Each Word", "DON'T stop me", "Don't Stop Me")]
    [InlineData("On one line", " one  two \r\n\r\n  three\nfour\n", "one  two three four")]
    [InlineData("Without extra spaces", "  a \t b\u00A0 c  \n\n\n\n d ", "a b c\n\nd")]
    public void Texts_get_another_form(string form, string text, string expected) =>
        Assert.Equal(expected.ReplaceLineEndings("\n"), In(form, text).ReplaceLineEndings("\n"));

    [Fact]
    public void Capitals_follow_the_language_of_the_user()
    {
        Assert.Equal("İSTANBUL IŞIK", In("UPPERCASE", "istanbul ışık", "tr-TR"));
        Assert.Equal("ışık istanbul", In("lowercase", "IŞIK İSTANBUL", "tr-TR"));
    }

    private static string Offered(string text) => string.Join(", ", TextForm.For(ClipItem.FromText(text)).Select(f => f.Name));

    [Fact]
    public void Only_forms_that_change_something_are_offered()
    {
        Assert.Equal("UPPERCASE, Sentence case, Capitalize Each Word", Offered("hello there"));
        Assert.Equal("", Offered("12345"));
        Assert.Equal("", Offered("https://example.com/Path"));
        Assert.Equal("", Offered("#ff6b35"));
        Assert.Empty(TextForm.For(ClipItem.FromFiles([@"C:\x\a.txt"])));
    }
}
