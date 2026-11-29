"""Generate the OmniCard roll-up banner SVG (33in x 81in; 1 unit = 0.01in).

Usage: python make_banner.py <out.svg>   (needs the `qrcode` package; see render.sh)
"""
import math, sys

W, H = 3300, 8100
CX = W / 2
out = []
a = out.append

a(f'''<svg xmlns="http://www.w3.org/2000/svg" width="33in" height="81in" viewBox="0 0 {W} {H}">
<defs>
  <style>
    @import url('https://fonts.googleapis.com/css2?family=Montserrat:wght@600;700;800&amp;family=Inter:wght@400;500;600&amp;family=Roboto:wght@400;500;700&amp;display=block');
    .h {{ font-family: 'Montserrat', 'Segoe UI', sans-serif; font-weight: 800; }}
    .s {{ font-family: 'Montserrat', 'Segoe UI', sans-serif; font-weight: 700; }}
    .b {{ font-family: 'Inter', 'Segoe UI', sans-serif; font-weight: 500; }}
  </style>
  <linearGradient id="bg" x1="0" y1="0" x2="0" y2="1">
    <stop offset="0" stop-color="#090D20"/>
    <stop offset="0.45" stop-color="#121A40"/>
    <stop offset="1" stop-color="#080B1C"/>
  </linearGradient>
  <radialGradient id="glowV" cx="0.5" cy="0.5" r="0.5">
    <stop offset="0" stop-color="#7C5CFF" stop-opacity="0.55"/>
    <stop offset="1" stop-color="#7C5CFF" stop-opacity="0"/>
  </radialGradient>
  <radialGradient id="glowT" cx="0.5" cy="0.5" r="0.5">
    <stop offset="0" stop-color="#2EE6D6" stop-opacity="0.22"/>
    <stop offset="1" stop-color="#2EE6D6" stop-opacity="0"/>
  </radialGradient>
  <linearGradient id="brand" x1="0" y1="0" x2="1" y2="0">
    <stop offset="0" stop-color="#2EE6D6"/>
    <stop offset="1" stop-color="#8B6BFF"/>
  </linearGradient>
  <linearGradient id="brandV" x1="0" y1="0" x2="1" y2="1">
    <stop offset="0" stop-color="#2EE6D6"/>
    <stop offset="1" stop-color="#7C5CFF"/>
  </linearGradient>
  <linearGradient id="teal" x1="0" y1="0" x2="1" y2="1">
    <stop offset="0" stop-color="#2EE6D6"/>
    <stop offset="1" stop-color="#3B8BFF"/>
  </linearGradient>
  <linearGradient id="violet" x1="0" y1="0" x2="1" y2="1">
    <stop offset="0" stop-color="#9B7BFF"/>
    <stop offset="1" stop-color="#C04CFD"/>
  </linearGradient>
  <linearGradient id="area" x1="0" y1="0" x2="0" y2="1">
    <stop offset="0" stop-color="#2EE6D6" stop-opacity="0.45"/>
    <stop offset="1" stop-color="#2EE6D6" stop-opacity="0"/>
  </linearGradient>
  <pattern id="dots" width="90" height="90" patternUnits="userSpaceOnUse">
    <circle cx="45" cy="45" r="4" fill="#FFFFFF" fill-opacity="0.07"/>
  </pattern>
  <filter id="shadow" x="-20%" y="-20%" width="140%" height="140%">
    <feDropShadow dx="0" dy="40" stdDeviation="45" flood-color="#000" flood-opacity="0.55"/>
  </filter>
''')

# Per-card art gradients
card_colors = [("#FF5C8A", "#7A1E4A"), ("#3B8BFF", "#16306E"), ("#FFC857", "#7A4A10"),
               ("#2EE6D6", "#0E5A5E"), ("#9B7BFF", "#3A1F7A")]
