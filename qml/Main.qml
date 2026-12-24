import QtQuick
import QtQuick.Controls
import QtQuick.Layouts
import QtQuick.Dialogs as Dialogs
import org.kde.layershell as LayerShell
import "Theme.js" as Theme
import "KeyboardEffects.js" as Lighting

ApplicationWindow {
 id: window
 width: 1280; height: 800; minimumWidth: 1024; minimumHeight: 640
 property bool showAtStartup: true
 visible: showAtStartup; title: "Project Ananke · Linux"
 property int currentPage: 0
 // Pages are loaded only while shown; the choices worth keeping live here.
 property int fansChartMode: 0
 property int radeonSection: 0
 property bool closeAfterDisplayPreview: false
 property bool exiting: false
 function showMain() {
  if (visibility === Window.Minimized || !visible) showNormal()
  if (currentPage === 7) { backend.refreshDisks(); systemHealth.refreshDrives() }
  if (currentPage === 5) { hdrControl.refresh(); audioControl.refresh() }
  if (currentPage === 6) { hdrControl.refresh(); displayInfo.refresh() }
  if (currentPage === 4) desktopApps.refresh()
  raise()
  requestActivate()
 }
 onClosing: function(event) {
  if (displayInfo.changeBusy && (!displayInfo.automatedChange || exiting)) {
   event.accepted = false
   closeAfterDisplayPreview = true
   displayInfo.revertRefreshRate()
  } else if (!exiting && desktop.trayAvailable) {
   event.accepted = false
   hide()
  }
 }
 onVisibilityChanged: {
  desktopApps.monitor(currentPage === 8 && visible && visibility !== Window.Minimized)
  if (window.visibility === Window.Minimized && desktop.trayAvailable && !exiting)
   Qt.callLater(function() {
    if (window.visibility === Window.Minimized && desktop.trayAvailable) window.close()
   })
 }
 Connections {
  target: desktop
  function onOpenRequested() { window.showMain() }
  function onQuickRequested() { quickPanel.show(); quickPanel.raise(); quickPanel.requestActivate() }
  function onAboutRequested() { window.showMain(); about.open() }
  function onExitRequested() {
   window.exiting = true
   quickPanel.hide()
   if (desktop.overlay) desktop.toggleOverlay()
   if (displayInfo.changeBusy) window.showMain()
   window.close()
   if (!displayInfo.changeBusy) Qt.quit()
  }
 }
 Connections {
  target: displayInfo
  function onChangeChanged() {
   if (displayInfo.awaitingConfirmation && !displayConfirmation.visible)
    displayConfirmation.open()
   else if (!displayInfo.awaitingConfirmation && displayConfirmation.visible)
    displayConfirmation.close()
   if (!displayInfo.changeBusy && window.closeAfterDisplayPreview) {
    window.closeAfterDisplayPreview = false
    Qt.callLater(function() {
     window.close()
     if (window.exiting) Qt.quit()
    })
   }
  }
 }
 onCurrentPageChanged: {
  desktopApps.monitor(currentPage === 8 && visible && visibility !== Window.Minimized)
  if (currentPage === 0 || currentPage === 4) displayInfo.refresh()
  if (currentPage === 4) { screenBrightness.refresh(); desktopApps.refresh() }
  if (currentPage === 6) { hdrControl.refresh(); displayInfo.refresh() }
  if (currentPage === 5) { hdrControl.refresh(); audioControl.refresh() }
  if (currentPage === 7) { powerProfiles.refresh(); backend.refreshDisks(); systemHealth.refreshDrives() }
 }
 readonly property bool spectrumVisible: !window.isDemo && (quickPanel.visible ||
                           (window.visible && window.visibility !== Window.Minimized && [0, 3].includes(window.currentPage)))
 onSpectrumVisibleChanged: spectrum.setMonitoring(spectrumVisible)
 // Brightness is shown only on Display & battery, the microphone and
 // touchpad only on Keyboard and in the quick panel: read them there only.
 readonly property bool brightnessVisible: !window.isDemo && window.visible &&
                           window.visibility !== Window.Minimized && window.currentPage === 4
 onBrightnessVisibleChanged: screenBrightness.setMonitoring(brightnessVisible)
 readonly property bool inputVisible: !window.isDemo && (quickPanel.visible ||
                           (window.visible && window.visibility !== Window.Minimized && window.currentPage === 3))
 onInputVisibleChanged: inputControls.setMonitoring(inputVisible)
 Component.onCompleted: {
  spectrum.setMonitoring(spectrumVisible)
  screenBrightness.setMonitoring(brightnessVisible)
  inputControls.setMonitoring(inputVisible)
 }
 readonly property bool canForceFans: !window.isDemo && !performanceControl.busy &&
     window.snapshotData.profile === "custom" && window.reading("Alimentazione esterna") === "online"
 // Why the fan overrides are off, so the switches do not just stay grey:
 // the firmware takes fan targets only in Custom, and the service only on mains.
 function fanBlock(detailed) {
  if (window.isDemo) return ""
  if (performanceControl.fanMode !== 0) return detailed ? "Another fan override is running" : "Busy"
  if (performanceControl.busy) return detailed ? "Waiting for the hardware service" : "Busy"
  if (window.snapshotData.profile !== "custom") return detailed ? "Switch Performance to Custom first" : "Needs Custom"
  if (window.reading("Alimentazione esterna") !== "online") return detailed ? "Plug in the charger first" : "Needs charger"
  return ""
 }
 function fanDetail(seconds, detailed) {
  const block = fanBlock(detailed)
  return seconds + " s" + (block ? " · " + block : "")
 }
 function useFanMode(mode) {
  if (performanceControl.fanMode === mode) performanceControl.setFanMode(0)
  else if (canForceFans && performanceControl.fanMode === 0) performanceControl.setFanMode(mode)
 }
 Timer {
  // Only an override started from here can be active, and each request
  // reads the state when it finishes: poll the countdown only while one runs.
  interval: 1000
  repeat: true; triggeredOnStart: true
  running: !window.isDemo && performanceControl.fanMode !== 0 &&
           (quickPanel.visible || (window.visible && [0, 2].includes(window.currentPage)))
  onTriggered: performanceControl.refreshFans()
 }
 Timer {
  // The RTX has no hwmon sensor with the NVIDIA driver: its temperature and
  // power come from nvidia-smi. SystemHealth decides whether it may be asked.
  // Each run costs tens of milliseconds of CPU, so it stays slow.
  interval: 10000
  repeat: true; triggeredOnStart: true
  running: !window.isDemo && (quickPanel.visible || telemetryOverlay.visible ||
           (window.visible && window.visibility !== Window.Minimized && [0, 2, 4].includes(window.currentPage)))
  onTriggered: systemHealth.refreshRtx()
 }
 readonly property var rtxReading: !window.isDemo && systemHealth.rtx && systemHealth.rtx.access === "read"
                                   ? systemHealth.rtx : ({})
 SystemPalette { id: desktopPalette; colorGroup: SystemPalette.Active }
 // Default bindings follow palette changes delivered by the KDE platform theme.
 property bool lightTheme: desktopPalette.window.hslLightness > 0.5
 property color accentSeed: desktopPalette.highlight
 readonly property var tones: Theme.scheme(accentSeed, lightTheme)
 readonly property color bg: tones.bg
 readonly property color pane: tones.pane
 readonly property color card: tones.card
 readonly property color tile: tones.tile
 readonly property color ink: tones.ink
 readonly property color faint: tones.faint
 readonly property color accent: tones.accent
 readonly property color primaryInk: tones.primaryInk
 readonly property color selection: tones.selection
 readonly property color track: tones.track
 readonly property color outline: tones.outline
 readonly property color outlineVariant: tones.outlineVariant
 readonly property var snapshotData: backend.snapshot
 readonly property var readings: snapshotData.readings || []
 readonly property bool isDemo: snapshotData.mode === "demo"
 readonly property var panelMode: isDemo
     ? ({width: 2560, height: 1600, refreshRate: 165, refreshRates: [60, 165]})
     : displayInfo.panel
 readonly property bool canPreviewRefresh: !isDemo && displayInfo.switchAvailable &&
     (panelMode.switchRates || []).length > 0
 readonly property var desktopProfiles: ["power-saver", "balanced", "performance"]
 readonly property bool canCycleProfile: !window.isDemo && !powerProfiles.busy && !powerProfiles.held
     && powerProfiles.active.length > 0 && powerProfiles.choices.length > 1
 function canSelectProfile(profile) {
  return !window.isDemo && profile && !powerProfiles.held && !powerProfiles.busy
         && powerProfiles.active.length > 0 && powerProfiles.active !== profile
         && powerProfiles.choices.indexOf(profile) >= 0
         && (profile !== "performance" || reading("Alimentazione esterna") === "online")
 }
 function cycleProfile() {
  const start = desktopProfiles.indexOf(powerProfiles.active)
  for (let step = 1; step < desktopProfiles.length; ++step) {
   const next = desktopProfiles[(start + step) % desktopProfiles.length]
   if (powerProfiles.choices.indexOf(next) >= 0 &&
       (next !== "performance" || window.reading("Alimentazione esterna") === "online")) {
    powerProfiles.select(next)
    return
   }
  }
 }
 function toggleRefresh() {
  const rates = (panelMode.refreshRates || []).slice().sort((a, b) => a - b)
  if (rates.length < 2 || !canPreviewRefresh || displayInfo.changeBusy) return
  const target = Math.abs(panelMode.refreshRate - rates[0]) < 0.1
                 ? rates[rates.length - 1] : rates[0]
  if ((panelMode.switchRates || []).indexOf(target) >= 0) displayInfo.requestRefreshRate(target)
 }
 readonly property string panelResolution: panelMode.width ? panelMode.width + "×" + panelMode.height : ""
 readonly property string panelRefresh: panelMode.refreshRate ? formatHz(panelMode.refreshRate) + " Hz" : "—"
 readonly property var graphicsDevices: isDemo ? [
   { name: "AMD Radeon 780M", primary: true, option: "" },
   { name: "NVIDIA GeForce RTX 5060 Laptop GPU", primary: false, option: "" }
 ] : desktopApps.graphicsDevices
 readonly property string graphicsSummary: graphicsDevices.length > 1 && graphicsDevices[0].primary
                                           ? "Hybrid graphics · " + graphicsDevices[0].name
                                           : graphicsDevices.length ? graphicsDevices[0].name : "Graphics routing unavailable"
 function formatHz(rate) {
  return Number(rate).toLocaleString(Qt.locale(), 'f', Number.isInteger(rate) ? 0 : 2)
 }
 readonly property var pages: ["Overview","Performance","Fans","Keyboard","Display & battery","Colour & sound","Radeon","System","Apps"]
 readonly property var notes: [profileName+" · "+cpu+"° · "+fan+" rpm","Profiles and power limits","RPM, temperatures, cleaning","Lighting slots and locks","Refresh rate, graphics, charge","Calibration, HDR, equaliser","Game launch options, screen","Power mode, automation, disks","Startup and GPU apps"]
 readonly property var symbols: ["home","bolt","fan","keyboard","monitor","sound","gpu","chip","list"]
 readonly property var iconBg: ["#512c08","#403700","#003d38","#4c234d","#512b0d","#003e4f","#5a202b","#13365e","#153f18"]
 readonly property var iconInk: ["#ffca9e","#e1d57e","#63dfcf","#e6b6e5","#edbc98","#8edaf3","#f4b9c3","#b5cef6","#a6d99e"]
 readonly property string profileName: ({"balanced":"Balanced","low-power":"Quiet","performance":"Performance","max-power":"Extreme","custom":"Custom"})[snapshotData.profile] || "—"
 function reading(name, fallback) { for (let r of readings) if (r.name===name) return r.value; return fallback === undefined ? "—" : fallback }
 readonly property string cpu: isDemo ? "46" : reading("k10temp / Tctl")
 readonly property string gpu: isDemo ? "43" : rtxReading.temperature !== undefined
                                ? Math.round(rtxReading.temperature).toString() : reading("nvidia / temp1_input")
 readonly property string fan: isDemo ? "0" : reading("lenovo_wmi_other / fan1_input")
 readonly property string battery: isDemo ? "97" : reading("Batteria")
 readonly property string powerLabel: isDemo ? "Plugged in" : ({"online":"Plugged in","offline":"On battery"})[reading("Alimentazione esterna")] || "Power source unknown"
 readonly property string batteryDetail: isDemo ? "84.6 / 80.0 Wh · 13 cycles" :
     reading("Capacità piena")+" / "+reading("Capacità nominale")+" Wh · "+reading("Cicli batteria")+" cycles"
 readonly property string batteryPower: isDemo ? "0.0 W" : withUnit(reading("Potenza batteria"), "W")
 readonly property string socPower: isDemo ? "8.0 W" : withUnit(reading("AMD SoC power"), "W")
 readonly property string nvidiaPower: isDemo ? "5.0 W" : rtxReading.power !== undefined
                                       ? Number(rtxReading.power).toFixed(1) + " W" : withUnit(reading("NVIDIA power"), "W")
 readonly property string firmwarePowerSummary: {
  const cpuLimit = firmwareLimit("ppt_pl1_spl")
  const gpuLimit = reading("gpu_nv_ctgp", "")
  const entries = []
  if (cpuLimit && cpuLimit.current !== null) entries.push("CPU sustained " + cpuLimit.current + " W")
  if (gpuLimit) entries.push("RTX cTGP " + gpuLimit + " W")
  return entries.length ? entries.join(" · ") : "Current limits unavailable"
 }
 function withUnit(value, unit) { return value === "—" ? value : value + " " + unit }
 function degrees(value) { return value === "—" ? value : value + "°" }
 function firmwareLimit(id) {
  for(let item of (snapshotData.firmwareLimits || [])) if(item.id===id) return item;
  return null;
 }
 component FirmwareMeter: Meter {
  id: firmwareMeter
  // The Performance page that owns the draft; it lives in a Loader, so it
  // is handed in rather than looked up by id.
  property var page: null
  property string limitId: ""
  property real demoValue: 0
  property real demoMin: 0
  property real demoMax: 1
  property string unit: "W"
  readonly property var limits: window.firmwareLimit(limitId)
  readonly property bool editable: !!page && page.canEdit && limits && limits.current !== null
  readonly property real shown: editable && page.draft[limitId] !== undefined
                               ? page.draft[limitId] : limits ? limits.current ?? 0 : 0
  showBar: !editable
  value: window.isDemo ? demoValue + " " + unit : limits && limits.current !== null ? shown + " " + limits.unit : "—"
  low: window.isDemo ? demoMin + " " + unit : limits ? limits.minimum + " " + limits.unit + " · step " + limits.step : "Range unavailable"
  high: window.isDemo ? demoMax + " " + unit : limits ? limits.maximum + " " + limits.unit : ""
  fraction: window.isDemo ? (demoValue-demoMin)/(demoMax-demoMin)
            : limits && limits.current !== null ? (shown-limits.minimum)/(limits.maximum-limits.minimum) : -1
  ESlider {
   y: 32; width: parent.width
   visible: firmwareMeter.editable
   enabled: !performanceControl.busy
   from: firmwareMeter.limits?.minimum ?? 0
   to: firmwareMeter.limits?.maximum ?? 1
   stepSize: firmwareMeter.limits?.step ?? 1
   snapMode: Slider.SnapAlways
   value: firmwareMeter.shown
   Accessible.name: firmwareMeter.heading
   onMoved: firmwareMeter.page.stage(firmwareMeter.limitId, Math.round(value))
  }
 }
 readonly property string pending: "Not yet available in Ananke Linux"
 color: bg; font.family: "Segoe UI"; font.pixelSize: 15
 component Txt: Text { color: window.ink; font.pixelSize: 15; elide: Text.ElideRight; verticalAlignment: Text.AlignVCenter }
 component GlyphIcon: Image {
  property string glyph: "home"
  property color inkColor: window.ink
  width: 24; height: 24
  sourceSize.width: 48; sourceSize.height: 48
  source: {
   const paths = {
    home: '<path fill="INK" stroke="none" d="M3 11L12 4L21 11V20H15V14H9V20H3Z"/>',
    bolt: '<path d="M13 3L5 14H11L10 21L18 10H12Z"/>',
    fan: '<circle cx="12" cy="12" r="2"/><path d="M12 10C13 4 18 3 17 8L14 11"/><path transform="rotate(120 12 12)" d="M12 10C13 4 18 3 17 8L14 11"/><path transform="rotate(240 12 12)" d="M12 10C13 4 18 3 17 8L14 11"/>',
    keyboard: '<rect x="2" y="6" width="20" height="12" rx="2"/><path d="M6 10h0M10 10h0M14 10h0M18 10h0M7 14H17"/>',
    monitor: '<rect x="3" y="4" width="18" height="12" rx="2"/><path d="M8 20H16M12 16V20"/>',
    sound: '<path d="M4 10V14M8 6V18M12 9V15M16 4V20M20 8V16"/>',
    gpu: '<rect x="2" y="6" width="20" height="12" rx="2"/><circle cx="12" cy="12" r="3"/>',
    chip: '<rect x="6" y="6" width="12" height="12" rx="2"/><path d="M9 3V6M12 3V6M15 3V6M9 18V21M12 18V21M15 18V21M3 9H6M3 12H6M3 15H6M18 9H21M18 12H21M18 15H21"/>',
    list: '<path d="M4 7H20M4 12H14M4 17H10"/>',
    lock: '<rect x="5" y="11" width="14" height="10" rx="2"/><path d="M8 11V7a4 4 0 0 1 8 0V11"/>',
    refresh: '<path d="M3 9a9 9 0 1 1 2 9M3 4V9H8"/>',
    touchpad: '<rect x="3" y="5" width="18" height="14" rx="2"/><path d="M3 15H21M12 15V19"/>',
    sun: '<circle cx="12" cy="12" r="4"/><path d="M12 2v2m0 16v2M2 12h2m16 0h2M5 5l1.5 1.5m11 11L19 19m0-14-1.5 1.5m-11 11L5 19"/>',
    plus: '<path d="M4 12H20M12 4V20"/>',
    check: '<path d="M5 12.5L10 17.5L19 7"/>',
    down: '<path d="M6 9L12 15L18 9"/>'
   };
   let body=(paths[glyph] || paths.chip).replace(/INK/g,inkColor.toString());
   return "data:image/svg+xml,"+encodeURIComponent('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24" fill="none" stroke="'+inkColor+'" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">'+body+'</svg>');
  }
 }
 component Small: Txt { font.pixelSize: 13; color: window.faint }
 component Card: Rectangle {
  property string heading: ""
  color: window.card; radius: 28
  Txt { x: 24; y: 20; width: parent.width-48; height: 26; text: parent.heading; font.pixelSize: 18; font.weight: Font.DemiBold }
 }
 component Chip: Button {
  id: chipControl
  property bool selected: false
  property bool available: false
  enabled: available
  implicitHeight: 40; implicitWidth: Math.max(65, label.implicitWidth+36)
  background: Rectangle { radius: height/2; color: parent.selected ? window.accent : window.tile; border.width: parent.activeFocus ? 2 : 0; border.color: window.accent }
  property bool showSelectionMark: false
  property bool fitText: false
  contentItem: Txt {
   id: label
   text: chipControl.showSelectionMark && chipControl.selected ? "✓  " + chipControl.text : chipControl.text
   color: chipControl.selected ? window.primaryInk : window.ink
   horizontalAlignment: Text.AlignHCenter
   font.weight: chipControl.selected ? Font.Normal : Font.DemiBold
   fontSizeMode: chipControl.fitText ? Text.HorizontalFit : Text.FixedSize
   minimumPixelSize: 11
  }
 }
 component Options: Row {
  id: options
  property var items: []; property int selected: -1
  property bool interactive: false
  property bool showSelectionMark: true
  property real buttonWidth: 0
  signal chosen(int index)
  spacing: 8
  Repeater {
   model: options.items
   Chip {
    required property string modelData
    required property int index
    width: options.buttonWidth > 0 ? options.buttonWidth : implicitWidth
    text: modelData
    selected: index === options.selected
    showSelectionMark: options.showSelectionMark
    fitText: options.buttonWidth > 0
    available: options.interactive
    onClicked: options.chosen(index)
   }
  }
 }
 component RadeonChoices: Item {
  id: choiceGroup
  property string label
  property var names: []
  property int columns: names.length
  implicitHeight: 70
  Txt { text: choiceGroup.label }
  Grid {
   x: 0; y: 26; width: parent.width; columns: choiceGroup.columns; spacing: 6
   Repeater {
    model: choiceGroup.names
    Chip {
     required property string modelData
     width: (choiceGroup.width-(choiceGroup.columns-1)*parent.spacing)/choiceGroup.columns
     height: 36
     text: modelData
     fitText: true
    }
   }
  }
 }
 // Pixel.cs ListRow: rows of a group touch with a thin gap and only the
 // group's outer corners are fully rounded. Raised rows sit on a tile, the
 // others on the card colour; a row that opens a page lightens on hover.
 component Setting: Rectangle {
  id: settingRow
  property string heading: ""; property string detail: window.pending
  property string trailing: "—"; property int destination: -1
  property bool raised: false
  readonly property bool groupFirst: Positioner.index < 0 || Positioner.isFirstItem
  readonly property bool groupLast: Positioner.index < 0 || Positioner.isLastItem
  readonly property bool hot: rowArea.containsMouse && destination >= 0
  signal activated()
  height: 70
  topLeftRadius: groupFirst ? 24 : 4; topRightRadius: topLeftRadius
  bottomLeftRadius: groupLast ? 24 : 4; bottomRightRadius: bottomLeftRadius
  color: raised ? (hot ? window.track : window.tile) : (hot ? window.tile : window.card)
  Txt { x: 22; y: Math.round(parent.height/2) - 22; height: 24; width: parent.width-120; text: parent.heading }
  property real reserve: 0
  Small { x: 22; y: Math.round(parent.height/2) + 2; width: parent.width-Math.max(100, trailingText.implicitWidth+66, settingRow.reserve); height: 20; text: parent.detail }
  Txt { id: trailingText; anchors.right: parent.right; anchors.rightMargin: 22; anchors.verticalCenter: parent.verticalCenter; text: parent.destination>=0 ? "›" : parent.trailing; font.pixelSize: parent.destination>=0 ? 28 : 15 }
  MouseArea { id: rowArea; anchors.fill: parent; enabled: parent.destination>=0; hoverEnabled: true; cursorShape: Qt.PointingHandCursor; onClicked: window.currentPage=parent.destination }
 }
 component ToggleRow: Setting {
  id: toggleRow
  property int reportedState: -1
  property bool actionable: false
  property string controlName: ""
  property string activeHint: "Turn off " + heading.toLowerCase()
  trailing: ""
  Button {
   objectName: toggleRow.controlName
   width: 52; height: 32
   padding: 0
   anchors.right: parent.right; anchors.rightMargin: 22
   anchors.verticalCenter: parent.verticalCenter
   enabled: toggleRow.actionable
   Accessible.name: toggleRow.heading + (toggleRow.reportedState === 1 ? " on" : toggleRow.reportedState === 0 ? " off" : " unavailable")
   ToolTip.visible: hovered && enabled
   ToolTip.text: toggleRow.reportedState === 1 ? toggleRow.activeHint : "Enable " + toggleRow.heading.toLowerCase()
   background: SwitchMark {
    state: toggleRow.reportedState
    hovered: parent.hovered && parent.enabled
    focused: parent.activeFocus
   }
   contentItem: Item {}
   onClicked: toggleRow.activated()
  }
 }
 component ChargeModeRow: ToggleRow {
  property string readingName
  property string otherReading
  property string otherLabel
  activeHint: "Use standard charging"
  reportedState: window.isDemo ? 0 : ({"on": 1, "off": 0})[window.reading(readingName, "unknown")] ?? -1
  detail: {
   if (reportedState < 0) return "State unavailable"
   const state = reportedState === 1 ? "On" : "Off"
   if (window.isDemo) return state + " · demo"
   if (window.reading(otherReading) === "on") return "Turn off " + otherLabel + " first"
   return actionable || backend.chargeBusy ? state : state + " · read only"
  }
 }
 // The Material switch from Pixel.cs DrawSwitch: an outlined track with a
 // small thumb when off, a filled track with a large thumb and a check when
 // on. An unknown state is drawn as a faded off switch.
 component SwitchMark: Item {
  id: switchMark
  property int state: -1
  property bool hovered: false
  property bool focused: false
  readonly property bool on: state === 1
  readonly property bool known: state >= 0
  implicitWidth: 52; implicitHeight: 32
  opacity: known ? 1 : 0.6
  Rectangle {
   anchors.fill: parent
   radius: height / 2
   color: switchMark.on ? window.accent : window.track
   border.width: switchMark.on ? 0 : 2
   border.color: switchMark.known ? window.outline : window.outlineVariant
   Behavior on color { ColorAnimation { duration: 150 } }
  }
  Rectangle {
   width: 40; height: 40; radius: 20
   anchors.centerIn: thumb
   color: window.ink
   opacity: switchMark.hovered ? 0.08 : 0
   Behavior on opacity { NumberAnimation { duration: 120 } }
  }
  Rectangle {
   id: thumb
   property real d: switchMark.on ? 24 : (switchMark.hovered ? 18 : 16)
   Behavior on d { NumberAnimation { duration: 150; easing.type: Easing.OutCubic } }
   width: d; height: d; radius: d / 2
   x: switchMark.on ? switchMark.width - d - 4 : 8 - (d - 16) / 2
   y: (switchMark.height - d) / 2
   color: switchMark.on ? window.primaryInk : switchMark.known ? window.outline : window.outlineVariant
   GlyphIcon {
    anchors.centerIn: parent
    width: 14; height: 14
    glyph: "check"; inkColor: window.accent
    opacity: switchMark.on ? 1 : 0
    Behavior on opacity { NumberAnimation { duration: 120 } }
   }
  }
  Rectangle {
   anchors.fill: parent; anchors.margins: -3
   radius: height / 2
   color: "transparent"
   border.width: 2; border.color: window.accent
   visible: switchMark.focused
  }
 }
 // The slider track from Pixel.cs ESlider: the active part, a gap, a thin
 // vertical handle and the inactive part. A negative fraction means no value,
 // so only the empty track is drawn.
 component ETrack: Item {
  id: track
  property real fraction: -1
  property bool active: true
  property bool pressed: false
  property bool focused: false
  height: 40
  readonly property bool known: fraction >= 0
  readonly property real bar: pressed ? 2 : 4
  readonly property real gap: 6
  readonly property real thick: 16
  readonly property real hx: known ? Math.max(bar / 2, Math.min(width - bar / 2, Math.min(1, fraction) * width)) : 0
  readonly property color activeColor: active ? window.accent : window.outline
  Rectangle {
   visible: track.known && width > 0
   y: (track.height - track.thick) / 2
   width: track.hx - track.bar / 2 - track.gap; height: track.thick
   topLeftRadius: track.thick / 2; bottomLeftRadius: track.thick / 2
   topRightRadius: 2; bottomRightRadius: 2
   color: track.activeColor
  }
  Rectangle {
   readonly property real start: track.known ? track.hx + track.bar / 2 + track.gap : 0
   visible: width > 0
   x: start; y: (track.height - track.thick) / 2
   width: track.width - start; height: track.thick
   topLeftRadius: track.known ? 2 : track.thick / 2; bottomLeftRadius: topLeftRadius
   topRightRadius: track.thick / 2; bottomRightRadius: track.thick / 2
   color: window.track
  }
  Rectangle {
   visible: track.known
   x: track.hx - track.bar / 2
   width: track.bar; height: track.height; radius: track.bar / 2
   color: track.activeColor
  }
  Rectangle {
   visible: track.known && track.focused
   x: track.hx - 6; y: -3; width: 12; height: track.height + 6; radius: 6
   color: "transparent"; border.width: 2; border.color: window.accent
  }
 }
 component ESlider: Slider {
  id: eslider
  padding: 0
  implicitHeight: 40
  background: ETrack {
   width: eslider.availableWidth
   fraction: eslider.visualPosition
   active: eslider.enabled
   pressed: eslider.pressed
   focused: eslider.activeFocus
  }
  handle: Item { width: 0; height: 0 }
 }
 // Pixel.cs BatteryGauge: a tall rounded cell that fills from the bottom,
 // red when low on battery, with a bolt while charging.
 component BatteryGauge: Rectangle {
  id: gauge
  property real percent: -1
  property bool charging: false
  readonly property bool known: percent >= 0 && percent <= 100
  radius: 16; color: window.tile
  Rectangle {
   visible: gauge.known
   width: parent.width
   height: Math.max(parent.radius * 2, parent.height * Math.min(100, gauge.percent) / 100)
   y: parent.height - height
   radius: parent.radius
   color: gauge.percent <= 15 && !gauge.charging ? (window.lightTheme ? "#ba1a1a" : "#ffb4ab") : window.accent
  }
  GlyphIcon {
   visible: gauge.charging && gauge.known
   anchors.centerIn: parent
   glyph: "bolt"; inkColor: window.primaryInk
  }
 }
 // Pixel.cs WavyBar: caption and value over a wavy line that runs as far
 // as the fan speed, scaled to 4600 rpm as in MainWindow.cs, then a flat track.
 component WavyBar: Item {
  id: wavy
  property string caption: ""
  property string note: ""
  property string rpm: "—"
  readonly property real fraction: rpm === "—" || rpm === "" || isNaN(Number(rpm)) ? -1 : Number(rpm) / 4600
  height: 44
  Accessible.name: caption + " " + valueText.text
  Row {
   spacing: 6; height: 20
   Txt { height: 20; text: wavy.caption; color: window.faint; font.pixelSize: 14 }
   Small { height: 20; text: wavy.note ? "· " + wavy.note : ""; visible: text.length > 0 }
  }
  Txt { id: valueText; anchors.right: parent.right; height: 20; text: window.withUnit(wavy.rpm, "rpm"); font.pixelSize: 14; font.weight: Font.DemiBold }
  Canvas {
   id: waveCanvas
   y: 26; width: parent.width; height: 16
   readonly property color waveColor: window.accent
   readonly property color trackColor: window.track
   onWaveColorChanged: requestPaint()
   onTrackColorChanged: requestPaint()
   onWidthChanged: requestPaint()
   Connections { target: wavy; function onFractionChanged() { waveCanvas.requestPaint() } }
   onPaint: {
    const ctx = getContext("2d")
    ctx.reset()
    const y = height / 2, amp = 3, wave = 9
    const end = wavy.fraction < 0 ? 0 : Math.max(6, Math.min(1, wavy.fraction) * width)
    ctx.lineCap = "round"; ctx.lineJoin = "round"; ctx.lineWidth = 4
    if (end + 8 < width) {
     ctx.strokeStyle = trackColor
     ctx.beginPath(); ctx.moveTo(end + 8, y); ctx.lineTo(width - 2, y); ctx.stroke()
    }
    if (end > 0) {
     ctx.strokeStyle = waveColor
     ctx.beginPath()
     for (let x = 2; x <= end; x += 1.5) {
      const py = y + Math.sin(x / wave * Math.PI) * amp
      if (x === 2) ctx.moveTo(x, py); else ctx.lineTo(x, py)
     }
     ctx.stroke()
    }
   }
  }
 }
 // A drop-down list in the program's own colours instead of the Basic
 // style's light box: a tonal pill with a chevron and a rounded popup.
 component Picker: ComboBox {
  id: picker
  implicitHeight: 40
  leftPadding: 16; rightPadding: 44
  font.pixelSize: 14
  background: Rectangle {
   radius: height / 2
   color: picker.hovered && picker.enabled ? window.selection : window.tile
   border.width: picker.activeFocus ? 2 : 0; border.color: window.accent
   opacity: picker.enabled ? 1 : 0.6
  }
  contentItem: Txt {
   text: picker.displayText
   font.pixelSize: 14
   color: picker.enabled ? window.ink : window.faint
  }
  indicator: GlyphIcon {
   x: picker.width - width - 16; y: (picker.height - height) / 2
   width: 18; height: 18; glyph: "down"
   inkColor: picker.enabled ? window.ink : window.faint
   rotation: picker.popup.visible ? 180 : 0
   Behavior on rotation { NumberAnimation { duration: 120 } }
  }
  delegate: ItemDelegate {
   required property int index
   width: ListView.view ? ListView.view.width : picker.width
   height: 40
   text: picker.textAt(index)
   highlighted: picker.highlightedIndex === index
   background: Rectangle {
    radius: 12
    color: parent.highlighted ? window.selection : parent.hovered ? window.tile : "transparent"
   }
   contentItem: Txt {
    text: (picker.currentIndex === parent.index ? "✓  " : "") + parent.text
    font.pixelSize: 14
    leftPadding: 4
   }
  }
  popup: Popup {
   y: picker.height + 4
   width: Math.max(picker.width, 180)
   implicitHeight: Math.min(contentItem.implicitHeight + 12, 320)
   padding: 6
   contentItem: ListView {
    clip: true
    implicitHeight: contentHeight
    model: picker.popup.visible ? picker.delegateModel : null
    currentIndex: picker.highlightedIndex
    ScrollIndicator.vertical: ScrollIndicator {}
   }
   background: Rectangle {
    radius: 16; color: window.card
    border.width: 1; border.color: window.outlineVariant
   }
  }
 }
 // ColorSoundPage.cs EqualiserView, read only: the ten bands and the curve
 // they make together, on the same +/-12 dB scale and band columns as
 // Windows. The curve comes from AudioControl, from the gains Ananke writes.
 component EqView: Rectangle {
  id: eq
  property int preset: -1
  // Custom (index 4) is edited by dragging a band up or down; the curve
  // follows while dragging and Easy Effects gets the preset on release.
  property bool editable: false
  property int dragging: -1
  readonly property bool custom: preset === 4
  readonly property var gains: custom ? (audioControl.customGains || [])
                               : preset >= 0 ? ((audioControl.presetGains || [])[preset] || []) : []
  readonly property var curve: custom && typeof audioControl.curveFor === "function" ? audioControl.curveFor(gains, 161)
                               : preset >= 0 && typeof audioControl.presetCurve === "function"
                               ? audioControl.presetCurve(preset, 161) : []
  readonly property bool shown: gains.length === 10
  readonly property real limit: 12
  readonly property real plotX: 10
  readonly property real plotY: 16
  readonly property real plotW: width - 20
  readonly property real plotH: height - 66
  readonly property real band: plotW / 10
  readonly property color ink: shown ? window.accent : window.outline
  function yFor(db) { return plotY + plotH / 2 - Math.max(-limit, Math.min(limit, db)) / limit * plotH / 2 }
  radius: 18; color: window.tile
  Accessible.name: shown ? "Equaliser curve " + gains.join(" ") + " dB" : "Equaliser curve unavailable"
  Repeater {
   model: 10
   Rectangle {
    required property int index
    x: eq.plotX + eq.band * (index + 0.5) - 2; y: eq.plotY
    width: 4; height: eq.plotH; radius: 2; color: window.track
   }
  }
  Canvas {
   id: eqCanvas
   anchors.fill: parent
   readonly property var watch: [eq.curve, eq.ink, window.outline, window.tile, eq.width, eq.height]
   onWatchChanged: requestPaint()
   onPaint: {
    const ctx = getContext("2d")
    ctx.reset()
    const zero = eq.yFor(0)
    ctx.strokeStyle = window.outline; ctx.lineWidth = 1
    ctx.setLineDash([4, 4])
    ctx.beginPath(); ctx.moveTo(eq.plotX, zero); ctx.lineTo(eq.plotX + eq.plotW, zero); ctx.stroke()
    ctx.setLineDash([])
    const points = eq.curve
    if (!eq.shown || points.length < 2) return
    const step = eq.plotW / (points.length - 1)
    ctx.beginPath()
    for (let i = 0; i < points.length; ++i) {
     const x = eq.plotX + i * step, y = eq.yFor(points[i])
     if (i === 0) ctx.moveTo(x, y); else ctx.lineTo(x, y)
    }
    ctx.lineTo(eq.plotX + eq.plotW, zero); ctx.lineTo(eq.plotX, zero); ctx.closePath()
    ctx.fillStyle = Qt.rgba((eq.ink.r + window.tile.r) / 2, (eq.ink.g + window.tile.g) / 2, (eq.ink.b + window.tile.b) / 2, 1)
    ctx.fill()
    ctx.beginPath()
    for (let i = 0; i < points.length; ++i) {
     const x = eq.plotX + i * step, y = eq.yFor(points[i])
     if (i === 0) ctx.moveTo(x, y); else ctx.lineTo(x, y)
    }
    ctx.strokeStyle = eq.ink; ctx.lineWidth = 2.5; ctx.lineJoin = "round"
    ctx.stroke()
   }
  }
  Repeater {
   model: 10
   Item {
    required property int index
    readonly property real gain: eq.shown ? Number(eq.gains[index]) : 0
    readonly property int hz: [31, 62, 125, 250, 500, 1000, 2000, 4000, 8000, 16000][index]
    x: eq.plotX + eq.band * index; width: eq.band; height: eq.height
    Rectangle {
     visible: eq.shown
     width: 20; height: 20; radius: 10; color: window.tile
     x: (parent.width - width) / 2; y: eq.yFor(parent.gain) - height / 2
     Rectangle {
      anchors.centerIn: parent; width: 16; height: 16; radius: 8
      color: eq.dragging === parent.parent.index ? Qt.darker(eq.ink, 1.2) : eq.ink
     }
    }
    Txt {
     y: eq.plotY + eq.plotH + 8; width: parent.width; height: 18
     horizontalAlignment: Text.AlignHCenter; font.pixelSize: 12; font.weight: Font.DemiBold
     color: eq.shown ? window.ink : window.faint
     text: eq.shown ? (parent.gain > 0 ? "+" : "") + parent.gain : "—"
    }
    Small {
     y: eq.plotY + eq.plotH + 28; width: parent.width; height: 18
     horizontalAlignment: Text.AlignHCenter; font.pixelSize: 11
     text: parent.hz >= 1000 ? parent.hz / 1000 + "k" : String(parent.hz)
    }
   }
  }
  Small {
   visible: !eq.shown
   anchors.horizontalCenter: parent.horizontalCenter
   y: eq.yFor(0) - 30
   text: "No Ananke preset loaded in Easy Effects"
  }
  MouseArea {
   x: eq.plotX; y: 0; width: eq.plotW; height: eq.plotY + eq.plotH + 8
   enabled: eq.editable && eq.shown
   cursorShape: enabled ? Qt.SizeVerCursor : Qt.ArrowCursor
   function gainAt(py) {
    const db = Math.round((eq.plotY + eq.plotH / 2 - py) / (eq.plotH / 2) * eq.limit)
    return Math.max(-eq.limit, Math.min(eq.limit, db))
   }
   onPressed: mouse => {
    eq.dragging = Math.max(0, Math.min(9, Math.floor(mouse.x / eq.band)))
    audioControl.setCustomGain(eq.dragging, gainAt(mouse.y))
   }
   onPositionChanged: mouse => { if (eq.dragging >= 0) audioControl.setCustomGain(eq.dragging, gainAt(mouse.y)) }
   onReleased: { if (eq.dragging >= 0) audioControl.applyCustom(); eq.dragging = -1 }
   onCanceled: eq.dragging = -1
  }
 }
 component Meter: Item {
  property bool showBar: true
  property string heading: ""; property string value: "—"; property real fraction: -1; property string low: ""; property string high: ""
  height: 96
  Txt { y: 0; width: parent.width-80; text: parent.heading }
  Txt { anchors.right: parent.right; text: parent.value }
  ETrack { y: 32; width: parent.width; visible: parent.showBar; fraction: parent.fraction }
  Small { y: 75; text: parent.low }
  Small { y: 75; anchors.right: parent.right; text: parent.high }
 }
 component KeyBrightness: Slider {
  id: pill
  objectName: home ? "overviewKeyboardBrightness" : "keyboardBrightness"
  property bool home: false
  property bool dragChanged: false
  readonly property string valueLabel: spectrum.brightness >= 0
      ? (home ? "Keyboard " : "") + Math.round(value) + " / 9"
      : "—"
  from: 0; to: 9; stepSize: 1; snapMode: Slider.SnapAlways
  height: 56; padding: 0
  enabled: spectrum.brightness >= 0 && !spectrum.busy
  Accessible.name: "Keyboard brightness"
  handle: Item { width: 0; height: 0 }
  Binding {
   target: pill; property: "value"; value: Math.max(0, spectrum.brightness)
   when: !pill.pressed && !pill.dragChanged
  }
  background: Rectangle {
   radius: height / 2
   color: window.tile
   border.width: pill.activeFocus ? 2 : 0
   border.color: window.accent
   Rectangle {
    id: fill
    width: Math.max(parent.height, pill.visualPosition * parent.width)
    height: parent.height
    radius: height / 2
    color: spectrum.brightness >= 0 ? window.selection : window.tile
   }
   GlyphIcon { x: 18; width: 22; height: 22; anchors.verticalCenter: parent.verticalCenter; glyph: "sun"; inkColor: spectrum.brightness >= 0 ? window.ink : window.faint }
   Txt {
    readonly property bool inside: fill.width - implicitWidth > 72
    x: (inside ? fill.width : parent.width) - width - 20
    anchors.verticalCenter: parent.verticalCenter
    text: pill.valueLabel
    color: spectrum.brightness >= 0 ? window.ink : window.faint
   }
  }
  onMoved: {
   if (pressed) dragChanged = true
   else spectrum.setBrightness(Math.round(value))
  }
  onPressedChanged: {
   if (!pressed && dragChanged) {
    const requested = Math.round(value)
    dragChanged = false
    spectrum.setBrightness(requested)
   }
  }
 }
 component QuickTile: Rectangle {
  id: quickTile
  property bool actionable: false
  signal activated()
  property string heading: ""; property string detail: window.pending; property string symbol: ""
  property bool highlighted: false
  property int destination: -1
  height: 76; antialiasing: true; radius: highlighted ? 38 : 24; color: highlighted ? window.accent : window.tile
  GlyphIcon { x: 18; y: 26; width: 24; height: 24; glyph: parent.symbol; inkColor: parent.highlighted ? window.primaryInk : window.ink }
  Txt { x: 54; y: 18; width: parent.width-66; text: parent.heading; color: parent.highlighted ? window.primaryInk : window.ink; font.weight: Font.DemiBold }
  Small { x: 54; y: 41; width: parent.width-66; text: parent.detail; elide: Text.ElideRight; color: parent.highlighted ? window.primaryInk : window.faint }
  Button {
   anchors.fill: parent
   visible: quickTile.actionable || quickTile.destination >= 0
   Accessible.name: parent.heading
   background: Rectangle {
    radius: parent.parent.radius
    color: parent.hovered ? "#18000000" : "transparent"
    border.width: parent.activeFocus ? 2 : 0
    border.color: window.ink
   }
   onClicked: {
    if (quickTile.actionable) quickTile.activated()
    else window.currentPage = quickTile.destination
   }
  }
 }
 Item {
  id: canvas
  property real zoom: Math.min(window.width/1280,window.height/800)
  width: window.width/zoom; height: window.height/zoom
  scale: zoom; transformOrigin: Item.TopLeft
  Item {
   id: navigation; objectName: "navigation"; width: 312; height: parent.height
   Txt { x: 28; y: 30; height: 56; text: "Ananke"; font.pixelSize: 40 }
   Repeater { model: window.pages
    Button {
     required property string modelData; required property int index
     x: 12; y: 104+index*68; width: 288; height: 64
     background: Rectangle { radius: 32; antialiasing: true; color: window.currentPage===parent.index ? window.selection : parent.hovered ? window.tile : "transparent"; border.width: parent.activeFocus ? 2 : 0; border.color: window.accent }
     contentItem: Item {
      Rectangle { x: 14; y: 14; width: 36; height: 36; radius: 18; color: window.currentPage===index ? window.accent : window.iconBg[index]
       GlyphIcon { anchors.centerIn: parent; width: 18; height: 18; glyph: window.symbols[index]; inkColor: window.currentPage===index ? window.primaryInk : window.iconInk[index] }
      }
      Txt { x: 66; y: 12; width: 214; height: 24; text: modelData; font.bold: window.currentPage===index }
      Small { x: 66; y: 36; width: 214; height: 20; text: window.notes[index] }
     }
     padding: 0; Accessible.name: modelData; onClicked: window.currentPage=index
    }
   }
   Button { x: 12; y: parent.height-76; width: 288; height: 64; text: "About this machine"
    padding: 0; Accessible.name: text
    background: Rectangle { radius: 32; antialiasing: true; color: parent.hovered ? window.tile : "transparent"; border.width: parent.activeFocus ? 2 : 0; border.color: window.accent }
    contentItem: Item {
     Rectangle { x: 14; y: 14; width: 36; height: 36; radius: 18; color: window.tile
      GlyphIcon { anchors.centerIn: parent; width: 18; height: 18; glyph: "chip"; inkColor: window.faint }
     }
     Txt { x: 66; y: 0; width: 214; height: 64; text: "About this machine" }
    }
    onClicked: about.open()
   }
  }
  Rectangle {
   id: panel; objectName: "mainPanel"
   x: 324; y: 12; width: canvas.width-336; height: canvas.height-24
   radius: 28; color: window.pane; antialiasing: true
   readonly property real iw: width-72
   readonly property real cw: (iw-12)/2
   Txt { x: 36; y: 28; height: 42; text: window.pages[window.currentPage]; visible: window.currentPage!==0; font.pixelSize: 32 }
   Small { anchors.bottom: parent.bottom; anchors.bottomMargin: 5; x: 36; width: parent.width-72; horizontalAlignment: Text.AlignRight; font.pixelSize: 10; text: window.isDemo ? "DEMO · simulated values" : "Ananke Linux · preview" }

   Loader {
    // Each page exists only while it is on screen: hidden pages and
    // the window in the tray hold no QML objects or canvases.
    anchors.fill: parent
    active: window.visible && window.currentPage === 0
    sourceComponent: Component {
   Item { anchors.fill: parent
    Small { x: 36; y: 32; font.pixelSize: 16; text: window.powerLabel+" · "+window.battery+"%" }
    Txt { x: 36; y: 65; width: panel.iw*0.6; height: 100; font.pixelSize: 72; color: window.accent; text: window.profileName }
    Row { x: parent.width-352; y: 105; spacing: 12
     Repeater { model: [[window.cpu+"°","CPU"],[(window.gpu==="—" ? "—" : window.gpu+"°"),"GPU"],[window.fan,"rpm"]]
      Column { required property var modelData; width: 96; Txt { width: parent.width; horizontalAlignment: Text.AlignRight; text: modelData[0]; font.pixelSize: 38 } Small { text: modelData[1]; anchors.right: parent.right } }
     }
    }
    Item { x: 36; y: 184; width: panel.iw; height: 160; property real cell: (width-24)/4
     QuickTile { width: parent.cell*2+8; heading: "Profile"; detail: window.profileName; symbol: "bolt"; highlighted: true; actionable: window.canCycleProfile; onActivated: window.cycleProfile() }
     QuickTile { x: (parent.cell+8)*2; width: parent.cell; heading: "Full speed"; symbol: "fan"
      highlighted: performanceControl.fanMode === 120
      detail: highlighted ? performanceControl.fanSeconds + " s" : window.fanDetail(120, false)
      actionable: performanceControl.fanMode === 120 || (window.canForceFans && performanceControl.fanMode === 0)
      onActivated: window.useFanMode(120) }
     QuickTile { x: (parent.cell+8)*3; width: parent.cell; heading: "Dust clean"; symbol: "refresh"
      highlighted: performanceControl.fanMode === 30
      detail: highlighted ? performanceControl.fanSeconds + " s" : window.fanDetail(30, false)
      actionable: performanceControl.fanMode === 30 || (window.canForceFans && performanceControl.fanMode === 0)
      onActivated: window.useFanMode(30) }
     Repeater { model: [["Refresh","monitor"],["Overdrive","plus"],["Win key","lock"],["Lighting","keyboard"]]
      QuickTile { required property var modelData; required property int index; x: index*(parent.cell+8); y: 84; width: parent.cell; heading: index===0 && window.panelMode.refreshRate ? window.panelRefresh : modelData[0]; symbol: modelData[1]; highlighted: window.isDemo && index===0; actionable: index === 3 ? spectrum.slot > 0 && !spectrum.busy : index === 0 && window.canPreviewRefresh && !displayInfo.changeBusy; onActivated: {
       if (index === 0) window.toggleRefresh()
       else if (index === 3) spectrum.selectSlot(spectrum.slot % 6 + 1)
      } detail: index === 3 ? (spectrum.slot > 0 ? "Slot " + spectrum.slot + " / 6" : "Unavailable") : window.isDemo ? ["High","Not available","Unlocked"][index] : index === 0 && window.panelResolution ? window.panelResolution + " · KDE" : "Unavailable" }
     }
    }
    KeyBrightness { x: 36; y: 364; width: panel.iw; home: true }
    Small { x: 36; y: 423; width: panel.iw; text: spectrum.status }
    Column { x: 36; y: 440; width: panel.iw; spacing: 2
     Setting { width: parent.width; heading: "Graphics mode"; detail: window.isDemo ? "Hybrid · AMD Radeon 780M" : window.graphicsSummary; destination: 4 }
     Setting { width: parent.width; heading: "Power limits"; detail: window.isDemo ? "CPU sustained 65 W · RTX cTGP 60 W" : window.firmwarePowerSummary; destination: 1 }
     Setting { width: parent.width; heading: "Power draw"; detail: "Measured by the AMD SoC (CPU included), the RTX and the battery"
               trailing: "SoC " + window.socPower + " · RTX " + window.nvidiaPower + " · Battery " + window.batteryPower }
     Setting { width: parent.width; heading: "Battery"; detail: window.powerLabel+" · "+window.battery+"% · "+window.batteryDetail; destination: 4 }
    }
   }
    }
   }
   Loader {
    anchors.fill: parent
    active: window.visible && window.currentPage === 1
    sourceComponent: Component {
   Item {
    id: performancePage
    anchors.fill: parent
    readonly property bool onMains: window.reading("Alimentazione esterna") === "online"
    readonly property bool canEdit: !window.isDemo && window.snapshotData.profile === "custom" && onMains
    property var draft: ({})
    property var expected: ({})
    readonly property bool hasDraft: Object.keys(draft).length > 0
    // The service refuses a sustained limit above the boost limit; say so
    // here rather than after the authorization prompt.
    function planned(id) {
     if (draft[id] !== undefined) return draft[id]
     const limit = window.firmwareLimit(id)
     return limit ? limit.current : null
    }
    readonly property bool boostOrderValid: {
     const sustained = planned("ppt_pl1_spl"), boost = planned("ppt_pl2_sppt")
     return sustained === null || boost === null || sustained <= boost
    }
    onCanEditChanged: if (!canEdit) clear()
    function clear() { draft = ({}); expected = ({}) }
    function stage(id, value) {
     const limit = window.firmwareLimit(id)
     if (!canEdit || !limit || limit.current === null) return
     const edited = Object.assign({}, draft)
     const before = Object.assign({}, expected)
     if (value === limit.current) { delete edited[id]; delete before[id] }
     else {
      if (before[id] === undefined) before[id] = limit.current
      edited[id] = value
     }
     draft = edited
     expected = before
    }
    function stageFactory() {
     clear()
     for (const id of ["ppt_pl1_spl", "ppt_pl2_sppt", "cpu_temp", "gpu_temp"]) {
      const limit = window.firmwareLimit(id)
      if (limit && limit.factory !== null) stage(id, limit.factory)
     }
    }
    function canSelect(model) {
     if (window.isDemo || performanceControl.busy || powerProfiles.busy || powerProfiles.held ||
         !(window.snapshotData.profileChoices || []).includes(model.firmware) ||
         window.snapshotData.profile === model.firmware) return false
     if (["max-power", "custom", "performance"].includes(model.firmware) && !onMains) return false
     if (model.id.length === 0 || powerProfiles.active === model.id) return true
     return window.canSelectProfile(model.id)
    }
    function select(model) {
     if (model.id.length === 0 || powerProfiles.active === model.id)
      performanceControl.select(window.snapshotData.profile, model.firmware)
     else powerProfiles.select(model.id)
    }
    Connections {
     target: performanceControl
     function onLimitsApplied() { performancePage.clear() }
    }
    Row { x: 36; y: 92; spacing: 8
     Repeater {
      model: [
       {name: "Quiet", id: "power-saver", firmware: "low-power"},
       {name: "Balanced", id: "balanced", firmware: "balanced"},
       {name: "Performance", id: "performance", firmware: "performance"},
       {name: "Extreme", id: "", firmware: "max-power"},
       {name: "Custom", id: "", firmware: "custom"}
      ]
      Chip {
       required property var modelData
       width: (panel.iw-32)/5; height: 56; text: modelData.name
       selected: window.profileName === modelData.name
       showSelectionMark: true
       available: performancePage.canSelect(modelData)
       onClicked: performancePage.select(modelData)
      }
     }
    }
    Card { x: 36; y: 168; width: panel.cw; height: panel.height-264; heading: "CPU"
     Small { x: parent.width-170; y: 24; text: "Ryzen 7 260" }
     Column { x: 24; y: 66; width: parent.width-48; spacing: 14
      FirmwareMeter { page: performancePage; width: parent.width; heading: "Sustained power"; limitId: "ppt_pl1_spl"; demoValue: 65; demoMin: 40; demoMax: 90 }
      FirmwareMeter { page: performancePage; width: parent.width; heading: "Short boost"; limitId: "ppt_pl2_sppt"; demoValue: 85; demoMin: 45; demoMax: 100 }
      FirmwareMeter { page: performancePage; width: parent.width; heading: "Temperature limit"; limitId: "cpu_temp"; demoValue: 100; demoMin: 85; demoMax: 100; unit: "°C" }
     }
    }
    Card { x: 48+panel.cw; y: 168; width: panel.cw; height: panel.height-264; heading: "GPU"
     Small { x: parent.width-170; y: 24; text: "RTX 5060 Laptop" }
     Txt { x: 24; y: 66; text: "Power (cTGP)" }
     Options { x: 24; y: 94; visible: window.isDemo; items: ["50 W","60 W","80 W","90 W"]; selected: window.isDemo ? 1 : -1 }
     Small { x: 24; y: 104; visible: !window.isDemo; text: window.reading("gpu_nv_ctgp") === "—" ? "Unavailable" : window.reading("gpu_nv_ctgp") + " W" }
     Txt { x: 24; y: 184; text: "Dynamic boost (PPAB)" }
     Small { x: 24; y: 224; visible: !window.isDemo; text: window.reading("gpu_nv_ppab") === "—" ? "Unavailable" : window.reading("gpu_nv_ppab") + " W" }
     Options { x: 24; y: 212; visible: window.isDemo; items: ["Off","10 W","15 W"]; selected: window.isDemo ? 2 : -1 }
     FirmwareMeter { page: performancePage; x: 24; y: 270; width: parent.width-48; heading: "Temperature limit"; limitId: "gpu_temp"; unit: "°C"; demoValue: 87; demoMin: 75; demoMax: 87 }
    }
    Small {
     x: 36; y: parent.height-72; width: panel.iw-420; height: 48; wrapMode: Text.WordWrap
     text: performancePage.canEdit && !performancePage.boostOrderValid
           ? "Sustained power cannot be higher than short boost."
           : performanceControl.status || (performancePage.canEdit
           ? "Review the limits, then apply them to Custom." : "Select Custom on mains to edit supported limits.")
    }
    Chip {
     x: parent.width-428; y: parent.height-76; width: 180; height: 48
     text: "Factory values"; available: performancePage.canEdit && !performanceControl.busy
     onClicked: performancePage.stageFactory()
    }
    Chip {
     x: parent.width-236; y: parent.height-76; width: 200; height: 48; text: "Apply to Custom"
     available: performancePage.canEdit && performancePage.hasDraft && performancePage.boostOrderValid &&
                !performanceControl.busy
     selected: available
     onClicked: performanceControl.apply(performancePage.expected, performancePage.draft)
    }
   }
    }
   }
   Loader {
    anchors.fill: parent
    active: window.visible && window.currentPage === 2
    sourceComponent: Component {
   Item {
    id: fansPage
    objectName: "fansPage"
    property int chartMode: window.fansChartMode
    onChartModeChanged: window.fansChartMode = chartMode
    function targetText(id) {
     const value = window.reading("lenovo_wmi_other / fan" + id + "_target", "")
     return window.isDemo || value === "0" ? "Automatic" : value ? "Target " + value + " rpm" : ""
    }
    Card { x: 36; y: 92; width: panel.iw*0.63; height: panel.height-120; heading: "Fan telemetry"
     Options {
      x: parent.width-272; y: 14; width: 248
      items: ["Fan RPM", "Temperature"]; buttonWidth: (width-spacing)/2
      selected: fansPage.chartMode; interactive: true; showSelectionMark: true
      onChosen: index => fansPage.chartMode = index
     }
     Rectangle { x: 24; y: 76; width: parent.width-48; height: parent.height-170; color: "transparent"
      Item {
       id: thermalChart
       anchors.fill: parent
       readonly property var samples: window.isDemo
          ? Array.from({length: 25}, (_, i) => ({
             time: i*5000,
             fan1: i > 20 ? 0 : 1800+Math.round(Math.sin(i*.32)*500),
             fan2: i > 20 ? 0 : 1400+Math.round(Math.sin(i*.32+1)*400),
             cpu: i > 20 ? 46 : 60+Math.sin(i*.32)*10,
             radeon: i > 20 ? 42 : 50+Math.sin(i*.32+1)*5,
             nvidia: i > 20 ? 43 : 51+Math.sin(i*.32+1)*5
          })) : backend.thermalHistory || []
       readonly property bool temperatures: fansPage.chartMode === 1
       readonly property var series: temperatures
          ? [{field:"cpu", label:"CPU", color:window.accent},
             {field:"radeon", label:"Radeon", color:secondInk},
             {field:"nvidia", label:"RTX", color:thirdInk}]
          : [{field:"fan1", label:"CPU fan", color:window.accent},
             {field:"fan2", label:"GPU fan", color:secondInk}]
       readonly property color secondInk: window.lightTheme ? "#884158" : window.iconInk[6]
       readonly property color thirdInk: window.lightTheme ? "#204a82" : window.iconInk[7]
       readonly property int ceiling: {
        let maximum = temperatures ? 100 : 5000
        for (const sample of samples)
         for (const item of series) if (typeof sample[item.field] === "number") maximum = Math.max(maximum, sample[item.field])
        return temperatures ? Math.ceil(maximum/20)*20 : Math.ceil(maximum/1000)*1000
       }
       readonly property bool hasData: samples.some(sample => series.some(item => typeof sample[item.field] === "number"))
       Row {
        x: 44; spacing: 16
        Repeater {
         model: thermalChart.series
         Small { required property var modelData; text: modelData.label; color: modelData.color }
        }
       }
       Item {
        x: 44; y: 40; width: parent.width-52; height: parent.height-78
        Repeater {
         model: 5
         Item {
          required property int index
          y: index*(parent.height-1)/4; width: parent.width
          Rectangle { width: parent.width; height: 1; color: window.tile }
          Small {
           anchors.right: parent.left; anchors.rightMargin: 8; y: -8
           text: Math.round(thermalChart.ceiling*(1-parent.index/4)).toString()
          }
         }
        }
        Canvas {
         anchors.fill: parent
         property var readings: thermalChart.samples
         property var traces: thermalChart.series
         property int maximum: thermalChart.ceiling
         onReadingsChanged: requestPaint()
         onTracesChanged: requestPaint()
         onMaximumChanged: requestPaint()
         onPaint: {
          const ctx = getContext("2d")
          ctx.clearRect(0, 0, width, height)
          if (!readings.length) return
          const newest = readings[readings.length-1].time
          for (const trace of traces) {
           ctx.strokeStyle = trace.color
           ctx.fillStyle = trace.color
           ctx.lineWidth = 2
           let previous = null
           for (const sample of readings) {
            const value = sample[trace.field]
            if (typeof value !== "number" || !Number.isFinite(value)) { previous = null; continue }
            const x = 2 + (width-4)*(1-(newest-sample.time)/120000)
            const y = 2 + (height-4)*(1-Math.max(0, value)/maximum)
            if (previous && sample.time-previous.time <= 12000) {
             ctx.beginPath(); ctx.moveTo(previous.x, previous.y); ctx.lineTo(x, y); ctx.stroke()
            }
            ctx.beginPath(); ctx.arc(x, y, 2.1, 0, Math.PI*2); ctx.fill()
            previous = {x: x, y: y, time: sample.time}
           }
          }
         }
        }
        Small { anchors.centerIn: parent; visible: !thermalChart.hasData; text: "Waiting for sensor readings" }
        Small { anchors.top: parent.bottom; anchors.topMargin: 8; text: "−2 min" }
        Small { anchors.top: parent.bottom; anchors.topMargin: 8; anchors.right: parent.right; text: "Now" }
       }
       Small { x: 10; y: 11; text: thermalChart.temperatures ? "°C" : "rpm" }
      }
     }
     Small { x: 24; y: parent.height-65; width: parent.width-48; text: "Firmware curve editing unavailable on this driver" }
    }
    Card { x: 48+panel.iw*0.63; y: 92; width: panel.iw*0.37-12; height: 164; heading: "Right now"
     WavyBar { x: 24; y: 58; width: parent.width-48; caption: "CPU fan"; note: fansPage.targetText(1); rpm: window.fan }
     WavyBar { x: 24; y: 108; width: parent.width-48; caption: "GPU fan"; note: fansPage.targetText(2)
               rpm: window.isDemo ? "0" : window.reading("lenovo_wmi_other / fan2_input") }
    }
    Column { x: 48+panel.iw*0.63; y: 268; width: panel.iw*0.37-12; spacing: 2
     ToggleRow {
      width: parent.width; heading: "Full speed"
      detail: reportedState ? performanceControl.fanSeconds + " s remaining" : window.fanDetail(120, true)
      reportedState: performanceControl.fanMode === 120 ? 1 : 0
      actionable: reportedState === 1 || (window.canForceFans && performanceControl.fanMode === 0)
      onActivated: window.useFanMode(120)
     }
     ToggleRow {
      width: parent.width; heading: "Dust cleaning"
      detail: reportedState ? performanceControl.fanSeconds + " s remaining" : window.fanDetail(30, true)
      reportedState: performanceControl.fanMode === 30 ? 1 : 0
      actionable: reportedState === 1 || (window.canForceFans && performanceControl.fanMode === 0)
      onActivated: window.useFanMode(30)
     }
     Small { width: parent.width; wrapMode: Text.WordWrap; text: performanceControl.status; visible: text.length > 0 }
    }
   }
    }
   }

   Loader {
    anchors.fill: parent
    active: window.visible && window.currentPage === 3
    sourceComponent: Component {
   Item {
    id: keyboardPage
    anchors.fill: parent
    property int effect: window.isDemo ? 2 : -1
    property int speed: 1
    property int direction: 1
    property int preset: window.isDemo ? 12 : -1

    Dialogs.FileDialog {
     id: lightingImport
     title: "Import keyboard lighting"
     nameFilters: ["Ananke lighting (*.ananke)", "All files (*)"]
     onAccepted: spectrum.importProfiles(selectedFile)
    }
    Dialogs.FileDialog {
     id: lightingExport
     title: "Export keyboard lighting"
     fileMode: Dialogs.FileDialog.SaveFile
     nameFilters: ["Ananke lighting (*.ananke)"]
     defaultSuffix: "ananke"
     onAccepted: spectrum.exportProfiles(selectedFile)
    }
    Row {
     anchors.right: parent.right; anchors.rightMargin: 36
     y: 28; spacing: 8
     Repeater {
      model: ["Import", "Export"]
      Button {
       required property string modelData
       width: 108; height: 40
       enabled: !window.isDemo && spectrum.slot > 0 && !spectrum.busy
       onClicked: {
        if (modelData === "Import") lightingImport.open()
        else lightingExport.open()
       }
       text: modelData
       background: Rectangle { radius: 20; color: "transparent"; border.color: Qt.alpha(window.faint, 0.52) }
       contentItem: Txt { text: parent.text; color: window.faint; horizontalAlignment: Text.AlignHCenter; font.weight: Font.DemiBold }
      }
     }
    }
    Card { x: 36; y: 92; width: panel.iw; height: 196
     Rectangle {
      id: keyDeck
      anchors.fill: parent
      anchors.margins: 18
      radius: 8
      color: "#12131a"
      border.color: "#2a2d3c"
      readonly property real gap: 3.5
      readonly property real unitWidth: (width - 28 - gap * 18.5) / 19.5
      readonly property real rowHeight: (height - 24 - gap * 5) / 6
      Column {
       x: 14; y: 12; spacing: keyDeck.gap
       Repeater {
        model: Lighting.keys
        Row {
         id: keyRow
         required property var modelData
         required property int index
         spacing: keyDeck.gap
         Repeater {
          model: keyRow.modelData
          Rectangle {
           id: keycap
           required property var modelData
           width: modelData[1] * keyDeck.unitWidth + (modelData[1] - 1) * keyDeck.gap
           height: keyDeck.rowHeight
           radius: 8
           antialiasing: true
           readonly property var rgb: Lighting.keyColor(keyboardPage.effect, keyboardPage.preset,
                 (x + keyRow.x + 14) / keyDeck.width, keyRow.index)
           color: Qt.rgba(rgb[0]/255, rgb[1]/255, rgb[2]/255, 1)
           Txt {
            anchors.fill: parent
            anchors.margins: 2
            text: keycap.modelData[0]
            horizontalAlignment: Text.AlignHCenter
            font.pixelSize: keycap.height * 0.42
            minimumPixelSize: 5
            fontSizeMode: Text.Fit
            font.weight: Font.DemiBold
            color: keyboardPage.effect === 12 ? "#c3bdbe"
                 : keycap.rgb[0]*0.299 + keycap.rgb[1]*0.587 + keycap.rgb[2]*0.114 > 140 ? "#191923" : "#ebebf2"
           }
          }
         }
        }
       }
      }
     }
    }
    Card {
     id: effectLibrary
     x: 36; y: 302; width: panel.iw*0.56; height: panel.height-330

     GridView {
      id: effectGrid
      x: 20; y: 18; width: parent.width-40; height: Math.max(67, parent.height-224)
      model: Lighting.names
      clip: true
      cellWidth: width / 2; cellHeight: 59
      boundsBehavior: Flickable.StopAtBounds
      ScrollBar.vertical: ScrollBar { }
      delegate: Button {
       id: effectTile
       required property int index
       required property string modelData
       objectName: "keyboardEffect" + index
       readonly property bool selected: keyboardPage.effect === index
       readonly property int previewPreset: selected ? keyboardPage.preset : Lighting.defaults[index]
       readonly property int previewDirection: selected ? keyboardPage.direction : index === 8 ? 3 : 1
       readonly property int previewSpeed: selected ? keyboardPage.speed : 1
       width: effectGrid.cellWidth - 8; height: 51
       hoverEnabled: true
       Accessible.name: modelData
       onClicked: {
        if (selected) return
        keyboardPage.effect = index
        keyboardPage.speed = 1
        keyboardPage.direction = index === 8 ? 3 : 1
        keyboardPage.preset = Lighting.defaults[index]
       }
       background: Rectangle {
        radius: 14; antialiasing: true
        color: effectTile.selected ? window.selection : effectTile.hovered ? window.tile : window.card
        border.width: effectTile.selected || effectTile.activeFocus ? 1.5 : 1
        border.color: effectTile.selected || effectTile.activeFocus ? window.accent : Qt.alpha(window.faint, 0.10)
       }
       contentItem: Item {
        Canvas {
         id: thumbnail
         objectName: "keyboardEffectThumbnail"
         x: 3; width: 58; height: 36
         anchors.verticalCenter: parent.verticalCenter
         property real phase: 0.3
         onPhaseChanged: requestPaint()
         Connections {
          target: effectTile
          function onPreviewPresetChanged() { thumbnail.requestPaint() }
          function onPreviewDirectionChanged() { thumbnail.requestPaint() }
         }
         onPaint: {
          const ctx = getContext("2d")
          ctx.clearRect(0, 0, width, height)
          ctx.fillStyle = "#110e0c"
          ctx.beginPath()
          ctx.roundedRect(0, 0, width, height, 6, 6)
          ctx.fill()
          const gap = 1.5, pad = 3
          const kw = (width - 2*pad - 8*gap) / 9
          const kh = (height - 2*pad - 2*gap) / 3
          for (let row=0; row<3; ++row) {
           for (let col=0; col<9; ++col) {
            const c = Lighting.led(effectTile.index, effectTile.previewPreset, effectTile.previewDirection,
                  (col+0.5)/9, (row+0.5)/3, phase, col, row, width/height)
            ctx.fillStyle = Qt.rgba(c[0], c[1], c[2], 1)
            ctx.fillRect(pad + col * (kw + gap), pad + row * (kh + gap), kw, kh)
           }
          }
         }
         NumberAnimation on phase {
          id: playback
          running: false
          from: 0; to: 2
          duration: 2 * Lighting.period(effectTile.previewSpeed)
          onFinished: thumbnail.phase = 0.3
         }
        }
        Txt {
         x: 76; width: parent.width - 76; anchors.verticalCenter: parent.verticalCenter
         text: effectTile.modelData; font.weight: Font.DemiBold
        }
       }
       onHoveredChanged: {
        if (hovered && index !== 6 && index !== 12) playback.restart()
        else {
         playback.stop()
         thumbnail.phase = 0.3
        }
       }
      }
     }

     Column {
      x: 22; y: effectGrid.y + effectGrid.height + 12; width: parent.width-44
      spacing: 6
      Item {
       width: parent.width; height: 38
       Small { text: "Speed"; anchors.verticalCenter: parent.verticalCenter }
       Options {
        x: 83; items: ["Slow","Medium","Fast"]
        showSelectionMark: true
        interactive: Lighting.hasSpeed(keyboardPage.effect)
        selected: interactive ? keyboardPage.speed : -1
        onChosen: index => keyboardPage.speed = index
       }
      }
      Item {
       width: parent.width; height: 38
       Small { text: "Direction"; anchors.verticalCenter: parent.verticalCenter }
       Options {
        x: 83; items: ["←","→","↑","↓"]; buttonWidth: Math.min(54, (parent.width-109)/4)
        showSelectionMark: false
        interactive: Lighting.hasDirection(keyboardPage.effect)
        selected: interactive ? keyboardPage.direction : -1
        onChosen: index => keyboardPage.direction = index
       }
      }
      Item {
       width: parent.width; height: 38
       Small { text: "Colours"; anchors.verticalCenter: parent.verticalCenter }
       Row {
        x: 83; width: parent.width-x; spacing: 2
        Repeater {
         model: Lighting.presets
         Button {
          id: swatch
          required property var modelData
          required property int index
          width: (parent.width - 24) / 13; height: 38; padding: 2
          enabled: keyboardPage.effect >= 0 && Lighting.defaults[keyboardPage.effect] >= 0
          Accessible.name: Lighting.presetNames[index]
          ToolTip.text: Accessible.name
          ToolTip.visible: hovered
          onClicked: keyboardPage.preset = index
          background: Item { }
          contentItem: Canvas {
           onPaint: {
            const ctx = getContext("2d")
            ctx.clearRect(0, 0, width, height)
            const colours = swatch.modelData.length ? swatch.modelData : Lighting.rainbow
            const radius = Math.min(width, height) * 0.47
            for (let i=0; i<colours.length; ++i) {
             const c = Lighting.rgb(colours[i])
             ctx.fillStyle = Qt.rgba(c[0]/255, c[1]/255, c[2]/255, 1)
             ctx.beginPath()
             ctx.moveTo(width/2, height/2)
             ctx.arc(width/2, height/2, radius, 2*Math.PI*i/colours.length, 2*Math.PI*(i+1)/colours.length)
             ctx.closePath()
             ctx.fill()
            }
           }
          }
          Rectangle {
           anchors.centerIn: parent
           width: Math.min(parent.width, parent.height)
           height: width
           radius: width/2
           color: "transparent"
           border.width: 1.5; border.color: window.accent
           visible: keyboardPage.preset === swatch.index || swatch.activeFocus
          }
         }
        }
       }
      }
     }
     Chip {
      anchors.right: parent.right; anchors.rightMargin: 20
      anchors.bottom: parent.bottom; anchors.bottomMargin: 15
      width: 200; height: 45
      text: keyboardPage.effect < 0 ? "Choose an effect" : "Write to slot " + (spectrum.slot > 0 ? spectrum.slot : "—")
      available: !window.isDemo && keyboardPage.effect >= 0 && spectrum.slot > 0 && !spectrum.busy
      selected: available
      onClicked: {
       const effect = keyboardPage.effect
       const colors = keyboardPage.preset >= 0 ? Lighting.presets[keyboardPage.preset] : []
       const mode = keyboardPage.preset < 0 ? 0 : colors.length ? 2 : 1
       spectrum.writeEffect(spectrum.slot, Lighting.codes[effect],
                            Lighting.hasSpeed(effect) ? keyboardPage.speed + 1 : 0,
                            [3, 4, 1, 2][keyboardPage.direction], mode, colors)
      }
     }
    }
    Column { x: 48+panel.iw*0.56; y: 302; width: panel.iw*0.44-12; spacing: 10
     Options {
      width: parent.width
      items: ["1","2","3","4","5","6"]
      buttonWidth: (width - 5 * spacing) / 6
      selected: spectrum.slot - 1
      interactive: spectrum.slot > 0 && !spectrum.busy
      showSelectionMark: true
      onChosen: index => spectrum.selectSlot(index + 1)
     }
     KeyBrightness { width: parent.width }
     ToggleRow { width: parent.width; heading: "Windows key lock"; detail: "Unavailable through the Lenovo Linux driver" }
     ToggleRow { width: parent.width; heading: "Touchpad lock"; detail: "Fn+F10"; reportedState: inputControls.touchpadLock
      actionable: !window.isDemo && !inputControls.busy && reportedState >= 0; onActivated: inputControls.toggleTouchpad() }
     ToggleRow { width: parent.width; heading: "Microphone"; detail: "Fn+F4 · every microphone at once"; reportedState: inputControls.microphone
      actionable: !window.isDemo && !inputControls.busy && reportedState >= 0; onActivated: inputControls.toggleMicrophone() }
     ToggleRow {
      width: parent.width
      heading: "Fn Lock"; detail: reportedState < 0 ? "Unavailable" : "Fn+Esc"
      reportedState: inputControls.fnLock
      actionable: !window.isDemo && !inputControls.busy && reportedState >= 0
      onActivated: inputControls.toggleFnLock()
     }
     Small { width: parent.width; text: spectrum.status || inputControls.status; visible: text.length > 0 }
    }
   }
    }
   }
Loader {
 anchors.fill: parent
 active: window.visible && window.currentPage === 4
 sourceComponent: Component {
Item { anchors.fill: parent
Card { x: 36; y: 92; width: panel.cw; height: 296; heading: "Graphics mode"
Options { x: 24; y: 64; items: ["Hybrid","iGPU only","Auto"] }
Small { x: 24; y: 113; width: parent.width-48; text: "Firmware mode is configured in UEFI" }
Column {
 x: 12; y: 139; width: parent.width-24; spacing: 2
 Repeater {
  model: window.graphicsDevices.slice(0, 2)
  Setting {
   required property var modelData
   width: parent.width; height: 58
   heading: modelData.primary ? "Desktop GPU" : "Offload GPU"
   detail: modelData.name
   trailing: ""
  }
 }
}
Chip {
 anchors.right: parent.right; anchors.rightMargin: 20; y: 14; height: 36; text: "Steam GPU options"
 available: window.isDemo || window.graphicsDevices.some(device => device.option)
 onClicked: {
  steamGpu.deviceIndex = 0
  copyGpu.text = "Copy"
  steamGpu.open()
 }
}
Dialog {
 id: steamGpu
 title: "GPU for a Steam game"
 width: Math.min(560, window.width-40)
 anchors.centerIn: Overlay.overlay
 modal: true
 standardButtons: Dialog.Close
 property int deviceIndex: 0
 readonly property var devices: window.isDemo ? [
  {name: "AMD Radeon 780M", option: "DRI_PRIME=1 %command%"},
  {name: "NVIDIA GeForce RTX 5060 Laptop GPU", option: "__NV_PRIME_RENDER_OFFLOAD=1 __GLX_VENDOR_LIBRARY_NAME=nvidia %command%"}
 ] : window.graphicsDevices.filter(device => device.option)
 contentItem: ColumnLayout {
  spacing: 12
  Picker {
   Layout.fillWidth: true
   Accessible.name: "Graphics device"
   model: steamGpu.devices
   textRole: "name"
   currentIndex: steamGpu.deviceIndex
   onActivated: index => { steamGpu.deviceIndex = index; copyGpu.text = "Copy" }
  }
  Small {
   Layout.fillWidth: true; wrapMode: Text.WordWrap
   text: "Steam → Game properties → Launch options"
  }
  RowLayout {
   Layout.fillWidth: true
   TextField {
    id: steamGpuOption
    Layout.fillWidth: true
    readOnly: true; selectByMouse: true
    Accessible.name: "Steam GPU launch option"
    text: steamGpu.devices[steamGpu.deviceIndex]?.option || ""
   }
   Chip {
    id: copyGpu
    text: "Copy"; available: steamGpuOption.text !== ""
    onClicked: {
     steamGpuOption.selectAll()
     steamGpuOption.copy()
     text = "Copied"
    }
   }
  }
 }
}
}
Card { x: 48+panel.cw; y: 92; width: panel.cw; height: 296; heading: "Screen"
Setting {
 id: refreshRow
 x: 12; y: 58; width: parent.width-24; height: 60
 heading: "Refresh rate"
 // Windows shows the panel's rates as a row of choices. A panel with more
 // rates than fit keeps the menu.
 readonly property var rates: (window.panelMode.refreshRates || []).slice().sort((a, b) => a - b)
 readonly property bool asChoices: rates.length >= 2 && rates.length <= 4
 trailing: asChoices || window.canPreviewRefresh ? "" : window.panelRefresh
 reserve: asChoices ? refreshChoices.width + 34 : 0
 detail: displayInfo.changeStatus || (window.panelResolution
         ? (asChoices ? window.panelResolution + " · lower saves battery"
                      : window.panelResolution + " · " + rates.map(window.formatHz).join(" / ") + " Hz")
         : "Internal display unavailable")
 Row {
  id: refreshChoices
  objectName: "refreshChoices"
  visible: refreshRow.asChoices
  spacing: 6
  anchors.right: parent.right; anchors.rightMargin: 16
  anchors.verticalCenter: parent.verticalCenter
  Repeater {
   model: refreshRow.asChoices ? refreshRow.rates : []
   Chip {
    required property real modelData
    height: 36; implicitWidth: Math.max(72, contentItem.implicitWidth + 24)
    text: window.formatHz(modelData) + " Hz"
    selected: Math.abs(modelData - window.panelMode.refreshRate) < 0.1
    showSelectionMark: true
    available: window.canPreviewRefresh && !displayInfo.changeBusy
               && (window.panelMode.switchRates || []).indexOf(modelData) >= 0
    Accessible.name: "Refresh rate " + text
    onClicked: displayInfo.requestRefreshRate(modelData)
   }
  }
 }
 Chip {
  id: refreshControl
  objectName: "refreshControl"
  visible: window.canPreviewRefresh && !refreshRow.asChoices
  available: !displayInfo.changeBusy
  width: 106; height: 34
  anchors.right: parent.right; anchors.rightMargin: 16
  anchors.verticalCenter: parent.verticalCenter
  text: window.panelRefresh + " ▾"
  Accessible.name: "Change refresh rate"
  onClicked: refreshMenu.open()
  Menu {
   id: refreshMenu
   y: refreshControl.height
   Instantiator {
    model: window.panelMode.switchRates || []
    delegate: MenuItem {
     required property real modelData
     text: window.formatHz(modelData) + " Hz"
     onTriggered: displayInfo.requestRefreshRate(modelData)
    }
    onObjectAdded: function(index, object) { refreshMenu.insertItem(index, object) }
    onObjectRemoved: function(index, object) { refreshMenu.removeItem(object) }
   }
  }
 }
}
ToggleRow { x: 12; y: 120; width: parent.width-24; height: 60; heading: "Overdrive" }
Item {
 id: brightnessRow
 x: 24; y: 199; width: parent.width-48; height: 84
 readonly property int level: window.isDemo ? 95 : screenBrightness.percent
 readonly property string rawLevel: window.reading("Luminosità display")
 Txt { text: "Screen brightness" }
 Txt {
  anchors.right: parent.right
  text: slider.pressed ? Math.round(slider.value) + "%" : brightnessRow.level >= 0 ? brightnessRow.level + "%" :
        brightnessRow.rawLevel !== "—" ? brightnessRow.rawLevel + "%" : "—"
 }
 ESlider {
  id: slider
  objectName: "screenBrightnessControl"
  y: 28; width: parent.width
  from: 5; to: 100; stepSize: 1
  visible: parent.level >= 0
  enabled: !window.isDemo && !screenBrightness.busy
  Accessible.name: "Internal screen brightness"
  property bool movedWhilePressed: false
  Binding { target: slider; property: "value"; value: Math.max(5, slider.parent.level); when: !slider.pressed && !slider.movedWhilePressed }
  onMoved: {
   if (pressed) movedWhilePressed = true
   else screenBrightness.setPercent(Math.round(value))
  }
  onPressedChanged: {
   if (!pressed && movedWhilePressed) {
    const requested = Math.round(value)
    movedWhilePressed = false
    screenBrightness.setPercent(requested)
   }
  }
 }
 Small {
  y: 63; width: parent.width
  text: screenBrightness.busy ? "Reading back from KDE…" :
        screenBrightness.status || (parent.level < 0 ? "Control unavailable" : "")
 }
}
}
Card { x: 36; y: 400; width: panel.cw; height: panel.height-428; heading: "Battery"
BatteryGauge {
 x: 24; y: 62; width: 54; height: 88
 percent: Number(window.battery)
 charging: window.isDemo || window.reading("Stato batteria") === "Charging"
}
Txt { x: 98; y: 66; text: window.battery+"%"; font.pixelSize: 46 }
Small { x: 98; y: 122; width: parent.width-122; text: [window.powerLabel, window.reading("Stato batteria"), window.batteryPower].filter(part => part && part !== "—").join(" · ") }
Small { x: 24; y: 156; width: parent.width-48; text: window.batteryDetail }
Small { x: 24; y: 176; width: parent.width-48; text: backend.chargeStatus }
ChargeModeRow {
 x: 12; y: 196; width: parent.width-24; height: 60
 heading: "Conservation"
 controlName: "conservationControl"
 readingName: "Conservazione batteria"
 otherReading: "Carica rapida"
 otherLabel: "rapid charge"
 actionable: backend.canChangeConservation
 onActivated: backend.setConservation(reportedState === 0)
}
ChargeModeRow {
 x: 12; y: 258; width: parent.width-24; height: 60
 heading: "Rapid charge"
 controlName: "rapidChargeControl"
 readingName: "Carica rapida"
 otherReading: "Conservazione batteria"
 otherLabel: "conservation"
 actionable: backend.canChangeRapidCharge
 onActivated: backend.setRapidCharge(reportedState === 0)
}
}
Card { x: 48+panel.cw; y: 400; width: panel.cw; height: panel.height-428; heading: "RTX 5060 Laptop"
Column {
 x: 12; y: 58; width: parent.width-24; spacing: 2
 id: rtxColumn
 readonly property var rtx: systemHealth.rtx || ({})
 readonly property bool measured: rtx.access === "read"
 function value(key, unit, digits) {
  return measured && rtx[key] !== undefined ? Number(rtx[key]).toFixed(digits) + " " + unit : "—"
 }
 Setting {
  width: parent.width; height: 58; trailing: ""
  heading: "Runtime power"
  detail: {
   const access = parent.rtx.access
   if (window.isDemo) return "suspended"
   if (access === "asleep") return "Asleep, nothing read"
   if (access === "letSleep") return "Awake, not read so it can sleep"
   if (access === "read") return "Awake · read with nvidia-smi"
   return window.reading("NVIDIA runtime power")
  }
 }
 Setting { width: parent.width; height: 58; heading: "Temperature"; detail: parent.measured ? parent.value("temperature", "°C", 0) : window.withUnit(window.gpu,"°C"); trailing: "" }
 Setting { width: parent.width; height: 58; heading: "Load and clock"; trailing: ""
           detail: parent.measured ? parent.value("load", "%", 0) + " · " + parent.value("clock", "MHz", 0) : "—" }
 Setting { width: parent.width; height: 58; heading: "Power draw"; trailing: ""
           detail: parent.measured ? parent.value("power", "W", 1) : window.nvidiaPower }
}
}
}
 }
}
Loader {
 anchors.fill: parent
 active: window.visible && window.currentPage === 5
 sourceComponent: Component {
Item { anchors.fill: parent
Card { x: 36; y: 92; width: panel.cw; height: 306; heading: "Colour"
 id: colourCard
 readonly property string source: window.isDemo ? "sRGB" : hdrControl.colourSource
 readonly property bool canChange: !window.isDemo && !hdrControl.busy && hdrControl.state !== 1 &&
                                   source !== "" && !displayInfo.changeBusy
 // Lenovo's factory profiles for this very panel, as Ananke Windows offers
 // them; "Off" goes back to KDE's sRGB.
 readonly property var factory: window.isDemo
     ? [{key: "sRGB", label: "sRGB", name: "TPLCD_4245_sRGB", deltaE: "0.18"},
        {key: "DisplayP3", label: "Display P3", name: "TPLCD_4245_DisplayP3", deltaE: "0.18"},
        {key: "DCIP3", label: "DCI-P3", name: "TPLCD_4245_DCIP3", deltaE: "0.23"},
        {key: "AdobeRGB", label: "Adobe RGB", name: "TPLCD_4245_AdobeRGB", deltaE: "0.27"},
        {key: "REC709", label: "Rec. 709", name: "TPLCD_4245_REC709", deltaE: "0.33"},
        {key: "Native", label: "Native", name: "TPLCD_4245_Native", deltaE: "0.43"},
        {key: "Default", label: "Default", name: "TPLCD_4245_Default", deltaE: "0.41"}]
     : hdrControl.factoryProfiles
 readonly property int factoryActive: {
  if (window.isDemo) return 0
  if (source !== "ICC") return -1
  for (let i = 0; i < factory.length; ++i) if (factory[i].name === hdrControl.activeIcc) return i
  return -1
 }
 readonly property real extraY: factory.length ? 96 : 0
 Rectangle {
  visible: colourCard.factory.length > 0
  anchors.right: parent.right; anchors.rightMargin: 20; y: 18
  width: factoryBadge.implicitWidth + 24; height: 28; radius: 14
  color: window.selection
  Txt { id: factoryBadge; anchors.centerIn: parent; text: "Factory calibrated"; font.pixelSize: 12; font.weight: Font.DemiBold }
 }
 Small {
  x: 24; y: 56; width: parent.width-48; elide: Text.ElideRight
  text: colourCard.factoryActive >= 0
        ? "Lenovo · " + colourCard.factory[colourCard.factoryActive].label + " · ΔE " + colourCard.factory[colourCard.factoryActive].deltaE + " average, measured on this panel"
        : colourCard.source === "ICC" ? hdrControl.activeIcc : colourCard.source === "EDID" ? "Panel EDID"
        : colourCard.source === "sRGB" ? "KDE sRGB" : colourCard.source || "Internal panel profile unavailable"
 }
 Grid {
  id: factoryGrid
  x: 24; y: 82; width: parent.width-48; columns: 4; spacing: 6
  visible: colourCard.factory.length > 0
  Repeater {
   model: colourCard.factory
   Chip {
    required property var modelData
    required property int index
    width: (factoryGrid.width - 3 * factoryGrid.spacing) / 4; height: 38; fitText: true
    text: modelData.label
    showSelectionMark: true
    selected: colourCard.factoryActive === index
    available: colourCard.canChange && !selected
    Accessible.name: "Lenovo factory " + modelData.label + ", delta E " + modelData.deltaE
    onClicked: hdrControl.applyIcc(modelData.url)
   }
  }
  Chip {
   width: (factoryGrid.width - 3 * factoryGrid.spacing) / 4; height: 38; fitText: true
   text: "Off"; showSelectionMark: true
   selected: colourCard.source === "sRGB" && !window.isDemo
   available: colourCard.canChange && !selected
   Accessible.name: "Factory profile off, KDE sRGB"
   onClicked: hdrControl.setColourSource("sRGB")
  }
 }
 Flow {
  x: 24; y: 82 + colourCard.extraY; width: parent.width-48; spacing: 8
  Chip { visible: colourCard.factory.length === 0; showSelectionMark: true; text: "sRGB"; available: colourCard.canChange; selected: colourCard.source === "sRGB"; onClicked: hdrControl.setColourSource("sRGB") }
  Chip { showSelectionMark: true; text: "Panel EDID"; available: colourCard.canChange; selected: colourCard.source === "EDID"; onClicked: hdrControl.setColourSource("EDID") }
  Chip { showSelectionMark: true; text: "Choose ICC…"; available: colourCard.canChange; selected: colourCard.source === "ICC" && colourCard.factoryActive < 0; onClicked: iccDialog.open() }
 }
 Picker {
  x: 24; y: colourCard.factory.length ? 226 : 140; width: parent.width-48
  objectName: "savedIccProfiles"
  Accessible.name: "Saved ICC profiles"
  model: hdrControl.savedProfiles
  textRole: "name"; valueRole: "url"
  displayText: "Saved ICC profiles"
  currentIndex: -1
  visible: count > 0
  enabled: colourCard.canChange
  onActivated: index => hdrControl.applyIcc(valueAt(index))
 }
 Small {
  x: 24; y: colourCard.factory.length ? 274 : 196; width: parent.width-48; wrapMode: Text.WordWrap; maximumLineCount: 2
  text: hdrControl.busy ? "Checking KDE settings…" : hdrControl.state === 1 ? "Switch to SDR to choose a colour profile" :
        hdrControl.status || (colourCard.factory.length ? "Applied by KDE, read back after every change."
                              : "Import a compatible Lenovo factory or calibration profile (.icc or .icm).")
 }
 Dialogs.FileDialog {
  id: iccDialog
  title: "Choose an SDR display profile"
  nameFilters: ["ICC display profiles (*.icc *.icm *.ICC *.ICM)"]
  onAccepted: if (colourCard.canChange) hdrControl.applyIcc(selectedFile)
 }
}
Card { x: 36; y: 410; width: panel.cw; height: panel.height-438; heading: "HDR"
id: hdrCard
readonly property var figures: [
 [window.reading("Panel peak luminance", ""), "nits peak"],
 [window.reading("Panel full-frame luminance", ""), "nits full screen"],
 [window.reading("Panel black luminance", ""), "nits black"]
]
readonly property bool hasFigures: figures.some(entry => entry[0] !== "")
Rectangle {
 visible: hdrCard.hasFigures
 anchors.right: parent.right; anchors.rightMargin: 20; y: 18
 width: badgeText.implicitWidth + 24; height: 28; radius: 14
 color: window.selection
 Txt { id: badgeText; anchors.centerIn: parent; text: "Panel's own values"; font.pixelSize: 12; font.weight: Font.DemiBold }
}
Column {
 x: 12; y: 58; width: parent.width-24; spacing: 2
 ToggleRow {
  width: parent.width; height: 58; raised: true; heading: "HDR"
  detail: reportedState < 0 ? "Unavailable" : reportedState ? "On" : "Off"
  reportedState: hdrControl.state
  actionable: !window.isDemo && !hdrControl.busy && reportedState >= 0 && !displayInfo.changeBusy
  onActivated: hdrControl.toggle()
 }
 Rectangle {
  width: parent.width; height: 58; radius: 16; color: window.tile
  Txt { x: 16; y: 8; height: 22; text: "Desktop white in HDR"; font.pixelSize: 13; font.weight: Font.DemiBold }
  Small {
   x: 16; y: 31; height: 18; font.pixelSize: 11
   text: hdrControl.hdrWhite <= 0 ? "Unavailable" : hdrControl.hdrWhite > 400 ? hdrControl.hdrWhite + " nits · high for an OLED" : hdrControl.hdrWhite + " nits · peaks unchanged"
  }
  Options {
   id: hdrWhiteOptions
   objectName: "hdrWhite"
   anchors.right: parent.right; anchors.rightMargin: 12; anchors.verticalCenter: parent.verticalCenter
   spacing: 6; buttonWidth: 54; showSelectionMark: false
   items: hdrControl.hdrWhiteChoices.map(nits => String(nits))
   selected: hdrControl.hdrWhiteChoices.indexOf(hdrControl.hdrWhite)
   interactive: !window.isDemo && !hdrControl.busy && hdrControl.state >= 0 && hdrControl.hdrWhite > 0 && !displayInfo.changeBusy
   onChosen: index => hdrControl.setHdrWhite(hdrControl.hdrWhiteChoices[index])
  }
 }
}
Row {
 x: 12; y: 192; width: parent.width-24; spacing: 8
 visible: hdrCard.hasFigures
 Repeater {
  model: hdrCard.figures
  Rectangle {
   required property var modelData
   width: (parent.width - 16) / 3; height: 64; radius: 16; color: window.tile
   Txt { x: 14; y: 8; height: 28; text: modelData[0] || "—"; font.pixelSize: 20; font.weight: Font.DemiBold }
   Small { x: 14; y: 38; height: 18; text: modelData[1]; font.pixelSize: 12 }
  }
 }
}
Small {
 x: 24; y: hdrCard.hasFigures ? 264 : 192; width: parent.width-48; wrapMode: Text.WordWrap
 text: hdrCard.hasFigures
       ? "Declared in the panel EDID" + (window.reading("Panel HDR transfer", "") ? " · " + window.reading("Panel HDR transfer") : "") + ". Not measured."
       : "Panel HDR values unavailable"
}
Picker {
 id: hdrProfilePicker
 objectName: "hdrProfile"
 x: 186; y: hdrCard.hasFigures ? 288 : 220; width: parent.width - 210; height: 36
 Accessible.name: "Colour profile used in HDR"
 readonly property var entries: [{label: "HDR profile: panel EDID", value: "EDID", name: ""}].concat(
     colourCard.factory.map(p => ({label: "HDR profile: Lenovo " + p.label, value: p.url ? p.url.toString() : "", name: p.name})))
 model: entries
 textRole: "label"
 currentIndex: {
  if (window.isDemo || hdrControl.hdrSource === "EDID") return 0
  for (let i = 1; i < entries.length; ++i) if (entries[i].name === hdrControl.activeHdrIcc) return i
  return -1
 }
 displayText: currentIndex >= 0 ? currentText : hdrControl.hdrSource === "ICC" ? "HDR profile: " + hdrControl.activeHdrIcc : "HDR profile unavailable"
 enabled: !window.isDemo && !hdrControl.busy && hdrControl.hdrSource !== "" && !displayInfo.changeBusy
 ToolTip.visible: hovered; ToolTip.text: "Used by KDE only while HDR is on"
 onActivated: index => { if (index !== currentIndex) hdrControl.setHdrProfile(entries[index].value) }
}
Chip {
 x: 24; y: hdrCard.hasFigures ? 288 : 220; height: 36
 text: "Calibrate in KDE"
 available: !window.isDemo && hdrControl.state === 1
 ToolTip.visible: hovered; ToolTip.text: hdrControl.state === 1 ? "Opens KDE display settings, where HDR calibration lives" : "Turn HDR on to calibrate it"
 onClicked: systemHealth.openHdrCalibration()
}
}
Card { x: 48+panel.cw; y: 92; width: panel.cw; height: panel.height-120; heading: "Audio by Harman"
 Picker {
  id: audioOutputs
  objectName: "audioOutputs"
  x: 24; y: 55; width: parent.width-48; height: 40
  Accessible.name: "Default audio output"
  model: audioControl.outputs
  textRole: "label"; valueRole: "name"
  currentIndex: indexOfValue(audioControl.outputName)
  enabled: !window.isDemo && !audioControl.busy && count > 1
  displayText: currentIndex >= 0 ? currentText : audioControl.output || "Default audio output unavailable"
  onActivated: index => audioControl.selectOutput(valueAt(index))
 }
 Timer {
  interval: 5000; repeat: true
  running: !window.isDemo && window.currentPage === 5 && window.visible
           && window.visibility !== Window.Minimized && !audioOutputs.popup.visible
  onTriggered: audioControl.refresh()
 }
 Item {
  x: 24; y: 105; width: parent.width-48; height: 92
  Txt { text: "Volume" }
  Txt { anchors.right: parent.right; text: audioControl.volume >= 0 ? audioControl.volume + "%" : "—" }
  ESlider {
   id: volumeSlider
   y: 32; width: parent.width
   from: 0; to: 100; stepSize: 1; snapMode: Slider.SnapAlways
   enabled: !window.isDemo && !audioControl.busy && audioControl.volume >= 0
   Accessible.name: "Output volume"
   property bool changedWhilePressed: false
   Binding {
    target: volumeSlider; property: "value"; value: Math.min(100, Math.max(0, audioControl.volume))
    when: !volumeSlider.pressed && !volumeSlider.changedWhilePressed
   }
   onMoved: {
    if (pressed) changedWhilePressed = true
    else audioControl.setVolume(Math.round(value))
   }
   onPressedChanged: if (!pressed && changedWhilePressed) {
    const level = Math.round(value)
    changedWhilePressed = false
    audioControl.setVolume(level)
   }
  }
 }
 Row {
  id: presetRow
  x: 24; y: 190; width: parent.width-48; spacing: 6
  Repeater {
   model: ["Flat", "Music", "Gaming", "Voice", "Custom"]
   Chip {
    required property int index
    required property string modelData
    width: (presetRow.width - 4 * presetRow.spacing) / 5
    fitText: true
    text: modelData
    available: !window.isDemo && audioControl.effectsAvailable && !audioControl.busy
    selected: audioControl.preset === index
    onClicked: audioControl.applyPreset(index)
   }
  }
 }
 EqView {
  x: 24; y: 240; width: parent.width-48; height: 176; preset: audioControl.preset
  editable: !window.isDemo && !audioControl.busy && audioControl.preset === 4
 }
 Column {
  x: 12; y: 426; width: parent.width-24; spacing: 2
  Setting {
   objectName: "speakerCorrection"
   width: parent.width; height: 54; raised: true; trailing: ""
   heading: "Lenovo speaker tuning"
   reserve: 170
   readonly property var tuning: audioControl.speakerTuning || ({})
   readonly property int mode: window.isDemo ? 0 : audioControl.speakerMode
   detail: window.isDemo ? "Factory filter for the built-in speakers"
           : !tuning.available ? "Factory tuning for this codec not found"
           : mode >= 1 && audioControl.speakerPaused ? "Paused: another output is playing"
           : mode === 1 ? "Factory filter · limiter −1 dB"
           : mode >= 2 ? "Filter + Nahimic · limiter −1 dB"
           : "Built-in speakers only"
   Picker {
    anchors.right: parent.right; anchors.rightMargin: 12; anchors.verticalCenter: parent.verticalCenter
    width: 150; height: 40
    Accessible.name: "Lenovo speaker tuning"
    model: audioControl.speakerModes
    currentIndex: parent.mode
    enabled: !window.isDemo && parent.tuning.available === true && audioControl.effectsAvailable && !audioControl.busy
    ToolTip.visible: hovered; ToolTip.text: "Built-in speakers only: headphones and other outputs get the same preset without it. Profiles use only the values Lenovo's Nahimic files declare"
    onActivated: index => { if (index !== audioControl.speakerMode) audioControl.setSpeakerMode(index) }
   }
  }
  Setting {
   width: parent.width; height: 54; raised: true; trailing: ""
   heading: "Headroom"
   readonly property bool custom: audioControl.preset === 4
   readonly property real peak: custom ? audioControl.peakFor(audioControl.customGains)
                                : audioControl.preset >= 0 ? Number((audioControl.presetPeaks || [])[audioControl.preset] ?? -1) : -1
   readonly property real room: custom ? audioControl.headroomFor(audioControl.customGains) : -audioControl.inputGain
   detail: audioControl.preset === 0 ? "Flat: nothing boosted, input unchanged"
           : custom && room === 0 ? "No boost, input unchanged"
           : peak >= 0 ? "Input lowered " + room + " dB · peak +" + peak.toFixed(1) + " dB, no clipping"
           : "No Ananke preset loaded"
  }
  ToggleRow {
   width: parent.width; height: 54; raised: true; heading: "Mute output"
   detail: "PipeWire"
   reportedState: audioControl.volume < 0 ? -1 : audioControl.muted ? 1 : 0
   actionable: !window.isDemo && !audioControl.busy && reportedState >= 0
   onActivated: audioControl.toggleMute()
  }
  Setting {
   width: parent.width; height: 54; raised: true; trailing: ""
   heading: "Easy Effects"
   detail: audioControl.status || (audioControl.effectsAvailable ? "Presets replace the output chain" : "Easy Effects unavailable")
   reserve: 110
   Chip {
    anchors.right: parent.right; anchors.rightMargin: 18; anchors.verticalCenter: parent.verticalCenter
    text: "Open"; available: !window.isDemo && audioControl.effectsAvailable
    onClicked: audioControl.openEffects()
   }
  }
 }

}
}
 }
}
Loader {
 anchors.fill: parent
 active: window.visible && window.currentPage === 6
 sourceComponent: Component {
Item {
 id: radeonPage
 objectName: "radeonPage"
 anchors.fill: parent
 property int section: window.radeonSection
 onSectionChanged: window.radeonSection = section
 readonly property string unavailable: "Unavailable on Linux"
 // Linux equivalents of Adrenalin features, as documented Steam launch
 // options; features without one say so instead of showing a dead switch.
 readonly property var launchDetails: ({
  "rsr": "gamescope · FSR 1",
  "antilag": "Mesa Anti-Lag layer",
  "sharpen": "vkBasalt · CAS",
  "fps": "MangoHud frame limit",
  "vsync": "Mesa Vulkan present mode",
  "vsr": "gamescope · downscale",
  "gpuscale": "gamescope · fit, fill, stretch",
  "integer": "gamescope · whole pixels",
  "smaa": "vkBasalt · SMAA",
  "anisotropy": "Mesa RADV · RADV_TEX_ANISO",
  "fxaa": "vkBasalt · FXAA"
 })
 component LaunchRow: Setting {
  property string option: ""
  width: parent ? parent.width : 0; height: 56; raised: true; trailing: ""
  reserve: option ? 116 : 0
  detail: option ? radeonPage.launchDetails[option] : "No Linux equivalent · Windows driver only"
  Chip {
   visible: parent.option !== ""
   anchors.right: parent.right; anchors.rightMargin: 18; anchors.verticalCenter: parent.verticalCenter
   text: "Option"; available: true
   onClicked: steamGraphics.openFor(parent.option)
  }
 }
 readonly property int abm: window.isDemo ? 0 : hdrControl.backlightModulation
 readonly property var abmLabels: ["Off", "Level 1", "Level 2", "Level 3", "Level 4"]
 readonly property string vrr: window.isDemo ? "incapable" : hdrControl.vrrPolicy
 readonly property string vrrLabel: vrr === "incapable" ? "Unavailable for this panel"
                                    : vrr === "Never" ? "Off in KDE" : vrr || "State unavailable"
 readonly property string device: {
  if (window.isDemo) return "Radeon 780M · 42 °C · 3% · 800 MHz · 349 / 512 MiB"
  const power = window.reading("Radeon runtime power", "")
  if (!power) return "Radeon telemetry unavailable"
  if (power !== "active") return "AMD Radeon · " + power
  const readings = [["amdgpu / edge", " °C"], ["Radeon load", "%"], ["Radeon clock", " MHz"], ["Radeon VRAM", " MiB"]]
  const parts = ["AMD Radeon"]
  for (const entry of readings) {
   const value = window.reading(entry[0], "")
   if (value) parts.push(value + entry[1])
  }
  return parts.join(" · ")
 }
 Options {
  id: radeonTabs
  objectName: "radeonTabs"
  x: parent.width-366; y: 30; width: 330
  items: ["Games", "Screen", "Advanced"]
  selected: radeonPage.section
  interactive: true
  showSelectionMark: true
  buttonWidth: (width-2*spacing)/3
  onChosen: index => {
   radeonPage.section = index
   if (index === 1) { hdrControl.refresh(); displayInfo.refresh() }
  }
 }
 Small {
  x: 186; y: 41; width: radeonTabs.x-x-12
  text: radeonPage.device
  horizontalAlignment: Text.AlignRight
 }

 Item {
  anchors.fill: parent
  visible: radeonPage.section === 0
  Card {
   x: 36; y: 92; width: panel.cw; height: 416; heading: "Features"
   Column {
    x: 12; y: 58; width: parent.width-24; spacing: 2
    Repeater {
     model: [["Fluid Motion Frames", ""], ["Super Resolution", "rsr"], ["Anti-Lag", "antilag"], ["Chill", ""],
             ["Boost", ""], ["Image Sharpening", "sharpen"]]
     LaunchRow { required property var modelData; heading: modelData[0]; option: modelData[1] }
    }
   }
  }
  Card {
   id: shaderCard
   x: 36; y: 520; width: panel.cw; height: 60; heading: "Shader cache"
   onVisibleChanged: if (visible) systemHealth.refreshShaderCache()
   Component.onCompleted: if (visible) systemHealth.refreshShaderCache()
   Small {
    x: 160; width: parent.width - 160 - 110; anchors.verticalCenter: parent.verticalCenter
    text: systemHealth.shaderCacheBusy ? "Working…"
          : systemHealth.shaderCacheStatus || (systemHealth.shaderCacheBytes >= 0
             ? "Mesa · " + Qt.locale("en_GB").formattedDataSize(systemHealth.shaderCacheBytes, 1) : "Mesa cache size unavailable")
   }
   Chip {
    anchors.right: parent.right; anchors.rightMargin: 18; anchors.verticalCenter: parent.verticalCenter
    text: "Reset"; available: !window.isDemo && !systemHealth.shaderCacheBusy && systemHealth.shaderCacheBytes > 0
    onClicked: shaderReset.open()
   }
   Dialog {
    id: shaderReset
    title: "Reset the Radeon shader cache?"
    anchors.centerIn: Overlay.overlay
    width: Math.min(460, window.width - 40)
    modal: true
    standardButtons: Dialog.Cancel | Dialog.Reset
    Label {
     width: parent.width; wrapMode: Text.WordWrap
     text: "Deletes Mesa's shader cache for this user. Close games first: they rebuild it on their next run, so the first minutes can stutter. Steam's own shader caches are left alone."
    }
    onReset: { systemHealth.resetShaderCache(); close() }
   }
  }
  Card {
   x: 36; y: 592; width: panel.cw; height: parent.height-y-28
   Small {
    x: 18; y: 12; width: parent.width-36; wrapMode: Text.WordWrap
    text: "Adrenalin settings live in the Windows AMD driver. Each one here shows its documented Linux launch option, or says there is none."
   }
  }
  Card {
   x: 48+panel.cw; y: 92; width: panel.cw; height: 324; heading: "Frame pacing"
   Column {
    x: 12; y: 58; width: parent.width-24; spacing: 2
    LaunchRow { heading: "Vertical sync"; option: "vsync" }
    LaunchRow { heading: "Frame rate target"; option: "fps" }
    LaunchRow { heading: "HYPR-RX profile"; option: "" }
    LaunchRow { heading: "Chill range and Boost resolution"; option: "" }
   }
  }
  Card {
   x: 48+panel.cw; y: 428; width: panel.cw; height: 318; heading: "How launch options work"
   Small {
    x: 24; y: 58; width: parent.width-48; wrapMode: Text.WordWrap
    text: "Each option is a documented Linux setting for one game: open it, copy the line and paste it in Steam → game Properties → Launch options. Several can be combined before %command%; gamescope lines wrap the game, so keep one gamescope per game. Mesa options (RADV, Anti-Lag, vertical sync) act when the game runs on the Radeon GPU; gamescope, MangoHud and vkBasalt work on either GPU."
   }
  }
 }

 Item {
  objectName: "radeonScreen"
  anchors.fill: parent
  visible: radeonPage.section === 1
  Card {
   x: 36; y: 92; width: panel.iw; height: 150
   Setting {
    x: 12; y: 8; width: parent.width-24; height: 64; heading: "Adaptive backlight modulation"
    detail: radeonPage.abm >= 0 ? "KDE · " + radeonPage.abmLabels[radeonPage.abm] : "Unavailable for this panel"
    trailing: ""
   }
   Options {
    x: 24; y: 84; width: parent.width-48
    items: radeonPage.abmLabels
    selected: radeonPage.abm
    interactive: !window.isDemo && radeonPage.abm >= 0 && hdrControl.state === 0
                 && !hdrControl.busy && !displayInfo.changeBusy
    buttonWidth: (width-4*spacing)/5
    showSelectionMark: true
    onChosen: index => { if (index !== selected) hdrControl.setBacklightModulation(index) }
   }
   Small {
    x: 24; y: 126; width: parent.width-48
    text: hdrControl.busy ? "Checking KDE settings…" : hdrControl.status
   }
  }
  Card {
   x: 36; y: 254; width: panel.cw; height: parent.height-282; heading: "Colour"
   Column {
    x: 12; y: 58; width: parent.width-24; spacing: 2
    Setting {
     width: parent.width; height: 56; raised: true; heading: "Colour profiles"
     detail: "Factory calibration and HDR · Colour & sound"; destination: 5
    }
    LaunchRow { heading: "Temperature, saturation, contrast, hue"; option: "" }
   }
  }
  Card {
   x: 48+panel.cw; y: 254; width: panel.cw; height: parent.height-282; heading: "Display"
   Column {
    x: 12; y: 60; width: parent.width-24; spacing: 2
    Repeater {
     model: [["Virtual Super Resolution", "vsr"], ["GPU scaling", "gpuscale"], ["Integer scaling", "integer"]]
     LaunchRow { required property var modelData; heading: modelData[0]; option: modelData[1] }
    }
    Setting { width: parent.width; height: 56; raised: true; heading: "Adaptive sync (VRR)"; detail: radeonPage.vrrLabel; trailing: "" }
   }
   LaunchRow { x: 12; y: 302; width: parent.width-24; heading: "Video Super Resolution"; option: "" }
   Setting {
    x: 12; y: 360; width: parent.width-24; height: 62; raised: true; heading: "Refresh rate"
    detail: window.panelResolution ? window.panelResolution + " · " + window.panelRefresh : "Internal panel unavailable"
    destination: 4
   }
  }
 }

 Item {
  objectName: "radeonAdvanced"
  anchors.fill: parent
  visible: radeonPage.section === 2
  Card {
   x: 36; y: 92; width: panel.cw; height: 252; heading: "Anti-aliasing"
   Column {
    x: 12; y: 58; width: parent.width-24; spacing: 2
    LaunchRow { heading: "Morphological AA"; option: "smaa" }
    LaunchRow { heading: "Fast approximate AA"; option: "fxaa" }
    LaunchRow { heading: "Multisampling override"; option: "" }
   }
  }
  Card {
   x: 36; y: 356; width: panel.cw; height: 184; heading: "Surfaces and OpenGL"
   LaunchRow { x: 12; y: 58; width: parent.width-24; heading: "Surface format optimization"; option: "" }
   LaunchRow { x: 12; y: 116; width: parent.width-24; heading: "OpenGL triple buffering"; option: "" }
  }
  Card {
   x: 48+panel.cw; y: 92; width: panel.cw; height: 212; heading: "Texture filtering"
   LaunchRow { x: 12; y: 56; width: parent.width-24; height: 60; heading: "Anisotropic filtering"; option: "anisotropy" }
   Txt { x: 24; y: 128; text: "Level" }
   Options {
    x: 24; y: 154; width: parent.width-48
    items: ["2×", "4×", "8×", "16×"]
    interactive: window.isDemo || window.reading("Radeon runtime power", "") !== ""
    buttonWidth: (width-3*spacing)/4
    onChosen: index => steamGraphics.openFor("anisotropy", index)
   }
  }
  Card {
   x: 48+panel.cw; y: 316; width: panel.cw; height: 124; heading: "Tessellation"
   LaunchRow { x: 12; y: 58; width: parent.width-24; heading: "Tessellation override"; option: "" }
  }
 }
 Dialog {
  id: steamGraphics
  objectName: "steamGraphicsDialog"
  modal: true
  anchors.centerIn: Overlay.overlay
  width: Math.min(560, window.width-40)
  property string option: ""
  readonly property bool fps: option === "fps"
  readonly property bool aniso: option === "anisotropy"
  readonly property int panelW: window.panelMode.width || 2560
  readonly property int panelH: window.panelMode.height || 1600
  function size(scale) { return "-w " + Math.round(panelW*scale) + " -h " + Math.round(panelH*scale) + " -W " + panelW + " -H " + panelH }
  readonly property var entries: ({
   "fps": ["Frame rate target", "Limit FPS in a Steam game using MangoHud."],
   "anisotropy": ["Anisotropic filtering", "Force anisotropic filtering in a Vulkan game rendered by AMD Mesa RADV."],
   "rsr": ["Super Resolution", "The game renders at 75% and gamescope upscales it to the panel with AMD FidelityFX Super Resolution 1.0.",
           "gamescope " + size(0.75) + " -F fsr -- %command%"],
   "antilag": ["Anti-Lag", "Enables Mesa's open-source VK_AMD_anti_lag layer. It acts only in Vulkan games that use AMD Anti-Lag (for example through vkd3d-proton) and only on the Radeon GPU.",
               "ENABLE_LAYER_MESA_ANTI_LAG=1 %command%"],
   "sharpen": ["Image Sharpening", "Contrast Adaptive Sharpening through vkBasalt, with Ananke's own config file (strength: casSharpness in that file). The Home key switches it in game.",
               "ENABLE_VKBASALT=1 VKBASALT_CONFIG_FILE=\"{cfg}\" %command%", null, "cas"],
   "vsr": ["Virtual Super Resolution", "The game renders at 150% of the panel and gamescope scales it down.",
           "gamescope " + size(1.5) + " -- %command%"],
   "gpuscale": ["GPU scaling", "The game keeps its own resolution (here 75%) and gamescope scales it on the GPU, keeping the aspect ratio.",
                "gamescope " + size(0.75) + " -S {v} -- %command%",
                [["Keep aspect (fit)", "fit"], ["Fill and crop (fill)", "fill"], ["Full panel (stretch)", "stretch"]]],
   "integer": ["Integer scaling", "The game renders at half the panel and gamescope scales it by whole pixels.",
               "gamescope " + size(0.5) + " -S integer -F nearest -- %command%"],
   "vsync": ["Vertical sync", "Mesa's Vulkan present mode for this game, from Mesa's documented MESA_VK_WSI_PRESENT_MODE values.",
             "MESA_VK_WSI_PRESENT_MODE={v} %command%",
             [["Always off (immediate)", "immediate"], ["Always on (fifo)", "fifo"], ["Adaptive (relaxed)", "relaxed"], ["Mailbox", "mailbox"]]],
   "fxaa": ["Fast approximate AA", "Fast Approximate Anti-Aliasing through vkBasalt, with Ananke's own config file. The Home key switches it in game.",
            "ENABLE_VKBASALT=1 VKBASALT_CONFIG_FILE=\"{cfg}\" %command%", null, "fxaa"],
   "smaa": ["Morphological AA", "Enhanced Subpixel Morphological Anti-Aliasing through vkBasalt, with Ananke's own config file. The Home key switches it in game.",
            "ENABLE_VKBASALT=1 VKBASALT_CONFIG_FILE=\"{cfg}\" %command%", null, "smaa"]
  })
  readonly property var entry: entries[option] || ["", "", ""]
  title: entry[0]
  standardButtons: Dialog.Close
  property string configPath: ""
  readonly property bool needsBasalt: !!entry[4]
  function openFor(value, level = -1) {
   option = value
   configPath = entry[4] && systemHealth.vkBasaltAvailable ? systemHealth.vkBasaltConfigPath(entry[4]) : ""
   if (level >= 0) filterLevel.currentIndex = level
   choice.currentIndex = 0
   copyOption.text = "Copy"
   open()
  }
  contentItem: ColumnLayout {
   spacing: 12
   Small {
    Layout.fillWidth: true; wrapMode: Text.WordWrap
    text: steamGraphics.entry[1] + (steamGraphics.needsBasalt && !systemHealth.vkBasaltAvailable
          ? " vkBasalt is not installed." : steamGraphics.needsBasalt && !steamGraphics.configPath
          ? " Ananke could not write its vkBasalt config." : "")
   }
   SpinBox {
    id: fpsValue
    visible: steamGraphics.fps
    from: 30; to: 300; value: 60; editable: true
    Accessible.name: "Frame rate limit"
    onValueChanged: copyOption.text = "Copy"
   }
   Picker {
    id: filterLevel
    visible: steamGraphics.aniso
    Accessible.name: "Anisotropic level"
    model: [2, 4, 8, 16]
    currentIndex: 2
    onCurrentIndexChanged: copyOption.text = "Copy"
   }
   Picker {
    id: choice
    visible: (steamGraphics.entry[3] || []).length > 0
    Layout.fillWidth: true
    Accessible.name: steamGraphics.entry[0] + " choice"
    model: (steamGraphics.entry[3] || []).map(item => item[0])
    onCurrentIndexChanged: copyOption.text = "Copy"
   }
   Small { Layout.fillWidth: true; wrapMode: Text.WordWrap; text: "Steam → Game properties → Launch options" }
   RowLayout {
    Layout.fillWidth: true
    TextField {
     id: optionText
     Layout.fillWidth: true
     readOnly: true
     selectByMouse: true
     Accessible.name: "Steam launch option"
     text: steamGraphics.fps ? "MANGOHUD_CONFIG=fps_limit=" + fpsValue.value + " mangohud %command%"
           : steamGraphics.aniso ? "RADV_TEX_ANISO=" + filterLevel.currentText + " %command%"
           : steamGraphics.needsBasalt && !steamGraphics.configPath ? ""
           : (steamGraphics.entry[2] || "").replace("{v}", ((steamGraphics.entry[3] || [])[choice.currentIndex] || ["", ""])[1])
                                           .replace("{cfg}", steamGraphics.configPath)
    }
    Chip {
     id: copyOption
     text: "Copy"; available: optionText.text !== ""
     onClicked: {
      optionText.selectAll()
      optionText.copy()
      text = "Copied"
     }
    }
   }
  }
 }
}
 }
}
Loader {
 anchors.fill: parent
 active: window.visible && window.currentPage === 7
 sourceComponent: Component {
Item { anchors.fill: parent
Card { x: 36; y: 92; width: panel.cw; height: 208; heading: "Linux power mode"
Row {
 x: 24; y: 62; width: parent.width-48; spacing: 8
 Repeater {
  model: [{id: "power-saver", label: "Efficiency"}, {id: "balanced", label: "Balanced"},
          {id: "performance", label: "Performance"}]
  Chip {
   required property var modelData
   width: (parent.width-2*parent.spacing)/3
   text: modelData.label
   selected: powerProfiles.active === modelData.id
   available: !window.isDemo && !selected && !powerProfiles.busy && !powerProfiles.held
              && powerProfiles.choices.indexOf(modelData.id) >= 0 && powerProfiles.active !== ""
   onClicked: powerProfiles.select(modelData.id)
  }
 }
}
Small {
 x: 24; y: 113; width: parent.width-48; height: 36; wrapMode: Text.WordWrap
 text: powerProfiles.held ? "Another app is temporarily holding a profile"
       : powerProfiles.status || (powerProfiles.active ? "" : "System power profiles unavailable")
}
Small { x: 24; y: 163; width: parent.width-48; text: "Lenovo firmware · " + window.profileName }
}
Column { x: 36; y: 312; width: panel.cw; spacing: 2; ToggleRow {
 width: parent.width; heading: "Keep awake"
 detail: desktop.awakeStatus || "No sleep, and the screen stays on"
 reportedState: desktop.awake ? 1 : 0
 actionable: !window.isDemo && !desktop.awakeBusy
 onActivated: desktop.toggleAwake()
}ToggleRow { width: parent.width; heading: "In-game overlay"; reportedState: desktop.overlay ? 1 : 0; detail: desktop.overlay ? "On" : "Off"; actionable: true; onActivated: desktop.toggleOverlay() }ToggleRow {
 width: parent.width; heading: "Quiet in full screen"
 detail: reportedState < 0 ? "KDE setting unavailable" : "KDE: no notification popups over full-screen apps"
 reportedState: window.isDemo ? 1 : systemHealth.fullscreenQuiet
 actionable: !window.isDemo && !systemHealth.fullscreenBusy && reportedState >= 0
 onActivated: systemHealth.setFullscreenQuiet(reportedState === 0)
 onVisibleChanged: if (visible) systemHealth.refreshFullscreen()
 Component.onCompleted: if (visible) systemHealth.refreshFullscreen()
}}
Card { x: 36; y: 538; width: panel.cw; height: panel.height-566; heading: "Disks"
id: disksCard
readonly property var volumes: window.isDemo
    ? [{name: "System & home", type: "btrfs", free: "925 GiB", total: "952 GiB", usedFraction: 0.027}]
    : backend.disks
onVisibleChanged: if (visible) systemHealth.refreshDrives()
Component.onCompleted: if (visible) systemHealth.refreshDrives()
Column {
 x: 12; y: 58; width: parent.width-24; spacing: 2
 Repeater {
  model: systemHealth.drives
  Setting {
   required property var modelData
   width: parent.width; height: 54; raised: true
   heading: modelData.model
   detail: modelData.reasons && modelData.reasons.length ? modelData.reasons.join(" · ") : modelData.detail
   trailing: modelData.verdict
  }
 }
}
Small {
 x: 24; y: 58 + systemHealth.drives.length * 56 + 8; width: parent.width-48
 visible: disksCard.volumes.length > 0
 text: disksCard.volumes.length ? disksCard.volumes[0].name + " · " + disksCard.volumes[0].type + " · "
       + disksCard.volumes[0].free + " free of " + disksCard.volumes[0].total : ""
}
Small { x: 24; y: 64; visible: disksCard.volumes.length === 0 && systemHealth.drives.length === 0; text: "Storage information unavailable" }
}
Card { x: 48+panel.cw; y: 92; width: panel.cw; height: panel.height-120; heading: "Automation"
ToggleRow {
 x: 12; y: 58; width: parent.width-24; height: 60
 heading: "Switch with the power source"; detail: automation.status || "Apply a profile when power changes"
 reportedState: automation.enabled ? 1 : 0
 actionable: !window.isDemo
 onActivated: automation.setEnabled(!automation.enabled)
}
Txt { x: 24; y: 150; text: "On battery" }
Options {
 x: 24; y: 180; width: parent.width-48; items: ["Leave it", "Quiet", "Balanced"]
 buttonWidth: (width - 2 * spacing) / 3
 selected: automation.batteryChoice; interactive: !window.isDemo; showSelectionMark: true
 onChosen: index => automation.setChoice(true, index)
}
Txt { x: 24; y: 260; text: "On mains" }
Options {
 x: 24; y: 290; width: parent.width-48; items: ["Leave it", "Quiet", "Balanced", "Performance"]
 buttonWidth: (width - 3 * spacing) / 4
 selected: automation.mainsChoice; interactive: !window.isDemo; showSelectionMark: true
 onChosen: index => automation.setChoice(false, index)
}
ToggleRow {
 x: 12; y: 372; width: parent.width-24; height: 60
 heading: "Lowest refresh rate on battery"
 detail: refreshAutomation.status || "Highest again on mains"
 reportedState: refreshAutomation.available ? (refreshAutomation.enabled ? 1 : 0) : -1
 actionable: refreshAutomation.available
 onActivated: refreshAutomation.setEnabled(!refreshAutomation.enabled)
}
Setting {
 x: 12; y: 434; width: parent.width-24; height: 60
 heading: "Game profiles"
 detail: automation.activeGame || (automation.gameRules.length
         ? automation.gameRules.length + (automation.gameRules.length === 1 ? " rule" : " rules")
         : "Choose a profile while a game runs")
 trailing: ""
 Chip {
  anchors.right: parent.right; anchors.rightMargin: 18; anchors.verticalCenter: parent.verticalCenter
  text: "Edit"; available: true
  onClicked: gameRulesDialog.open()
 }
}
}
}
 }
}
Loader {
 anchors.fill: parent
 active: window.visible && window.currentPage === 8
 sourceComponent: Component {
Item {
 anchors.fill: parent
 Card {
  x: 36; y: 92; width: panel.cw; height: panel.height-120; heading: "Starts with Linux"
  Chip {
   anchors.right: parent.right; anchors.rightMargin: 18
   y: 12; text: "KDE settings"; available: !window.isDemo
   onClicked: desktopApps.openAutostart()
  }
  ScrollView {
   id: autostartList
   x: 12; y: 58; width: parent.width-24; height: parent.height-104
   contentWidth: availableWidth
   Column {
    width: autostartList.availableWidth
    spacing: 2
    ToggleRow {
     width: parent.width; height: 64
     raised: true
     heading: "Start Ananke at login"
     detail: desktop.startupStatus || "Open in the system tray"
     reportedState: desktop.startup ? 1 : 0
     actionable: !window.isDemo
     onActivated: desktop.toggleStartup()
    }
    Repeater {
     model: window.isDemo ? [
      {name: "Steam", id: "steam.desktop", user: true, state: 1},
      {name: "KDE Connect", id: "kdeconnect.desktop", user: false, state: 1}
     ] : desktopApps.startupEntries
     ToggleRow {
      required property var modelData
      width: parent.width; height: 64
      raised: true
      heading: modelData.name
      detail: modelData.state < 0 ? "Controlled by the session" : modelData.user ? "This user" : "System entry"
      reportedState: modelData.state
      actionable: !window.isDemo && !!modelData.editable && !desktopApps.busy
      onActivated: desktopApps.toggleStartup(modelData.id, modelData.state === 1)
     }
    }
   }
  }
  Small {
   x: 24; y: parent.height-38; width: parent.width-48
   text: desktopApps.status
  }
 }
 Card {
  id: rtxCard
  x: 48+panel.cw; y: 92; width: panel.cw; height: panel.height-120; heading: "Keeping the RTX awake"
  readonly property string runtime: window.isDemo ? "suspended" : desktopApps.runtime
  Small {
   x: 24; y: 58; width: parent.width-48; wrapMode: Text.WordWrap
   text: "Processes with open RTX device handles for this user."
  }
  Setting {
   x: 12; y: 94; width: parent.width-24
   raised: true
   heading: rtxCard.runtime === "suspended" ? "Nothing" : "Runtime power"
   detail: rtxCard.runtime === "suspended" ? "The RTX is asleep"
           : rtxCard.runtime === "active" ? "The RTX is active" : rtxCard.runtime || "RTX status unavailable"
   trailing: ""
  }
  ScrollView {
   id: gpuClientList
   visible: rtxCard.runtime === "active"
   x: 12; y: 169; width: parent.width-24; height: parent.height-187
   contentWidth: availableWidth
   Column {
    width: gpuClientList.availableWidth
    spacing: 2
    Small {
     x: 12; width: parent.width-24; visible: desktopApps.gpuClients.length === 0
     text: "No accessible RTX device handles"
    }
    Repeater {
     model: desktopApps.gpuClients
     Setting {
      required property var modelData
      width: parent.width; height: 62
      raised: true
      heading: modelData.name
      detail: "PID " + modelData.pid
      trailing: ""
     }
    }
   }
  }
 }
}
 }
}
  }
 }
 Window {
  id: quickPanel
  objectName: "quickPanelWindow"
  transientParent: null
  width: 400; height: 568
  title: "Project Ananke · Quick panel"
  flags: Qt.Tool | Qt.FramelessWindowHint | Qt.WindowStaysOnTopHint
  color: "transparent"
  property real motion: 0
  property bool activated: false
  function dismiss() { if (visible && !quickOut.running) quickOut.start() }
  onVisibleChanged: {
   if (visible) {
    activated = false
    quickOut.stop()
    quickIn.restart()
    quickTimeout.restart()
    displayInfo.refresh()
    powerProfiles.refresh()
   } else quickTimeout.stop()
  }
  onActiveChanged: {
   if (active) activated = true
   else if (activated) dismiss()
  }
  Timer { id: quickTimeout; interval: 6000; onTriggered: quickPanel.dismiss() }
  NumberAnimation { id: quickIn; target: quickPanel; property: "motion"; from: 0; to: 1; duration: 180; easing.type: Easing.OutCubic }
  NumberAnimation { id: quickOut; target: quickPanel; property: "motion"; to: 0; duration: 140; easing.type: Easing.InCubic; onFinished: quickPanel.hide() }
  Shortcut { sequence: "Escape"; onActivated: quickPanel.dismiss() }
  Rectangle {
   id: quickSurface
   width: parent.width; height: parent.height
   y: 24 * (1 - quickPanel.motion)
   opacity: quickPanel.motion
   color: window.pane
   radius: 24
   HoverHandler { onPointChanged: if (quickPanel.visible && !quickOut.running) quickTimeout.restart() }
   Image { x: 18; y: 22; width: 48; height: 48; source: desktop.trayAvailable ? "qrc:/packaging/icons/ananke-256.png" : "" }
   Txt { x: 76; y: 22; width: 300; height: 28; text: "Project Ananke"; font.pixelSize: 24 }
   Small { x: 76; y: 54; width: 302; text: window.powerLabel + " · " + window.battery + "%" }
   Small { x: 18; y: 92; width: 364; text: "CPU " + window.degrees(window.cpu) + "    GPU " + window.degrees(window.gpu)
                                           + "    " + window.withUnit(window.fan, "rpm") }
   Grid {
    x: 18; y: 132
    columns: 2; spacing: 8
    Repeater {
     model: [
      { title: "Profile", icon: "bolt", detail: window.profileName, ready: window.canCycleProfile },
      { title: "Full speed", icon: "fan", detail: performanceControl.fanMode === 120 ? performanceControl.fanSeconds + " s" : window.fanDetail(120, false),
        ready: performanceControl.fanMode === 120 || (window.canForceFans && performanceControl.fanMode === 0) },
      { title: "Dust clean", icon: "refresh", detail: performanceControl.fanMode === 30 ? performanceControl.fanSeconds + " s" : window.fanDetail(30, false),
        ready: performanceControl.fanMode === 30 || (window.canForceFans && performanceControl.fanMode === 0) },
      { title: "Refresh", icon: "monitor", detail: window.panelRefresh, ready: window.canPreviewRefresh },
      { title: "Overdrive", icon: "plus", detail: "Unavailable", ready: false },
      { title: "Win key", icon: "lock", detail: "Unavailable", ready: false },
      { title: "Microphone", icon: "sound", detail: inputControls.microphone < 0 ? "Unavailable" : inputControls.microphone ? "On" : "Off",
        ready: !window.isDemo && !inputControls.busy && inputControls.microphone >= 0 },
      { title: "Touchpad", icon: "touchpad", detail: inputControls.touchpadLock < 0 ? "Unavailable" : inputControls.touchpadLock ? "Locked" : "Unlocked",
        ready: !window.isDemo && !inputControls.busy && inputControls.touchpadLock >= 0 }
     ]
     QuickTile {
      required property int index
      required property var modelData
      width: 178; height: 68
      heading: modelData.title; detail: modelData.detail; symbol: modelData.icon
      highlighted: index === 0
      actionable: modelData.ready
      onActivated: {
       quickTimeout.restart()
       if (index === 0) window.cycleProfile()
       if (index === 1) window.useFanMode(120)
       if (index === 2) window.useFanMode(30)
       if (index === 6) inputControls.toggleMicrophone()
       if (index === 7) inputControls.toggleTouchpad()
       if (index === 3) {
        quickPanel.dismiss()
        window.showMain()
        window.toggleRefresh()
       }
      }
     }
    }
   }
   KeyBrightness { x: 18; y: 442; width: 364; height: 52; home: true }
   Chip {
    anchors.right: parent.right; anchors.rightMargin: 18
    y: 510; width: 160
    text: "Open Ananke"; available: true
    onClicked: { quickPanel.dismiss(); window.showMain() }
   }
  }
 }
 Window {
  id: telemetryOverlay
  objectName: "telemetryOverlayWindow"
  transientParent: null
  title: "Project Ananke · In-game overlay"
  width: 315; height: 56
  visible: desktop.overlay
  color: "transparent"
  flags: Qt.Tool | Qt.FramelessWindowHint | Qt.WindowStaysOnTopHint |
         Qt.WindowTransparentForInput | Qt.WindowDoesNotAcceptFocus
  LayerShell.Window.layer: LayerShell.Window.LayerOverlay
  LayerShell.Window.anchors: LayerShell.Window.AnchorTop | LayerShell.Window.AnchorRight
  LayerShell.Window.margins.top: 16
  LayerShell.Window.margins.right: 16
  LayerShell.Window.exclusionZone: -1
  LayerShell.Window.keyboardInteractivity: LayerShell.Window.KeyboardInteractivityNone
  LayerShell.Window.scope: "project-ananke-overlay"
  Rectangle {
   anchors.fill: parent
   radius: 14
   color: Qt.alpha(window.pane, 0.92)
   border.color: Qt.alpha(window.accent, 0.54)
   Txt {
    anchors.fill: parent
    horizontalAlignment: Text.AlignHCenter
    text: "CPU " + window.withUnit(window.cpu, "°C") + "    RTX " + window.withUnit(window.gpu, "°C")
          + "    " + window.withUnit(window.fan, "rpm")
   }
  }
 }
 Dialog {
  id: gameRulesDialog
  objectName: "gameRulesDialog"
  title: "Game profiles"
  anchors.centerIn: parent
  width: 568
  modal: true
  standardButtons: Dialog.Close
  background: Rectangle { color: window.pane; radius: 20 }
  readonly property var labels: ["Quiet", "Balanced", "Performance"]
  property string feedback: ""
  onClosed: feedback = ""
  contentItem: Column {
   spacing: 12
   Small { width: parent.width; text: "Runs while Switch with the power source is on. Performance requires mains."; wrapMode: Text.WordWrap }
   ListView {
    id: gameList
    width: parent.width; height: Math.min(contentHeight, 210)
    clip: true; spacing: 5; model: automation.gameRules
    ScrollBar.vertical: ScrollBar { }
    delegate: Rectangle {
     required property int index
     required property var modelData
     width: gameList.width; height: 44; radius: 10; color: window.tile
     Txt { x: 12; width: parent.width - 185; anchors.verticalCenter: parent.verticalCenter; text: modelData.executable }
     Small { anchors.right: removeGame.left; anchors.rightMargin: 10; anchors.verticalCenter: parent.verticalCenter; text: gameRulesDialog.labels[modelData.profile - 1] }
     Chip {
      id: removeGame
      anchors.right: parent.right; anchors.rightMargin: 4
      anchors.verticalCenter: parent.verticalCenter; height: 36
      text: "Remove"; available: !window.isDemo
      onClicked: automation.removeGameRule(index)
     }
    }
   }
   RowLayout {
    width: parent.width
    TextField {
     id: gameExecutable
     Layout.fillWidth: true
     placeholderText: "Executable name"
     Accessible.name: "Executable name"
     selectByMouse: true
     maximumLength: 120
    }
    Picker { id: gameProfile; Layout.preferredWidth: 137; model: gameRulesDialog.labels; Accessible.name: "Game power profile" }
    Chip {
     text: "Save"; selected: true
     available: !window.isDemo && gameExecutable.text.trim().length > 0
     onClicked: {
      if (automation.saveGameRule(gameExecutable.text, gameProfile.currentIndex + 1)) {
       gameExecutable.clear()
       gameRulesDialog.feedback = ""
      } else {
       gameRulesDialog.feedback = "Could not save the rule. Check the name or remove a rule."
      }
     }
    }
   }
   Small { visible: text.length > 0; width: parent.width; text: gameRulesDialog.feedback; wrapMode: Text.WordWrap }
  }
 }
 Dialog {
  id: displayConfirmation
  objectName: "displayConfirmation"
  title: "Keep this refresh rate?"
  anchors.centerIn: parent
  width: 440
  modal: true
  closePolicy: Popup.NoAutoClose
  background: Rectangle { color: window.pane; radius: 20 }
  contentItem: Small {
   text: "Restoring the previous rate in " + displayInfo.secondsLeft + " s"
  }
  footer: RowLayout {
   spacing: 10
   Item { Layout.fillWidth: true }
   Chip { text: "Revert"; available: true; onClicked: displayInfo.revertRefreshRate() }
   Chip {
    text: "Keep"; selected: true
    available: displayInfo.secondsLeft > 0
    onClicked: displayInfo.keepRefreshRate()
   }
  }
 }
 Dialog { id: about; title: "About this machine"; anchors.centerIn: parent; width: 520; modal: true; standardButtons: Dialog.Close
  background: Rectangle { color: window.pane; radius: 20 }
  contentItem: Column { spacing: 14
   Txt { text: "Ananke Linux · 0.1.0"; font.pixelSize: 24 }
   Small { text: (window.snapshotData.vendor||"")+" "+(window.snapshotData.model||"")+" · BIOS "+(window.snapshotData.bios||"—") }
   Small { text: "Kernel "+(window.snapshotData.kernel||"—") }
   Small { text: "Legion diagnostics · battery charge modes" }
   Small { text: "Appearance and accent follow the KDE global theme" }
   Chip { text: "Refresh readings"; available: !backend.busy; onClicked: { backend.refresh(); displayInfo.refresh() } }
  }
 }
}
