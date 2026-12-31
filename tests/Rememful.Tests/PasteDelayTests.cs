namespace Rememful.Tests;

public class PasteDelayTests
{
    [Theory]
    [InlineData(@"resources\app\out\vs\workbench", true)]
    [InlineData(@"cfbea10c5f\resources\app\out\vs\workbench", true)]
    [InlineData(@"resources\app\dist", false)]
    public void Editors_made_from_VS_Code_are_known_by_their_files(string inside, bool expected)
    {
        var folder = Directory.CreateTempSubdirectory("Rememful test ");
        try
        {
            folder.CreateSubdirectory(inside);
            Assert.Equal(expected, PasteDelay.IsVsCode(Path.Combine(folder.FullName, "Any name.exe")));
        }
        finally { folder.Delete(recursive: true); }
    }

    [Fact]
    public void An_unknown_program_gets_the_usual_time()
    {
        Assert.False(PasteDelay.IsVsCode(@"Z:\not\there.exe"));
        Assert.Equal(60, PasteDelay.Of(0).TotalMilliseconds);
    }

    /// <summary>The real thing, where it is installed. It is only looked at.</summary>
    [Fact]
    public void The_installed_VS_Code_is_recognised()
    {
        string program = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\Microsoft VS Code\Code.exe");
        Assert.True(!File.Exists(program) || PasteDelay.IsVsCode(program));
    }
}