for i, (c1, c2) in enumerate(card_colors):
    a(f'''  <linearGradient id="art{i}" x1="0" y1="0" x2="1" y2="1">
    <stop offset="0" stop-color="{c1}"/><stop offset="1" stop-color="{c2}"/>
  </linearGradient>''')
a('</defs>')

# Background
a(f'<rect width="{W}" height="{H}" fill="url(#bg)"/>')
a(f'<rect width="{W}" height="{H}" fill="url(#dots)"/>')
a(f'<ellipse cx="{CX}" cy="2500" rx="1900" ry="1600" fill="url(#glowV)"/>')
a(f'<ellipse cx="{CX}" cy="5600" rx="1900" ry="1300" fill="url(#glowT)"/>')

# ---------- Logo lockup ----------
a('''<g transform="translate(560,590)">
  <rect x="-115" y="-165" width="230" height="330" rx="32" fill="url(#violet)" transform="rotate(-16)"/>
  <rect x="-115" y="-165" width="230" height="330" rx="32" fill="url(#teal)" transform="rotate(8) translate(40,10)"/>
  <circle cx="0" cy="0" r="72" fill="none" stroke="#0B1130" stroke-width="34" transform="rotate(8) translate(40,10)"/>
</g>''')
a('<text x="800" y="735" class="h" font-size="400" letter-spacing="-8">'
  '<tspan fill="#FFFFFF">Omni</tspan><tspan fill="url(#brand)">Card</tspan></text>')
a(f'<text x="{CX}" y="1110" class="s" font-size="118" fill="#B8C6EE" text-anchor="middle" '
  'letter-spacing="6">THE ERP FOR TRADING CARDS</text>')

# ---------- Card fan ----------
pivot = (CX, 3550)
cw, ch = 700, 980
for i, ang in enumerate([-30, -15, 0, 15, 30]):
    x0, y0 = -cw / 2, -2130
    c1, _ = card_colors[i]
    a(f'<g transform="translate({pivot[0]},{pivot[1]}) rotate({ang})" filter="url(#shadow)">')
    a(f'<rect x="{x0}" y="{y0}" width="{cw}" height="{ch}" rx="44" fill="#151D48" stroke="{c1}" stroke-width="14"/>')
    a(f'<rect x="{x0+45}" y="{y0+45}" width="{cw-90}" height="70" rx="16" fill="#FFFFFF" fill-opacity="0.12"/>')
    a(f'<rect x="{x0+45}" y="{y0+140}" width="{cw-90}" height="440" rx="22" fill="url(#art{i})"/>')
    ax, ay = 0, y0 + 360
    a(f'<circle cx="{ax}" cy="{ay}" r="135" fill="#FFFFFF" fill-opacity="0.18"/>')
    a(f'<path d="M {ax} {ay-95} L {ax+80} {ay} L {ax} {ay+95} L {ax-80} {ay} Z" fill="#FFFFFF" fill-opacity="0.55"/>')
    for j, wl in enumerate([560, 470, 520]):
        a(f'<rect x="{x0+70}" y="{y0+630+j*70}" width="{wl}" height="34" rx="17" fill="#FFFFFF" fill-opacity="0.14"/>')
    a(f'<rect x="{x0+cw-270}" y="{y0+ch-115}" width="210" height="62" rx="31" fill="{c1}"/>')
    a('</g>')

# ---------- Dashboard (vector copy of the real OmniCard dashboard) ----------
# Drawn in the screenshot's own pixel space (1994 x 1079), then scaled onto the banner.
SW, SH = 1994, 1079
px, pw = 250, 2800
sc = pw / SW
py = 2230
R = "font-family=\"'Roboto', 'Segoe UI', sans-serif\""
FG, FG2, PANEL, GREEN = "#FFFFFF", "#B3B3B3", "#1E1E1E", "#66BB6A"

def t(x, y, s, size, fill=FG, weight=400, anchor="start", extra=""):
    return (f'<text x="{x}" y="{y}" {R} font-size="{size}" font-weight="{weight}" fill="{fill}" '
            f'text-anchor="{anchor}" {extra}>{s}</text>')

