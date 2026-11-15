.pragma library

// Tonal roles ported from Ananke Windows Theme.cs, baseline 38838b8.
// CIELAB preserves the accent hue while selecting readable surface tones.
function linear(v) { return v <= 0.04045 ? v / 12.92 : Math.pow((v + 0.055) / 1.055, 2.4); }
function gamma(v) { return v <= 0.0031308 ? v * 12.92 : 1.055 * Math.pow(v, 1 / 2.4) - 0.055; }
function labF(v) { return v > 216 / 24389 ? Math.cbrt(v) : (24389 / 27 * v + 16) / 116; }
function labInverse(v) { let c = v * v * v; return c > 216 / 24389 ? c : (116 * v - 16) / (24389 / 27); }
function lch(color) {
    let r = linear(color.r), g = linear(color.g), b = linear(color.b);
    let x = labF((0.4124564*r + 0.3575761*g + 0.1804375*b) / 0.95047);
    let y = labF(0.2126729*r + 0.7151522*g + 0.0721750*b);
    let z = labF((0.0193339*r + 0.1191920*g + 0.9503041*b) / 1.08883);
    let a = 500 * (x-y), bb = 200 * (y-z);
    return { hue: (Math.atan2(bb,a)*180/Math.PI+360)%360, chroma: Math.sqrt(a*a+bb*bb) };
}
function tone(hue, chroma, lightness) {
    if (lightness >= 100) return Qt.rgba(1,1,1,1);
    if (lightness <= 0) return Qt.rgba(0,0,0,1);
    let h = hue*Math.PI/180;
    for(let i=0;i<40;i++) {
        let fy=(lightness+16)/116;
        let x=0.95047*labInverse(fy+chroma*Math.cos(h)/500);
        let y=labInverse(fy), z=1.08883*labInverse(fy-chroma*Math.sin(h)/200);
        let r=gamma(3.2404542*x-1.5371385*y-0.4985314*z);
        let g=gamma(-0.9692660*x+1.8760108*y+0.0415560*z);
        let b=gamma(0.0556434*x-0.2040259*y+1.0572252*z);
        if(r>=-0.001 && r<=1.001 && g>=-0.001 && g<=1.001 && b>=-0.001 && b<=1.001)
            return Qt.rgba(Math.max(0,Math.min(1,r)),Math.max(0,Math.min(1,g)),Math.max(0,Math.min(1,b)),1);
        chroma*=0.9;
    }
    return Qt.rgba(lightness/100,lightness/100,lightness/100,1);
}
function scheme(seed, light) {
    let c=lch(seed);
    if(c.chroma<8) c={hue:lch(Qt.rgba(0,120/255,212/255,1)).hue,chroma:8};
    let h=c.hue, p=Math.max(c.chroma,36);
    return {
        bg:tone(h,4,light?98:6), pane:tone(h,4,light?96:10),
        card:tone(h,4,light?94:12), tile:tone(h,4,light?92:17),
        ink:tone(h,4,light?10:90), faint:tone(h,8,light?30:80),
        accent:tone(h,p,light?40:80), primaryInk:tone(h,p,light?100:20),
        selection:tone(h,p,light?90:30),
        track:tone(h,4,light?90:22), outline:tone(h,8,light?50:60),
        outlineVariant:tone(h,8,light?80:30)
    };
}
