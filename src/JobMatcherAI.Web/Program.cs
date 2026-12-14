using JobMatcherAI.Application;
using JobMatcherAI.Application.Features.JobScraping;
using JobMatcherAI.Infrastructure;
using JobMatcherAI.Infrastructure.BackgroundJobs;
using JobMatcherAI.Infrastructure.Persistence;
using JobMatcherAI.Infrastructure.Telemetry;
using JobMatcherAI.Web.Components;
using JobMatcherAI.Web.Hubs;
using JobMatcherAI.Web.Services;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

var builder = WebApplication.CreateBuilder(args);

var renderPort = Environment.GetEnvironmentVariable("PORT");
if (!string.IsNullOrWhiteSpace(renderPort) || builder.Environment.IsProduction())
{
    var effectivePort = string.IsNullOrWhiteSpace(renderPort) ? "8080" : renderPort;
    builder.WebHost.UseUrls($"http://0.0.0.0:{effectivePort}");
}

// Add services to the container.
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

var otlpEndpoint = builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]
    ?? Environment.GetEnvironmentVariable("OTEL_EXPORTER_OTLP_ENDPOINT");
var enableConsoleExporter = builder.Configuration.GetValue<bool>("OpenTelemetry:EnableConsoleExporter");

builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService("JobMatcherAI.Web"))
    .WithTracing(tracing =>
    {
        tracing
            .AddSource(JobMatcherDiagnostics.AiSourceName)
            .AddSource(JobMatcherDiagnostics.PipelineSourceName)
            .AddAspNetCoreInstrumentation()
            .AddHttpClientInstrumentation();

        if (!string.IsNullOrWhiteSpace(otlpEndpoint))
        {
            tracing.AddOtlpExporter(options => options.Endpoint = new Uri(otlpEndpoint));
        }

        if (enableConsoleExporter)
        {
            tracing.AddConsoleExporter();
        }
    })
    .WithMetrics(metrics =>
    {
        metrics
            .AddMeter(JobMatcherDiagnostics.AiSourceName)
            .AddMeter(JobMatcherDiagnostics.MeterName)
            .AddAspNetCoreInstrumentation()
            .AddHttpClientInstrumentation();

        if (!string.IsNullOrWhiteSpace(otlpEndpoint))
        {
            metrics.AddOtlpExporter(options => options.Endpoint = new Uri(otlpEndpoint));
        }

        if (enableConsoleExporter)
        {
            metrics.AddConsoleExporter();
        }
    });
builder.Services.AddSignalR();
builder.Services.AddHostedService<ScheduledJobSearchService>();
builder.Services.AddHostedService<SessionCleanupBackgroundService>();
builder.Services.AddScoped<ActiveProfileState>();
builder.Services.AddScoped<IUserSessionService, BrowserSessionService>();
builder.Services.AddSingleton<IScrapingProgressNotifier, SignalRScrapingProgressNotifier>();
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

var app = builder.Build();

var forwardedHeadersOptions = new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
};
forwardedHeadersOptions.KnownIPNetworks.Clear();
forwardedHeadersOptions.KnownProxies.Clear();
app.UseForwardedHeaders(forwardedHeadersOptions);

await using (var scope = app.Services.CreateAsyncScope())
{
    var startupLogger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
    try
    {
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        startupLogger.LogInformation("Aplicando migraciones pendientes de PostgreSQL...");
        await db.Database.MigrateAsync();
        startupLogger.LogInformation("Migraciones de PostgreSQL al día.");
    }
    catch (Exception ex)
    {
        startupLogger.LogError(ex, "Error al aplicar migraciones automáticas de PostgreSQL al iniciar.");
        throw;
    }
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
if (!app.Environment.IsProduction())
{
    app.UseHttpsRedirection();
}

app.UseAntiforgery();

app.MapStaticAssets();
app.MapGet("/health", () => Results.Ok(new { status = "healthy" }));
app.MapHub<ScrapingProgressHub>("/hubs/scraping");
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
