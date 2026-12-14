using System.ClientModel;
using JobMatcherAI.Application.Common.Interfaces;
using JobMatcherAI.Infrastructure.AI.Services;
using JobMatcherAI.Infrastructure.Documents;
using JobMatcherAI.Infrastructure.Persistence;
using JobMatcherAI.Infrastructure.Scraping;
using JobMatcherAI.Infrastructure.Scraping.Common;
using JobMatcherAI.Infrastructure.Scraping.Portals;
using JobMatcherAI.Infrastructure.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenAI;

namespace JobMatcherAI.Infrastructure;

public static class DependencyInjection
{
    private const string DefaultGeminiOpenAiEndpoint = "https://generativelanguage.googleapis.com/v1beta/openai/";
    private const string DefaultChatModel = "gemini-3.5-flash-lite";
    private const string DefaultEmbeddingModel = "gemini-embedding-001";

    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException(
                "Connection string 'DefaultConnection' was not found.");

        services.AddDbContext<AppDbContext>(options =>
            options.UseNpgsql(connectionString, npgsqlOptions =>
            {
                npgsqlOptions.UseVector();
                npgsqlOptions.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName);
            }));

        services.AddScoped<IApplicationDbContext>(provider =>
            provider.GetRequiredService<AppDbContext>());

        // AI Clients (Google Gemini via OpenAI-compatible endpoint + Microsoft.Extensions.AI)
        services.AddSingleton<OpenAIClient>(_ =>
        {
            var apiKey = configuration["AI:ApiKey"];
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                apiKey = Environment.GetEnvironmentVariable("GEMINI_API_KEY");
            }

            if (string.IsNullOrWhiteSpace(apiKey))
            {
                throw new InvalidOperationException(
                    "No se configuró 'AI:ApiKey' en IConfiguration ni la variable de entorno 'GEMINI_API_KEY'.");
            }

            var endpoint = configuration["AI:Endpoint"];
            if (string.IsNullOrWhiteSpace(endpoint))
            {
                endpoint = DefaultGeminiOpenAiEndpoint;
            }

            return new OpenAIClient(
                new ApiKeyCredential(apiKey),
                new OpenAIClientOptions { Endpoint = new Uri(endpoint) });
        });

        services.AddSingleton<IChatClient>(sp =>
        {
            var client = sp.GetRequiredService<OpenAIClient>();
            var model = configuration["AI:Model"];
            if (string.IsNullOrWhiteSpace(model))
            {
                model = DefaultChatModel;
            }

            return client.GetChatClient(model)
                .AsIChatClient()
                .AsBuilder()
                .UseOpenTelemetry(
                    sourceName: JobMatcherDiagnostics.AiSourceName,
                    configure: c => c.EnableSensitiveData = false)
                .Build(sp);
        });

        services.AddSingleton<IEmbeddingGenerator<string, Embedding<float>>>(sp =>
        {
            var client = sp.GetRequiredService<OpenAIClient>();
            var embeddingModel = configuration["AI:EmbeddingModel"];
            if (string.IsNullOrWhiteSpace(embeddingModel))
            {
                embeddingModel = DefaultEmbeddingModel;
            }

            return client.GetEmbeddingClient(embeddingModel)
                .AsIEmbeddingGenerator()
                .AsBuilder()
                .UseOpenTelemetry(
                    sourceName: JobMatcherDiagnostics.AiSourceName,
                    configure: c => c.EnableSensitiveData = false)
                .Build(sp);
        });

        // Document & AI Services
        services.AddScoped<ICvParserService, CompositeCvParserService>();
        services.AddScoped<ICvProfileExtractor, LlmProfileExtractor>();
        services.AddScoped<IEmbeddingService, GeminiEmbeddingService>();
        services.AddScoped<IJobEvaluatorAgent, LlmJobEvaluatorAgent>();
        services.AddScoped<IJobMatchingService, JobMatchingService>();

        // Scraping Infrastructure & Portals
        services.AddSingleton<PlaywrightBrowserFactory>();
        services.AddSingleton<ScraperResiliencePolicies>();

        services.AddHttpClient(GetOnBoardApiScraper.HttpClientName, client =>
        {
            client.BaseAddress = new Uri("https://www.getonbrd.com/");
            client.DefaultRequestHeaders.Add("Accept", "application/json");
            client.Timeout = TimeSpan.FromSeconds(30);
        })
        .AddStandardResilienceHandler();

        services.AddHttpClient(LinkedInGuestScraper.HttpClientName, client =>
        {
            client.BaseAddress = new Uri("https://www.linkedin.com/");
            client.DefaultRequestHeaders.Add(
                "User-Agent",
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
            client.DefaultRequestHeaders.Add("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8");
            client.DefaultRequestHeaders.Add("Accept-Language", "es-ES,es;q=0.9,en;q=0.8");
            client.Timeout = TimeSpan.FromSeconds(30);
        })
        .AddStandardResilienceHandler();

        services.AddScoped<IJobPortalScraper, GetOnBoardApiScraper>();
        services.AddScoped<IJobPortalScraper, BumeranPlaywrightScraper>();
        services.AddScoped<IJobPortalScraper, LinkedInGuestScraper>();
        services.AddScoped<IJobScrapingOrchestrator, JobScrapingOrchestrator>();

        return services;
    }
}
