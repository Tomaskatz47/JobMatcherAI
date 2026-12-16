using JobMatcherAI.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace JobMatcherAI.Application.Features.JobScraping;

public sealed class ScrapingBackgroundWorker(
    IScrapingTaskQueue taskQueue,
    IServiceScopeFactory scopeFactory,
    IScrapingProgressNotifier notifier,
    ILogger<ScrapingBackgroundWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("ScrapingBackgroundWorker iniciado y escuchando cola de trabajos.");

        while (!stoppingToken.IsCancellationRequested)
        {
            ScrapingJobRequest request;
            try
            {
                request = await taskQueue.DequeueAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }

            await ProcessRequestAsync(request, stoppingToken);
        }
    }

    private async Task ProcessRequestAsync(
        ScrapingJobRequest request,
        CancellationToken stoppingToken)
    {
        logger.LogInformation(
            "Procesando scraping para perfil {ProfileId} en portales: {Portals}",
            request.CandidateProfileId,
            string.Join(", ", request.SelectedPortals));

        try
        {
            await notifier.NotifyProgressAsync(
                request.CandidateProfileId,
                "Pipeline",
                "Iniciando búsqueda de vacantes en portales seleccionados...",
                0,
                stoppingToken);

            await using var scope = scopeFactory.CreateAsyncScope();
            var orchestrator = scope.ServiceProvider.GetRequiredService<IJobScrapingOrchestrator>();
            var matchingService = scope.ServiceProvider.GetRequiredService<IJobMatchingService>();
            var dbContext = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

            var startedAt = DateTime.UtcNow;

            await orchestrator.RunScrapingPipelineAsync(
                request.CandidateProfileId,
                request.SelectedPortals,
                stoppingToken);

            var totalNewJobs = await dbContext.JobPostings
                .AsNoTracking()
                .CountAsync(
                    j => j.CandidateProfileId == request.CandidateProfileId && j.ScrapedAt >= startedAt,
                    stoppingToken);

            await notifier.NotifyProgressAsync(
                request.CandidateProfileId,
                "IA Judge",
                "Calculando similitud vectorial y evaluando mejores vacantes con IA...",
                0,
                stoppingToken);

            var evaluatedCount = await matchingService.EvaluatePendingJobsAsync(
                request.CandidateProfileId,
                topN: 20,
                stoppingToken);

            await notifier.NotifyCompletedAsync(
                request.CandidateProfileId,
                totalNewJobs,
                evaluatedCount,
                stoppingToken);

            logger.LogInformation(
                "Scraping y evaluación finalizados para perfil {ProfileId}. Vacantes nuevas: {TotalNewJobs}. Evaluadas con IA: {EvaluatedCount}.",
                request.CandidateProfileId,
                totalNewJobs,
                evaluatedCount);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            logger.LogInformation(
                "Scraping cancelado por apagado del servicio para perfil {ProfileId}.",
                request.CandidateProfileId);
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Error ejecutando scraping en segundo plano para perfil {ProfileId}.",
                request.CandidateProfileId);

            try
            {
                await notifier.NotifyErrorAsync(
                    request.CandidateProfileId,
                    ex.Message,
                    CancellationToken.None);
            }
            catch (Exception notifyEx)
            {
                logger.LogWarning(
                    notifyEx,
                    "No se pudo enviar la notificación de error por SignalR para perfil {ProfileId}.",
                    request.CandidateProfileId);
            }
        }
    }
}
