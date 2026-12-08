using System.Diagnostics;
using NexusExtract.Domain.Observability;

namespace NexusExtract.Api.Middleware;

public sealed class CorrelationIdMiddleware
{
    private const string CorrelationHeader = "X-Correlation-ID";
    private readonly RequestDelegate _next;

    public CorrelationIdMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = context.Request.Headers[CorrelationHeader].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(correlationId))
        {
            correlationId = Guid.NewGuid().ToString("N");
        }

        context.Items[CorrelationHeader] = correlationId;
        context.Response.Headers[CorrelationHeader] = correlationId;

        Activity? activity = null;
        if (context.Request.Path.StartsWithSegments("/api"))
        {
            ActivityContext parentContext = default;
            if (context.Request.Headers.TryGetValue("traceparent", out var tp) &&
                ActivityContext.TryParse(tp.ToString(), context.Request.Headers["tracestate"].ToString(), isRemote: true, out var parsed))
            {
                parentContext = parsed;
            }

            activity = NexusObservability.ActivitySource.StartActivity(
                $"HTTP {context.Request.Method} {context.Request.Path}",
                ActivityKind.Server,
                parentContext);
            activity?.SetTag("http.method", context.Request.Method);
            activity?.SetTag("http.route", context.Request.Path.Value);
            activity?.SetTag("correlation.id", correlationId);
        }

        try
        {
            await _next(context);
            activity?.SetTag("http.status_code", context.Response.StatusCode);
        }
        finally
        {
            activity?.Dispose();
        }
    }
}
