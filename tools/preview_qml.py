"""Development-only QML smoke test using simulated data; no Windows backend."""
import argparse
import json
import os
from pathlib import Path
import subprocess
import sys

os.environ.setdefault("QT_QPA_PLATFORM", "offscreen")
os.environ.setdefault("QT_QUICK_BACKEND", "software")
os.environ.setdefault("QT_QUICK_CONTROLS_STYLE", "Basic")
if os.name == "nt":
    os.environ.setdefault("QT_QPA_FONTDIR", str(Path(os.environ["WINDIR"]) / "Fonts"))
from PySide6.QtCore import QObject, Property, Signal, Slot, QUrl, QTimer, qInstallMessageHandler
from PySide6.QtGui import QGuiApplication
from PySide6.QtQml import QQmlApplicationEngine
from PySide6.QtQuick import QQuickWindow

parser = argparse.ArgumentParser()
parser.add_argument("--cli", required=True)
parser.add_argument("--output", type=Path, default=Path("build/ui"))
parser.add_argument("--width", type=int, default=1280)
parser.add_argument("--height", type=int, default=800)
parser.add_argument("--live", action="store_true")
parser.add_argument("--display-json", type=Path)
args = parser.parse_args()
payload = json.loads(subprocess.check_output([args.cli, "--probe" if args.live else "--demo"], encoding="utf-8"))
messages = []
def handler(kind, context, message):
    messages.append(message)
    print(message, file=sys.stderr)
qInstallMessageHandler(handler)

class Backend(QObject):
    @Property("QVariantList", constant=True)
    def thermalHistory(self):
        names = {"fan1": "lenovo_wmi_other / fan1_input",
                 "fan2": "lenovo_wmi_other / fan2_input", "cpu": "k10temp / Tctl",
                 "radeon": "amdgpu / edge", "nvidia": "nvidia / temp1_input"}
        snapshot_readings = {entry["name"]: entry["value"] for entry in payload["readings"]}
        sample = {field: float(snapshot_readings[name]) for field, name in names.items()
                  if name in snapshot_readings}
        return [{**sample, "time": seconds * 1000} for seconds in (0, 5, 10)]
    @Property("QVariantList", constant=True)
    def disks(self): return []
    @Slot()
    def refreshDisks(self): pass
    snapshotChanged = Signal()
    busyChanged = Signal()
    @Property("QVariantMap", notify=snapshotChanged)
    def snapshot(self):
        return payload
    @Property(bool, notify=busyChanged)
    def busy(self):
        return False
    @Property(bool, notify=busyChanged)
    def canChangeConservation(self): return False
    @Property(bool, notify=busyChanged)
    def canChangeRapidCharge(self): return False
    @Property(bool, notify=busyChanged)
    def chargeBusy(self): return False
    @Slot(bool)
    def setRapidCharge(self, enabled): pass
    @Property(str, notify=busyChanged)
    def chargeStatus(self): return ""
    @Slot(bool)
    def setConservation(self, enabled): pass
    @Slot()
    def refresh(self):
        self.snapshotChanged.emit()

class DisplayPreview(QObject):
    @Property("QVariantMap", constant=True)
    def panel(self): return json.loads(args.display_json.read_text()) if args.display_json else {}

    changeChanged = Signal()

    @Property(bool, constant=True)
    def switchAvailable(self): return False

    @Property(bool, notify=changeChanged)
    def changeBusy(self): return False
    @Property(bool, constant=True)
    def automatedChange(self): return False


    @Property(bool, notify=changeChanged)
    def awaitingConfirmation(self): return False

    @Property(int, notify=changeChanged)
    def secondsLeft(self): return 0

    @Property(str, notify=changeChanged)
    def changeStatus(self): return ""

    @Slot()
    def refresh(self): pass

app = QGuiApplication([])
engine = QQmlApplicationEngine()
backend = Backend()
engine.rootContext().setContextProperty("backend", backend)
display = DisplayPreview()
engine.rootContext().setContextProperty("displayInfo", display)
class PowerPreview(QObject):
    @Property(str, constant=True)
    def active(self): return "balanced"
    @Property("QStringList", constant=True)
    def choices(self): return ["power-saver", "balanced", "performance"]
    @Property(bool, constant=True)
    def held(self): return False
    @Property(bool, constant=True)
    def busy(self): return False
    @Property(str, constant=True)
    def status(self): return ""
    @Slot()
    def refresh(self): pass

power = PowerPreview()
engine.rootContext().setContextProperty("powerProfiles", power)
class ScreenBrightnessPreview(QObject):
    @Slot(bool)
    def setMonitoring(self, enabled): pass
    @Property(int, constant=True)
    def percent(self): return 95
    @Property(bool, constant=True)
    def busy(self): return False
    @Property(str, constant=True)
    def status(self): return ""
    @Slot()
    def refresh(self): pass

