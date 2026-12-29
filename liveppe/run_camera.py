"""
Run your YOLO model on a live camera and send frames + alerts to the SafetyMonitor ASP.NET app.

Install:   pip install opencv-python requests ultralytics
Test pipe: python run_camera.py --demo                      (no model; sends camera + a fake alert every 15 s)
Real run:  python run_camera.py --weights best.pt           (your trained YOLOv8 model, webcam 0)
RTSP cam:  python run_camera.py --weights best.pt --source rtsp://user:pass@192.168.1.10/stream1
"""
import argparse, base64, threading, time
import cv2, requests

p = argparse.ArgumentParser()
p.add_argument("--server", default="http://localhost:5000")
p.add_argument("--camera-id", default="cam1")
p.add_argument("--source", default="0", help="0 = webcam, or an RTSP/HTTP URL, or a video file")
p.add_argument("--weights", help="path to your YOLOv8 .pt file")
p.add_argument("--conf", type=float, default=0.5)
p.add_argument("--violations", default="NO-Hardhat,NO-Safety Vest,NO-Mask,no_helmet,no_vest",
               help="comma-separated class names in YOUR model that mean a violation")
p.add_argument("--cooldown", type=float, default=10, help="seconds between alerts of the same type")
p.add_argument("--fps", type=float, default=10, help="max frames/sec pushed to the server")
p.add_argument("--demo", action="store_true", help="no model: fake alert every 15 s to test the app")
a = p.parse_args()

model = None
if not a.demo:
    if not a.weights:
        p.error("give --weights your_model.pt (or use --demo)")
    from ultralytics import YOLO
    model = YOLO(a.weights)
violation_names = {v.strip().lower() for v in a.violations.split(",")}

src = int(a.source) if a.source.isdigit() else a.source
cap = cv2.VideoCapture(src)
if not cap.isOpened():
    raise SystemExit(f"Cannot open camera/source: {a.source}")

http = requests.Session()
latest = {"jpg": None}

def sender():                       # frames are sent from a thread so the AI loop never waits on the network
    while True:
        jpg = latest["jpg"]
        if jpg is not None:
            latest["jpg"] = None
            try:
                http.post(f"{a.server}/api/cameras/{a.camera_id}/frame", data=jpg,
                          headers={"Content-Type": "image/jpeg"}, timeout=2)
            except requests.RequestException as e:
                print("frame send failed:", e); time.sleep(1)
        time.sleep(1 / a.fps)
threading.Thread(target=sender, daemon=True).start()

def send_alert(kind, jpg, conf=None, severity="critical"):
    try:
        r = http.post(f"{a.server}/api/alerts", timeout=3, json={
            "cameraId": a.camera_id, "type": kind, "severity": severity,
            "message": kind.replace("_", " ").replace("-", " ").title(),
            "confidence": conf, "snapshotBase64": base64.b64encode(jpg).decode()})
        print("alert sent:", kind, r.status_code)
    except requests.RequestException as e:
        print("alert send failed:", e)

last_sent, last_demo = {}, time.time()
print("Running. Press q in the preview window to quit.")
while True:
    ok, frame = cap.read()
    if not ok:
        print("camera read failed"); time.sleep(0.5); continue

    found = []                                          # (type, confidence)
    if model:
        res = model(frame, conf=a.conf, verbose=False)[0]
        frame = res.plot()                              # draws boxes
        for b in res.boxes:
            name = res.names[int(b.cls)]
            if name.lower() in violation_names:
                found.append((name.lower().replace(" ", "_").replace("-", "_"), float(b.conf)))
    elif time.time() - last_demo > 15:
        last_demo = time.time(); found.append(("demo_no_helmet", 0.9))

    jpg = cv2.imencode(".jpg", frame, [cv2.IMWRITE_JPEG_QUALITY, 70])[1].tobytes()
    latest["jpg"] = jpg

    for kind, conf in found:                            # throttle per type
        if time.time() - last_sent.get(kind, 0) > a.cooldown:
            last_sent[kind] = time.time()
            send_alert(kind, jpg, conf)

    cv2.imshow("AI preview (q to quit)", frame)
    if cv2.waitKey(1) & 0xFF == ord("q"):
        break
cap.release(); cv2.destroyAllWindows()
