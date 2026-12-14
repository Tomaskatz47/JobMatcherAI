using JobMatcherAI.Application;
using JobMatcherAI.Application.Features.JobScraping;
using JobMatcherAI.Infrastructure;
using JobMatcherAI.Web.Components;
using JobMatcherAI.Web.Hubs;
using JobMatcherAI.Web.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddSignalR();
builder.Services.AddScoped<ActiveProfileState>();
builder.Services.AddSingleton<IScrapingProgressNotifier, SignalRScrapingProgressNotifier>();
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.UseAntiforgery();

app.MapStaticAssets();
app.MapHub<ScrapingProgressHub>("/hubs/scraping");
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
