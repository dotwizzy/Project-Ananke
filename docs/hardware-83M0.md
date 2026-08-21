# Lenovo Legion 5 15AHP10 — what the firmware answers

Machine type **83M0**, board LNVNB161216, BIOS **RGCN35WW** (25 March 2026),
Ryzen 7 260 with Radeon 780M, RTX 5060 Laptop (`10DE:2D19`, subsystem
`800B17AA`), 32 GB, Windows 11 26200.

Everything here was measured by `tools\probe.ps1` on this machine. The raw
output is in [`probe-report.txt`](probe-report.txt), with a machine-readable
copy in `probe.json`. Nothing below is copied from a document, because there
is no document.

## Interface versions

| | |
|---|---|
| `GAMEZONE GetVersion` | 17 |
| `GetHardwareInfoSupportVersion` | 1 |
| `IsSupportSmartFan` | 8 |
| `SupportedPowerModes` | `0x1001F` — Quiet, Balanced, Performance, Custom |

`Get_Support_LegionZone_Version` and `GetSupportThermalMode` do not exist on
this machine. Code that assumes they do will fall over here.

## Profiles, on the wire

The interface counts from one. The program's own numbering counts from zero,
and the two must never be confused — asking for profile 0 means nothing.

| Profile | Wire value | Fan table `Mode` |
|---|---|---|
| Quiet | 1 | 1 |
| Balanced | 2 | 2 |
| Performance | 3 | 3 |
| Extreme | 224 | 224 |
| Custom | 255 | 255 |

## Power limits

Read from `LENOVO_CAPABILITY_DATA_01`, one row per identifier, where the
profile byte selects the row. `GetFeatureValue` answers zero for all of these,
in every profile, and is the wrong door.

| Identifier | Quiet | Balanced | Performance | Custom may be |
|---|---|---|---|---|
| `0x0102__00` CPU sustained | 45 W | 65 W | 80 W | 40–90 W, step 1 |
| `0x0101__00` CPU short term | 50 W | 85 W | 100 W | 45–100 W, step 1 |
| `0x0103__00` CPU peak | 60 W | 102 W | 125 W | 55–125 W, step 1 |
| `0x0104__00` CPU temperature | 100 °C | 100 °C | 100 °C | 85–100 °C, step 1 |
| `0x0202__00` GPU cTGP | 50 W | 60 W | 100 W | 50/60/80/90/100 W |
| `0x0201__00` GPU PPAB | 10 W | 15 W | 15 W | 0/10/15 W |
| `0x020B__00` GPU dynamic boost | 10 W | 10 W | 15 W | 0/10/15 W |
| `0x0203__00` GPU temperature | 87 °C | 87 °C | 87 °C | 75–87 °C, step 1 |

`__` is the profile byte from the table above; `FF` is the custom profile.
The GPU budgets are not ranges but short lists, enumerated in
`LENOVO_DISCRETE_DATA` — so a slider would be the wrong control for them.

At the top of the custom profile that is a 90 W CPU and a 115 W GPU.

## Live readings

Through `LENOVO_OTHER_METHOD.GetFeatureValue`, which is the only path that
works for these.

| Identifier | What |
|---|---|
| `0x05040000` | CPU temperature, °C |
| `0x05050000` | GPU temperature, °C |
| `0x05010000` | board temperature, °C |
| `0x04030001` | CPU fan, rpm |
| `0x04030002` | GPU fan, rpm |
| `0x04020000` | fan full speed, 0 or 1 |

**`GetCPUTemp` and `GetGPUTemp` on `LENOVO_GAMEZONE_DATA` return zero** with a
success code. They are not used.

## Cooling

Three sensor-and-fan pairs, ten steps each.

| Pair | Sensor | Fan | Temperature steps |
|---|---|---|---|
| CPU | 1 | 1 | 36, 39, 42, 45, then 127 ×6 |
| GPU | 5 | 2 | 56, 56, 56, 56, 56, 60, 64, 69, 74, 78 |
| Board | 4 | 1 | 60, 60, 60, 60, 64, 67, 70, 78, 84, 89 |

A step parked at 127 °C is unreachable by design, so the CPU curve really has
four usable points.

Speed ladder, the same for every pair and profile:

```
1800  2000  2100  2300  2500  3000  3300  3500  4000  4600 rpm
```