brightness = ScreenBrightnessPreview()
engine.rootContext().setContextProperty("screenBrightness", brightness)

class SpectrumPreview(QObject):
    @Property(int, constant=True)
    def slot(self): return -1 if args.live else 1
    @Property(int, constant=True)
    def brightness(self): return -1 if args.live else 9
    @Slot(bool)
    def setMonitoring(self, enabled): pass
    @Property(bool, constant=True)
    def busy(self): return False
    @Property(str, constant=True)
    def status(self): return ""
    @Slot(int)
    def setBrightness(self, value): pass
    @Slot(int)
    def selectSlot(self, value): pass


spectrum = SpectrumPreview()
engine.rootContext().setContextProperty("spectrum", spectrum)
class DesktopAppsPreview(QObject):
    @Property("QVariantList", constant=True)
    def startupEntries(self): return []
    @Property("QVariantList", constant=True)
    def gpuClients(self): return []
    @Property("QVariantList", constant=True)
    def graphicsDevices(self): return []
    @Property(str, constant=True)
    def runtime(self): return ""
    @Property(str, constant=True)
    def status(self): return ""
    @Property(bool, constant=True)
    def busy(self): return False
    @Slot()
    def refresh(self): pass
    @Slot(bool)
    def monitor(self, enabled): pass

desktop_apps = DesktopAppsPreview()
engine.rootContext().setContextProperty("desktopApps", desktop_apps)

class DesktopPreview(QObject):
    @Property(bool, constant=True)
    def mangoHudAvailable(self): return True
    openRequested = Signal()
    quickRequested = Signal()
    aboutRequested = Signal()
    exitRequested = Signal()
    @Property(bool, constant=True)
    def startup(self): return False
    @Property(str, constant=True)
    def startupStatus(self): return ""
    @Property(bool, constant=True)
    def trayAvailable(self): return False
    @Property(bool, constant=True)
    def overlay(self): return False
    @Property(bool, constant=True)
    def awake(self): return False
    @Property(bool, constant=True)
    def awakeBusy(self): return False
    @Property(str, constant=True)
    def awakeStatus(self): return ""

desktop = DesktopPreview()
engine.rootContext().setContextProperty("desktop", desktop)
class InputPreview(QObject):
    @Slot(bool)
    def setMonitoring(self, enabled): pass
    @Property(int, constant=True)
    def fnLock(self): return 0
    @Property(bool, constant=True)
    def busy(self): return False
    @Property(int, constant=True)
    def microphone(self): return 1
    @Property(int, constant=True)
    def touchpadLock(self): return 0
    @Property(str, constant=True)
    def status(self): return ""

inputs = InputPreview()
engine.rootContext().setContextProperty("inputControls", inputs)
class AutomationPreview(QObject):
    @Property(bool, constant=True)
    def enabled(self): return False
    @Property(int, constant=True)
    def batteryChoice(self): return 0
    @Property(int, constant=True)
    def mainsChoice(self): return 0
    @Property(str, constant=True)
    def status(self): return ""
    @Property("QVariantList", constant=True)
    def gameRules(self): return []
    @Property(str, constant=True)
    def activeGame(self): return ""


automation = AutomationPreview()
engine.rootContext().setContextProperty("automation", automation)
class RefreshAutomationPreview(QObject):
    @Property(bool, constant=True)
    def available(self): return False
    @Property(bool, constant=True)
    def enabled(self): return False
    @Property(str, constant=True)
    def status(self): return ""

display_rules = RefreshAutomationPreview()
engine.rootContext().setContextProperty("refreshAutomation", display_rules)
class PerformancePreview(QObject):
    limitsApplied = Signal()
    @Property(bool, constant=True)
    def busy(self): return False
    @Property(str, constant=True)
    def status(self): return ""
    @Property(int, constant=True)
    def fanMode(self): return 0
    @Property(int, constant=True)
    def fanSeconds(self): return 0
    @Slot()
    def refreshFans(self): pass


