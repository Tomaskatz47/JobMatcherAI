using Microsoft.JSInterop;

namespace JobMatcherAI.Web.Services;

public sealed class ThemeService(IJSRuntime jsRuntime)
{
    public string CurrentTheme { get; private set; } = "dark";

    public bool IsDark => CurrentTheme == "dark";

    public event Action? Changed;

    public async Task InitializeAsync()
    {
        try
        {
            var theme = await jsRuntime.InvokeAsync<string>("jmTheme.get");
            CurrentTheme = theme is "light" or "dark" ? theme : "dark";
            await jsRuntime.InvokeVoidAsync("jmTheme.set", CurrentTheme);
            Changed?.Invoke();
        }
        catch (JSException)
        {
            // Ignorar si JS aún no está disponible
        }
    }

    public async Task ToggleAsync()
    {
        CurrentTheme = IsDark ? "light" : "dark";
        await jsRuntime.InvokeVoidAsync("jmTheme.set", CurrentTheme);
        Changed?.Invoke();
    }
}