Levels are 1-based indices into that ladder. Level 1 is the slowest the fan is
allowed to turn, not a stopped fan. `DesignMaxFanSpeedNumber` caps how far up
the ladder a profile may go: 7 in Quiet, 8 in Balanced, 9 in Performance, 10
in Extreme.

`Fan_Get_Table` answers ten zeroes unless the custom profile is the active
one. `LENOVO_FAN_METHOD` on this machine has **only** `Fan_Get_Table` and
`Fan_Set_Table` — none of the per-fan query methods other models carry.

Safe floor, enforced by the program: `1 1 1 1 1 1 1 1 3 5`.
Firmware default: `1 2 3 4 5 6 7 8 9 10`.

The custom profile's own ceiling is **8**, so a curve written here can reach
3500 rpm and no further. 4000 and 4600 rpm belong to Performance and Extreme.
Asking for level 10 is not refused, it is silently stored as 8.

### What a curve actually does, measured

Three shapes, each written and then held under a steady light load for two
minutes, reading where the fans settled:

| curve | settled | at |
|---|---|---|
| `1 1 1 1 1 1 1 1 3 5` — the minimum | 1250 rpm | 38.7 °C |
| `1 3 5 7 8 8 8 8 8 8` — a steep ramp | **1800 rpm** | 41.2 °C |
| `8 8 8 8 8 8 8 8 8 8` — flat at the ceiling | **400 rpm** | 37.3 °C |

**The flat table is the dangerous one.** It is accepted without complaint, it
reads back exactly as written, and it produces the *worst* cooling of the
three — from the curve that looks loudest. Whatever the firmware does with a
table that never rises, it is not cooling. A user dragging every point to the
top expecting maximum airflow would get close to none.

So a curve has to be a real ramp: start low, climb. The program refuses
anything else before it reaches the firmware, and the editor will not draw it.
The first step is capped at level 2 — 1 is the value measured good, 8 the value
measured bad, and 2 is the conservative line between them.

Three further things that only show up when you measure:

- **Below 36 °C the fans stop completely.** Settled and idle this machine sits
  at 31 °C with both fans at 0 rpm, whatever the curve says. That is the
  chassis, not a fault.
- **Above the last step the firmware takes over.** Held at 94 °C with a lazy
  curve it pushed the fans to 4000 rpm on its own — past the custom profile's
  own 3500 ceiling. The curve is a floor for cooling, never a cap on safety.
- **The fans take a minute and a half to spin down.** Any measurement taken
  sooner is reading the previous test.

### One table, three sensors

`Fan_Set_Table` takes a single ten-value blob with no fan or sensor selector.
Writing it and then reading back all three pairs gives the same ten levels
every time, so there is one curve on this machine, interpreted against each
sensor's own temperature steps. An interface offering three editable curves
would be describing something the hardware does not have.

## Lighting

`LENOVO_LIGHTING_DATA` reports `Lighting_Id` 0, type 5, six state types, four
brightness levels. `Get_Lighting_Current_Status(0)` answers.

The keyboard itself is on HID: **vendor `048D`, product `C195`**, which masks
to `C100` — the Spectrum family, not the four BIOS-addressable zones of the
OMEN.

### The six presets are NOT the WMI state types

`State_Type_Num = 6` is a coincidence that costs an evening. The six numbered
presets the Lenovo on-screen display draws on Fn+Space live in the keyboard,
not in the BIOS interface, and are reached over HID. Selecting between the WMI
state types changes something — but not that, and the difference is obvious
the moment you look at the keyboard.

Likewise **the BIOS backlight level is not the brightness the hardware uses**.
That interface has three levels, accepts one, reads it back unchanged, and the
keyboard ignores it: it was sitting at 9 on its own ten-step scale the whole
time. `0xCD` reads that scale and `0xCE` writes it.

### The HID conversation

A 960-byte feature report, report id 7, on the one HID collection whose
`FeatureReportByteLength` is 960 — nine collections share the vendor and
product, and only that one answers.

```
[0] 07  report id      [1] type       [2] size       [3] 03 tail
[4] payload (profile number, for the calls that carry one)
```

