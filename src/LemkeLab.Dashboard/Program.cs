using LemkeLab.Dashboard;
using Microsoft.AspNetCore.Server.Kestrel.Core;

var builder = WebApplication.CreateBuilder(args);
var ports = new PortSettings(builder.Configuration.GetValue("Ports:Ui", 8080),
    builder.Configuration.GetValue("Ports:Ingest", 8081));
if (!ports.IsValid) throw new InvalidOperationException("UI and ingest ports must differ and be valid.");

builder.WebHost.ConfigureKestrel(options =>
{
    options.AddServerHeader = false;
    options.Limits.MaxRequestBodySize = 128 * 1024;
    options.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(10);
    options.Limits.MaxRequestHeadersTotalSize = 32 * 1024;
    if (builder.Environment.IsDevelopment())
    {
        options.ListenLocalhost(ports.Ui, o => o.Protocols = HttpProtocols.Http1);
        options.ListenLocalhost(ports.Ingest, o => o.Protocols = HttpProtocols.Http1);
    }
    else
    {
        options.ListenAnyIP(ports.Ui, o => o.Protocols = HttpProtocols.Http1);
        options.ListenAnyIP(ports.Ingest, o => o.Protocols = HttpProtocols.Http1);
    }
});
builder.Services.AddSingleton(ports);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<SnapshotValidator>();
builder.Services.AddSingleton<SnapshotStore>();
builder.Services.AddSingleton(sp => IngestAuthenticator.FromConfig(
    sp.GetRequiredService<IConfiguration>(), builder.Environment.IsDevelopment() ||
    builder.Environment.IsEnvironment("Testing")));

var app = builder.Build();
// Eager resolution: missing secret fails startup, not the first request.
_ = app.Services.GetRequiredService<IngestAuthenticator>();

app.Use(async (context, next) =>
{
    context.Response.Headers["Cache-Control"] = "no-store";
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["X-Frame-Options"] = "DENY";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    context.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
    context.Response.Headers["Content-Security-Policy"] =
        "default-src 'none'; script-src 'self'; style-src 'self'; img-src 'self' data:; connect-src 'self'; base-uri 'none'; frame-ancestors 'none'; form-action 'none'";
    if (!PortPolicy.Allows(context.Connection.LocalPort, context.Request.Path, context.Request.Method, ports))
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return;
    }
    // Authentication precedes JSON deserialization.
    if (context.Connection.LocalPort == ports.Ingest &&
        !context.RequestServices.GetRequiredService<IngestAuthenticator>()
            .Authenticate(context.Request.Headers.Authorization.ToString()))
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return;
    }
    await next();
});

app.UseDefaultFiles();
app.UseStaticFiles();
app.MapGet("/healthz", () => Results.Ok(new { status = "ok" }));
app.MapGet("/api/dashboard", (SnapshotStore store) => Results.Ok(store.Read()));
app.MapPost("/internal/snapshot", (Snapshot snapshot, SnapshotValidator validator, SnapshotStore store) =>
{
    var errors = validator.Validate(snapshot);
    if (errors.Count != 0) return Results.BadRequest(new { errors });
    return store.TryPublish(snapshot) ? Results.NoContent() : Results.Conflict();
});

app.Run();
public partial class Program { }
