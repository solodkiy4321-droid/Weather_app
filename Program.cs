using BLAZOR.Components;
using BLAZOR.Services.Implementations;
using BLAZOR.Services.Interfaces;
var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Services.AddScoped<IWeatherService, MeteoserviceWeatherService>();
builder.Services.AddHttpClient<IWeatherService, MeteoserviceWeatherService>();
builder.Services.AddSingleton<IBackgroundTaskQueue>(sp =>
{
    return new DefaultBackgroundTaskQueue(10); 
});
builder.Services.AddHostedService<QueuedHostedService>();
builder.Services.AddMemoryCache();
var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();


app.UseAntiforgery();

app.UseStaticFiles(); 
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
