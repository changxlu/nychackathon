def cap(l, r, by, ty, uid, flat=False, line=False):
    w, h, c = r-l, by-ty, (l+r)/2
    crown = f"M{l} {by} C{l-0.07*w:.1f} {by-0.55*h:.1f}, {l+0.12*w:.1f} {ty}, {c} {ty} C{r-0.12*w:.1f} {ty}, {r+0.07*w:.1f} {by-0.55*h:.1f}, {r} {by} C{r-0.25*w:.1f} {by-0.2*h:.1f}, {l+0.25*w:.1f} {by-0.2*h:.1f}, {l} {by} Z"
    brim = f"M{l} {by} C{l+0.25*w:.1f} {by-0.2*h:.1f}, {r-0.25*w:.1f} {by-0.2*h:.1f}, {r} {by}"
    ties = f'<path d="M{r-2} {by-5} c{0.1*w:.1f} -3, {0.17*w:.1f} 4, {0.2*w:.1f} {0.2*h:.1f} M{r-2} {by-3} c{0.07*w:.1f} 5, {0.1*w:.1f} 12, {0.09*w:.1f} {0.36*h:.1f}" fill="none" stroke="#1E3A6B" stroke-width="{0.04*w:.1f}" stroke-linecap="round"/>'
    if line:
        return ties + f'<path d="{crown}" fill="#2F5596" stroke="#1E3A6B" stroke-width="4" stroke-linejoin="round"/><path d="{brim}" fill="none" stroke="#1E3A6B" stroke-width="{0.055*w:.1f}" stroke-linecap="round"/>'
    if flat:
        return ties + f'<path d="{crown}" fill="#2F5596"/><path d="{brim}" fill="none" stroke="#1E3A6B" stroke-width="{0.06*w:.1f}" stroke-linecap="round"/>'
    seams = "".join(f'<path d="M{c+d*w:.1f} {ty+abs(d)*0.5*h+1:.1f} C{c+d*1.25*w:.1f} {ty+0.35*h:.1f}, {c+d*1.3*w:.1f} {ty+0.6*h:.1f}, {c+d*1.2*w:.1f} {by-0.19*h+abs(d)*0.25*h:.1f}"/>' for d in (-0.24, 0, 0.24))
    return ties + f'''<clipPath id="c{uid}"><path d="{crown}"/></clipPath>
      <path d="{crown}" fill="#2F5596"/>
      <g clip-path="url(#c{uid})"><ellipse cx="{r+0.02*w:.1f}" cy="{by-0.3*h:.1f}" rx="{0.24*w:.1f}" ry="{0.8*h:.1f}" fill="#234378"/><ellipse cx="{l+0.24*w:.1f}" cy="{ty+0.22*h:.1f}" rx="{0.2*w:.1f}" ry="{0.2*h:.1f}" fill="#4A72B8" opacity="0.6" transform="rotate(-28 {l+0.24*w:.1f} {ty+0.22*h:.1f})"/>
      <g fill="none" stroke="#1E3A6B" stroke-width="2.2" stroke-linecap="round" opacity="0.75">{seams}</g></g>
      <path d="{brim}" fill="none" stroke="#1E3A6B" stroke-width="{0.065*w:.1f}" stroke-linecap="round"/>'''

def svg(body, label):
    return f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 260 280" role="img" aria-label="{label}">\n{body}\n</svg>\n'

F, D, C_, P = '#A9744A', '#865734', '#F2DEC4', '#E2B79B'
INK = '#2B1D2E'

# A: softened version of the current mascot: small dark eyes, smaller head, no blush.
A = f'''  <ellipse cx="130" cy="268" rx="76" ry="7" fill="#000" opacity="0.14"/>
  <path d="M160 246 C 206 262, 246 244, 246 206 C 246 196, 232 196, 231 206 C 229 230, 204 236, 172 222 Z" fill="{D}"/>
  <ellipse cx="98" cy="262" rx="32" ry="10" fill="{D}"/><ellipse cx="162" cy="262" rx="32" ry="10" fill="{D}"/>
  <path d="M130 140 C 178 140, 194 192, 192 226 C 190 256, 162 264, 130 264 C 98 264, 70 256, 68 226 C 66 192, 82 140, 130 140 Z" fill="{F}"/>
  <path d="M130 172 C 158 172, 167 204, 166 228 C 165 250, 149 258, 130 258 C 111 258, 95 250, 94 228 C 93 204, 102 172, 130 172 Z" fill="{C_}"/>
  <rect x="70" y="176" width="22" height="44" rx="11" fill="{D}" transform="rotate(16 81 198)"/>
  <rect x="168" y="176" width="22" height="44" rx="11" fill="{D}" transform="rotate(-16 179 198)"/>
  <circle cx="76" cy="62" r="17" fill="{D}"/><circle cx="78" cy="64" r="8.500" fill="{P}"/>
  <circle cx="184" cy="62" r="17" fill="{D}"/><circle cx="182" cy="64" r="8.500" fill="{P}"/>
  <path d="M130 44 C 174 44, 196 76, 196 106 C 196 140, 166 158, 130 158 C 94 158, 64 140, 64 106 C 64 76, 86 44, 130 44 Z" fill="{F}"/>
  {cap(72, 188, 80, 26, 'a')}
  <ellipse cx="130" cy="128" rx="33" ry="23" fill="{C_}"/>
  <ellipse cx="104" cy="103" rx="7" ry="8" fill="{INK}"/><circle cx="106.500" cy="100" r="2.400" fill="#fff"/>
  <ellipse cx="156" cy="103" rx="7" ry="8" fill="{INK}"/><circle cx="158.500" cy="100" r="2.400" fill="#fff"/>
  <path d="M120 116 Q130 111 140 116 Q138 126 130 127 Q122 126 120 116 Z" fill="{INK}"/>
  <path d="M113 132 Q122 143 130 133 Q138 143 147 132" fill="none" stroke="{INK}" stroke-width="3.500" stroke-linecap="round" stroke-linejoin="round"/>'''

