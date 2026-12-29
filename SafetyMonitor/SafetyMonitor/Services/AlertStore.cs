using System.Collections.Concurrent;
using SafetyMonitor.Models;

namespace SafetyMonitor.Services;

public class AlertStore
{
    private readonly List<Alert> _alerts = new();
    private readonly object _lock = new();
    private readonly int _max;
    private long _nextId;
    private readonly string _snapDir;

    public AlertStore(IConfiguration cfg, IWebHostEnvironment env)
    {
        _max = cfg.GetValue("Safety:MaxAlertsInMemory", 1000);
        _snapDir = Path.Combine(env.ContentRootPath, "data", "snapshots");
        Directory.CreateDirectory(_snapDir);
    }

    public string SnapshotPath(long id) => Path.Combine(_snapDir, $"{id}.jpg");

    public Alert Add(AlertIn input, byte[]? snapshot)
    {
        var a = new Alert
        {
            Id = Interlocked.Increment(ref _nextId),
            CameraId = input.CameraId,
            Type = input.Type,
            Severity = NormalizeSeverity(input.Severity),
            Message = input.Message ?? input.Type.Replace('_', ' '),
            Confidence = input.Confidence,
            Zone = input.Zone,
            Timestamp = input.Timestamp ?? DateTimeOffset.UtcNow,
        };
        if (snapshot is { Length: > 0 })
        {
            File.WriteAllBytes(SnapshotPath(a.Id), snapshot);
            a.SnapshotUrl = $"/api/alerts/{a.Id}/snapshot";
        }
        lock (_lock)
        {
            _alerts.Add(a);
            if (_alerts.Count > _max)
            {
                var old = _alerts[0];
                _alerts.RemoveAt(0);
                try { File.Delete(SnapshotPath(old.Id)); } catch { }
            }
        }
        return a;
    }

    public List<Alert> Query(int limit, string? cameraId, bool onlyUnacked, long? afterId)
    {
        lock (_lock)
        {
            IEnumerable<Alert> q = _alerts;
            if (!string.IsNullOrEmpty(cameraId)) q = q.Where(a => a.CameraId == cameraId);
            if (onlyUnacked) q = q.Where(a => !a.Acknowledged);
            if (afterId is not null) q = q.Where(a => a.Id > afterId);
            return q.OrderByDescending(a => a.Id).Take(Math.Clamp(limit, 1, 500)).ToList();
        }
    }

    public Alert? Get(long id) { lock (_lock) return _alerts.FirstOrDefault(a => a.Id == id); }

    public Alert? Acknowledge(long id, string? note)
    {
        lock (_lock)
        {
            var a = _alerts.FirstOrDefault(x => x.Id == id);
            if (a is null) return null;
            a.Acknowledged = true;
            a.AcknowledgedAt = DateTimeOffset.UtcNow;
            a.Note = note;
            return a;
        }
    }

    private static string NormalizeSeverity(string? s) => s?.ToLowerInvariant() switch
    {
        "info" => "info",
        "critical" or "high" => "critical",
        _ => "warning",
    };
}
