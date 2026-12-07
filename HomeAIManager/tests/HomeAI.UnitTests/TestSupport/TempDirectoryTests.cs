using HomeAI.TestSupport;

namespace HomeAI.UnitTests.TestSupport;

public sealed class TempDirectoryTests
{
    [Fact]
    public void Creates_and_removes_directory()
    {
        string path;

        using (var directory = new TempDirectory("homeai-test"))
        {
            path = directory.RootPath;
            Assert.True(Directory.Exists(path));

            var file = directory.GetPath("probe.txt");
            File.WriteAllText(file, "ok");
            Assert.True(File.Exists(file));
        }

        Assert.False(Directory.Exists(path));
    }
}
