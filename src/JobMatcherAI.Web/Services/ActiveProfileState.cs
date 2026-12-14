using JobMatcherAI.Application.Common.Interfaces;
using JobMatcherAI.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace JobMatcherAI.Web.Services;

/// <summary>
/// Estado por circuito (scoped) del perfil activo y de las vacantes nuevas sin revisar.
/// Lo consumen el header del layout y las páginas.
/// </summary>
public sealed class ActiveProfileState(IServiceScopeFactory scopeFactory)
{
    private bool _loaded;

    public Guid? ProfileId { get; private set; }

    public string? ProfileName { get; private set; }

    public string? Seniority { get; private set; }

    public int NewJobsCount { get; private set; }

    public event Action? Changed;

    public async Task EnsureLoadedAsync(CancellationToken ct = default)
    {
        if (!_loaded)
        {
            await RefreshAsync(ct);
        }
    }

    public async Task RefreshAsync(CancellationToken ct = default)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

        var latest = await db.CandidateProfiles
            .AsNoTracking()
            .OrderByDescending(p => p.UpdatedAt)
            .Select(p => new { p.Id, p.FullName, p.Seniority })
            .FirstOrDefaultAsync(ct);

        ProfileId = latest?.Id;
        ProfileName = latest is null
            ? null
            : string.IsNullOrWhiteSpace(latest.FullName) ? "Perfil sin nombre" : latest.FullName;
        Seniority = latest?.Seniority;

        NewJobsCount = await db.JobPostings
            .AsNoTracking()
            .CountAsync(j => j.Status == ApplicationStatus.New, ct);

        _loaded = true;
        Changed?.Invoke();
    }
}
