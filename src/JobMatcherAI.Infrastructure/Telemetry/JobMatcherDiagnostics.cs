using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace JobMatcherAI.Infrastructure.Telemetry;

public static class JobMatcherDiagnostics
{
    public const string AiSourceName = "JobMatcherAI.AI";
    public const string PipelineSourceName = "JobMatcherAI.Pipeline";
    public const string MeterName = "JobMatcherAI.Pipeline";

    public static readonly ActivitySource PipelineActivitySource = new(PipelineSourceName);

    public static readonly Meter PipelineMeter = new(MeterName);

    public static readonly Counter<long> JobsScrapedCounter = PipelineMeter.CreateCounter<long>(
        name: "jobmatcher.jobs.scraped",
        unit: "{job}",
        description: "Cantidad de vacantes obtenidas durante el scraping por portal y estado (new/duplicate).");

    public static readonly Histogram<int> JobsEvaluatedHistogram = PipelineMeter.CreateHistogram<int>(
        name: "jobmatcher.jobs.evaluated",
        unit: "{score}",
        description: "Distribución de AiFitScore obtenido al evaluar vacantes con el LLM Judge.");
}