firmware = PerformancePreview()
engine.rootContext().setContextProperty("performanceControl", firmware)
class HdrPreview(QObject):
    @Property(int, constant=True)
    def backlightModulation(self): return 0
    @Property(str, constant=True)
    def vrrPolicy(self): return "incapable"
    @Property(int, constant=True)
    def hdrWhite(self): return 300
    @Property("QVariantList", constant=True)
    def hdrWhiteChoices(self): return [203, 300, 400]
    @Slot(int)
    def setHdrWhite(self, nits): pass
    @Property(str, constant=True)
    def colourSource(self): return "sRGB"
    @Property(str, constant=True)
    def activeIcc(self): return ""
    @Property("QVariantList", constant=True)
    def savedProfiles(self): return []
    @Property("QVariantList", constant=True)
    def factoryProfiles(self):
        modes = [("sRGB","sRGB","0.18"),("DisplayP3","Display P3","0.18"),("DCIP3","DCI-P3","0.23"),("AdobeRGB","Adobe RGB","0.27"),
                 ("REC709","Rec. 709","0.33"),("Native","Native","0.43"),("Default","Default","0.41")]
        return [{"key": k, "label": l, "name": "TPLCD_4245_" + k, "deltaE": d, "url": "file:///preview/TPLCD_4245_" + k + ".icm"} for k, l, d in modes]
    @Property(str, constant=True)
    def hdrSource(self): return "EDID"
    @Property(str, constant=True)
    def activeHdrIcc(self): return ""
    @Slot(str)
    def setHdrProfile(self, value): pass
    @Property(int, constant=True)
    def state(self): return 0
    @Property(bool, constant=True)
    def busy(self): return False
    @Property(str, constant=True)
    def status(self): return ""
    @Slot()
    def refresh(self): pass

hdr = HdrPreview()
engine.rootContext().setContextProperty("hdrControl", hdr)
class AudioPreview(QObject):
    @Property("QVariantList", constant=True)
    def outputs(self): return [{"name": "speakers", "label": "Built-in speakers"}]
    @Property(str, constant=True)
    def outputName(self): return "speakers"
    @Property(int, constant=True)
    def preset(self): return int(os.environ.get("ANANKE_PREVIEW_PRESET", "1"))
    @Property("QVariantList", constant=True)
    def presetGains(self): return [[0]*10, [0,1,2,1,0,0,0,1,1,0], [0,-1,-2,-1,0,0,1,2,1,0], [0,-2,-2,-1,0,1,2,1,0,0]]
    @Property("QVariantList", constant=True)
    def presetPeaks(self): return [0.0, 2.37, 2.33, 2.35]
    @Property(int, constant=True)
    def inputGain(self): return -3
    @Property("QVariantMap", constant=True)
    def speakerTuning(self): return {"available": True, "note": "Laptop / Lenovo / Legion5-15AHP10 / v02", "attenuation": 0, "peak": 11.5}
    @Property(int, constant=True)
    def speakerMode(self): return 2
    @Property(bool, constant=True)
    def speakerPaused(self): return False
    @Property("QStringList", constant=True)
    def speakerModes(self): return ["Off", "Speakers", "Music", "Movie", "Gaming", "Calls"]
    @Slot(int)
    def setSpeakerMode(self, mode): pass
    @Property("QVariantList", constant=True)
    def customGains(self): return [3, 2, 0, -1, 0, 0, 1, 3, 2, 0]
    @Slot(int, int)
    def setCustomGain(self, band, gain): pass
    @Slot()
    def applyCustom(self): pass
    @Slot("QVariantList", int, result="QVariantList")
    def curveFor(self, gains, points): return self._curve(list(gains), points)
    @Slot("QVariantList", result=float)
    def peakFor(self, gains): return max([0.0] + self._curve(list(gains), 241))
    @Slot("QVariantList", result=float)
    def headroomFor(self, gains):
        import math
        return math.ceil(self.peakFor(gains) * 2 - 1e-9) / 2
    @Slot(int, int, result="QVariantList")
    def presetCurve(self, index, points):
        return self._curve(self.customGains if index == 4 else self.presetGains[index], points)
    def _curve(self, gains, points):
        # Preview only: the same RBJ peaking sum as src/equaliser.cpp.
        import math
        bands = [31, 62, 125, 250, 500, 1000, 2000, 4000, 8000, 16000]
        out = []
        for k in range(points):
            f = 31.25 * 2 ** (k / (points - 1) * 10 - 0.5)
            db = 0.0
            for b, g in zip(bands, gains):
                if not g: continue
                a = 10 ** (g / 40); w0 = 2 * math.pi * b / 48000; al = math.sin(w0) / 2.8; c = math.cos(w0)
                b0, b1, b2, a0, a1, a2 = 1 + al * a, -2 * c, 1 - al * a, 1 + al / a, -2 * c, 1 - al / a
                w = 2 * math.pi * f / 48000
                cr, ci, c2r, c2i = math.cos(w), -math.sin(w), math.cos(2 * w), -math.sin(2 * w)
                nr, ni = b0 + b1 * cr + b2 * c2r, b1 * ci + b2 * c2i
                dr, di = a0 + a1 * cr + a2 * c2r, a1 * ci + a2 * c2i
                db += 10 * math.log10((nr * nr + ni * ni) / (dr * dr + di * di))
            out.append(db)
        return out
    @Property(int, constant=True)
    def volume(self): return 35
    @Property(bool, constant=True)
    def busy(self): return False
    @Property(bool, constant=True)
    def muted(self): return False
    @Property(bool, constant=True)
    def effectsAvailable(self): return True
    @Property(str, constant=True)
    def output(self): return "Built-in speakers"
    @Property(str, constant=True)
    def status(self): return ""
    @Slot()
    def refresh(self): pass

