using System.Text;

namespace OneADay.Services;

/// <summary>
/// Tiny uncached liveness endpoint at <see cref="Path"/> for Fly.io's internal HTTP check
/// and external uptime monitors (PRD 11).
/// </summary>
/// <remarks>
/// <para><b>Registered right after <see cref="TrafficCount.UseTrafficCount"/></b>, ahead of
/// HTTPS redirection, the connection cap, static files, and Blazor. Fly's internal check hits
/// port 8080 over plain HTTP without proxy headers or Cloudflare's secret, so placing this
/// above HTTPS redirection avoids a 307 redirect and returns a fixed 2-byte body with
/// <c>Content-Length: 2</c> (no chunked framing).</para>
/// </remarks>
public static class HealthCheck
{
    public const string Path = "/health";

    private static readonly byte[] OkBody = Encoding.ASCII.GetBytes("ok");

    /// <summary>Whether the request is a GET or HEAD for the exact <see cref="Path"/>.</summary>
    public static bool IsHealthRequest(HttpRequest request) =>
        request.Path.Equals(Path, StringComparison.OrdinalIgnoreCase)
        && (HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method));

    /// <summary>
    /// Whether the request looks like Fly's internal liveness probe hitting port 8080 directly
    /// (not arriving through fly-proxy or Cloudflare). Public requests to <c>.fly.dev/health</c>
    /// pass through fly-proxy, which stamps <c>Fly-Client-IP</c> and <c>X-Forwarded-For</c>, so
    /// they do not qualify and stay rejected by <see cref="CloudflareLock"/>.
    /// </summary>
    public static bool IsInternalHealthProbe(HttpRequest request) =>
        IsHealthRequest(request)
        && !request.Headers.ContainsKey(CloudflareLock.HeaderName)
        && !request.Headers.ContainsKey("Fly-Client-IP")
        && !request.Headers.ContainsKey("X-Forwarded-For")
        && !request.Headers.ContainsKey("X-Forwarded-Proto")
        && !request.Headers.ContainsKey("CF-Connecting-IP");

    /// <summary>
    /// Answers <c>GET /health</c> and <c>HEAD /health</c> with an uncached <c>200 OK</c>
    /// (<c>ok</c>, <c>Content-Length: 2</c>) and short-circuits the pipeline so nothing behind it runs.
    /// </summary>
    public static WebApplication UseHealthCheck(this WebApplication app)
    {
        app.Use(async (context, next) =>
        {
            if (!IsHealthRequest(context.Request))
            {
                await next(context);
                return;
            }

            context.Response.StatusCode = StatusCodes.Status200OK;
            context.Response.Headers.CacheControl = "no-store";
            context.Response.ContentType = "text/plain; charset=utf-8";
            context.Response.ContentLength = OkBody.Length;

            if (!HttpMethods.IsHead(context.Request.Method))
            {
                await context.Response.Body.WriteAsync(OkBody, context.RequestAborted);
            }
        });

        return app;
    }
}
