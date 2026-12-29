# Safety Monitor – ASP.NET Core prototype

Receives **alerts** and **live camera frames** from your Python/OpenCV AI model, shows them on a web
dashboard, and exposes a REST + SignalR API for a Flutter app later. No auth, no accounts, no database
(everything is in memory; snapshots go to `./data/snapshots`).

## Run
    dotnet run            # needs .NET 8 SDK
Dashboard: http://localhost:5000  (listens on all interfaces, so a phone on the same Wi-Fi can use http://<PC-IP>:5000).
Change the port in `appsettings.json` (`Urls`).

## API
| Method | URL | Purpose |
|---|---|---|
| POST | `/api/cameras/{id}/frame` | Python pushes one JPEG (raw body, `Content-Type: image/jpeg`) |
| GET  | `/api/cameras` | Cameras + online/offline |
| GET  | `/api/cameras/{id}/stream` | MJPEG live stream (use in `<img>` / Flutter) |
| GET  | `/api/cameras/{id}/snapshot` | Latest frame as JPEG |
| POST | `/api/alerts` | Python sends an alert (JSON, below) |
| GET  | `/api/alerts?limit=50&cameraId=&unacknowledged=true&afterId=` | List alerts (newest first) |
| GET  | `/api/alerts/{id}` / `/api/alerts/{id}/snapshot` | One alert / its image |
| POST | `/api/alerts/{id}/acknowledge` | Body `{"note":"..."}` optional |
| WS   | `/hubs/alerts` (SignalR) | Events: `alert`, `alertAcknowledged` |

Alert JSON: `cameraId`, `type` (required); `severity` (info/warning/critical), `message`, `confidence`,
`zone`, `timestamp`, `snapshotBase64` (optional).

## Python side
```python
import cv2, base64, requests, time
SERVER = "http://localhost:5000"; CAM = "cam1"
cap = cv2.VideoCapture(0)          # or your RTSP URL
last_alert = 0
while True:
    ok, frame = cap.read()
    if not ok: break
    # ... run your model, draw boxes on `frame` ...
    jpg = cv2.imencode(".jpg", frame, [cv2.IMWRITE_JPEG_QUALITY, 70])[1].tobytes()
    requests.post(f"{SERVER}/api/cameras/{CAM}/frame", data=jpg,
                  headers={"Content-Type": "image/jpeg"}, timeout=2)
    violation = False  # <- your model's result
    if violation and time.time() - last_alert > 10:      # throttle so you don't flood
        last_alert = time.time()
        requests.post(f"{SERVER}/api/alerts", timeout=2, json={
            "cameraId": CAM, "type": "no_helmet", "severity": "critical",
            "message": "Worker without helmet", "confidence": 0.91, "zone": "Scaffolding A",
            "snapshotBase64": base64.b64encode(jpg).decode()})
```
Tip: push frames at ~10 FPS (`time.sleep`) to keep CPU/network light.

## Flutter later
- Alerts in real time: `signalr_netcore` package → connect to `http://<PC-IP>:5000/hubs/alerts`, listen to `alert`.
  Or poll `GET /api/alerts?afterId=<lastId>`.
- Live view: MJPEG URL `http://<PC-IP>:5000/api/cameras/cam1/stream` (e.g. `flutter_mjpeg`).
- Android emulator reaches your PC at `10.0.2.2`; real phones need the PC's LAN IP. Plain HTTP on Android
  needs `android:usesCleartextTraffic="true"`.
- CORS is open (prototype only).
