"""Check palette changes and contrast without changing the desktop settings."""
import os
os.environ.setdefault('QT_QPA_PLATFORM', 'offscreen')
os.environ.setdefault('QT_QUICK_BACKEND', 'software')
from pathlib import Path
from PySide6.QtCore import QObject, Property, Signal, Slot, QUrl
from PySide6.QtGui import QGuiApplication, QPalette, QColor
from PySide6.QtQml import QQmlApplicationEngine

class Backend(QObject):
    @Property("QVariantList", constant=True)
    def thermalHistory(self): return []
    @Property("QVariantList", constant=True)
    def disks(self): return []
    @Slot()
    def refreshDisks(self): pass
    changed = Signal()
    @Property('QVariantMap', notify=changed)
    def snapshot(self): return {}
    @Property(bool, notify=changed)
    def busy(self): return False
    @Property(bool, notify=changed)
    def canChangeConservation(self): return False
    @Property(bool, notify=changed)
    def canChangeRapidCharge(self): return False
    @Property(bool, notify=changed)
    def chargeBusy(self): return False
    @Slot(bool)
    def setRapidCharge(self, enabled): pass
    @Property(str, notify=changed)
    def chargeStatus(self): return ""
    @Slot(bool)
    def setConservation(self, enabled): pass
    @Slot()
    def refresh(self): pass

def luminance(c):
    def linear(x): return x/12.92 if x <= .04045 else ((x+.055)/1.055)**2.4
    return sum(w*linear(v) for w,v in zip((.2126,.7152,.0722), (c.redF(),c.greenF(),c.blueF())))
def contrast(a,b):
    x,y=sorted((luminance(a),luminance(b)))
    return (y+.05)/(x+.05)

class DisplayPreview(QObject):
    @Property("QVariantMap", constant=True)
    def panel(self): return {}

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

app=QGuiApplication([])
engine=QQmlApplicationEngine()
backend=Backend()
engine.rootContext().setContextProperty('backend',backend)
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
    def slot(self): return 1
    @Property(int, constant=True)
    def brightness(self): return 9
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
engine.load(QUrl.fromLocalFile(str(Path(__file__).resolve().parents[1]/'qml/Main.qml')))
assert engine.rootObjects(), 'QML load failed'
window=engine.rootObjects()[0]
previous=None
for light in (False,True,False):
    for accent in ('#3daee9','#e1a82d','#ad42d2','#808080'):
        palette=QPalette(app.palette())
        palette.setColor(QPalette.Window,QColor('#eeeeee' if light else '#202326'))
        palette.setColor(QPalette.Highlight,QColor(accent))
        app.setPalette(palette)
        for _ in range(3): app.processEvents()
        assert window.property('lightTheme')==light, 'Appearance did not follow palette'
        assert window.property('accentSeed').name()==accent, 'Accent did not follow palette'
        primary=window.property('accent')
        if accent!='#808080' and previous:
            assert primary!=previous, 'Tonal accent did not update'
        previous=primary
        for fg,bg in [('ink','bg'),('ink','card'),('ink','tile'),('faint','pane'),('primaryInk','accent')]:
            ratio=contrast(window.property(fg),window.property(bg))
            assert ratio>=4.5, (light,accent,fg,bg,window.property(fg).name(),window.property(bg).name(),ratio)
print('12 palette transitions passed; text contrast >= 4.5:1')
window.close()
