// Mock Interview Coach — Aspire AppHost (development-time
// orchestration only).
//
// What it orchestrates:
//   api      — Api/MockInterviewCoach.Api.csproj (net10.0, minimal API).
//              Aspire starts it and watches its GET /health endpoint.
//   frontend — Frontend/MockInterviewCoach.Web.csproj (net10.0, Blazor
//              Web App, interactive server). Aspire starts it and gives
//              it the API's URL via the Api__BaseUrl environment
//              variable, so the drill flow calls the orchestrated API.
//
// No secrets, keys or credentials anywhere here. The API reads its
// Azure OpenAI / Speech / Cosmos settings from user-secrets on the
// laptop (see README 'Laptop setup'); Aspire passes the environment
// through. Without keys the app runs in visible fallback mode:
// text answers, local heuristic, banners shown.

var builder = DistributedApplication.CreateBuilder(args);

// --- API ---------------------------------------------------------------
// AddProject<T> is the Aspire 13.6 form. Aspire 17 (Nov 2026) marks it
// obsolete in favour of AddDotnetProject — if the laptop scaffolds
// Aspire 17, replace this line with:
//   var api = builder.AddDotnetProject("api", "../Api/MockInterviewCoach.Api.csproj")
// and add the Aspire.Hosting.Dotnet package.
var api = builder.AddProject<Projects.MockInterviewCoach_Api>("api")
    // The API's own /health (custom JSON: status, counts, evaluation
    // mode). Aspire polls it as the resource health check.
    .WithHttpHealthCheck("/health");

// --- Frontend (Blazor Web App) -----------------------------------------
var frontend = builder.AddProject<Projects.MockInterviewCoach_Web>("frontend")
    .WithReference(api)
    .WithHttpHealthCheck("/health")
    .WithExternalHttpEndpoints()
    // The frontend reads Api:BaseUrl from configuration; under Aspire
    // it is the orchestrated API endpoint. Standalone (`dotnet run`
    // in Frontend/) it falls back to http://localhost:5000 — see
    // Frontend/Program.cs.
    .WithEnvironment("Api__BaseUrl", api.GetEndpoint("http"));

builder.Build().Run();
