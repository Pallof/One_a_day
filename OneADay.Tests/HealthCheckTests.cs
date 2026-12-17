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
/// header or HTTPS, while keeping every other path locked behind CloudflareLock.
/// </summary>
public class HealthCheckTests
{
    private const string Secret = "a-test-secret-that-is-long-enough-0123456789";

    private static async Task<(WebApplication App, Uri Address)> Start()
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

        var app = builder.Build();
        app.UseCloudflareLock();
        app.UseHealthCheck();
        app.UseHttpsRedirection();
        app.Run(context => context.Response.WriteAsync("app body"));
        await app.StartAsync();

        var address = app.Services.GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()!.Addresses.Single();
        return (app, new Uri(address));
    }

    [Fact]
    public async Task Get_and_head_health_return_uncached_200_ok_without_Cloudflare_header()
    {
        var (app, address) = await Start();
        await using var _ = app;
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = address };

        using var get = await http.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        Assert.Equal("ok", await get.Content.ReadAsStringAsync());
        Assert.Equal("no-store", get.Headers.CacheControl?.ToString());

        using var headReq = new HttpRequestMessage(HttpMethod.Head, "/health");
        using var head = await http.SendAsync(headReq);
        Assert.Equal(HttpStatusCode.OK, head.StatusCode);
        Assert.Empty(await head.Content.ReadAsStringAsync());
        Assert.Equal("no-store", head.Headers.CacheControl?.ToString());

        await app.StopAsync();
    }

    [Theory]
    [InlineData("POST", "/health")]
    [InlineData("GET", "/health/extra")]
    [InlineData("GET", "/healthz")]
    [InlineData("GET", "/")]
    public async Task Non_health_requests_without_Cloudflare_header_still_get_empty_403(string method, string path)
    {
        var (app, address) = await Start();
        await using var _ = app;
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = address };

        using var req = new HttpRequestMessage(new HttpMethod(method), path);
        using var res = await http.SendAsync(req);

        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
        Assert.Empty(await res.Content.ReadAsStringAsync());

        await app.StopAsync();
    }

    [Fact]
    public void Health_check_sits_after_traffic_count_and_before_HTTPS_redirection_in_Program_cs()
    {
        var program = File.ReadAllText(Path.Combine(FindRepoRoot(), "OneADay", "Program.cs"));
        var pipeline = Regex.Matches(program, @"^\s*app\.(?:Use|Map)\w*\(", RegexOptions.Multiline)
            .Select(m => m.Value.Trim())
            .ToList();

        var traffic = pipeline.IndexOf("app.UseTrafficCount(");
        var health = pipeline.IndexOf("app.UseHealthCheck(");
        var https = pipeline.IndexOf("app.UseHttpsRedirection(");

        Assert.True(health > traffic && traffic >= 0, "UseHealthCheck must come right after UseTrafficCount.");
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