a(f'<clipPath id="dashClip"><rect width="{SW}" height="{SH}" rx="16"/></clipPath>')
a(f'<g transform="translate({px},{py}) scale({sc:.4f})">')
a(f'<rect x="0" y="0" width="{SW}" height="{SH}" rx="16" fill="#000" filter="url(#shadow)"/>')
a('<g clip-path="url(#dashClip)">')
a(f'<rect width="{SW}" height="{SH}" fill="#121212"/>')

# top bar
a(f'<rect width="{SW}" height="46" fill="#272727"/>')
a(t(23, 29, "OmniCard", 18, weight=700))
a('<rect x="1721" y="4" width="219" height="37" rx="4" fill="none" stroke="#6B6B6B" stroke-width="1.2"/>')
a(t(1735, 27, "Magic: The Gathering", 14))
a('<path d="M1915 20 L1925 20 L1920 26 Z" fill="#FFFFFF"/>')
a('<circle cx="1964" cy="22" r="10" fill="#FFFFFF"/><circle cx="1964" cy="19" r="3.5" fill="#272727"/>'
  '<path d="M1957 28 Q1964 22 1971 28" fill="#272727"/>')

# sidebar
a(f'<rect x="0" y="46" width="198" height="{SH-46}" fill="#161616"/>')
a(f'<line x1="198" y1="46" x2="198" y2="{SH}" stroke="#2E2E2E" stroke-width="1"/>')
a('<rect x="0" y="54" width="198" height="46" fill="#26303F"/>')
nav = ["Dashboard", "Scan", "Collection", "Locations", "Sets", "Inventory", "Lists", "Buy List",
       "Intake", "Trades", "Import", "Sales", "Ship", "Administration"]
for k, name in enumerate(nav):
    cy = 77 + k * 46.2
    a(f'<rect x="18" y="{cy-8:.1f}" width="16" height="16" rx="3" fill="#E0E0E0"/>')
    a(t(55, f"{cy+5:.1f}", name, 15))
a('<circle cx="36" cy="113" r="8" fill="#1FA3A3"/>' + t(36, 117, "1", 10, anchor="middle"))
a(f'<line x1="0" y1="1019" x2="198" y2="1019" stroke="#2E2E2E" stroke-width="1"/>')
a('<circle cx="26" cy="1050" r="8" fill="none" stroke="#E0E0E0" stroke-width="2"/>' + t(55, 1055, "Help", 15))

# header
a(t(223, 101, "Dashboard", 32))
a('<rect x="386" y="78" width="102" height="22" rx="11" fill="none" stroke="#BDBDBD" stroke-width="1"/>')
a(t(437, 93, "Your own layout", 12, anchor="middle"))
a('<circle cx="1825" cy="89" r="7" fill="none" stroke="#E0E0E0" stroke-width="2"/>')
a('<rect x="1852" y="72" width="123" height="34" rx="4" fill="none" stroke="#3E6BB0" stroke-width="1.2"/>')
a(t(1929, 94, "CUSTOMIZE", 13, fill="#90CAF9", weight=500, anchor="middle", extra='letter-spacing="0.6"'))
a('<path d="M1866 84 h14 M1866 89 h14 M1866 94 h14" stroke="#90CAF9" stroke-width="1.6"/>')

# stat tiles
stats = [("TOTAL UNITS", "60,749", FG), ("COST", "$391.08", FG), ("MARKET", "$27,146.61", FG),
         ("UNREALIZED", "$26,755.53", GREEN), ("REALIZED PROFIT", "$1,354.03", GREEN)]
for k, (lab, val, col) in enumerate(stats):
    x = 231 + k * 352
    a(f'<rect x="{x}" y="133" width="335" height="103" rx="6" fill="{PANEL}"/>')
    a(t(x + 16, 167, lab, 11, fill=FG2, weight=500, extra='letter-spacing="1.2"'))
    a(t(x + 16, 202, val, 23, fill=col))