audio = AudioPreview()
engine.rootContext().setContextProperty("audioControl", audio)
class SystemHealthPreview(QObject):
    changed = Signal()
    @Property("QVariantList", constant=True)
    def drives(self): return [{"model": "SK hynix HFS001TEM4X182N", "verdict": "Healthy", "detail": "1% worn · 26 °C · 79 h on", "reasons": []},
                              {"model": "SK hynix HFS001TEM4X182N", "verdict": "Healthy", "detail": "1% worn · 27 °C · 141 h on", "reasons": []}]
    @Property("QVariantMap", constant=True)
    def rtx(self): return {"access": "read", "temperature": 45.0, "load": 3.0, "clock": 210.0, "power": 5.1}
    @Property(int, constant=True)
    def fullscreenQuiet(self): return 1
    @Property(bool, constant=True)
    def fullscreenBusy(self): return False
    @Property(float, constant=True)
    def shaderCacheBytes(self): return 9.6 * 1024 * 1024
    @Property(bool, constant=True)
    def shaderCacheBusy(self): return False
    @Property(str, constant=True)
    def shaderCacheStatus(self): return ""
    @Slot()
    def refreshDrives(self): pass
    @Slot()
    def refreshRtx(self): pass
    @Slot()
    def refreshFullscreen(self): pass
    @Slot(bool)
    def setFullscreenQuiet(self, enabled): pass
    @Slot()
    def refreshShaderCache(self): pass
    @Slot()
    def resetShaderCache(self): pass
    @Slot(result=bool)
    def openHdrCalibration(self): return False
    @Property(bool, constant=True)
    def vkBasaltAvailable(self): return True
    @Slot(str, result=str)
    def vkBasaltConfigPath(self, effect): return "/home/user/.local/share/Ananke Linux/vkbasalt/" + effect + ".conf"

systemHealth = SystemHealthPreview()
engine.rootContext().setContextProperty("systemHealth", systemHealth)
engine.load(QUrl.fromLocalFile(str(Path(__file__).resolve().parents[1] / "qml/Main.qml")))
if not engine.rootObjects():
    sys.exit(1)
window = engine.rootObjects()[0]
window.setWidth(args.width)
window.setHeight(args.height)
args.output.mkdir(parents=True, exist_ok=True)
frames = [(page, light, section) for light in (False, True) for page in range(9)
          for section in ((0, 1, 2) if page == 6 else (0, 1) if page == 2 else (0,))]
index = 0
failed = False
def capture_frame():
    global index, failed
    if index:
        page, light, section = frames[index - 1]
        panel = window.findChild(QObject, "mainPanel")
        navigation = window.findChild(QObject, "navigation")
        if panel.property("width") < 500 or navigation.property("width") > 320:
            raise RuntimeError("Main panel or sidebar has invalid geometry")
        if page == 6:
            items = [window.findChild(QObject, name) for name in ("radeonScreen", "radeonAdvanced")]
            if [item.property("visible") for item in items] != [section == 1, section == 2]:
                raise RuntimeError("Wrong Radeon tab displayed")
        image = window.grabWindow()
        suffix = "-temperature" if page == 2 and section == 1 else ("", "-screen", "-advanced")[section]
        if image.isNull() or not image.save(str(args.output / f"{'light' if light else 'dark'}-{page}{suffix}.png")):
            failed = True
    if index == len(frames):
        app.quit()
        return
    page, light, section = frames[index]
    # Pages are created on demand: their tabs are kept on the window.
    window.setProperty("radeonSection", section if page == 6 else 0)
    window.setProperty("fansChartMode", section if page == 2 else 0)
    window.setProperty("currentPage", page)
    window.setProperty("lightTheme", light)
    index += 1
    QTimer.singleShot(150, frame)
def frame():
    global failed
    try:
        capture_frame()
    except Exception as exc:
        failed = True
        print(f"Capture failed: {exc}", file=sys.stderr)
        app.quit()

def timeout():
    global failed
    failed = True
    print("Capture timed out", file=sys.stderr)
    app.quit()
QTimer.singleShot(15000, timeout)
QTimer.singleShot(250, frame)
app.exec()
engine.deleteLater()
from PySide6.QtCore import QCoreApplication, QEvent
QCoreApplication.sendPostedEvents(None, QEvent.DeferredDelete)
# Keep this strict: runtime warnings often hide a broken binding or clipped layout.
errors = [m for m in messages if any(word in m for word in
          ["Error", "Cannot", "Unable", "failed", "Binding loop", "ReferenceError", "TypeError"])]
print(f"Rendered {len(frames)} QML page/theme combinations; {len(errors)} errors")
sys.exit(1 if failed or errors else 0)
