using JobMatcherAI.Application.Common.Interfaces;
using JobMatcherAI.Application.Features.JobScraping;
using JobMatcherAI.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace JobMatcherAI.Infrastructure.BackgroundJobs;

public sealed class ScheduledJobSearchService(
    IServiceScopeFactory scopeFactory,
    IScrapingTaskQueue taskQueue,
    ILogger<ScheduledJobSearchService> logger) : BackgroundService
{
    private static readonly TimeSpan CheckInterval = TimeSpan.FromMinutes(30);
    private static readonly PortalSource[] DefaultPortals = [PortalSource.GetOnBoard, PortalSource.Bumeran];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("ScheduledJobSearchService iniciado (intervalo de revisión: {Minutes} min).", CheckInterval.TotalMinutes);

        using var timer = new PeriodicTimer(CheckInterval);

        // Ejecuta una primera revisión tras un breve arranque, y luego cada 30 minutos.
        await CheckAndEnqueueDueProfilesAsync(stoppingToken);

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await CheckAndEnqueueDueProfilesAsync(stoppingToken);
        }
    }

    private async Task CheckAndEnqueueDueProfilesAsync(CancellationToken ct)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

            var now = DateTime.UtcNow;
            var enabledProfiles = await dbContext.CandidateProfiles
                .Where(p => p.AutoSearchEnabled)
                .ToListAsync(ct);

            if (enabledProfiles.Count == 0)
            {
                return;
            }

            var updatedAny = false;

            foreach (var profile in enabledProfiles)
            {
                if (profile.SearchQueries.Count == 0)
                {
                    continue;
                }

                var intervalHours = Math.Max(1, profile.AutoSearchIntervalHours);
                var isDue = profile.LastAutoSearchAt is null
                    || profile.LastAutoSearchAt.Value.AddHours(intervalHours) <= now;

                if (!isDue)
                {
                    continue;
                }

                var portals = profile.PreferredPortals.Count > 0
                    ? profile.PreferredPortals
                    : [.. DefaultPortals];

                await taskQueue.QueueScrapingJobAsync(
                    new ScrapingJobRequest(profile.Id, portals),
                    ct);

                profile.LastAutoSearchAt = now;
                updatedAny = true;

                logger.LogInformation(
                    "Búsqueda automática encolada para perfil '{ProfileId}' en portales: {Portals}.",
                    profile.Id,
                    string.Join(", ", portals));
            }

            if (updatedAny)
            {
                await dbContext.SaveChangesAsync(ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Apagado normal del host
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error en ScheduledJobSearchService al verificar búsquedas programadas.");
        }
    }
}