| type | what |
|---|---|
| `0xD1` | are you a Spectrum keyboard |
| `0xCA` | which profile is active |
| `0xC8` | change profile |
| `0xCD` / `0xCE` | read / write brightness, 0 to 9 |
| `0xCC` | read a profile's effects |
| `0xCB` | write a profile's effects |

**The device answers one request behind.** Send a question, read, and what
comes back is the reply to the question before it. Every read here is checked
against its own question and asked again until the two match — reading once
and trusting it is how the profile first came out as zero and every profile
came back holding the previous one's effects.

An effect description, after the four-byte header:

```
[4] profile   [5][6] unknown
per effect:
  effect number, 06, 01, TYPE, 02, SPEED, 03, CLOCKWISE, 04, DIRECTION,
  05, COLOUR MODE, 06, 00, colour count, RGB × count, zone count, zones × 2
```

The odd bytes between the fields are not padding: they count 1 to 6, and the
keyboard expects them.

### What this machine shipped with

| profile | effect |
|---|---|
| 1 | Colour wave, medium |
| 2 | Colour pulse `#158DDD` |
| 3 | Audio bounce |
| 4 | Smooth |
| 5 | Always on `#158DDD` |
| 6 | off (effect `255`) |

**24 zones**, not the four the OMEN edition drew.

### Audio effects: verified, and no Lenovo service involved

Audio bounce and audio ripple are done by the KEYBOARD, not fed to it by
software. Slot 3 ships from the factory holding audio bounce; the same effect
written by Ananke into slot 6 was indistinguishable from it by eye, with music
playing and nothing from Lenovo running.

The bytes agree too:

```
slot 3, factory : 07 CC 43 00 03 01 01 | 01 06 01 09 02 00 03 00 04 04 05 00 06 00 00 18
slot 6, Ananke  : 07 CC 47 03 06 01 01 | 01 06 01 09 02 00 03 00 04 04 05 00 06 00 00 18
```

Identical from the descriptor onward. The only differences are the profile
number, which is correct, and the length byte - the keyboard reports 67 where
Ananke writes 71, following the Lenovo tooling convention. The device accepts
either and behaves the same, so it is left alone rather than churned. Effect types run 1 to 13:
screw rainbow, rainbow wave, colour change, colour pulse, colour wave, smooth,
rain, ripple, audio bounce, audio ripple, always on, type lighting, aura sync.
Speed is 0 to 3, direction 1 to 4, colour mode is none, random or a list.

## Graphics

| | |
|---|---|
| `IsSupportIGPUMode` | 3 |
| `GetIGPUModeStatus` | 0 (hybrid) |
| `GetDGPUHWId` | `PCI\VEN_10DE&DEV_2D19&SUBSYS_800B17AA` |
| `IsSupportGpuOC` | 5 |
| `IsSupportGSync` | 2, status 0 |

## Keys

`IsSupportDisableWinKey` 1, `GetWinKeyStatus` readable, `SetWinKeyStatus`
present — so the Windows key lock is a real control here, unlike on the OMEN.
Touchpad lock the same. `GetMacrokeyCount` 0.

## Not available

- `LENOVO_PANEL_METHOD` — **no instance**, despite advertising twenty-two
  panel controls. The internal panel data class does answer: 165 Hz maximum,
  60 Hz minimum.
- `LENOVO_FAN_MAX_SPEED_DATA`, `LENOVO_GPU_OVERCLOCKING_DATA`,
  `LENOVO_MEMORY_OC_DATA` — all "not supported".

## Read but not yet used

`LENOVO_CPU_OVERCLOCKING_DATA` carries three AMD Precision Boost Overdrive
settings, as IEEE-754 bit patterns:

| Tune id | Setting | Default | Range |
|---|---|---|---|
| `0x414D4401` | PBO scalar | 7 | 1 – 10 |
| `0x414D4402` | boost frequency | +200 MHz | 0 – +200 |
| `0x414D4403` | all-core curve optimiser | 0 | −30 – +30 |

That last row is a real undervolt, which the OMEN edition could not offer at
all because the MSR module its tooling relied on implements Intel only. It is
read and not written, and it will stay that way until the safety behaviour
around it is as deliberate as the fan curve's.

## Environment

`LenovoVantageService` is running on a stock machine and wants the same
firmware; it should be stopped before trusting anything written here.
`LenovoFnAndFunctionKeys` handles the function row. `nvml.dll` is present with
the NVIDIA driver.
