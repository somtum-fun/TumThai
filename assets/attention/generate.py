#!/usr/bin/env python3
"""
Flat illustrations for the TumThai!Next startup "ATTENTION!" screen (StartupPrecautionsScreen).

Every panel is a 220x170 canvas, split into layers that the screen moves independently (device, moving part,
hand). Each layer is written as an SVG here and rasterised at 3x with rsvg-convert into
osu.Game/Resources/Textures/Intro/Attention/<name>.png. Contact points used by the C# code are listed in CONTACTS.

    python3 assets/attention/generate.py            # writes PNGs (+ SVGs into assets/attention/out/)
"""
import math
import os
import subprocess

W, H = 220, 170
SCALE = 3

ROOT = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(ROOT, '..', '..'))
SVG_OUT = os.path.join(ROOT, 'out')
PNG_OUT = os.path.join(REPO, 'osu.Game', 'Resources', 'Textures', 'Intro', 'Attention')

# palette (flat, no gradients)
NAVY = '#1E2B48'        # hand
NAVY_DARK = '#121A2E'   # cuff
NAVY_LINE = '#3A4D78'   # finger separations, nail
WHITE = '#FFFFFF'
LIGHT = '#DCE2EC'
MID = '#B3BDCF'
DEEP = '#8793AB'
SLATE = '#3A4763'
SLATE_TOP = '#56637F'
SLATE_AREA = '#48556F'
SCREEN = '#EEF2F8'
PINK = '#FF66AB'
PINK_SOFT = '#FFD3E6'
SHADOW = '#C99A10'      # flat ground shadow on the yellow panel

# fingertip / nib positions, also used by StartupPrecautionsScreen.cs
CONTACTS = {
    'keypad': (82, 99),
    'mouse': (86, 86),
    'pen': (104, 120),
    'phone': (100, 95),
    'trace_start': (66, 100),
    'trace_end': (154, 100),
}


def svg(body):
    return (f'<svg xmlns="http://www.w3.org/2000/svg" width="{W}" height="{H}" viewBox="0 0 {W} {H}">'
            f'{body}</svg>')


def finger(x1, y1, x2, y2, w, colour=NAVY):
    return (f'<line x1="{x1}" y1="{y1}" x2="{x2}" y2="{y2}" stroke="{colour}" stroke-width="{w}" '
            f'stroke-linecap="round"/>')


def crease(points, colour=NAVY_LINE, w=1.6):
    d = 'M' + ' L'.join(f'{x},{y}' for x, y in points)
    return f'<path d="{d}" fill="none" stroke="{colour}" stroke-width="{w}" stroke-linecap="round" stroke-linejoin="round"/>'


def place(inner, at, angle, scale=0.8):
    """Moves a drawing made with its tip at (0, 0) so the tip lands on `at`, rotated by `angle` degrees."""
    return f'<g transform="translate({at[0]},{at[1]}) rotate({angle}) scale({scale})">{inner}</g>'


# ---------------------------------------------------------------- hands (drawn pointing straight down, tip at 0,0)

def pointing_hand():
    s = []
    # cuff
    s.append(f'<rect x="-15" y="-104" width="52" height="15" rx="5" fill="{NAVY_DARK}"/>')
    # back of the hand
    s.append(f'<path d="M-13,-92 L35,-92 Q38,-92 38,-86 L38,-58 Q38,-40 22,-38 L-4,-38 Q-13,-38 -13,-50 Z" fill="{NAVY}"/>')
    # curled middle / ring / little finger knuckles
    s.append(f'<circle cx="12" cy="-40" r="9.5" fill="{NAVY}"/>')
    s.append(f'<circle cx="23.5" cy="-42.5" r="9" fill="{NAVY}"/>')
    s.append(f'<circle cx="33" cy="-48" r="7.5" fill="{NAVY}"/>')
    # index finger (two segments, very slightly bent)
    s.append(finger(0, -7, -1, -30, 14))
    s.append(finger(-1, -30, -2, -50, 14.5))
    # thumb resting against the index finger
    s.append(finger(-11, -76, -8, -54, 12.5))
    # details
    s.append(crease([(3.5, -15), (3.5, -6)], NAVY_LINE, 4.2))                 # nail
    s.append(crease([(-3, -31), (2.5, -30)]))                                   # index knuckle crease
    s.append(crease([(-5.5, -70), (-3, -54)]))                                  # thumb edge
    s.append(crease([(17.5, -45), (17.8, -38)]))                                # between curled fingers
    s.append(crease([(28.5, -48), (29, -42)]))
    return ''.join(s)


