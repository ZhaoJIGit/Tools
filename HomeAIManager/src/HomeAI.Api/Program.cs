using HomeAI.Ai.Configuration;
using HomeAI.Ai.DependencyInjection;
using HomeAI.Api.Configuration;
using HomeAI.Api.Endpoints;
using HomeAI.Api.Logging;
using HomeAI.Api.Observability;
using HomeAI.Api.Realtime;
using HomeAI.Devices.DependencyInjection;
using HomeAI.Devices.HomeAssistant.DependencyInjection;
using HomeAI.Devices.Virtual.Configuration;
using HomeAI.Devices.Virtual.DependencyInjection;
using HomeAI.Infrastructure.DependencyInjection;
using HomeAI.Infrastructure.Persistence;
using HomeAI.Shared.Events;
using HomeAI.Shared.Ids;
using HomeAI.Shared.Time;
using Microsoft.EntityFrameworkCore;
using Serilog;
using Serilog.Events;
using System.Text.Json.Serialization;

var builder = WebApplication.CreateBuilder(args);

LoggingSetup.Configure(builder);

builder.Services.AddSingleton<SystemClock>();
builder.Services.AddSingleton<IClock>(sp => sp.GetRequiredService<SystemClock>());
builder.Services.AddSingleton<IIdGenerator, GuidIdGenerator>();
builder.Services.AddDbContext<HomeAIDbContext>((services, options) =>
{
    // 延迟到服务解析时读取配置，确保测试/部署的配置覆盖在 Program 读取前生效。
    var configuration = services.GetRequiredService<IConfiguration>();
    var environment = services.GetRequiredService<IWebHostEnvironment>();
    var connectionString = DatabaseConfiguration.ResolveSqliteConnectionString(
        configuration,
        environment.ContentRootPath);

    options.UseSqlite(connectionString);
});
builder.Services.AddDeviceCore();
builder.Services.AddHomeAssistantDeviceAdapter(builder.Configuration);

var virtualOptions = new VirtualAdapterOptions();
builder.Configuration.GetSection(VirtualAdapterOptions.SectionName).Bind(virtualOptions);
builder.Services.AddVirtualDeviceAdapter(virtualOptions);

var aiOptions = new AiOptions();
builder.Configuration.GetSection(AiOptions.SectionName).Bind(aiOptions);
builder.Services.AddAiCore(aiOptions);
builder.Services.AddBuiltInTools();
builder.Services.AddHomeAiInfrastructure();
builder.Services.AddSingleton<RealtimeHub>();
builder.Services.AddSingleton<IRealtimeNotifier>(sp => sp.GetRequiredService<RealtimeHub>());
builder.Services.AddHostedService<DeviceStateSyncService>();

builder.Services.AddHealthChecks();
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<HomeAIDbContext>();
    await DatabaseInitializer.InitializeAsync(db);
}

app.UseMiddleware<CorrelationIdMiddleware>();

app.UseSerilogRequestLogging(options =>
{
    options.MessageTemplate =
        "HTTP {RequestMethod} {RequestPath} responded {StatusCode} in {Elapsed:0.0000} ms";

    options.GetLevel = (httpContext, _, exception) =>
        exception is not null || httpContext.Response.StatusCode >= 500
            ? LogEventLevel.Error
            : httpContext.Response.StatusCode >= 400
                ? LogEventLevel.Warning
                : LogEventLevel.Information;

    options.EnrichDiagnosticContext = (diagnosticContext, httpContext) =>
    {
        diagnosticContext.Set("CorrelationId", httpContext.TraceIdentifier);
        diagnosticContext.Set("RequestHost", httpContext.Request.Host.Value);
        diagnosticContext.Set("RequestScheme", httpContext.Request.Scheme);
    };
});

app.UseMiddleware<ExceptionHandlingMiddleware>();

app.UseStatusCodePages(async statusCodeContext =>
{
    var httpContext = statusCodeContext.HttpContext;
    if (httpContext.Response.HasStarted)
    {
        return;
    }

    var statusCode = httpContext.Response.StatusCode;
    var problem = ApiProblemFactory.Create(
        httpContext,
        statusCode,
        ApiProblemFactory.CodeForStatus(statusCode),
        ApiProblemFactory.TitleForStatus(statusCode));

    await ApiProblemFactory.WriteAsync(httpContext, problem, httpContext.RequestAborted);
});

app.MapGet("/", () => Results.Ok(new
{
    name = "HomeAIManager",
    status = "ok"
}));

app.MapGet("/health/live", (IClock clock) => Results.Ok(new
{
    status = "ok",
    utc = clock.UtcNow
}));

app.MapGet("/health/ready", async (HomeAIDbContext db, IClock clock, CancellationToken cancellationToken) =>
{
    var canConnect = await db.Database.CanConnectAsync(cancellationToken);
    return canConnect
        ? Results.Ok(new { status = "ready", utc = clock.UtcNow })
        : Results.Json(new { status = "unavailable" }, statusCode: StatusCodes.Status503ServiceUnavailable);
});

app.MapHealthChecks("/health");

app.MapAdapterEndpoints();
app.MapHomeEndpoints();
app.MapHouseholdEndpoints();
app.MapDeviceEndpoints();
app.MapSceneEndpoints();
app.MapAutomationEndpoints();
app.MapChatEndpoints();
app.MapAiModelEndpoints();
app.MapConfirmationEndpoints();
app.MapDecisionEndpoints();
app.MapWebSocketEndpoints();

app.Lifetime.ApplicationStopped.Register(() => Log.CloseAndFlush());

app.Run();

public partial class Program;