# B: naturalistic: small head, tapered muzzle, bead eyes, shaded fur, paws at the chest, long feet.
B = f'''  <defs><linearGradient id="fur" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#8E623F"/><stop offset="1" stop-color="#B58458"/></linearGradient>
  <linearGradient id="face" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#946742"/><stop offset="1" stop-color="#B98A60"/></linearGradient></defs>
  <ellipse cx="132" cy="268" rx="86" ry="7" fill="#000" opacity="0.14"/>
  <path d="M176 250 C 214 262, 248 258, 252 240 C 254 231, 244 228, 240 236 C 234 246, 208 242, 184 228 Z" fill="#7A5335"/>
  <path d="M70 262 C 70 252, 96 250, 122 256 C 126 260, 124 266, 118 266 L 78 266 C 72 266, 70 265, 70 262 Z" fill="#7A5335"/>
  <path d="M190 262 C 190 252, 164 250, 138 256 C 134 260, 136 266, 142 266 L 182 266 C 188 266, 190 265, 190 262 Z" fill="#7A5335"/>
  <path d="M130 128 C 168 128, 200 176, 200 220 C 200 252, 170 264, 130 264 C 90 264, 60 252, 60 220 C 60 176, 92 128, 130 128 Z" fill="url(#fur)"/>
  <path d="M130 160 C 152 160, 168 192, 168 222 C 168 248, 150 258, 130 258 C 110 258, 92 248, 92 222 C 92 192, 108 160, 130 160 Z" fill="#E6CDB0"/>
  <path d="M96 166 C 104 176, 112 190, 118 198 C 122 204, 116 210, 110 206 C 100 198, 90 184, 86 174 Z" fill="#8A5E3C"/>
  <path d="M164 166 C 156 176, 148 190, 142 198 C 138 204, 144 210, 150 206 C 160 198, 170 184, 174 174 Z" fill="#8A5E3C"/>
  <ellipse cx="116" cy="204" rx="7" ry="6" fill="#5E3F29"/><ellipse cx="144" cy="204" rx="7" ry="6" fill="#5E3F29"/>
  <ellipse cx="86" cy="62" rx="13" ry="15" fill="#7A5335" transform="rotate(-18 86 62)"/><ellipse cx="87" cy="64" rx="7" ry="9" fill="#C99C82" transform="rotate(-18 87 64)"/>
  <ellipse cx="174" cy="62" rx="13" ry="15" fill="#7A5335" transform="rotate(18 174 62)"/><ellipse cx="173" cy="64" rx="7" ry="9" fill="#C99C82" transform="rotate(18 173 64)"/>
  <path d="M130 48 C 162 48, 184 70, 186 98 C 188 112, 180 122, 168 132 C 158 142, 146 150, 130 150 C 114 150, 102 142, 92 132 C 80 122, 72 112, 74 98 C 76 70, 98 48, 130 48 Z" fill="url(#face)"/>
  {cap(80, 180, 78, 30, 'b')}
  <path d="M130 100 C 146 100, 158 112, 156 128 C 154 142, 144 148, 130 148 C 116 148, 106 142, 104 128 C 102 112, 114 100, 130 100 Z" fill="#E6CDB0"/>
  <circle cx="102" cy="98" r="5.500" fill="#1F1512"/><circle cx="103.800" cy="96.200" r="1.700" fill="#fff"/>
  <circle cx="158" cy="98" r="5.500" fill="#1F1512"/><circle cx="159.800" cy="96.200" r="1.700" fill="#fff"/>
  <path d="M121 113 Q130 108 139 113 Q138 123 130 124 Q122 123 121 113 Z" fill="#2A1C17"/>
  <path d="M130 124 L130 130 M118 131 Q124 138 130 130 Q136 138 142 131" fill="none" stroke="#2A1C17" stroke-width="2.600" stroke-linecap="round" stroke-linejoin="round"/>
  <g fill="none" stroke="#7A5335" stroke-width="2" stroke-linecap="round" opacity="0.7"><path d="M78 108 l-6 3 M80 116 l-6 4 M182 108 l6 3 M180 116 l6 4"/></g>'''