def panel(x, y, w, h, title):
    a(f'<rect x="{x}" y="{y}" width="{w}" height="{h}" rx="6" fill="{PANEL}"/>')
    a(t(x + 16, y + 37, title, 18, weight=500))

def table(x, y, w, cols, rows, row_h=31.5):
    """cols: [(label, x_offset, anchor)]; rows: list of tuples"""
    a(f'<rect x="{x}" y="{y}" width="{w}" height="34" fill="#181818"/>')
    for lab, ox, anc in cols:
        a(t(x + ox, y + 22, lab, 13, weight=700, anchor=anc))
    for r, row in enumerate(rows):
        by = y + 34 + r * row_h
        a(f'<line x1="{x}" y1="{by+row_h:.1f}" x2="{x+w}" y2="{by+row_h:.1f}" stroke="#333" stroke-width="1"/>')
        for (lab, ox, anc), val in zip(cols, row):
            a(t(x + ox, f"{by+row_h/2+4.5:.1f}", val, 13, anchor=anc))

panel(231, 253, 863, 303, "By Game")
table(247, 307, 832, [("Group", 16, "start"), ("Units", 452, "end"), ("Cost", 616, "end"), ("Market", 816, "end")], [
    ("Magic: The Gathering", "59,045", "$391.08", "$26,506.01"),
    ("One Piece TCG", "1", "$0.00", "$24.20"),
    ("Riftbound", "1,553", "$0.00", "$286.44"),
    ("Final Fantasy TCG", "149", "$0.00", "$303.91"),
    ("Pokémon", "1", "$0.00", "$26.05"),
])
panel(1111, 253, 863, 303, "By Category")
table(1127, 307, 832, [("Group", 16, "start"), ("Units", 350, "end"), ("Cost", 560, "end"), ("Market", 816, "end")], [
    ("Single", "60,749", "$391.08", "$27,146.61"),
])

# donut
panel(231, 573, 863, 423, "Magic: The Gathering cards by set")
slices = [(0.20, "#3B8BE8", "Star Trek (trk)"), (0.13, "#E0582A", "Reality Fracture (fra)"),
          (0.12, "#1FA37A", "The Hobbit (hob)"), (0.12, "#D08A10", "The Lord of the Rings: Tales of Middle-earth (ltr)"),
          (0.11, "#D9528A", "Marvel Super Heroes (msh)"), (0.07, "#1E8A1E", "Teenage Mutant Ninja Turtles (tmt)"),
          (0.07, "#8F7FE8", "Innistrad: Midnight Hunt (mid)"), (0.18, "#9E9E9E", "Other")]
dcx, dcy, ro, ri = 587, 793, 157, 66
start = -math.pi / 2
for frac, col, _ in slices:
    end = start + frac * 2 * math.pi
    large = 1 if frac > 0.5 else 0
    p = lambda r, ang: (dcx + r * math.cos(ang), dcy + r * math.sin(ang))
    (x1, y1), (x2, y2), (x3, y3), (x4, y4) = p(ro, start), p(ro, end), p(ri, end), p(ri, start)
    a(f'<path d="M{x1:.1f} {y1:.1f} A{ro} {ro} 0 {large} 1 {x2:.1f} {y2:.1f} L{x3:.1f} {y3:.1f} '
      f'A{ri} {ri} 0 {large} 0 {x4:.1f} {y4:.1f} Z" fill="{col}" stroke="{PANEL}" stroke-width="4" stroke-linejoin="round"/>')
    start = end
for k, (_, col, lab) in enumerate(slices):
    ly = 716 + k * 22
    a(f'<rect x="784" y="{ly-10}" width="10" height="10" fill="{col}"/>')
    a(t(799, ly, lab, 12))
a(t(247, 976, "Showing the first 10 rows", 11, fill="#9E9E9E"))

