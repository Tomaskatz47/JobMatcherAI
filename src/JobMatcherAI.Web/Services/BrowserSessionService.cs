using System.Security.Cryptography;
using JobMatcherAI.Application.Common.Interfaces;
using Microsoft.AspNetCore.Components.Server.ProtectedBrowserStorage;
using Microsoft.EntityFrameworkCore;

namespace JobMatcherAI.Web.Services;

public interface IUserSessionService
{
    Guid? CurrentSessionId { get; }

    Task<Guid> GetOrCreateSessionIdAsync(CancellationToken ct = default);

    Task ResetSessionAsync(CancellationToken ct = default);
}

public sealed class BrowserSessionService(
    ProtectedLocalStorage protectedLocalStorage,
    IServiceScopeFactory scopeFactory,
    ActiveProfileState activeProfileState,
    ILogger<BrowserSessionService> logger) : IUserSessionService
{
    private const string StorageKey = "jobmatcher_session_id";
    private Guid? _cachedSessionId;

    public Guid? CurrentSessionId => _cachedSessionId;

    public async Task<Guid> GetOrCreateSessionIdAsync(CancellationToken ct = default)
    {
        if (_cachedSessionId.HasValue && _cachedSessionId.Value != Guid.Empty)
        {
            return _cachedSessionId.Value;
        }

        Guid? stored = null;
        try
        {
            var result = await protectedLocalStorage.GetAsync<Guid>(StorageKey);
            if (result.Success && result.Value != Guid.Empty)
            {
                stored = result.Value;
            }
        }
        catch (CryptographicException ex)
        {
            logger.LogWarning(
                ex,
                "No se pudo descifrar '{StorageKey}' (posible rotación de claves). Se generará una nueva sesión.",
                StorageKey);
        }

        if (stored is { } existingId)
        {
            _cachedSessionId = existingId;
            return existingId;
        }

        var newSessionId = Guid.NewGuid();
        await protectedLocalStorage.SetAsync(StorageKey, newSessionId);
        _cachedSessionId = newSessionId;
        return newSessionId;
    }

    public async Task ResetSessionAsync(CancellationToken ct = default)
    {
        var currentSessionId = await GetOrCreateSessionIdAsync(ct);

        await using (var scope = scopeFactory.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            var existingProfile = await db.CandidateProfiles
                .FirstOrDefaultAsync(p => p.SessionId == currentSessionId, ct);

            if (existingProfile is not null)
            {
                db.CandidateProfiles.Remove(existingProfile);
                await db.SaveChangesAsync(ct);
            }
        }

        var newSessionId = Guid.NewGuid();
        await protectedLocalStorage.SetAsync(StorageKey, newSessionId);
        _cachedSessionId = newSessionId;

        await activeProfileState.RefreshAsync(newSessionId, ct);
    }
}
