using System.ClientModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml.Linq;
using JobMatcherAI.Infrastructure.AI.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using OpenAI;

namespace JobMatcherAI.Evals.Helpers;

public sealed class EvalFixture : IDisposable
{
    private const string DefaultGeminiEndpoint = "https://generativelanguage.googleapis.com/v1beta/openai/";
    private const string DefaultChatModel = "gemini-3.5-flash-lite";

    private static readonly JsonSerializerOptions DatasetJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public EvalFixture()
    {
        Dataset = LoadDataset();

        var (apiKey, model, endpoint) = ResolveAiSettings();
        HasApiKey = !string.IsNullOrWhiteSpace(apiKey);
        ModelName = model;

        if (HasApiKey)
        {
            var openAiClient = new OpenAIClient(
                new ApiKeyCredential(apiKey!),
                new OpenAIClientOptions { Endpoint = new Uri(endpoint) });

            ChatClient = openAiClient.GetChatClient(model).AsIChatClient();
            ProfileExtractor = new LlmProfileExtractor(ChatClient, NullLogger<LlmProfileExtractor>.Instance);
            JobEvaluatorAgent = new LlmJobEvaluatorAgent(ChatClient, NullLogger<LlmJobEvaluatorAgent>.Instance);
        }
    }

    public GoldenDataset Dataset { get; }

    public bool HasApiKey { get; }

    public string ModelName { get; }

    public IChatClient? ChatClient { get; }

    public LlmProfileExtractor? ProfileExtractor { get; }

    public LlmJobEvaluatorAgent? JobEvaluatorAgent { get; }

    public static bool HasConfiguredApiKey()
    {
        var (apiKey, _, _) = ResolveAiSettings();
        return !string.IsNullOrWhiteSpace(apiKey);
    }

    private static GoldenDataset LoadDataset()
    {
        var datasetPath = Path.Combine(AppContext.BaseDirectory, "Datasets", "golden_dataset.json");
        if (!File.Exists(datasetPath))
        {
            throw new FileNotFoundException(
                $"No se encontró el dataset de evaluación en '{datasetPath}'.",
                datasetPath);
        }

        var json = File.ReadAllText(datasetPath);
        return JsonSerializer.Deserialize<GoldenDataset>(json, DatasetJsonOptions)
               ?? throw new InvalidOperationException("No se pudo deserializar golden_dataset.json.");
    }

    private static (string? ApiKey, string Model, string Endpoint) ResolveAiSettings()
    {
        string? apiKey = FirstNonEmpty(
            Environment.GetEnvironmentVariable("AI__ApiKey"),
            Environment.GetEnvironmentVariable("GEMINI_API_KEY"),
            Environment.GetEnvironmentVariable("OPENAI_API_KEY"));

        string? model = Environment.GetEnvironmentVariable("AI__Model");
        string? endpoint = Environment.GetEnvironmentVariable("AI__Endpoint");

        var webProjectDir = FindWebProjectDirectory();
        if (webProjectDir is not null)
        {
            var webCsproj = Path.Combine(webProjectDir, "JobMatcherAI.Web.csproj");
            if (File.Exists(webCsproj))
            {
                var secretsId = TryReadUserSecretsId(webCsproj);
                if (!string.IsNullOrWhiteSpace(secretsId))
                {
                    var secretsPath = GetUserSecretsPath(secretsId);
                    if (File.Exists(secretsPath))
                    {
                        var secrets = ReadFlatOrNestedAiJson(secretsPath);
                        apiKey ??= secrets.ApiKey;
                        model ??= secrets.Model;
                        endpoint ??= secrets.Endpoint;
                    }
                }
            }

            var appSettingsDev = Path.Combine(webProjectDir, "appsettings.Development.json");
            if (File.Exists(appSettingsDev))
            {
                var dev = ReadFlatOrNestedAiJson(appSettingsDev);
                apiKey ??= dev.ApiKey;
                model ??= dev.Model;
                endpoint ??= dev.Endpoint;
            }

            var appSettings = Path.Combine(webProjectDir, "appsettings.json");
            if (File.Exists(appSettings))
            {
                var prod = ReadFlatOrNestedAiJson(appSettings);
                apiKey ??= prod.ApiKey;
                model ??= prod.Model;
                endpoint ??= prod.Endpoint;
            }
        }

        return (
            apiKey,
            string.IsNullOrWhiteSpace(model) ? DefaultChatModel : model,
            string.IsNullOrWhiteSpace(endpoint) ? DefaultGeminiEndpoint : endpoint);
    }

