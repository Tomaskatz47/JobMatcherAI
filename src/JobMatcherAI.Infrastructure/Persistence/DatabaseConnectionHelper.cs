using Microsoft.Extensions.Configuration;
using Npgsql;

namespace JobMatcherAI.Infrastructure.Persistence;

public static class DatabaseConnectionHelper
{
    public static string ResolveConnectionString(IConfiguration configuration)
    {
        var raw = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(raw))
        {
            raw = configuration["DATABASE_URL"]
                ?? Environment.GetEnvironmentVariable("DATABASE_URL");
        }

        if (string.IsNullOrWhiteSpace(raw))
        {
            throw new InvalidOperationException(
                "No se configuró 'ConnectionStrings:DefaultConnection' ni la variable de entorno 'DATABASE_URL'.");
        }

        return IsPostgresUri(raw) ? ConvertUriToNpgsqlConnectionString(raw) : raw;
    }

    private static bool IsPostgresUri(string value) =>
        value.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) ||
        value.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase);

    private static string ConvertUriToNpgsqlConnectionString(string databaseUrl)
    {
        var uri = new Uri(databaseUrl);
        var userInfo = uri.UserInfo.Split(':', 2);
        var username = userInfo.Length > 0 ? Uri.UnescapeDataString(userInfo[0]) : string.Empty;
        var password = userInfo.Length > 1 ? Uri.UnescapeDataString(userInfo[1]) : string.Empty;
        var database = uri.AbsolutePath.TrimStart('/');

        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.Port > 0 ? uri.Port : 5432,
            Database = database,
            Username = username,
            Password = password,
            SslMode = SslMode.Prefer
        };

        return $"{builder.ConnectionString};Trust Server Certificate=true";
    }
}
