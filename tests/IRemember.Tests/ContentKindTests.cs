namespace IRemember.Tests;

public class ContentKindTests
{
    [Theory]
    [InlineData(@"C:\Elvis Presley - Only You (Audio HQ) [ ezmp3.cc ].mp3", "Audio")]
    [InlineData(@"F:\DRONE\Düşüş.MOV", "Video")]
    [InlineData(@"C:\a.pdf", "PDF")]
    [InlineData(@"C:\a.jpg", "Image file")]
    [InlineData(@"C:\a.docx", "Document")]
    [InlineData(@"C:\a.zip", "Archive")]
    [InlineData(@"C:\a.stl", "3D model")]
    [InlineData(@"C:\a.unknown", "File")]
    [InlineData(@"C:\no-extension", "File")]
    public void A_file_is_named_by_its_extension(string path, string expected) =>
        Assert.Equal(expected, ContentKind.Describe(ClipItem.FromFiles([path])));

    [Fact]
    public void Several_files_share_a_name_only_when_they_are_the_same_kind()
    {
        Assert.Equal("2 audio files", ContentKind.Describe(ClipItem.FromFiles([@"C:\a.mp3", @"C:\b.wav"])));
        Assert.Equal("2 PDFs", ContentKind.Describe(ClipItem.FromFiles([@"C:\a.pdf", @"C:\b.pdf"])));
        Assert.Equal("2 files", ContentKind.Describe(ClipItem.FromFiles([@"C:\a.mp3", @"C:\b.pdf"])));
    }

    [Fact]
    public void A_folder_is_recognised_even_with_a_dot_in_its_name()
    {
        var folder = Directory.CreateTempSubdirectory("songs.mp3");
        try { Assert.Equal("Folder", ContentKind.Describe(ClipItem.FromFiles([folder.FullName]))); }
        finally { folder.Delete(); }
    }

    [Theory]
    [InlineData("hello", "Text")]
    [InlineData(" https://example.com/a ", "Link")]
    [InlineData("see https://example.com", "Text")]
    [InlineData("#2F6FDE", "Colour")]
    [InlineData("#hello1", "Text")]
    public void Text_is_told_apart(string text, string expected) =>
        Assert.Equal(expected, ContentKind.Describe(ClipItem.FromText(text)));

    [Fact]
    public void Searching_for_a_kind_finds_it()
    {
        Assert.True(ClipItem.FromFiles([@"C:\song.mp3"]).Matches("audio"));
        Assert.False(ClipItem.FromFiles([@"C:\song.mp3"]).Matches("video"));
    }
}
