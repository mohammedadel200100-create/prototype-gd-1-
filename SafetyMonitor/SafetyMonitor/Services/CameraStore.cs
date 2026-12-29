using System.Collections.Concurrent;
using SafetyMonitor.Models;

namespace SafetyMonitor.Services;

public class CameraStore
{
    private class Cam { public byte[]? Frame; public long Seq; public DateTimeOffset At; }
    private readonly ConcurrentDictionary<string, Cam> _cams = new();
    private readonly TimeSpan _offlineAfter;

    public CameraStore(IConfiguration cfg) =>
        _offlineAfter = TimeSpan.FromSeconds(cfg.GetValue("Safety:CameraOfflineAfterSeconds", 5));

    public void SetFrame(string id, byte[] jpeg)
    {
        var c = _cams.GetOrAdd(id, _ => new Cam());
        c.Frame = jpeg; c.At = DateTimeOffset.UtcNow; Interlocked.Increment(ref c.Seq);
    }

    public (byte[]? frame, long seq) GetFrame(string id) =>
        _cams.TryGetValue(id, out var c) ? (c.Frame, Interlocked.Read(ref c.Seq)) : (null, 0);

    public bool Exists(string id) => _cams.ContainsKey(id);

    public List<CameraInfo> List() => _cams.OrderBy(k => k.Key).Select(k => new CameraInfo
    {
        Id = k.Key,
        LastFrameAt = k.Value.At,
        Online = DateTimeOffset.UtcNow - k.Value.At < _offlineAfter,
        StreamUrl = $"/api/cameras/{k.Key}/stream",
        SnapshotUrl = $"/api/cameras/{k.Key}/snapshot",
    }).ToList();
}
