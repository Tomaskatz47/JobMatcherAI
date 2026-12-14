using JobMatcherAI.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace JobMatcherAI.Infrastructure.BackgroundJobs;

public sealed class SessionCleanupBackgroundService(
    IServiceScopeFactory scopeFactory,
    ILogger<SessionCleanupBackgroundService> logger) : BackgroundService
{
    private static readonly TimeSpan CleanupInterval = TimeSpan.FromHours(1);
    private static readonly TimeSpan SessionMaxAge = TimeSpan.FromHours(24);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation(
            "SessionCleanupBackgroundService iniciado (intervalo: {IntervalHours}h, expiración: {MaxAgeHours}h).",
            CleanupInterval.TotalHours,
            SessionMaxAge.TotalHours);

        using var timer = new PeriodicTimer(CleanupInterval);

        await CleanupExpiredSessionsAsync(stoppingToken);

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await CleanupExpiredSessionsAsync(stoppingToken);
        }
    }

    private async Task CleanupExpiredSessionsAsync(CancellationToken ct)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

            var cutoff = DateTime.UtcNow.Subtract(SessionMaxAge);
            var expiredProfiles = await dbContext.CandidateProfiles
                .Where(p => p.LastAccessedAt < cutoff)
                .ToListAsync(ct);

            if (expiredProfiles.Count == 0)
            {
                return;
            }

            dbContext.CandidateProfiles.RemoveRange(expiredProfiles);
            await dbContext.SaveChangesAsync(ct);

            logger.LogInformation(
                "Limpieza automática completada: {Count} perfil(es) de sesión expirados eliminados.",
                expiredProfiles.Count);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Apagado normal del host
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error en SessionCleanupBackgroundService al eliminar sesiones expiradas.");
        }
    }
}
