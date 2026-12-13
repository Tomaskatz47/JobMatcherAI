using Microsoft.Extensions.Logging;
using Microsoft.Playwright;

namespace JobMatcherAI.Infrastructure.Scraping.Common;

public sealed class PlaywrightBrowserFactory(
    ILogger<PlaywrightBrowserFactory> logger) : IAsyncDisposable
{
    private const string DefaultUserAgent =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    private static readonly HashSet<string> BlockedResourceTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "image",
        "media",
        "font",
        "stylesheet"
    };

    private readonly SemaphoreSlim _initLock = new(1, 1);
    private IPlaywright? _playwright;
    private IBrowser? _browser;
    private bool _disposed;

    public async Task<IBrowserContext> CreateIsolatedContextAsync(CancellationToken ct = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        var browser = await GetOrCreateBrowserAsync(ct);

        var context = await browser.NewContextAsync(new BrowserNewContextOptions
        {
            UserAgent = DefaultUserAgent,
            ViewportSize = new ViewportSize { Width = 1366, Height = 768 },
            Locale = "es-AR",
            TimezoneId = "America/Argentina/Buenos_Aires",
            JavaScriptEnabled = true
        });

        await context.RouteAsync("**/*", async route =>
        {
            var resourceType = route.Request.ResourceType;
            if (BlockedResourceTypes.Contains(resourceType))
            {
                await route.AbortAsync();
                return;
            }

            await route.ContinueAsync();
        });

        return context;
    }

    private async Task<IBrowser> GetOrCreateBrowserAsync(CancellationToken ct)
    {
        if (_browser is { IsConnected: true })
        {
            return _browser;
        }

        await _initLock.WaitAsync(ct);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (_browser is { IsConnected: true })
            {
                return _browser;
            }

            if (_browser is not null)
            {
                await _browser.DisposeAsync();
                _browser = null;
            }

            _playwright ??= await Playwright.CreateAsync();

            logger.LogInformation("Inicializando instancia compartida de Chromium headless para scraping.");

            _browser = await _playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
            {
                Headless = true,
                Args =
                [
                    "--disable-blink-features=AutomationControlled",
                    "--no-sandbox",
                    "--disable-dev-shm-usage"
                ]
            });

            return _browser;
        }
        finally
        {
            _initLock.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        await _initLock.WaitAsync();
        try
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;

            if (_browser is not null)
            {
                await _browser.DisposeAsync();
                _browser = null;
            }

            _playwright?.Dispose();
            _playwright = null;
        }
        finally
        {
            _initLock.Release();
            _initLock.Dispose();
        }
    }
}