# top cards
panel(1111, 573, 863, 423, "Top Magic: The Gathering cards")
table(1127, 627, 816, [("Name", 16, "start"), ("Set", 304, "start"), ("Number", 386, "start"),
                        ("Qty", 556, "end"), ("Price", 678, "end"), ("Value", 801, "end")], [
    ("Captain Jean-Luc Picard", "trk", "497", "2", "$190.99", "$381.98"),
    ("Sheoldred, the Apocalypse", "sds", "11", "2", "$95.94", "$191.88"),
    ("Force of Will", "soa", "84", "1", "$175.05", "$175.05"),
    ("Tifa Lockhart", "fin", "567", "1", "$151.51", "$151.51"),
    ("The Theorist, Jace Beleren", "fra", "43", "4", "$37.31", "$149.24"),
    ("Locutus of Borg", "trc", "209", "3", "$44.34", "$133.02"),
    ("Demonic Tutor", "plst", "UMA-93", "2", "$65.36", "$130.72"),
    ("The One Ring", "ltr", "246", "1", "$109.15", "$109.15"),
    ("Orcish Bowmasters", "ltr", "103", "3", "$36.28", "$108.84"),
    ("Choco, Seeker of Paradise", "fin", "569", "1", "$92.55", "$92.55"),
])
a('<rect x="1947" y="632" width="6" height="314" rx="3" fill="#5A5A5A"/>')

a('</g>')
a(f'<rect x="0.5" y="0.5" width="{SW-1}" height="{SH-1}" rx="16" fill="none" stroke="#3A3A3A" stroke-width="1.5"/>')
a('</g>')

# ---------- Headline ----------
a(f'<text x="{CX}" y="4140" class="h" font-size="215" fill="#FFFFFF" text-anchor="middle" letter-spacing="-4">Run your collection</text>')
a(f'<text x="{CX}" y="4400" class="h" font-size="215" fill="url(#brand)" text-anchor="middle" letter-spacing="-4">like a business.</text>')
a(f'<text x="{CX}" y="4600" class="b" font-size="92" fill="#B8C6EE" text-anchor="middle">For big collections and growing card shops.</text>')

# ---------- Features ----------
def icon(kind, cx, cy):
    s = 'fill="none" stroke="#FFFFFF" stroke-width="15" stroke-linecap="round" stroke-linejoin="round"'
    if kind == "scan":  # viewfinder corners around a card
        c = []
        for sx, sy in [(-1, -1), (1, -1), (1, 1), (-1, 1)]:
            x, y = cx + sx * 72, cy + sy * 72
            c.append(f'<polyline points="{x},{y - sy * 32} {x},{y} {x - sx * 32},{y}" {s}/>')
        return "".join(c) + f'<rect x="{cx-26}" y="{cy-38}" width="52" height="76" rx="8" fill="#FFFFFF"/>'
    if kind == "box":  # storage box
        return (f'<rect x="{cx-70}" y="{cy-30}" width="140" height="95" rx="12" {s}/>'
                f'<path d="M {cx-80} {cy-30} L {cx-60} {cy-70} L {cx+60} {cy-70} L {cx+80} {cy-30}" {s}/>'
                f'<line x1="{cx-25}" y1="{cy+5}" x2="{cx+25}" y2="{cy+5}" {s}/>')
    if kind == "sales":
        return (f'<path d="M {cx-70} {cy-70} L {cx+5} {cy-70} L {cx+75} {cy} L {cx} {cy+75} L {cx-70} {cy+5} Z" {s}/>'
                f'<circle cx="{cx-30}" cy="{cy-30}" r="14" fill="#FFFFFF"/>')
    if kind == "value":
        return (f'<polyline points="{cx-75},{cy+45} {cx-25},{cy-5} {cx+10},{cy+25} {cx+70},{cy-45}" {s}/>'
                f'<polyline points="{cx+25},{cy-50} {cx+75},{cy-50} {cx+75},{cy}" {s}/>')
    if kind == "deck":  # checklist
        out = []
        for k in range(3):
            y = cy - 50 + k * 50
            out.append(f'<polyline points="{cx-75},{y} {cx-60},{y+14} {cx-35},{y-14}" {s}/>')
            out.append(f'<line x1="{cx-5}" y1="{y}" x2="{cx+75}" y2="{y}" {s}/>')
        return "".join(out)

