"""Flat, Duolingo-style teddy mascots in a navy scrub cap. Writes teddy-*.svg and sheet.html."""
FUR, FUR_D, FUR_S, CREAM, PINK, INK = '#B67C4B', '#8E5B36', '#A46C3F', '#F7E4C9', '#E9B49A', '#2B1D2E'
NAVY, NAVY_D, NAVY_L, NAVY_E = '#2F5596', '#1E3A6B', '#4A72B8', '#5C84C8'


def cap(t=''):
    """Scrub cap drawn for a head centred on x=130 with its band at y=75; `t` moves or scales it."""
    return f'''<g transform="{t}">
    <path d="M200 68 C 216 64, 228 72, 232 86 M200 70 C 212 76, 217 86, 215 99" fill="none" stroke="{NAVY_D}" stroke-width="6.5" stroke-linecap="round"/>
    <path d="M57 75 C 46 50, 52 26, 76 15 C 92 6, 112 9, 130 7 C 150 5, 172 6, 187 17 C 209 29, 213 52, 203 75 C 166 59, 94 59, 57 75 Z" fill="{NAVY}"/>
    <path d="M187 17 C 209 29, 213 52, 203 75 C 192 70, 180 66.5, 167 64 C 180 50, 186 33, 187 17 Z" fill="#234378"/>
    <path d="M76 15 C 92 6, 112 9, 130 7 C 108 14, 86 26, 70 50 C 60 44, 62 24, 76 15 Z" fill="{NAVY_L}" opacity="0.7"/>
    <path d="M57 75 C 94 59, 166 59, 203 75" fill="none" stroke="{NAVY_D}" stroke-width="10" stroke-linecap="round"/>
    <path d="M62 70.5 C 96 56, 164 56, 198 70.5" fill="none" stroke="{NAVY_E}" stroke-width="2" stroke-linecap="round" opacity="0.8"/>
  </g>'''


def eye(cx, cy, rx=20, ry=22, look=4, white=True):
    if not white:
        return f'<ellipse cx="{cx}" cy="{cy}" rx="{rx}" ry="{ry}" fill="{INK}"/><circle cx="{cx + rx * 0.3}" cy="{cy - ry * 0.35}" r="{rx * 0.32}" fill="#fff"/>'
    return f'<ellipse cx="{cx}" cy="{cy}" rx="{rx}" ry="{ry}" fill="#fff"/><circle cx="{cx + look}" cy="{cy + 2}" r="{rx * 0.56}" fill="{INK}"/><circle cx="{cx + look + rx * 0.2}" cy="{cy - 3}" r="{rx * 0.2}" fill="#fff"/>'


def ears(lx, y, r):
    return ''.join(f'<circle cx="{x}" cy="{y}" r="{r}" fill="{FUR_D}"/><circle cx="{x + s * 2}" cy="{y + 2}" r="{r * 0.52}" fill="{PINK}"/>' for x, s in ((lx, 1), (260 - lx, -1)))


NOSE = f'<path d="M116 119 Q130 111 144 119 Q142 134 130 135 Q118 134 116 119 Z" fill="{INK}"/><ellipse cx="125" cy="119.5" rx="5" ry="2.2" fill="#fff" opacity="0.35"/>'
SMILE = f'<path d="M108 139 Q119 153 130 141 Q141 153 152 139" fill="none" stroke="{INK}" stroke-width="4.5" stroke-linecap="round" stroke-linejoin="round"/>'
SHADOW = '<ellipse cx="130" cy="268" rx="76" ry="8" fill="#000" opacity="0.16"/>'

# 1. Classic: big head on a small body, big white eyes, one arm up.
T1 = f'''{SHADOW}
  <rect x="74" y="238" width="48" height="30" rx="15" fill="{FUR_D}"/><rect x="138" y="238" width="48" height="30" rx="15" fill="{FUR_D}"/>
  <path d="M130 150 C 178 150, 192 196, 190 226 C 188 256, 160 262, 130 262 C 100 262, 72 256, 70 226 C 68 196, 82 150, 130 150 Z" fill="{FUR}"/>
  <path d="M130 184 C 154 184, 162 208, 161 228 C 160 248, 147 255, 130 255 C 113 255, 100 248, 99 228 C 98 208, 106 184, 130 184 Z" fill="{CREAM}"/>
  <rect x="62" y="180" width="28" height="50" rx="14" fill="{FUR_D}" transform="rotate(16 76 205)"/>
  <rect x="176" y="150" width="28" height="52" rx="14" fill="{FUR_D}" transform="rotate(38 190 176)"/>
  {ears(42, 58, 27)}
  <path d="M130 30 C 186 30, 216 70, 216 108 C 216 152, 178 174, 130 174 C 82 174, 44 152, 44 108 C 44 70, 74 30, 130 30 Z" fill="{FUR}"/>
  <path d="M60 150 C 84 170, 176 170, 200 150 C 186 168, 160 174, 130 174 C 100 174, 74 168, 60 150 Z" fill="{FUR_S}"/>
  {cap()}
  <ellipse cx="130" cy="134" rx="44" ry="29" fill="{CREAM}"/>
  {eye(98, 98)}{eye(162, 98, look=-4)}
  {NOSE}{SMILE}'''

