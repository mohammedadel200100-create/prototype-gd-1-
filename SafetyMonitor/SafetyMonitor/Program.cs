using Microsoft.AspNetCore.SignalR;
using SafetyMonitor.Hubs;
using SafetyMonitor.Models;
using SafetyMonitor.Services;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSignalR();
builder.Services.AddSingleton<AlertStore>();
builder.Services.AddSingleton<CameraStore>();
// Prototype: allow any origin so a Flutter app (web/emulator/phone) can call the API.
builder.Services.AddCors(o => o.AddDefaultPolicy(p =>
    p.SetIsOriginAllowed(_ => true).AllowAnyHeader().AllowAnyMethod().AllowCredentials()));
builder.Services.ConfigureHttpJsonOptions(o =>
    o.SerializerOptions.PropertyNameCaseInsensitive = true);

var app = builder.Build();
app.UseCors();
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapHub<AlertHub>("/hubs/alerts");
app.MapGet("/api/health", () => new { status = "ok", time = DateTimeOffset.UtcNow });

// ───────────── Alerts (Python -> server, Flutter/dashboard <- server) ─────────────

// Python posts a detection here.
app.MapPost("/api/alerts", async (AlertIn input, AlertStore alerts, IHubContext<AlertHub> hub) =>
{
    if (string.IsNullOrWhiteSpace(input.CameraId) || string.IsNullOrWhiteSpace(input.Type))
        return Results.BadRequest(new { error = "cameraId and type are required" });

    byte[]? snap = null;
    if (!string.IsNullOrEmpty(input.SnapshotBase64))
    {
        var b64 = input.SnapshotBase64;
        var comma = b64.IndexOf(',');
        if (b64.StartsWith("data:") && comma > 0) b64 = b64[(comma + 1)..];
        try { snap = Convert.FromBase64String(b64); }
        catch (FormatException) { return Results.BadRequest(new { error = "snapshotBase64 is not valid base64" }); }
    }

    var alert = alerts.Add(input, snap);
    await hub.Clients.All.SendAsync("alert", alert);
    return Results.Created($"/api/alerts/{alert.Id}", alert);
});

app.MapGet("/api/alerts", (AlertStore alerts, int? limit, string? cameraId, bool? unacknowledged, long? afterId) =>
    alerts.Query(limit ?? 50, cameraId, unacknowledged ?? false, afterId));

app.MapGet("/api/alerts/{id:long}", (long id, AlertStore alerts) =>
    alerts.Get(id) is { } a ? Results.Ok(a) : Results.NotFound());

app.MapGet("/api/alerts/{id:long}/snapshot", (long id, AlertStore alerts) =>
{
    var path = alerts.SnapshotPath(id);
    return File.Exists(path) ? Results.File(path, "image/jpeg") : Results.NotFound();
});

app.MapPost("/api/alerts/{id:long}/acknowledge", async (long id, AckIn? body, AlertStore alerts, IHubContext<AlertHub> hub) =>
{
    var a = alerts.Acknowledge(id, body?.Note);
    if (a is null) return Results.NotFound();
    await hub.Clients.All.SendAsync("alertAcknowledged", a);
    return Results.Ok(a);
});

// ───────────── Cameras (Python pushes annotated JPEG frames) ─────────────

app.MapGet("/api/cameras", (CameraStore cams) => cams.List());

// Body = raw JPEG bytes, Content-Type: image/jpeg
app.MapPost("/api/cameras/{id}/frame", async (string id, HttpRequest req, CameraStore cams) =>
{
    using var ms = new MemoryStream();
    await req.Body.CopyToAsync(ms);
    if (ms.Length < 4) return Results.BadRequest(new { error = "empty body; send raw JPEG bytes" });
    cams.SetFrame(id, ms.ToArray());
    return Results.NoContent();
});

app.MapGet("/api/cameras/{id}/snapshot", (string id, CameraStore cams) =>
    cams.GetFrame(id).frame is { } f ? Results.File(f, "image/jpeg") : Results.NotFound());

// MJPEG re-stream: works in <img src>, browsers, and Flutter (flutter_mjpeg etc.).
app.MapGet("/api/cameras/{id}/stream", async (string id, HttpContext ctx, CameraStore cams) =>
{
    if (!cams.Exists(id)) { ctx.Response.StatusCode = 404; return; }
    const string boundary = "frame";
    ctx.Response.ContentType = $"multipart/x-mixed-replace; boundary={boundary}";
    ctx.Response.Headers.CacheControl = "no-cache";
    long last = -1;
    var ct = ctx.RequestAborted;
    try
    {
        while (!ct.IsCancellationRequested)
        {
            var (frame, seq) = cams.GetFrame(id);
            if (frame is not null && seq != last)
            {
                last = seq;
                await ctx.Response.WriteAsync($"--{boundary}\r\nContent-Type: image/jpeg\r\nContent-Length: {frame.Length}\r\n\r\n", ct);
                await ctx.Response.Body.WriteAsync(frame, ct);
                await ctx.Response.WriteAsync("\r\n", ct);
                await ctx.Response.Body.FlushAsync(ct);
            }
            await Task.Delay(30, ct);
        }
    }
    catch (OperationCanceledException) { }
});

app.Run();
