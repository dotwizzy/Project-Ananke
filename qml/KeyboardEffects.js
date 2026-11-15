.pragma library

// Geometry and preview behavior follow the Windows Ananke keyboard page.
var keys = [
    [["Esc",1],["F1",1],["F2",1],["F3",1],["F4",1],["F5",1],["F6",1],["F7",1],["F8",1],["F9",1],["F10",1],["F11",1],["F12",1],["Ins",1],["Del",1],["Home",1],["End",1],["PgUp",1],["PgDn",1]],
    [["~",1],["1",1],["2",1],["3",1],["4",1],["5",1],["6",1],["7",1],["8",1],["9",1],["0",1],["-",1],["=",1],["Backspace",2],["Num",1],["/",1],["*",1],["-",1]],
    [["Tab",1.5],["Q",1],["W",1],["E",1],["R",1],["T",1],["Y",1],["U",1],["I",1],["O",1],["P",1],["[",1],["]",1],["\\",1.5],["7",1],["8",1],["9",1],["+",1]],
    [["Caps",1.75],["A",1],["S",1],["D",1],["F",1],["G",1],["H",1],["J",1],["K",1],["L",1],[";",1],["'",1],["Enter",2.25],["4",1],["5",1],["6",1]],
    [["Shift",2.25],["Z",1],["X",1],["C",1],["V",1],["B",1],["N",1],["M",1],[",",1],[".",1],["/",1],["Shift",1.75],["▲",1],["1",1],["2",1],["3",1],["Enter",1]],
    [["Ctrl",1.25],["Fn",1.25],["Win",1.25],["Alt",1.25],["Space",5.5],["Alt",1.25],["Ctrl",1.25],["◄",1],["▼",1],["►",1],["0",2],[".",1]]
];

var names = ["Rainbow wave", "Screw rainbow", "Colour wave", "Colour pulse",
    "Colour change", "Smooth", "Always on", "Ripple", "Rain", "Type lighting",
    "Audio bounce", "Audio ripple", "Off"];
var codes = [2, 1, 5, 4, 3, 6, 11, 8, 7, 12, 9, 10, 255];
var presets = [[], [0x158ddd], [0xa855f7], [0xff2d2d], [0xffc400], [0x2dff6a],
    [0xffffff], [0xbfefff], [0x22e1ff], [0xff2d2d, 0xff6a00, 0xffc400],
    [0x2d6aff, 0x22e1ff, 0xbfefff], [0x2dff6a, 0x7cff3d, 0x22e1ff],
    [0xff2dc4, 0x8a2dff, 0x22e1ff]];
var presetNames = ["Random", "Legion blue", "Ananke purple", "Red", "Amber",
    "Green", "White", "Ice", "Cyan", "Sunset", "Ocean", "Forest", "Synthwave"];
var defaults = [-1, -1, 12, 1, 0, 0, 1, 8, 7, 2, -1, -1, -1];
var rainbow = [0xff2d2d, 0xffc400, 0x2dff6a, 0x22e1ff, 0x8a2dff, 0xff2dc4];
var pastel = [0xffb3ba, 0xffdfba, 0xffffba, 0xbaffc9, 0xbae1ff, 0xdabaff, 0xffbaf3];

function hasSpeed(effect) { return effect >= 0 && effect <= 9 && effect !== 6; }
function hasDirection(effect) { return effect === 0 || effect === 2; }
function period(speed) { return [4000, 2600, 1600][speed]; }
function frac(x) { return x - Math.floor(x); }
function hash(a, b) { return frac(Math.sin(a * 127.1 + b * 311.7) * 43758.547); }
function rgb(hex) { return [(hex >> 16) & 255, (hex >> 8) & 255, hex & 255]; }
function hue(h) {
    return [5,3,1].map(a => {
        const k = (a + frac(h) * 6) % 6;
        return 255 * (1 - Math.max(0, Math.min(k, 4-k, 1)));
    });
}
function pick(palette, index) { return rgb(palette[((index % palette.length) + palette.length) % palette.length]); }
function blend(palette, phase) {
    const start = Math.floor(phase), mix = frac(phase);
    const next = pick(palette, start + 1);
    return pick(palette, start).map((value, i) => value + mix * (next[i] - value));
}
function keyColor(effect, preset, x, row) {
    const colors = presets[preset];
    if (effect === 12) return rgb(0x1c1e28);
    if (effect <= 1) return pick(pastel, Math.floor(x * pastel.length + row));
    if (colors && colors.length) return pick(colors, Math.floor(x * colors.length));
    return rgb(0xbae1ff);
}
function led(effect, preset, direction, x, y, t, i, j, aspect) {
    const colors = presets[preset];
    const palette = colors && colors.length ? colors : rainbow;
    const pos = [1-x, x, 1-y, y][direction];
    const turn = 2 * Math.PI;
    let c = pick(palette, 0), b = 1;
    switch (effect) {
    case 0: c = hue(pos * 0.9 - t); break;
    case 1: c = hue(Math.atan2(y - 0.5, (x - 0.5) * aspect) / turn + t); break;
    case 2: {
        const phase = pos * 1.4 - t;
        b = 0.12 + 0.88 * Math.pow(0.5 + 0.5 * Math.cos(turn * phase), 2);
        c = pick(palette, Math.round(phase)); break;
    }
    case 3:
        b = 0.08 + 0.92 * (0.5 - 0.5 * Math.cos(turn * t));
        c = pick(palette, Math.floor(t)); break;
    case 4: c = blend(palette, t); break;
    case 5: c = colors && colors.length ? blend(palette, t * 0.5) : hue(t * 0.5); break;
    case 6: break;
    case 7: {
        const k = Math.floor(t);
        const d = Math.hypot((x - 0.2 - 0.6 * hash(k, 1)) * aspect, y - 0.2 - 0.6 * hash(k, 2));
        b = Math.max(0.06, (1 - Math.min(1, Math.abs(d - frac(t) * aspect * 0.9) * 3.5))
                     * (1 - frac(t) * 0.5)); break;
    }
    case 8: {
        const drop = frac(t * 1.2 + hash(i, 7)) * 1.6 - 0.3;
        b = y <= drop ? Math.max(0.05, 1 - (drop-y) * 3) : 0.05; break;
    }
    case 9: {
        const h = hash(i, j);
        b = h < 0.4 ? Math.max(0.05, 1 - frac(t * 1.5 + h * 3) * 2.5) : 0.05; break;
    }
    case 10:
        b = 1-y < 0.5 + 0.45 * Math.sin(t*12.6+i*0.7) * Math.sin(t*8.2+i*0.31) ? 1 : 0.05;
        c = hue(x * 300 / 360); break;
    case 11: {
        const d = Math.hypot((x - 0.5) * aspect, y - 0.5);
        c = hue(d * 0.5 - t);
        b = 0.3 + 0.7 * Math.max(0, Math.cos(turn * (d * 1.5 - t * 2))); break;
    }
    default: c = [40, 36, 33]; break;
    }
    return c.map(value => (value * b + 16 * (1-b)) / 255);
}
