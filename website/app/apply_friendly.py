"""Apply the friendly layer to William's two exported prototypes.
   python3 apply_friendly.py original/student.html student.html
   Appends friendly.css after the design-package styles and, for the student app, puts the next task first on Home."""
import sys
src, out = sys.argv[1], sys.argv[2]
s = open(src).read()
css = open('friendly.css').read()
i = s.index('</style>')
s = s[:i] + '\n' + css + s[i:]
top = '        h("div", { className: "sp-top" }, h(Todo), h(Calendar)),\n'
if top in s:  # student Home: move to-do and calendar below the "up next" card
    a = s.index(top); s = s[:a] + s[a + len(top):]
    trend = '        h(Trend)));'
    b = s.index(trend, a); s = s[:b] + top + s[b:]
    old = 'h(Head, { title: "Welcome back, " + data.user.name }),'
    assert old in s
    s = s.replace(old, 'h(Head, { title: "Welcome back, " + data.user.name, sub: "Pick up where you left off." }),')
    s = s.replace('"Up next · " + c.title', '"Next for you · " + c.title')
open(out, 'w').write(s)
