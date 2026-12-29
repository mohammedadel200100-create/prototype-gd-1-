namespace SafetyMonitor.Models;

/// <summary>What the Python AI model POSTs to /api/alerts.</summary>
public class AlertIn
{
    public string CameraId { get; set; } = "cam1";
    /// <summary>e.g. no_helmet, no_vest, restricted_zone, machinery_proximity</summary>
    public string Type { get; set; } = "unknown";
    /// <summary>info | warning | critical (default: warning)</summary>
    public string? Severity { get; set; }
    public string? Message { get; set; }
    public double? Confidence { get; set; }
    /// <summary>Optional zone name, e.g. "Scaffolding A".</summary>
    public string? Zone { get; set; }
    /// <summary>Optional. Defaults to server time (UTC).</summary>
    public DateTimeOffset? Timestamp { get; set; }
    /// <summary>Optional JPEG snapshot, base64 (with or without data: prefix).</summary>
    public string? SnapshotBase64 { get; set; }
}

public class Alert
{
    public long Id { get; set; }
    public string CameraId { get; set; } = "";
    public string Type { get; set; } = "";
    public string Severity { get; set; } = "warning";
    public string Message { get; set; } = "";
    public double? Confidence { get; set; }
    public string? Zone { get; set; }
    public DateTimeOffset Timestamp { get; set; }
    /// <summary>Relative URL of the snapshot, or null if none was sent.</summary>
    public string? SnapshotUrl { get; set; }
    public bool Acknowledged { get; set; }
    public DateTimeOffset? AcknowledgedAt { get; set; }
    public string? Note { get; set; }
}

public class AckIn
{
    public string? Note { get; set; }
}

public class CameraInfo
{
    public string Id { get; set; } = "";
    public bool Online { get; set; }
    public DateTimeOffset? LastFrameAt { get; set; }
    public string StreamUrl { get; set; } = "";
    public string SnapshotUrl { get; set; } = "";
}
