using Serilog;
using Serilog.Events;

namespace HomeAI.Api.Logging;

public static class LoggingSetup
{
    private const string OutputTemplate =
        "[{Timestamp:yyyy-MM-dd HH:mm:ss.fff} {Level:u3}] [{CorrelationId}] {SourceContext}: {Message:lj}{NewLine}{Exception}";

    public static void Configure(WebApplicationBuilder builder)
    {
        var configuredLevel = builder.Configuration["Serilog:MinimumLevel"];
        var minimumLevel = Enum.TryParse<LogEventLevel>(configuredLevel, ignoreCase: true, out var parsed)
            ? parsed
            : LogEventLevel.Information;

        var logPath = builder.Configuration["Serilog:File:Path"] ?? "logs/homeai-.log";
        if (!Path.IsPathRooted(logPath))
        {
            logPath = Path.Combine(builder.Environment.ContentRootPath, logPath);
        }

        var logDirectory = Path.GetDirectoryName(logPath);
        if (!string.IsNullOrEmpty(logDirectory))
        {
            Directory.CreateDirectory(logDirectory);
        }

        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Is(minimumLevel)
            .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
            .MinimumLevel.Override("Microsoft.Hosting.Lifetime", LogEventLevel.Information)
            .MinimumLevel.Override("Microsoft.EntityFrameworkCore.Database.Command", LogEventLevel.Warning)
            .Enrich.FromLogContext()
            .Enrich.WithProperty("Application", "HomeAI")
            .WriteTo.Console(outputTemplate: OutputTemplate)
            .WriteTo.File(
                path: logPath,
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 14,
                shared: false,
                outputTemplate: OutputTemplate)
            .CreateLogger();

        builder.Host.UseSerilog();
    }
}
