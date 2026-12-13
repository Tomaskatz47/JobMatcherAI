using JobMatcherAI.Application.Common.Interfaces;
using JobMatcherAI.Infrastructure.AI.Services;
using JobMatcherAI.Infrastructure.Documents;
using JobMatcherAI.Infrastructure.Persistence;
using JobMatcherAI.Infrastructure.Scraping;
using JobMatcherAI.Infrastructure.Scraping.Common;
using JobMatcherAI.Infrastructure.Scraping.Portals;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenAI;

namespace JobMatcherAI.Infrastructure;

public static class DependencyInjection
{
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

        // AI Clients (OpenAI + Microsoft.Extensions.AI)
        services.AddSingleton<OpenAIClient>(_ =>
        {
            var apiKey = configuration["AI:ApiKey"];
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                apiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
            }

            if (string.IsNullOrWhiteSpace(apiKey))
            {
                throw new InvalidOperationException(
                    "No se configuró 'AI:ApiKey' en IConfiguration ni la variable de entorno 'OPENAI_API_KEY'.");
            }

            return new OpenAIClient(apiKey);
        });

        services.AddSingleton<IChatClient>(sp =>
        {
            var openAiClient = sp.GetRequiredService<OpenAIClient>();
            var model = configuration["AI:Model"];
            if (string.IsNullOrWhiteSpace(model))
            {
                model = "gpt-4o-mini";
            }

            return openAiClient.GetChatClient(model).AsIChatClient();
        });

        services.AddSingleton<IEmbeddingGenerator<string, Embedding<float>>>(sp =>
        {
            var openAiClient = sp.GetRequiredService<OpenAIClient>();
            var embeddingModel = configuration["AI:EmbeddingModel"];
            if (string.IsNullOrWhiteSpace(embeddingModel))
            {
                embeddingModel = "text-embedding-3-small";
            }

            return openAiClient.GetEmbeddingClient(embeddingModel).AsIEmbeddingGenerator();
        });

        // Document & AI Services
        services.AddScoped<ICvParserService, CompositeCvParserService>();
        services.AddScoped<ICvProfileExtractor, LlmProfileExtractor>();
        services.AddScoped<IEmbeddingService, OpenAiEmbeddingService>();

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

        services.AddScoped<IJobPortalScraper, GetOnBoardApiScraper>();
        services.AddScoped<IJobPortalScraper, BumeranPlaywrightScraper>();
        services.AddScoped<IJobScrapingOrchestrator, JobScrapingOrchestrator>();

        return services;
    }
}