feats = [
    ("scan", "Scan &amp; identify", "Snap a photo. OmniCard figures out the card."),
    ("box", "Know where every card is", "Binders, boxes, deck boxes &amp; bulk."),
    ("sales", "Sales &amp; fulfillment", "Orders, eBay listings, pick lists &amp; receipts."),
    ("value", "Value &amp; profit", "Holdings, sealed product &amp; realized P&amp;L."),
    ("deck", "Decks &amp; set completion", "Check decklists. Print want-lists."),
]
for k, (kind, title, desc) in enumerate(feats):
    cy = 4890 + k * 330
    ix = 420
    a(f'<circle cx="{ix}" cy="{cy}" r="125" fill="url(#brandV)"/>')
    a(icon(kind, ix, cy))
    a(f'<text x="620" y="{cy-12}" class="s" font-size="112" fill="#FFFFFF">{title}</text>')
    a(f'<text x="620" y="{cy+92}" class="b" font-size="74" fill="#B8C6EE">{desc}</text>')

# ---------- Supported games ----------
a(f'<text x="{CX}" y="6530" class="s" font-size="62" fill="#2EE6D6" text-anchor="middle" letter-spacing="8">SUPPORTS MULTIPLE TCG GAMES</text>')
a(f'<text x="{CX}" y="6650" class="b" font-size="80" fill="#E6ECFF" text-anchor="middle">…and always adding more.</text>')

# ---------- CTA ----------
import qrcode
URL = "https://github.com/anubisascends/OmniCard"
bx, by, bw, bh = 200, 6800, 2900, 800
a(f'<rect x="{bx}" y="{by}" width="{bw}" height="{bh}" rx="70" fill="#FFFFFF" fill-opacity="0.06" stroke="url(#brand)" stroke-width="10"/>')
qx, qy, qs = bx + 90, by + 90, 620
a(f'<rect x="{qx}" y="{qy}" width="{qs}" height="{qs}" rx="30" fill="#FFFFFF"/>')
qr = qrcode.QRCode(error_correction=qrcode.constants.ERROR_CORRECT_M, border=0)
qr.add_data(URL); qr.make(fit=True)
m = qr.get_matrix()
n = len(m)
pad = 40
mod = (qs - 2 * pad) / n
d = []
for r, row in enumerate(m):
    for c, on in enumerate(row):
        if on:
            x, y = qx + pad + c * mod, qy + pad + r * mod
            d.append(f'M{x:.2f} {y:.2f}h{mod:.2f}v{mod:.2f}h-{mod:.2f}z')
a(f'<path d="{"".join(d)}" fill="#0A0F24" shape-rendering="crispEdges"/>')
tx = qx + qs + 100
a(f'<text x="{tx}" y="{by+215}" class="h" font-size="124" fill="#FFFFFF">Free &amp; open source.</text>')
a(f'<text x="{tx}" y="{by+335}" class="s" font-size="84" fill="#FFFFFF">See it live at our table.</text>')
a(f'<text x="{tx}" y="{by+460}" class="b" font-size="68" fill="#B8C6EE">Scan to get it on GitHub:</text>')
a(f'<text x="{tx}" y="{by+565}" class="s" font-size="74" fill="url(#brand)">github.com/anubisascends/OmniCard</text>')
a(f'<text x="{tx}" y="{by+680}" class="b" font-size="58" fill="#8FA2D6">Paid setup &amp; priority support available.</text>')

# Bottom zone (hidden in most stand bases) - background only.
a('</svg>')

with open(sys.argv[1], "w", encoding="utf-8") as f:
    f.write("\n".join(out))
print("ok")
