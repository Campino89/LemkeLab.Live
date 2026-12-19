using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using NUnit.Framework;

namespace LemkeLab.Dashboard.Tests;

[TestFixture]
public class ApiTests
{
    private const string Token = "01234567890123456789012345678901";
    private WebApplicationFactory<Program> _factory = null!;

    [SetUp]
    public void Start() => _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Dashboard:DevToken"] = Token, ["Dashboard:TokenFile"] = "",
            ["Ports:Ui"] = "8080", ["Ports:Ingest"] = "8081"
        }));
    });

    [TearDown]
    public void Stop() => _factory.Dispose();

    private async Task<HttpResponseMessage> Send(
        int port,
        string path,
        string method = "GET",
        string? token = null,
        string? json = null)
    {
        using var handler = _factory.Server.CreateHandler(
            context => context.Connection.LocalPort = port);

        using var client = new HttpClient(handler)
        {
            BaseAddress = new Uri("http://localhost")
        };

        using var request = new HttpRequestMessage(
            new HttpMethod(method), path);

        if (token is not null)
        {
            request.Headers.Authorization =
                new System.Net.Http.Headers.AuthenticationHeaderValue(
                    "Bearer", token);
        }

        if (json is not null)
        {
            request.Content = new StringContent(
                json, Encoding.UTF8, "application/json");
        }

        return await client.SendAsync(request);
    }

    [Test]
    public async Task UiCannotIngestEvenWithToken()
    {
        var r = await Send(8080, "/internal/snapshot", "POST", Token, "{}");
        Assert.That((int)r.StatusCode, Is.EqualTo(404));
    }

    [Test]
    public async Task IngestRejectsMissingTokenBeforeParsing()
    {
        var r = await Send(8081, "/internal/snapshot", "POST", json: "not json");
        Assert.That((int)r.StatusCode, Is.EqualTo(401));
    }

    [Test]
    public async Task UiReturnsUnknownBeforeFirstSnapshot()
    {
        var r = await Send(8080, "/api/dashboard");
        Assert.That((int)r.StatusCode, Is.EqualTo(200));
        Assert.That(r.Headers.CacheControl?.ToString(), Is.EqualTo("no-store"));
        Assert.That(r.Headers.GetValues("Content-Security-Policy").Single(), Does.Contain("frame-ancestors 'none'"));
    }

    [Test]
    public async Task AuthorizedValidSnapshotThenReplay()
    {
        var json = JsonSerializer.Serialize(Samples.Good(DateTimeOffset.UtcNow),
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var accepted = await Send(8081, "/internal/snapshot", "POST", Token, json);
        Assert.That((int)accepted.StatusCode, Is.EqualTo(204), $"Response: {await accepted.Content.ReadAsStringAsync()}");
        var replay = await Send(8081, "/internal/snapshot", "POST", Token, json);
        Assert.That((int)replay.StatusCode, Is.EqualTo(409));
        var r = await Send(8080, "/api/dashboard");
        Assert.That((int)r.StatusCode, Is.EqualTo(200));
    }

    [Test]
    public async Task AuthenticatedInvalidSnapshotRejected()
    {
        var r = await Send(8081, "/internal/snapshot", "POST", Token, "{}");
        Assert.That((int)r.StatusCode, Is.EqualTo(400));
    }

    [Test]
    public async Task IngestPortDoesNotServeMetrics()
    {
        var r = await Send(8081, "/api/dashboard", token: Token);
        Assert.That((int)r.StatusCode, Is.EqualTo(404));
    }
}