def pen_with_hand():
    s = []
    # back of the hand behind the pen (on its upper side once tilted), cuff at the wrist
    s.append(f'<rect x="-36" y="-108" width="46" height="13" rx="5" fill="{NAVY_DARK}"/>')
    s.append(f'<path d="M-36,-98 L8,-98 Q12,-98 12,-92 L12,-62 Q12,-46 -2,-44 L-20,-44 Q-36,-44 -36,-60 Z" fill="{NAVY}"/>')
    # curled ring / little fingers peeking out under the pen
    s.append(f'<circle cx="7" cy="-50" r="8.5" fill="{NAVY}"/>')
    s.append(f'<circle cx="13" cy="-60" r="7" fill="{NAVY}"/>')

    # the pen: nib, grip, barrel, end cap (pointing straight down, nib tip at 0,0)
    s.append(f'<path d="M0,0 L-4.5,-12 L4.5,-12 Z" fill="{NAVY_DARK}" stroke="{NAVY_DARK}" stroke-width="1.6" stroke-linejoin="round"/>')
    s.append(f'<rect x="-5.5" y="-42" width="11" height="31" rx="3" fill="{PINK}"/>')
    s.append(f'<rect x="-5.5" y="-132" width="11" height="94" rx="4" fill="{WHITE}"/>')
    s.append(f'<rect x="1.5" y="-132" width="4" height="94" rx="2" fill="{LIGHT}"/>')
    s.append(f'<rect x="-5.5" y="-140" width="11" height="12" rx="5.5" fill="{SLATE}"/>')

    # index finger resting along the top of the grip, thumb wrapped over the front
    s.append(finger(-16, -66, -9, -44, 12.5))
    s.append(finger(-9, -44, -5, -24, 11.5))
    s.append(finger(12, -70, 6, -34, 12.5))
    s.append(crease([(9.2, -44), (8.4, -37)], NAVY_LINE, 4))          # thumb nail
    s.append(crease([(-12.5, -45), (-6, -43)]))                       # index knuckle
    s.append(crease([(-30, -86), (-12, -86)]))                        # knuckle line
    return ''.join(s)


# ---------------------------------------------------------------- devices

def ground(cx, cy, rx, ry=6.5):
    return f'<ellipse cx="{cx}" cy="{cy}" rx="{rx}" ry="{ry}" fill="{SHADOW}"/>'


def keycap(cx, top):
    return (f'<rect x="{cx - 24}" y="{top}" width="48" height="27" rx="8" fill="{MID}"/>'
            f'<rect x="{cx - 19}" y="{top - 2}" width="38" height="19" rx="6" fill="{WHITE}"/>'
            f'<rect x="{cx - 13}" y="{top + 3}" width="26" height="9" rx="4" fill="{LIGHT}"/>')


def keypad_device():
    s = [ground(110, 151, 82)]
    s.append(f'<rect x="34" y="118" width="152" height="30" rx="10" fill="{DEEP}"/>')     # front
    s.append(f'<rect x="34" y="104" width="152" height="28" rx="10" fill="{LIGHT}"/>')    # top
    s.append(f'<rect x="56" y="110" width="52" height="14" rx="5" fill="{MID}"/>')        # left key well
    s.append(keycap(138, 97))
    s.append(f'<circle cx="172" cy="133" r="3" fill="{PINK}"/>')                          # status light
    s.append(f'<rect x="46" y="131" width="18" height="3" rx="1.5" fill="{MID}"/>')
    return svg(''.join(s))


def keypad_key():
    return svg(keycap(82, 97))


