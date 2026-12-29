using Microsoft.AspNetCore.SignalR;
namespace SafetyMonitor.Hubs;

/// <summary>
/// Clients (dashboard now, Flutter later) connect to /hubs/alerts and listen for:
///   "alert"             -> Alert object (new alert)
///   "alertAcknowledged" -> Alert object (updated)
/// </summary>
public class AlertHub : Hub { }
