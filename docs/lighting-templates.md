# 🎨 Making your own lighting templates

Ananke reads and writes the keyboard's six hardware profiles directly, and it
stores a profile as a small text file. This page is how to write one by hand.

There is no community swapping Lenovo Spectrum profiles, because Lenovo's own
software has no way to get one out of itself. This format exists so there can
be one.

---

## 📄 The file

Plain text. Any editor. Extension `.ananke`, kept in
`%LOCALAPPDATA%\ananke\lighting`.

```ini
# Project Ananke keyboard lighting
version = 1

[profile]
name = Rainbow wave, left to right
effect = 2          # rainbow wave
speed = 2
direction = 4
colourmode = 0
colours =
```

One `[profile]` block per hardware slot, **in slot order** — the first block
goes to slot 1, the sixth to slot 6. Fewer than six is fine; the rest are left
alone. A block may start with `slot = N` (1 to 6) to name its slot: exports
write it, so a slot that could not be read leaves a gap instead of moving
the others. Anything after a `#` is a comment.

---

## 🔢 The numbers

These are the keyboard's own, not Ananke's. They come from the device, and
they are the same ones the Lenovo software writes.

### `effect`

| # | Effect | Uses colours | Uses speed | Uses direction |
|---|---|---|---|---|
| 1 | Screw rainbow | ✖️ own | ✔️ | ✔️ |
| 2 | Rainbow wave | ✖️ own | ✔️ | ✔️ |
| 3 | Colour change | ✔️ | ✔️ | ✖️ |
| 4 | Colour pulse | ✔️ | ✔️ | ✖️ |
| 5 | Colour wave | ✔️ | ✔️ | ✔️ |
| 6 | Smooth | ✔️ | ✔️ | ✔️ |
| 7 | Rain | ✔️ | ✔️ | ✔️ |
| 8 | Ripple | ✔️ | ✔️ | ✖️ |
| 9 | Audio bounce | ✖️ | ✖️ | ✖️ |
| 10 | Audio ripple | ✖️ | ✖️ | ✖️ |
| 11 | Always on | ✔️ | ✖️ | ✖️ |
| 12 | Type lighting | ✔️ | ✔️ | ✖️ |
| 13 | Aura sync | ✖️ | ✖️ | ✖️ |
| 255 | Off | ✖️ | ✖️ | ✖️ |

> 🌈 **The two rainbows bring their own colours.** Give them a colour list as
> well and you get one colour instead of all of them. Leave `colourmode = 0`.

### `speed`

`0` none · `1` slow · `2` medium · `3` fast

Effects that do not move ignore it. Use `0` for those; it reads more honestly
than a speed that does nothing.

### `direction`

`1` bottom to top · `2` top to bottom · `3` right to left · `4` left to right

### `colourmode`

| # | Meaning |
|---|---|
| 0 | none — the effect supplies its own |
| 1 | random — the keyboard picks |
| 2 | list — use the `colours` line |

### `colours`

`RRGGBB`, space separated, no `#` needed. Up to a handful; most effects use
one to three.

```ini
colours = 158DDD
colours = FF2D2D FF6A00 FFC400
```

`158DDD` is the blue this machine ships with. `A855F7` is Ananke's purple.

---

## 🗺️ Zones

This keyboard has **24 zones**, not per-key. Ananke keeps whatever zone list a
slot already holds and hands it straight back, so a template never has to name
them — and never accidentally shrinks a profile to a corner of the keyboard.

Editing which zones an effect covers is not in the format yet. When it is, it
will be a `zones =` line of numbers, and files without one will keep meaning
what they mean now.

---

## 📦 Ready-made examples

### 🌈 Rainbow everything

```ini
version = 1
[profile]
name = Rainbow wave, left to right
effect = 2
speed = 2
direction = 4
colourmode = 0
colours =
```

### 🌊 Legion blue, breathing

```ini
version = 1
[profile]
name = Legion blue, breathing
effect = 4
speed = 2
direction = 4
colourmode = 2
colours = 158DDD
```

### 🌇 Sunset wave

```ini
version = 1
[profile]
name = Sunset wave
effect = 5
speed = 2
direction = 4
colourmode = 2
colours = FF2D2D FF6A00 FFC400
```

### ⌨️ Reacts to typing

```ini
version = 1
[profile]
name = Type lighting, purple
effect = 12
speed = 2
direction = 4
colourmode = 2
colours = A855F7
```

### 🎵 Follows the music

```ini
version = 1
[profile]
name = Audio bounce
effect = 9
speed = 0
direction = 4
colourmode = 0
colours =
```

A full six-slot set is in [`example.ananke`](example.ananke).

---

## ✅ Trying it

1. **Keyboard** page → **Import**, pick the file.
2. Ananke says how many of the profiles the keyboard took. Not "done" — how
   many. The device refuses shapes it does not like, and a file written for
   another model may hold some of them.
3. Pick the slot at the top to see it.

To go the other way, **Export slots** writes all six of whatever the keyboard
currently holds, ready to send to somebody.

---

## 🧯 If something does not take

- **Nothing happens at all** — Ananke needs to run elevated, and the keyboard
  needs to be the Spectrum one. The **ⓘ** button at the bottom of the sidebar
  says whether it was found.
- **One profile refused** — that effect number is probably not supported on
  your keyboard. Try it on its own to find out which.
- **It went dark** — some effects need a colour and get none. Set
  `colourmode = 2` and give it one.
- **You want the shipped ones back** — Lenovo Vantage will rewrite its own
  defaults, and exporting before you experiment costs one click.

Nothing here is permanent. Every profile lives in the keyboard, survives
uninstalling Ananke, and can be set back.
