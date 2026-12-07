using Microsoft.Data.Sqlite;

namespace HomeAI.Api.Configuration;

internal static class DatabaseConfiguration
{
    public static string ResolveSqliteConnectionString(IConfiguration configuration, string contentRootPath)
    {
        var raw = configuration.GetConnectionString("Default") ?? "Data Source=data/homeai.db";
        var builder = new SqliteConnectionStringBuilder(raw);

        if (!string.IsNullOrWhiteSpace(builder.DataSource) && builder.DataSource != ":memory:")
        {
            var path = Path.IsPathRooted(builder.DataSource)
                ? builder.DataSource
                : Path.GetFullPath(Path.Combine(contentRootPath, builder.DataSource));

            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            builder.DataSource = path;
        }

        return builder.ToString();
    }
}