    private static string? FindWebProjectDirectory()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            var candidate = Path.Combine(current.FullName, "src", "JobMatcherAI.Web");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            current = current.Parent;
        }

        return null;
    }

    private static string? TryReadUserSecretsId(string csprojPath)
    {
        try
        {
            var doc = XDocument.Load(csprojPath);
            return doc.Descendants("UserSecretsId").FirstOrDefault()?.Value?.Trim();
        }
        catch
        {
            return null;
        }
    }

    private static string GetUserSecretsPath(string userSecretsId)
    {
        if (OperatingSystem.IsWindows())
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return Path.Combine(appData, "Microsoft", "UserSecrets", userSecretsId, "secrets.json");
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(home, ".microsoft", "usersecrets", userSecretsId, "secrets.json");
    }

    private static (string? ApiKey, string? Model, string? Endpoint) ReadFlatOrNestedAiJson(string jsonPath)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(jsonPath));
            var root = doc.RootElement;

            string? apiKey = GetStringProperty(root, "AI:ApiKey");
            string? model = GetStringProperty(root, "AI:Model");
            string? endpoint = GetStringProperty(root, "AI:Endpoint");

            if (root.TryGetProperty("AI", out var aiSection) && aiSection.ValueKind == JsonValueKind.Object)
            {
                apiKey ??= GetStringProperty(aiSection, "ApiKey");
                model ??= GetStringProperty(aiSection, "Model");
                endpoint ??= GetStringProperty(aiSection, "Endpoint");
            }

            return (apiKey, model, endpoint);
        }
        catch
        {
            return (null, null, null);
        }
    }

    private static string? GetStringProperty(JsonElement element, string name)
    {
        if (element.ValueKind == JsonValueKind.Object &&
            element.TryGetProperty(name, out var prop) &&
            prop.ValueKind == JsonValueKind.String)
        {
            var value = prop.GetString();
            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }

        return null;
    }

    private static string? FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim();

    public void Dispose() => ChatClient?.Dispose();
}

public sealed class RequiresAiKeyFactAttribute : FactAttribute
{
    public RequiresAiKeyFactAttribute()
    {
        if (!EvalFixture.HasConfiguredApiKey())
        {
            Skip = "Omitido: configura 'AI:ApiKey', 'GEMINI_API_KEY' o UserSecrets de JobMatcherAI.Web para ejecutar Evals LLM.";
        }
    }
}

public sealed class GoldenDataset
{
    public List<GoldenProfileCase> Profiles { get; init; } = [];

    public List<GoldenEvaluationPair> EvaluationPairs { get; init; } = [];
}

public sealed class GoldenProfileCase
{
    public string Id { get; init; } = string.Empty;

    public string Label { get; init; } = string.Empty;

    public string RawCvText { get; init; } = string.Empty;

    public List<string> ExpectedPrimaryRoles { get; init; } = [];

    public string ExpectedSeniority { get; init; } = string.Empty;

    public double ExpectedTotalYearsMin { get; init; }

    public double ExpectedTotalYearsMax { get; init; }

    public List<string> ExpectedKeySkills { get; init; } = [];

    public List<string> ForbiddenHallucinatedSkills { get; init; } = [];
}

public sealed class GoldenEvaluationPair
{
    public string Id { get; init; } = string.Empty;

    public string Tier { get; init; } = string.Empty;

    public string ProfileId { get; init; } = string.Empty;

    public int MinExpectedScore { get; init; }

    public int MaxExpectedScore { get; init; }

    public List<string> ExpectedMatchedSkills { get; init; } = [];

    public List<string> ExpectedMissingGaps { get; init; } = [];

    public GoldenJobSpec Job { get; init; } = new();
}

public sealed class GoldenJobSpec
{
    public string Title { get; init; } = string.Empty;

    public string Company { get; init; } = string.Empty;

    public string? Location { get; init; }

    public string? Modality { get; init; }

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public JobMatcherAI.Domain.Enums.PortalSource Source { get; init; }

    public string Description { get; init; } = string.Empty;
}
