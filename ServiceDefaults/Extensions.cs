// Mock Interview Coach — ServiceDefaults (Aspire shared wiring).
//
// Standard Aspire ServiceDefaults shape, mirrored from the SkinCheck
// project: OpenTelemetry (traces, metrics, logs — exported to the
// Aspire dashboard via OTLP when running under the AppHost), a "self"
// health check, service discovery, and resilient HttpClient defaults.
//
// One deliberate difference from the template: there is NO
// MapDefaultEndpoints() here. The API defines its own GET /health
// (custom JSON: status, counts, evaluation mode) and mapping Aspire's
// default /health as well would register the same route twice. The
// AppHost watches the API's own endpoint with
// .WithHttpHealthCheck("/health"). MapAliveEndpoint() below maps only
// GET /alive (liveness, no dependency checks) and is optional.
// The Blazor frontend may call MapDefaultEndpoints() — it has no
// custom /health of its own.

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace Microsoft.Extensions.Hosting;

public static class Extensions
{
    public static void AddServiceDefaults(this IHostApplicationBuilder builder)
    {
        builder.ConfigureOpenTelemetry();

        builder.AddDefaultHealthChecks();

        builder.Services.AddServiceDiscovery();

        builder.Services.ConfigureHttpClientDefaults(http =>
        {
            http.AddStandardResilienceHandler();
            http.AddServiceDiscovery();
        });
    }

    public static void ConfigureOpenTelemetry(this IHostApplicationBuilder builder)
    {
        builder.Logging.AddOpenTelemetry(logging =>
        {
            logging.IncludeFormattedMessage = true;
            logging.IncludeScopes = true;
        });

        builder.Services.AddOpenTelemetry()
            .WithMetrics(metrics =>
            {
                metrics.AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation()
                    .AddRuntimeInstrumentation();
            })
            .WithTracing(tracing =>
            {
                tracing.AddAspNetCoreInstrumentation()
                    .AddSource(builder.Environment.ApplicationName);
            });
    }

    public static void AddDefaultHealthChecks(this IHostApplicationBuilder builder)
    {
        builder.Services.AddHealthChecks()
            // "self" is always healthy. The meaningful health signal
            // is the API's own GET /health; this check only satisfies
            // Aspire's expectation that a health-check service is
            // registered.
            .AddCheck("self", () => HealthCheckResult.Healthy(), tags: ["live"]);
    }

    // Maps GET /alive only. Do NOT map /health here — the API defines
    // it in Program.cs. Optional; the API does not call it in Week 1.
    public static WebApplication MapAliveEndpoint(this WebApplication app)
    {
        app.MapHealthChecks("/alive", new HealthCheckOptions
        {
            Predicate = r => r.Tags.Contains("live")
        });
        return app;
    }

    // Maps the Aspire default endpoints GET /health and GET /alive.
    // ONLY the Blazor frontend calls this. The API must NOT call it —
    // the API defines its own GET /health, and mapping the default
    // would register the same route twice.
    public static WebApplication MapDefaultEndpoints(this WebApplication app)
    {
        app.MapHealthChecks("/health");
        app.MapAliveEndpoint();
        return app;
    }
}
