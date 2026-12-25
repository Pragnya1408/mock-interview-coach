using MockInterviewCoach.Web.Components;

var builder = WebApplication.CreateBuilder(args);

// Aspire wiring (OpenTelemetry, "self" health check, service
// discovery, resilient HttpClient defaults). Mirrors the API.
builder.AddServiceDefaults();

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// HTTP client for the Coach API. Base URL from configuration
// "Api:BaseUrl": the AppHost sets it to the orchestrated API
// endpoint; standalone it falls back to the API's own default,
// http://localhost:5000.
builder.Services.AddHttpClient("api", client =>
{
    var baseUrl = builder.Configuration["Api:BaseUrl"] ?? "http://localhost:5000";
    client.BaseAddress = new Uri(baseUrl);
});
builder.Services.AddScoped<MockInterviewCoach.Web.ApiClient>(sp =>
    new MockInterviewCoach.Web.ApiClient(
        sp.GetRequiredService<IHttpClientFactory>().CreateClient("api")));

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseAntiforgery();

// Aspire default endpoints: GET /health and GET /alive for the
// dashboard. Safe here — the frontend defines no custom /health of
// its own (unlike the API, which must NOT call this).
app.MapDefaultEndpoints();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