def keypad_hand():
    return svg(place(pointing_hand(), CONTACTS['keypad'], 24))


def mouse_device():
    body = ('M110,60 C140,60 148,84 148,108 C148,142 134,160 110,160 '
            'C86,160 72,142 72,108 C72,84 80,60 110,60 Z')
    s = [f'<ellipse cx="114" cy="158" rx="40" ry="7" fill="{SHADOW}"/>']
    s.append(f'<path d="M110,60 C110,40 92,36 78,28 S56,14 52,-4" fill="none" stroke="{SLATE}" stroke-width="4.5" stroke-linecap="round"/>')
    s.append(f'<defs><clipPath id="m"><path d="{body}"/></clipPath></defs>')
    s.append(f'<path d="{body}" fill="{WHITE}"/>')
    s.append(f'<rect x="60" y="104" width="100" height="70" fill="{LIGHT}" clip-path="url(#m)"/>')     # palm rest
    s.append(f'<rect x="138" y="50" width="20" height="120" fill="{MID}" opacity="0.55" clip-path="url(#m)"/>')  # flat side
    s.append(f'<path d="M73,104 Q110,110 147,104" fill="none" stroke="{DEEP}" stroke-width="2"/>')
    s.append(f'<line x1="110" y1="60" x2="110" y2="106" stroke="{DEEP}" stroke-width="2"/>')
    s.append(f'<rect x="104.5" y="70" width="11" height="22" rx="5.5" fill="{SLATE}"/>')       # wheel
    s.append(f'<rect x="107" y="74" width="6" height="3" rx="1.5" fill="{SLATE_TOP}"/>')
    s.append(f'<rect x="107" y="80" width="6" height="3" rx="1.5" fill="{SLATE_TOP}"/>')
    s.append(f'<rect x="107" y="86" width="6" height="3" rx="1.5" fill="{SLATE_TOP}"/>')
    return svg(''.join(s))


def mouse_hand():
    return svg(place(pointing_hand(), CONTACTS['mouse'], 34))


def tablet_device():
    s = [ground(110, 151, 88)]
    s.append(f'<rect x="22" y="120" width="176" height="28" rx="9" fill="{SLATE}"/>')
    s.append(f'<rect x="22" y="104" width="176" height="30" rx="9" fill="{SLATE_TOP}"/>')
    s.append(f'<rect x="58" y="108" width="122" height="22" rx="4" fill="{SLATE_AREA}"/>')
    # active-area corner marks
    for (x, y, dx, dy) in [(62, 111, 1, 1), (176, 111, -1, 1), (62, 127, 1, -1), (176, 127, -1, -1)]:
        s.append(crease([(x + 7 * dx, y), (x, y), (x, y + 4 * dy)], LIGHT, 1.6))
    # express keys
    for i, y in enumerate((108.5, 116, 123.5)):
        s.append(f'<rect x="32" y="{y}" width="16" height="5.5" rx="2.5" fill="{DEEP if i else LIGHT}"/>')
    s.append(f'<rect x="96" y="139" width="28" height="3" rx="1.5" fill="{SLATE_TOP}"/>')
    return svg(''.join(s))


def tablet_pen():
    return svg(place(pen_with_hand(), CONTACTS['pen'], 34, 0.85))


def phone_device():
    s = [f'<rect x="38" y="56" width="152" height="86" rx="15" fill="{SHADOW}"/>']
    s.append(f'<rect x="32" y="50" width="152" height="86" rx="15" fill="{SLATE}"/>')
    s.append(f'<rect x="43" y="58" width="130" height="70" rx="7" fill="{SCREEN}"/>')
    s.append(f'<circle cx="37.8" cy="93" r="2.2" fill="{SLATE_TOP}"/>')
    s.append(f'<rect x="178.5" y="80" width="2.5" height="26" rx="1.25" fill="{SLATE_TOP}"/>')
    cx, cy = CONTACTS['phone']
    s.append(f'<circle cx="{cx}" cy="{cy}" r="23" fill="none" stroke="{PINK_SOFT}" stroke-width="2.5"/>')
    s.append(f'<circle cx="{cx}" cy="{cy}" r="15" fill="{WHITE}"/>')
    s.append(f'<circle cx="{cx}" cy="{cy}" r="12" fill="{PINK}"/>')
    # score-ish bar at the top of the screen
    s.append(f'<rect x="50" y="63" width="40" height="3.5" rx="1.75" fill="{LIGHT}"/>')
    s.append(f'<rect x="50" y="63" width="26" height="3.5" rx="1.75" fill="{PINK}"/>')
    return svg(''.join(s))


