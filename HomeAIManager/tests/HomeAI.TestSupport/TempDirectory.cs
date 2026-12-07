namespace HomeAI.TestSupport;

/// <summary>
/// 独立的临时目录，用于数据库、日志等测试产物；Dispose 时递归清理。
/// </summary>
public sealed class TempDirectory : IDisposable
{
    public TempDirectory(string prefix = "homeai")
    {
        RootPath = Path.Combine(
            Path.GetTempPath(),
            $"{prefix}-{Guid.NewGuid():N}");

        Directory.CreateDirectory(RootPath);
    }

    public string RootPath { get; }

    public string GetPath(string fileName) => Path.Combine(RootPath, fileName);

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(RootPath))
            {
                Directory.Delete(RootPath, recursive: true);
            }
        }
        catch (IOException)
        {
            // 临时文件可能仍被 SQLite/Serilog 短暂持有，交给系统回收。
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