# 2. One piece: head and body in a single rounded shape, the way Duo is built, with a cream face mask.
T2 = f'''{SHADOW}
  <rect x="78" y="244" width="44" height="24" rx="12" fill="{FUR_D}"/><rect x="138" y="244" width="44" height="24" rx="12" fill="{FUR_D}"/>
  {ears(48, 56, 27)}
  <path d="M38 176 C 22 190, 24 222, 44 232 C 56 220, 58 196, 54 178 Z" fill="{FUR_D}"/>
  <path d="M222 176 C 238 190, 236 222, 216 232 C 204 220, 202 196, 206 178 Z" fill="{FUR_D}"/>
  <path d="M130 34 C 186 34, 214 72, 214 122 L 214 196 C 214 240, 182 258, 130 258 C 78 258, 46 240, 46 196 L 46 122 C 46 72, 74 34, 130 34 Z" fill="{FUR}"/>
  <path d="M130 196 C 160 196, 172 214, 170 232 C 168 250, 150 254, 130 254 C 110 254, 92 250, 90 232 C 88 214, 100 196, 130 196 Z" fill="{CREAM}"/>
  {cap('translate(0 4)')}
  <path d="M130 84 C 144 74, 190 76, 194 112 C 197 138, 176 150, 160 148 C 152 160, 108 160, 100 148 C 84 150, 63 138, 66 112 C 70 76, 116 74, 130 84 Z" fill="{CREAM}"/>
  {eye(101, 112, 21, 23)}{eye(159, 112, 21, 23, look=-4)}
  <g transform="translate(0 12)">{NOSE}</g>
  <path d="M114 154 Q130 166 146 154" fill="none" stroke="{INK}" stroke-width="4.5" stroke-linecap="round" transform="translate(0 -2)"/>'''

# 3. Sitting plush: seated like a toy bear, paw pads forward, solid eyes with one highlight.
T3 = f'''{SHADOW}
  <ellipse cx="130" cy="216" rx="64" ry="50" fill="{FUR}"/>
  <ellipse cx="130" cy="222" rx="36" ry="32" fill="{CREAM}"/>
  <rect x="50" y="176" width="30" height="56" rx="15" fill="{FUR_D}" transform="rotate(20 65 204)"/>
  <rect x="180" y="176" width="30" height="56" rx="15" fill="{FUR_D}" transform="rotate(-20 195 204)"/>
  <circle cx="84" cy="246" r="25" fill="{FUR_D}"/><ellipse cx="84" cy="248" rx="13" ry="14" fill="{PINK}"/>
  <circle cx="176" cy="246" r="25" fill="{FUR_D}"/><ellipse cx="176" cy="248" rx="13" ry="14" fill="{PINK}"/>
  {ears(40, 58, 28)}
  <ellipse cx="130" cy="104" rx="86" ry="72" fill="{FUR}"/>
  <path d="M62 148 C 88 172, 172 172, 198 148 C 184 168, 160 176, 130 176 C 100 176, 76 168, 62 148 Z" fill="{FUR_S}"/>
  {cap()}
  <ellipse cx="130" cy="136" rx="38" ry="28" fill="{CREAM}"/>
  {eye(94, 104, 11, 13, white=False)}{eye(166, 104, 11, 13, white=False)}
  <ellipse cx="72" cy="128" rx="11" ry="7" fill="#EE8F78" opacity="0.55"/><ellipse cx="188" cy="128" rx="11" ry="7" fill="#EE8F78" opacity="0.55"/>
  <g transform="translate(0 4)">{NOSE}{SMILE}</g>'''

OPTS = [('1-classic', T1, '1. Classic', 'Big head, big eyes, one arm up'), ('2-one-piece', T2, '2. One piece', 'Head and body in one shape, like Duo'), ('3-sitting', T3, '3. Sitting plush', 'Seated toy bear, paw pads forward')]
for name, body, label, _ in OPTS:
    open(f'teddy-{name}.svg', 'w').write(f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 260 280" role="img" aria-label="Teddy mascot in a scrub cap: {label[3:].lower()}">\n  {body}\n</svg>\n')

html = '<body style="margin:0;font:600 22px/1.2 system-ui;display:grid;grid-template-columns:repeat(3,400px)">' + ''.join(
    f'<div style="background:{bg};color:{fg};padding:26px 30px 14px"><div>{t if i == 0 else "&nbsp;"}</div><div style="font-weight:400;font-size:16px;opacity:.75;height:22px;margin-top:4px">{d if i == 0 else ""}</div><img src="teddy-{n}.svg" width="340" style="display:block;margin-top:8px"></div>'
    for i, (bg, fg) in enumerate([('#0C1728', '#EEF2F8'), ('#F7F7F7', '#191919')]) for n, _, t, d in OPTS) + '</body>'
open('sheet.html', 'w').write(html)