def phone_hand():
    return svg(place(pointing_hand(), CONTACTS['phone'], 22))


def trace_device():
    s = [f'<rect x="28" y="44" width="176" height="108" rx="13" fill="{SHADOW}"/>']
    s.append(f'<rect x="22" y="38" width="176" height="108" rx="13" fill="{SLATE}"/>')
    s.append(f'<rect x="32" y="47" width="156" height="90" rx="5" fill="{SCREEN}"/>')
    s.append(f'<circle cx="27.2" cy="92" r="2.2" fill="{SLATE_TOP}"/>')
    (x1, y), (x2, _) = CONTACTS['trace_start'], CONTACTS['trace_end']
    s.append(finger(x1, y, x2, y, 28, PINK))
    s.append(finger(x1, y, x2, y, 22, PINK_SOFT))
    s.append(f'<circle cx="{x2}" cy="{y}" r="12" fill="none" stroke="{PINK}" stroke-width="2.5"/>')
    s.append(f'<circle cx="{x1}" cy="{y}" r="14" fill="{WHITE}"/>')
    s.append(f'<circle cx="{x1}" cy="{y}" r="11" fill="{PINK}"/>')
    return svg(''.join(s))


def trace_hand():
    return svg(place(pointing_hand(), CONTACTS['trace_start'], 18))


LAYERS = {
    'keypad-device': keypad_device,
    'keypad-key': keypad_key,
    'keypad-hand': keypad_hand,
    'mouse-device': mouse_device,
    'mouse-hand': mouse_hand,
    'tablet-device': tablet_device,
    'tablet-pen': tablet_pen,
    'phone-device': phone_device,
    'phone-hand': phone_hand,
    'trace-device': trace_device,
    'trace-hand': trace_hand,
}


# small icons: (name, width, height, svg body)
ICONS = [
    ('eye', 30, 22,
     # almond outline (two arcs meeting in soft points), iris + pupil + highlight
     '<path d="M2.5,11 Q15,-1.5 27.5,11 Q15,23.5 2.5,11 Z" fill="none" stroke="#FFFFFF" stroke-width="2.6" stroke-linejoin="round"/>'
     '<circle cx="15" cy="11" r="5.4" fill="#9EE8FF"/>'
     '<circle cx="15" cy="11" r="2.5" fill="#1A212C"/>'
     '<circle cx="16.8" cy="9.2" r="1.1" fill="#FFFFFF"/>'),
]


def main():
    os.makedirs(SVG_OUT, exist_ok=True)
    os.makedirs(PNG_OUT, exist_ok=True)

    for name, w, h, body in ICONS:
        svg_path = os.path.join(SVG_OUT, f'{name}.svg')
        with open(svg_path, 'w') as f:
            f.write(f'<svg xmlns="http://www.w3.org/2000/svg" width="{w}" height="{h}" viewBox="0 0 {w} {h}">{body}</svg>')
        subprocess.run(['rsvg-convert', '-w', str(w * 4), '-h', str(h * 4), '-o',
                        os.path.join(PNG_OUT, f'{name}.png'), svg_path], check=True)

    for name, make in LAYERS.items():
        svg_path = os.path.join(SVG_OUT, f'{name}.svg')
        with open(svg_path, 'w') as f:
            f.write(make())
        subprocess.run(['rsvg-convert', '-w', str(W * SCALE), '-h', str(H * SCALE), '-o',
                        os.path.join(PNG_OUT, f'{name}.png'), svg_path], check=True)

    print('contacts:', CONTACTS)


if __name__ == '__main__':
    main()
