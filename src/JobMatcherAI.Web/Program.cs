using JobMatcherAI.Application;
using JobMatcherAI.Application.Features.JobScraping;
using JobMatcherAI.Infrastructure;
using JobMatcherAI.Infrastructure.BackgroundJobs;
using JobMatcherAI.Infrastructure.Telemetry;
using JobMatcherAI.Web.Components;
using JobMatcherAI.Web.Hubs;
using JobMatcherAI.Web.Services;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

var builder = WebApplication.CreateBuilder(args);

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
builder.Services.AddScoped<ActiveProfileState>();
builder.Services.AddSingleton<IScrapingProgressNotifier, SignalRScrapingProgressNotifier>();
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.UseAntiforgery();

app.MapStaticAssets();
app.MapHub<ScrapingProgressHub>("/hubs/scraping");
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
