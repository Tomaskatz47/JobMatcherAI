using JobMatcherAI.Application.Common.Interfaces;
using JobMatcherAI.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace JobMatcherAI.Web.Services;

/// <summary>
/// Estado por circuito (scoped) del perfil activo de la sesión actual y de las vacantes nuevas sin revisar.
/// </summary>
public sealed class ActiveProfileState(IServiceScopeFactory scopeFactory)
{
    public Guid? SessionId { get; private set; }

    public Guid? ProfileId { get; private set; }

    public string? ProfileName { get; private set; }

    public string? Seniority { get; private set; }

    public int NewJobsCount { get; private set; }

    public event Action? Changed;

    public Task EnsureLoadedForSessionAsync(Guid sessionId, CancellationToken ct = default)
    {
        if (SessionId == sessionId)
        {
            return Task.CompletedTask;
        }

        return RefreshAsync(sessionId, ct);
    }

    public async Task RefreshAsync(Guid? sessionId = null, CancellationToken ct = default)
    {
        var targetSessionId = sessionId ?? SessionId;
        SessionId = targetSessionId;

        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

        if (targetSessionId is { } sid)
        {
            var profile = await db.CandidateProfiles
                .FirstOrDefaultAsync(p => p.SessionId == sid, ct);

            if (profile is not null)
            {
                profile.LastAccessedAt = DateTime.UtcNow;
                await db.SaveChangesAsync(ct);

                ProfileId = profile.Id;
                ProfileName = string.IsNullOrWhiteSpace(profile.FullName)
                    ? "Perfil sin nombre"
                    : profile.FullName;
                Seniority = profile.Seniority;

                NewJobsCount = await db.JobPostings
                    .AsNoTracking()
                    .CountAsync(
                        j => j.CandidateProfileId == profile.Id && j.Status == ApplicationStatus.New,
                        ct);
            }
            else
            {
                ProfileId = null;
                ProfileName = null;
                Seniority = null;
                NewJobsCount = 0;
            }
        }
        else
        {
            ProfileId = null;
            ProfileName = null;
            Seniority = null;
            NewJobsCount = 0;
        }

        Changed?.Invoke();
    }
}
