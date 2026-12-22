using System.Diagnostics;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace Gamma.Erp.Api.Setup;

/// <summary>
/// What a server operator sees of the running API (audit item 29, 2026-12-22). Off unless the host turns it on, and none of it carries business data:
/// <list type="bullet">
/// <item>LOG_FORMAT=json: one JSON object per log line, with its scopes (the request's trace id), for a log collector.</item>
/// <item>OTEL_EXPORTER_OTLP_ENDPOINT (the OpenTelemetry standard setting): traces and metrics of the requests, of every call out (easyPos, the tax
/// systems, the banks, the card gateway: they all go through HttpClient) and of the database commands, sent over OTLP to a collector, Prometheus,
/// Grafana or Jaeger. OTEL_SERVICE_NAME names the server (gamma-erp by default).</item>
/// <item>Every answer carries X-Request-Id: the trace id its log lines carry, so a user's report can be found in the logs.</item>
/// <item>/health/live answers while the process runs; /health/ready (and /health, as before) only when the database answers and matches the code.</item>
/// </list>
/// </summary>
public static class Observability
{
    private const string Ready = "ready";

    public static void AddGammaObservability(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        if (string.Equals(builder.Configuration["LOG_FORMAT"], "json", StringComparison.OrdinalIgnoreCase))
        {
            builder.Logging.ClearProviders();
            builder.Logging.AddJsonConsole(o =>
            {
                o.IncludeScopes = true;
                o.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";
                o.UseUtcTimestamp = true;
            });
        }

        builder.Services.AddHealthChecks().AddCheck<SchemaHealthCheck>("schema", tags: [Ready]);

        if (string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
        {
            return;
        }

        builder.Services.AddOpenTelemetry()
            .ConfigureResource(r => r.AddService(builder.Configuration["OTEL_SERVICE_NAME"] ?? "gamma-erp"))
            .WithTracing(t => t
                .AddAspNetCoreInstrumentation(o => o.Filter = http => !http.Request.Path.StartsWithSegments("/health", StringComparison.Ordinal))
                .AddHttpClientInstrumentation()
                .AddSource("Npgsql")
                .AddOtlpExporter())
            .WithMetrics(m => m
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddRuntimeInstrumentation()
                .AddMeter("Npgsql")
                .AddOtlpExporter());
    }

    /// <summary>X-Request-Id on every answer; the probes.</summary>
    public static void UseGammaObservability(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.Use((context, next) =>
        {
            var id = Activity.Current?.TraceId.ToString() ?? context.TraceIdentifier;
            context.Response.OnStarting(() =>
            {
                context.Response.Headers["X-Request-Id"] = id;
                return Task.CompletedTask;
            });
            return next(context);
        });
    }

    public static void MapGammaHealth(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        // The status word first (Healthy, Unhealthy), then why: the container's probe reads the word.
        static Task Write(HttpContext context, HealthReport report)
        {
            context.Response.ContentType = "text/plain; charset=utf-8";
            var why = string.Join(Environment.NewLine, report.Entries.Select(e => $"{e.Key}: {e.Value.Description}"));
            return context.Response.WriteAsync($"{report.Status}{Environment.NewLine}{why}");
        }

        app.MapHealthChecks("/health", new HealthCheckOptions { ResponseWriter = Write });
        app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains(Ready), ResponseWriter = Write });
        app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false, ResponseWriter = Write });
    }
}
