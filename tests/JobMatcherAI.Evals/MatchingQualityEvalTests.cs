using System.Text;
using JobMatcherAI.Domain.Entities;
using JobMatcherAI.Evals.Helpers;
using Xunit.Abstractions;

namespace JobMatcherAI.Evals;

public sealed class MatchingQualityEvalTests(
    EvalFixture fixture,
    ITestOutputHelper output) : IClassFixture<EvalFixture>
{
    private const double RequiredSkillRecallThreshold = 0.80;

    [RequiresAiKeyFact]
    public async Task ExtractProfile_ShouldMeetPrecisionThreshold_OnGoldenCvs()
    {
        var extractor = fixture.ProfileExtractor
            ?? throw new InvalidOperationException("ProfileExtractor no inicializado.");

        output.WriteLine($"Modelo LLM evaluado: {fixture.ModelName}");
        output.WriteLine(new string('-', 80));

        foreach (var profileCase in fixture.Dataset.Profiles)
        {
            var extracted = await extractor.ExtractAsync(profileCase.RawCvText);

            var detectedExpectedCount = profileCase.ExpectedKeySkills.Count(expected =>
                extracted.HardSkills.Any(actual => SkillMatches(actual, expected)));

            var recall = profileCase.ExpectedKeySkills.Count == 0
                ? 1.0
                : (double)detectedExpectedCount / profileCase.ExpectedKeySkills.Count;

            var hallucinated = extracted.HardSkills
                .Where(actual => profileCase.ForbiddenHallucinatedSkills
                    .Any(forbidden => SkillMatches(actual, forbidden)))
                .ToList();

            output.WriteLine($"Perfil: {profileCase.Label} ({profileCase.Id})");
            output.WriteLine($"  Seniority -> Esperado: {profileCase.ExpectedSeniority} | Obtenido: {extracted.Seniority}");
            output.WriteLine($"  Años exp. -> Esperado: [{profileCase.ExpectedTotalYearsMin}, {profileCase.ExpectedTotalYearsMax}] | Obtenido: {extracted.TotalYearsExperience}");
            output.WriteLine($"  Recall HardSkills -> {detectedExpectedCount}/{profileCase.ExpectedKeySkills.Count} ({recall:P0})");
            output.WriteLine($"  Skills extraídas  -> {string.Join(", ", extracted.HardSkills)}");
            output.WriteLine($"  Queries generadas -> {string.Join(" | ", extracted.SearchQueries)}");
            output.WriteLine(new string('-', 80));

            Assert.Empty(hallucinated);
            Assert.True(
                SeniorityMatches(profileCase.ExpectedSeniority, extracted.Seniority),
                $"Seniority inesperado para {profileCase.Id}: esperado '{profileCase.ExpectedSeniority}', obtenido '{extracted.Seniority}'.");
            Assert.True(
                recall >= RequiredSkillRecallThreshold,
                $"Recall insuficiente para {profileCase.Id}: {recall:P0} < {RequiredSkillRecallThreshold:P0}.");
            Assert.NotEmpty(extracted.SearchQueries);
            Assert.False(string.IsNullOrWhiteSpace(extracted.SemanticSummary));
        }
    }

    [RequiresAiKeyFact]
    public async Task EvaluateFit_ShouldRankRelevantJobsHigher_AndRespectScoreBounds()
    {
        var agent = fixture.JobEvaluatorAgent
            ?? throw new InvalidOperationException("JobEvaluatorAgent no inicializado.");

        var profilesById = fixture.Dataset.Profiles.ToDictionary(p => p.Id, BuildCandidateProfile);

        var results = new List<(GoldenEvaluationPair Pair, int Score, List<string> Gaps)>();

        foreach (var pair in fixture.Dataset.EvaluationPairs)
        {
            var profile = profilesById[pair.ProfileId];
            var job = new JobPosting
            {
                Id = Guid.NewGuid(),
                Source = pair.Job.Source,
                Title = pair.Job.Title,
                Company = pair.Job.Company,
                Location = pair.Job.Location,
                Modality = pair.Job.Modality,
                Description = pair.Job.Description,
                Url = "https://eval.local/job"
            };

            var eval = await agent.EvaluateFitAsync(profile, job);
            results.Add((pair, eval.FitScore, eval.MissingGaps));
        }

        var table = new StringBuilder();
        table.AppendLine($"Modelo LLM Judge: {fixture.ModelName}");
        table.AppendLine("Pair ID     | Tier   | Esperado  | Obtenido | Brechas Detectadas (MissingGaps)");
        table.AppendLine(new string('-', 105));

        foreach (var (pair, score, gaps) in results)
        {
            var expectedRange = $"{pair.MinExpectedScore,3}-{pair.MaxExpectedScore,-3}";
            var gapsText = gaps.Count > 0 ? string.Join(", ", gaps.Take(5)) : "(ninguna)";
            table.AppendLine($"{pair.Id,-11} | {pair.Tier,-6} | {expectedRange,-9} | {score,8} | {gapsText}");
        }

        output.WriteLine(table.ToString());

        foreach (var (pair, score, _) in results)
        {
            Assert.InRange(score, pair.MinExpectedScore, pair.MaxExpectedScore);
        }

        var highScores = results.Where(r => r.Pair.Tier == "High").Select(r => r.Score).ToList();
        var mediumScores = results.Where(r => r.Pair.Tier == "Medium").Select(r => r.Score).ToList();
        var lowScores = results.Where(r => r.Pair.Tier == "Low").Select(r => r.Score).ToList();

        Assert.True(
            highScores.Min() > mediumScores.Max(),
            $"Ranking Monotonicity falló entre High ({highScores.Min()}) y Medium ({mediumScores.Max()}).");
        Assert.True(
            mediumScores.Min() > lowScores.Max(),
            $"Ranking Monotonicity falló entre Medium ({mediumScores.Min()}) y Low ({lowScores.Max()}).");
    }

    private static CandidateProfile BuildCandidateProfile(GoldenProfileCase c) => new()
    {
        Id = Guid.NewGuid(),
        FullName = c.Id == "profile-a" ? "Tomás Mendoza" : "Sofía Herrera",
        PrimaryRoles = c.ExpectedPrimaryRoles,
        Seniority = c.ExpectedSeniority,
        TotalYearsExperience = (c.ExpectedTotalYearsMin + c.ExpectedTotalYearsMax) / 2.0,
        HardSkills = c.ExpectedKeySkills,
        DomainExperience = c.Id == "profile-a" ? ["ERP", "FinTech"] : ["Web"],
        Location = c.Id == "profile-a" ? "Buenos Aires, Argentina" : "Córdoba, Argentina",
        Languages = c.Id == "profile-a" ? ["Español (Nativo)", "Inglés (B2)"] : ["Español (Nativo)", "Inglés (B1)"],
        SemanticSummary = c.RawCvText,
        RawCvText = c.RawCvText
    };

    private static bool SkillMatches(string actual, string expected)
    {
        var a = actual.Trim();
        var e = expected.Trim();
        if (a.Equals(e, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // Evita falsos positivos de subcadena (ej. "Java" dentro de "JavaScript")
        return ContainsWholeToken(a, e) || ContainsWholeToken(e, a);
    }

    private static bool ContainsWholeToken(string text, string token)
    {
        var index = text.IndexOf(token, StringComparison.OrdinalIgnoreCase);
        while (index >= 0)
        {
            var leftOk = index == 0 || !char.IsLetterOrDigit(text[index - 1]);
            var rightIndex = index + token.Length;
            var rightOk = rightIndex == text.Length || !char.IsLetterOrDigit(text[rightIndex]);
            if (leftOk && rightOk)
            {
                return true;
            }

            index = text.IndexOf(token, index + 1, StringComparison.OrdinalIgnoreCase);
        }

        return false;
    }

    private static bool SeniorityMatches(string expected, string actual)
    {
        if (string.IsNullOrWhiteSpace(actual))
        {
            return false;
        }

        var normExpected = expected.Trim().ToLowerInvariant();
        var normActual = actual.Trim().ToLowerInvariant();

        if (normExpected == normActual)
        {
            return true;
        }

        return normExpected switch
        {
            "semi-senior" => normActual.Contains("semi") || normActual.Contains("ssr") || normActual.Contains("mid"),
            "junior" => normActual.Contains("junior") || normActual.Contains("jr"),
            _ => normActual.Contains(normExpected)
        };
    }
}