# C: geometric and minimal: flat shapes, dot eyes, no mouth detail.
G, GD = '#9E7150', '#7D5638'
C = f'''  <path d="M168 250 C 210 258, 240 244, 240 214" fill="none" stroke="{GD}" stroke-width="14" stroke-linecap="round"/>
  <rect x="68" y="252" width="56" height="16" rx="8" fill="{GD}"/><rect x="136" y="252" width="56" height="16" rx="8" fill="{GD}"/>
  <rect x="68" y="136" width="124" height="128" rx="60" fill="{G}"/>
  <rect x="98" y="170" width="64" height="88" rx="32" fill="#EFE0CB"/>
  <circle cx="78" cy="66" r="16" fill="{GD}"/><circle cx="182" cy="66" r="16" fill="{GD}"/>
  <circle cx="130" cy="104" r="60" fill="{G}"/>
  {cap(72, 188, 82, 30, 'c', flat=True)}
  <ellipse cx="130" cy="128" rx="30" ry="21" fill="#EFE0CB"/>
  <circle cx="106" cy="104" r="5" fill="{INK}"/><circle cx="154" cy="104" r="5" fill="{INK}"/>
  <ellipse cx="130" cy="120" rx="8" ry="5.500" fill="{INK}"/>
  <path d="M122 133 Q130 139 138 133" fill="none" stroke="{INK}" stroke-width="3" stroke-linecap="round"/>'''

# D: line art, one weight, navy cap as the only fill.
S = 'fill="none" stroke="#B8845A" stroke-width="5" stroke-linecap="round" stroke-linejoin="round"'
Dv = f'''  <g {S}>
    <path d="M176 246 C 212 258, 244 246, 242 212"/>
    <path d="M100 262 C 78 262, 70 258, 72 252 M160 262 C 182 262, 190 258, 188 252"/>
    <path d="M96 150 C 74 176, 62 206, 68 232 C 74 256, 100 264, 130 264 C 160 264, 186 256, 192 232 C 198 206, 186 176, 164 150"/>
    <path d="M100 182 C 108 196, 116 204, 122 204 M160 182 C 152 196, 144 204, 138 204"/>
    <path d="M90 60 C 78 46, 62 52, 62 66 C 62 74, 66 80, 72 84 M170 60 C 182 46, 198 52, 198 66 C 198 74, 194 80, 188 84"/>
    <path d="M72 84 C 64 100, 66 122, 82 138 C 96 152, 112 158, 130 158 C 148 158, 164 152, 178 138 C 194 122, 196 100, 188 84"/>
    <path d="M118 134 Q124 142 130 134 Q136 142 142 134"/>
  </g>
  {cap(74, 186, 84, 32, 'd', line=True)}
  <circle cx="106" cy="106" r="5" fill="#B8845A"/><circle cx="154" cy="106" r="5" fill="#B8845A"/>
  <path d="M121 118 Q130 113 139 118 Q137 127 130 128 Q123 127 121 118 Z" fill="#B8845A"/>'''

for name, body, label in [('a-soft', A, 'Quokka, soft'), ('b-natural', B, 'Quokka, natural'), ('c-geometric', C, 'Quokka, geometric'), ('d-line', Dv, 'Quokka, line art')]:
    open(f'quokka-{name}.svg', 'w').write(svg(body, label))

html = '''<body style="margin:0;font:600 22px/1.2 system-ui;display:grid;grid-template-columns:repeat(4,400px)">''' + "".join(
    f'<div style="background:{bg};color:{fg};padding:26px 30px 14px"><div>{t if i==0 else "&nbsp;"}</div><div style="font-weight:400;font-size:16px;opacity:.75;height:22px;margin-top:4px">{d if i==0 else ""}</div><img src="quokka-{n}.svg" width="340" style="display:block;margin-top:8px"></div>'
    for i,(bg,fg) in enumerate([('#0C1728','#EEF2F8'),('#F7F7F7','#191919')])
    for n,t,d in [('a-soft','A. Soft','Current build, calmer face'),('b-natural','B. Natural','Closest to a real quokka'),('c-geometric','C. Geometric','Flat, minimal shapes'),('d-line','D. Line','One-weight outline mark')]) + '</body>'
open('sheet.html','w').write(html)
