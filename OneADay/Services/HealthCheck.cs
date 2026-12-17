namespace OneADay.Services;

/// <summary>
/// Tiny uncached liveness endpoint at <see cref="Path"/> for Fly.io's HTTP health check
/// and external uptime monitors (PRD 11).
/// </summary>
/// <remarks>
/// <para><b>Registered right after <see cref="TrafficCount.UseTrafficCount"/></b>, ahead of
/// HTTPS redirection, the connection cap, static files, and Blazor. Fly's internal check hits
/// port 8080 over plain HTTP without Cloudflare's header, so placing this above HTTPS
/// redirection avoids a 307 loop and keeps the response at ~100 bytes on the wire (the same
/// size as <see cref="CloudflareLock"/>'s empty 403).</para>
/// </remarks>
public static class HealthCheck
{
    public const string Path = "/health";

    /// <summary>Whether the request is a GET or HEAD for the exact <see cref="Path"/>.</summary>
    public static bool IsHealthRequest(HttpRequest request) =>
        request.Path.Equals(Path, StringComparison.OrdinalIgnoreCase)
        && (HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method));

    /// <summary>
    /// Answers <c>GET /health</c> and <c>HEAD /health</c> with an uncached <c>200 OK</c>
    /// (<c>ok</c>) and short-circuits the pipeline so nothing behind it runs.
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

            if (!HttpMethods.IsHead(context.Request.Method))
            {
                await context.Response.WriteAsync("ok");
            }
        });

        return app;
    }
}
