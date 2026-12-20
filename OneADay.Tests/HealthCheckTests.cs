using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OneADay.Services;

namespace OneADay.Tests;

/// <summary>
/// The /health liveness endpoint: reachable by Fly.io's internal HTTP check without Cloudflare's
/// header, proxy headers, or HTTPS, while keeping direct .fly.dev/health floods locked behind
/// CloudflareLock and keeping internal checks out of TrafficMonitor.
/// </summary>
public class HealthCheckTests
{
    private const string Secret = "a-test-secret-that-is-long-enough-0123456789";

    private static async Task<(WebApplication App, Uri Address, TrafficMonitor Traffic)> Start()
    {
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = "Production" });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Services.Configure<CloudflareLockOptions>(o =>
        {
            o.Enabled = true;
            o.Secret = Secret;
        });
        builder.Services.Configure<TrafficAlertOptions>(o => o.DailyThreshold = 1);
        builder.Services.AddSingleton<TrafficMonitor>();
        // Explicit HTTPS port so UseHttpsRedirection is active (without it, ASP.NET Core no-ops).
        builder.Services.AddHttpsRedirection(o => o.HttpsPort = 443);

        var app = builder.Build();
        app.UseCloudflareLock();
        app.UseTrafficCount();
        app.UseHealthCheck();
        app.UseHttpsRedirection();
        app.Run(context => context.Response.WriteAsync("app body"));
        await app.StartAsync();

        var address = app.Services.GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()!.Addresses.Single();
        return (app, new Uri(address), app.Services.GetRequiredService<TrafficMonitor>());
    }

    [Fact]
    public async Task Internal_get_and_head_health_return_uncached_200_with_content_length_2_and_skip_traffic_count()
    {
        var (app, address, traffic) = await Start();
        await using var _ = app;
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = address };

        using var get = await http.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        Assert.Equal("ok", await get.Content.ReadAsStringAsync());
        Assert.Equal(2, get.Content.Headers.ContentLength);
        Assert.Equal("no-store", get.Headers.CacheControl?.ToString());

        using var headReq = new HttpRequestMessage(HttpMethod.Head, "/health");
        using var head = await http.SendAsync(headReq);
        Assert.Equal(HttpStatusCode.OK, head.StatusCode);
        Assert.Empty(await head.Content.ReadAsStringAsync());
        Assert.Equal(2, head.Content.Headers.ContentLength);
        Assert.Equal("no-store", head.Headers.CacheControl?.ToString());

        // Control: HTTPS redirection really is active on normal routes with Cloudflare's header,
        // proving /health only escaped a 307 because UseHealthCheck sits ahead of it.
        using var homeReq = new HttpRequestMessage(HttpMethod.Get, "/");
        homeReq.Headers.TryAddWithoutValidation(CloudflareLock.HeaderName, Secret);
        using var home = await http.SendAsync(homeReq);
        Assert.Equal(HttpStatusCode.TemporaryRedirect, home.StatusCode);

        // Only the control request to / was counted; neither internal health probe polluted Served.
        var report = traffic.Check(new DateTime(2026, 10, 5, 12, 0, 0));
        Assert.NotNull(report);
        Assert.Equal(1, report.Served);
        Assert.Equal(0, report.TurnedAway);

        await app.StopAsync();
    }

    [Theory]
    [InlineData("Fly-Client-IP", "203.0.113.9")]
    [InlineData("X-Forwarded-For", "203.0.113.9")]
    [InlineData("X-Forwarded-Proto", "https")]
    [InlineData("CF-Connecting-IP", "203.0.113.9")]
    [InlineData(CloudflareLock.HeaderName, "wrong-secret")]
    public async Task Direct_public_health_requests_with_proxy_or_wrong_secret_headers_stay_blocked_and_count_as_turned_away(
        string headerName, string headerValue)
    {
        // A direct flood to stumpty.fly.dev/health arrives via fly-proxy (which stamps Fly-Client-IP
        // and X-Forwarded-For) without Cloudflare's secret. It must get 403 and count as TurnedAway.
        var (app, address, traffic) = await Start();
        await using var _ = app;
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = address };

        using var viaFlyProxy = new HttpRequestMessage(HttpMethod.Get, "/health");
        viaFlyProxy.Headers.TryAddWithoutValidation(headerName, headerValue);
        using var blocked = await http.SendAsync(viaFlyProxy);
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        Assert.Empty(await blocked.Content.ReadAsStringAsync());

        // The same request WITH Cloudflare's secret (an external uptime monitor via stumpty.com/health)
        // succeeds and counts as Served.
        using var viaCloudflare = new HttpRequestMessage(HttpMethod.Get, "/health");
        viaCloudflare.Headers.TryAddWithoutValidation("Fly-Client-IP", "203.0.113.9");
        viaCloudflare.Headers.TryAddWithoutValidation(CloudflareLock.HeaderName, Secret);
        using var allowed = await http.SendAsync(viaCloudflare);
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        Assert.Equal("ok", await allowed.Content.ReadAsStringAsync());
        Assert.Equal(2, allowed.Content.Headers.ContentLength);

        var report = traffic.Check(new DateTime(2026, 10, 5, 12, 0, 0));
        Assert.NotNull(report);
        Assert.Equal(1, report.Served);
        Assert.Equal(1, report.TurnedAway);

        await app.StopAsync();
    }

    [Theory]
    [InlineData("POST", "/health")]
    [InlineData("GET", "/health/extra")]
    [InlineData("GET", "/healthz")]
    [InlineData("GET", "/")]
    public async Task Non_health_requests_without_Cloudflare_header_still_get_empty_403(string method, string path)
    {
        var (app, address, _) = await Start();
        await using var _ = app;
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = address };

        using var req = new HttpRequestMessage(new HttpMethod(method), path);
        using var res = await http.SendAsync(req);

        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
        Assert.Empty(await res.Content.ReadAsStringAsync());

        await app.StopAsync();
    }

    [Fact]
    public void Health_check_sits_directly_after_traffic_count_and_before_proxy_and_HTTPS_redirection_in_Program_cs()
    {
        var program = File.ReadAllText(Path.Combine(FindRepoRoot(), "OneADay", "Program.cs"));
        var pipeline = Regex.Matches(program, @"^\s*app\.(?:Use|Map)\w*\(", RegexOptions.Multiline)
            .Select(m => m.Value.Trim())
            .ToList();

        var traffic = pipeline.IndexOf("app.UseTrafficCount(");
        var health = pipeline.IndexOf("app.UseHealthCheck(");
        var proxy = pipeline.IndexOf("app.UseProxyHeaders(");
        var https = pipeline.IndexOf("app.UseHttpsRedirection(");

        Assert.True(traffic >= 0);
        Assert.Equal(traffic + 1, health);
        Assert.True(health < proxy, "UseHealthCheck must come before UseProxyHeaders.");
        Assert.True(health < https, "UseHealthCheck must come before UseHttpsRedirection so plain HTTP checks succeed.");
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, ".gitignore")))
        {
            dir = dir.Parent;
        }
        return dir?.FullName ?? throw new InvalidOperationException("Couldn't find the repo root.");
    }
}
