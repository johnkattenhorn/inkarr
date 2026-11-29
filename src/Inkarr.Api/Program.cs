using System.Reflection;
using System.Text.Json.Serialization;
using Inkarr.Api.Background;
using Inkarr.Api.Endpoints;
using Inkarr.Api.Health;
using Inkarr.Api.OpenApi;
using Inkarr.Api.Options;
using Inkarr.Api.Security;
using Inkarr.Features;
using Inkarr.Infrastructure;
using Inkarr.Infrastructure.Observability;
using Inkarr.Infrastructure.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Scalar.AspNetCore;

var isOpenApiGen = string.Equals(
    Assembly.GetEntryAssembly()?.GetName().Name,
    "GetDocument.Insider",
    StringComparison.Ordinal);

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(static k => k.AddServerHeader = false);
builder.Logging.AddJsonConsole(static o => o.IncludeScopes = true);

builder.Services.Configure<ForwardedHeadersOptions>(static options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
});

var optionsBuilder = builder.Services
    .AddOptions<InkarrOptions>()
    .BindConfiguration(InkarrOptions.SectionName);
builder.Services.AddSingleton<IValidateOptions<InkarrOptions>, InkarrOptionsValidator>();
if (!isOpenApiGen)
{
    optionsBuilder.ValidateOnStart();
    builder.Services.AddHostedService<RequestPollingWorker>();
    builder.Services.AddHostedService<FollowPollingWorker>();
}

var dataDir = builder.Configuration["Inkarr:DataDir"]
    ?? Environment.GetEnvironmentVariable("DATA_DIR")
    ?? "./data";
var libraryDir = builder.Configuration["Inkarr:LibraryDir"]
    ?? Environment.GetEnvironmentVariable("LIBRARY_DIR")
    ?? "./ebooks";
var dbPath = Path.Combine(dataDir, "inkarr.db");

var dp = builder.Services.AddDataProtection().SetApplicationName("Inkarr");
if (!isOpenApiGen)
{
    var keysDir = new DirectoryInfo(Path.Combine(Path.GetFullPath(dataDir), "keys"));
    keysDir.Create();
    dp.PersistKeysToFileSystem(keysDir);
}

builder.Services.AddSingleton<ISecretProtector, DataProtectionSecretProtector>();

builder.Services.ConfigureHttpJsonOptions(static o =>
{
    o.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

builder.Services.AddProblemDetails();
builder.Services.AddInkarrInfrastructure(dbPath, libraryDir);
builder.Services.AddSingleton<ILoggerProvider>(static sp =>
    new RingBufferLoggerProvider(
        sp.GetRequiredService<InMemoryLogRingBuffer>(),
        sp.GetRequiredService<TimeProvider>()));
builder.Services.AddInkarrFeatures();

builder.Services.AddHealthChecks()
    .AddCheck("self", static () => HealthCheckResult.Healthy(), tags: ["live"]);

builder.Services.AddOpenApi(static o =>
{
    o.MapVogenTypesInOpenApiMarkers();
    o.CreateSchemaReferenceId = static t => t.Type.DeclaringType is { } slice
        ? $"{slice.Name}{t.Type.Name}"
        : Microsoft.AspNetCore.OpenApi.OpenApiOptions.CreateDefaultSchemaReferenceId(t);
});

builder.Services.AddOpenTelemetry()
    .ConfigureResource(static r => r.AddService("inkarr"))
    .WithTracing(static tracing => tracing
        .AddAspNetCoreInstrumentation()
        .AddHttpClientInstrumentation());

var app = builder.Build();

app.UseForwardedHeaders();
app.UseSecurityHeaders(static policies => policies
    .AddDefaultApiSecurityHeaders());
app.UseExceptionHandler();
app.UseMiddleware<SessionAuthMiddleware>();

app.MapHealthEndpoints();
app.MapSystemEndpoints();
app.MapAuthEndpoints();
app.MapCatalogEndpoints();
app.MapRequestEndpoints();
app.MapFollowEndpoints();
app.MapReadingListEndpoints();
app.MapUserEndpoints();
app.MapInviteEndpoints();
app.MapSettingsEndpoints();
app.MapIntegrationSettingsEndpoints();

app.MapOpenApi();
if (app.Environment.IsDevelopment())
{
    app.MapScalarApiReference();
}

app.UseDefaultFiles();
app.UseStaticFiles();

if (File.Exists(Path.Combine(app.Environment.WebRootPath ?? string.Empty, "index.html")))
{
    app.MapFallbackToFile("index.html");
}

if (!isOpenApiGen)
{
    await app.Services.InitializeDatabaseAsync(app.Lifetime.ApplicationStopping);
}

await app.RunAsync();

internal sealed partial class Program;
