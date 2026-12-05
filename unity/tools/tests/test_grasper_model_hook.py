"""Static guard for the Grasper model hook (Grasper implements IToolModelHost). Standard library only.
Run from the repo root:

    python3 -m unittest unity/tools/tests/test_grasper_model_hook.py -v

No C# compiles tonight, so this reads unity/Assets/Scripts/Runtime/Grasper.cs and checks that it is the
baseline (git HEAD e3e1eb8, embedded at the end of this file as HEAD_GRASPER) plus exactly the five
agreed changes, with comments free:
  1. the class also implements IToolModelHost;
  2. two new fields, _primitives and _model;
  3. Init adds the shaft and the two blade renderers to _primitives (never the shadow disc);
  4. one new public method, AttachToolModel, with the agreed body;
  5. Update gives the primitives back when the model is gone, and tints the model like the blades.

Later agreed changes to Grasper.cs, each tested in Play mode in its own PR, are listed in
LATER_CHANGED_MEMBERS: the real file may differ from HEAD in those members only (the patched-copy
tests still pin them to HEAD).

Every check is a function of source text. The tests run each check on the real file, on a patched copy
of the baseline (must pass) and on mutated copies (must fail the right check). Digests are sha256 of the
comment-stripped, whitespace-normalized member text of the baseline. Passing here is not compiling: the
Play-mode checks in unity/docs/instruments/grasper-model-hook.md are still needed.
"""
import hashlib
import re
import unittest
from pathlib import Path

TOOLS = Path(__file__).resolve().parents[1]
UNITY = TOOLS.parent
RUNTIME = UNITY / "Assets" / "Scripts" / "Runtime"
GRASPER_CS = RUNTIME / "Grasper.cs"
TOOL_MODEL_HOST_CS = RUNTIME / "Instruments" / "ToolModelHost.cs"
TOOL_MODEL_CS = RUNTIME / "Instruments" / "ToolModel.cs"

# ---- the agreed change: exact statements (whitespace and comments are free) ----
CLASS_BASES = ["MonoBehaviour", "ITelemetryTool", "IToolModelHost"]
FIELDS = ["readonly List<Renderer> _primitives = new List<Renderer>();", "ToolModel _model;"]
INIT_SHAFT_ANCHOR = "shaft.transform.localPosition = new Vector3(0f, 0f, -JawLength - ShaftLength * 0.5f);"
INIT_JAW_ANCHOR = '_jawLower = MakeJaw("JawLower", color, out _jawLowerR);'
INIT_SHAFT_ADD = "_primitives.Add(shaft.GetComponent<Renderer>());"
INIT_UPPER_ADD = "_primitives.Add(_jawUpperR);"
INIT_LOWER_ADD = "_primitives.Add(_jawLowerR);"
INIT_ADDS = [INIT_SHAFT_ADD, INIT_UPPER_ADD, INIT_LOWER_ADD]
PRIMITIVE_ARGS = {"shaft.GetComponent<Renderer>()", "_jawUpperR", "_jawLowerR"}
ATTACH_SIGNATURE = "public bool AttachToolModel(ToolModel model)"
ATTACH_BODY = ("if (_jawUpper == null) return false; _model = model; if (model != null) model.AttachTo(transform); "
               "for (int i = 0; i < _primitives.Count; i++) if (_primitives[i] != null) _primitives[i].enabled = model == null; "
               "return true;")
ATTACH_REQUIRED = ["if (_jawUpper == null) return false;", "_model = model;", "model.AttachTo(transform)",
                   ".enabled = model == null;", "return true;"]
ATTACH_FORBIDDEN = [("Destroy", r"\bDestroy"), ("Park", r"\bPark\b"), ("SetActive", r"\bSetActive\b"),
                    ("_shadow", r"_shadow"), ("Collider", r"Collider"), ("Rigidbody", r"Rigidbody"),
                    (".position", r"\.position\b"), (".rotation", r"\.rotation\b"),
                    (".localPosition", r"\.localPosition\b"), (".localRotation", r"\.localRotation\b")]
UPDATE_GUARD = "if (_jawUpper == null) return;"
UPDATE_SELF_HEAL = ("if (!ReferenceEquals(_model, null) && (_model == null || !_model.transform.IsChildOf(transform))) "
                    "AttachToolModel(null);")
UPDATE_TINT_ANCHOR = "_jawLowerR.material.color = c;"
UPDATE_SET_TINT = "if (_model != null) _model.SetTint(c);"
INHERITED_OK = {"transform", "gameObject", "name"}  # Component members a ToolModel has too

# ---- later agreed changes after the hook: member -> (the call it must now make, why)
LATER_CHANGED_MEMBERS = {
    "Bite": ("ContactProbe.InClosingJaws(", "PR 134: the bite is what the visible jaw parts pass through while closing; "
             "checked by unity/cs-tests/playmode/CholeContactCheck.cs"),
    "KeepBite": ("ContactProbe.InClosingJaws(", "PR 134: the same volume, closed jaw only"),
    "ApplyPose": ("TipBlocker.Move(", "tip stops at solid anatomy instead of passing through"),
    "ResetTool": ("TipBlocker.Forget(", "a reset jumps home without sweeping through tissue"),
}

# ---- baseline facts, computed from HEAD_GRASPER with the helpers below (BaselineTest recomputes them) ----
HEAD_COMMIT = "e3e1eb8"
HEAD_SHA256 = "cb61479a49f1018e361110c6715ac904e8418a2afcbb8422bed70e15216ea8ef"
UNCHANGED_DIGESTS = {
    "ShadowOnBoard": "72ae6a5e2517df1007f80a7436561d919c3ae149e725d47e6fbf1d176a32a4e9",
    "TipPosition": "aa57ea1683c0aa4ff4370e33492da2f7fd8f80d441e0aca5e854ac069df8f493",
    "TipRadius": "e8b46b86728100d45b06f782ba4d65c51dcf799f945d20ea009d62780893df5a",
    "ToolId": "75223660fcfdfaf8048f29466e6850274e848fd92bb7b9830c120558851f25da",
    "Position": "05f20dc3e365110f73548387de055525d57f4a2f723e59d09a429ea7e3337b95",
    "Rotation": "3a2e7222959f0505f7643f1245cd50bb59955bc4347f2c1af4115df32c47c428",
    "Jaw": "9b2e7948e95b1f09d3ed5dd0f40bd66eb3fbb4b87dd06b8699702197e7dfd9e3",
    "Contact": "0d8e7c062348eec70aaf1e062502facd7334298d33bfa90ee5695d32d5541756",
    "Force": "a505629a4c42761317b276ea65d34d2af790d36e58342765f57e69657bf0c470",
    "MakeJaw": "323b36999c8fb3194942a30903d36fa201ff3d25b01cc9521ea5a8b933fd1a10",
    "SetVisible": "098161dbb922d4f6969521341d863480055604df5f4e7e13374db3e7d00d9b25",
    "ToggleJaw": "db2ddf47a5c9de5cfaa5b7b16d2d1bcb0dc44e43624b2dce1955f1f63c67b38e",
    "SetClosed": "4541d71ab82e8cb33f2403ddd8dfff26c1732dc4aaf41d8a104f23677fa546e1",
    "HoldStructure": "79c932e92fa1475fe20b6b9644cd309c65c833bf24b9d7dd7b5bfa469026aabf",
    "LoseStructure": "0d367146548632230ced2c4c98380d67e911988625af66f838aad8f179f56b6f",
    "ResetTool": "67049d8231828f13fbb4f6ff06c0f0a97efa6c0baaecec80b0171f05eda7041a",
    "Bite": "f7aa68dbeaf1e14f826cb8263689f57a2b6fed20cd544f14f568c6ccbd464910",
    "KeepBite": "45d0dfc1792e09b5591e1fa8b71340f4f41e04f48160eb8570ce8f40f6bd72a2",
    "FindCandidate": "2ca62493c7f6a45a6e1b2da10946b7e5546ba19e6151296f23a86ba52036a719",
    "TryGrab": "da4ef2586e90558e9333b979e65b95e1b2b32270e8f9ff3a22294122a4f21137",
    "ReleaseHeld": "ecf634956afe5d45804c2d6d976dcd30c137ddea77689fcea530e0648d49f048",
    "ApplyPose": "11b182c7efe6221bab57778e4b0687285f0c70ac2fcb0a3e31e0b33995e1d0d2",
    "Home": "41ad08e9115e9ed0c315a955ceeb9532f80bae2050228f4f3156bf405c7cca56",
    "Closed": "4fe5c55efc4fc00a768b8fe1d3c71085d48fcb2883aaa4a1dce62c36c336f58e",
    "Held": "a4557ae344647c445520e856f8db9bcd8b29ebfd09ec2766076f0d9ef7141bf3",
    "HeldStructure": "99d2125cca33338740391420aeb1b7c9fc79a70c4f15f4b77c05bdb3be5a90da",
}
INIT_DIGEST = "d3dacc6fc3d845f464fd72ac29a385a6957d2f81c0934276929c1657ac37f4b9"
UPDATE_DIGEST = "4dec2d83c19cc98249812be7fab0c761d31e956693527bc6ebe1403a21960296"
SKELETON_DIGEST = "cbf28d818a2f278144dedf9a94aebc35b28808ee29d4440805184c80c35a9195"
HEAD_LITERALS = {'"Blade"', '"JawLower"', '"JawUpper"', '"Shaft"', '"_shadow"'}
HEAD_EVENTS = ["Grasped", "Released"]
HEAD_ADD_COMPONENT = 2
HEAD_CONSTS = [
    "public const float GrabRadius = 0.010f;",
    "public const float ContactRadius = 0.003f;",
    "const float ShaftLength = 0.30f;",
    "const float JawLength = 0.010f;",
    "const float JawOpenAngle = 28f;",
]


# ---------------------------------------------------------------- helpers
def _is_word(ch):
    return ch.isalnum() or ch == "_"


def _literal_span(text, i):
    """(index of the opening quote, index just past the literal, terminated) if a string or char literal
    starts at i, else None. Handles "..", '..', @"..", $"..", $@"..", @$"..". Interpolation holes that
    contain quotes are not supported (Grasper has none)."""
    n = len(text)
    j, verbatim = i, False
    while j < n and j - i < 2 and text[j] in "@$":
        verbatim = verbatim or text[j] == "@"
        j += 1
    if j >= n or text[j] not in "\"'" or (j > i and text[j] == "'"):
        return None
    if j > i and i > 0 and _is_word(text[i - 1]):
        return None
    quote, k = text[j], j + 1
    while k < n:
        ch = text[k]
        if verbatim:
            if ch == '"':
                if k + 1 < n and text[k + 1] == '"':
                    k += 2
                    continue
                return j, k + 1, True
        else:
            if ch == "\\":
                k += 2
                continue
            if ch == quote:
                return j, k + 1, True
            if ch == "\n":
                return j, k, False
        k += 1
    return j, n, False


def strip_comments(src):
    """Removes // and /* */ comments; string and char literals stay exactly as written."""
    out, i, n = [], 0, len(src)
    while i < n:
        if src.startswith("//", i):
            j = src.find("\n", i)
            i = n if j < 0 else j
            continue
        if src.startswith("/*", i):
            j = src.find("*/", i + 2)
            i = n if j < 0 else j + 2
            out.append(" ")
            continue
        span = _literal_span(src, i)
        if span is not None:
            out.append(src[i:span[1]])
            i = span[1]
            continue
        out.append(src[i])
        i += 1
    return "".join(out)


def blank_literals(text):
    """Same length, every character inside a literal (between its quotes) replaced by x: safe to regex."""
    out, i = list(text), 0
    while i < len(text):
        span = _literal_span(text, i)
        if span is None:
            i += 1
            continue
        q, end, terminated = span
        for k in range(q + 1, end - 1 if terminated else end):
            if out[k] != "\n":
                out[k] = "x"
        i = end
    return "".join(out)


def normalize(text):
    """Whitespace collapsed to single spaces, ends stripped."""
    return " ".join(text.split())


def digest(text):
    return hashlib.sha256(normalize(text).encode("utf-8")).hexdigest()


_PAIRS = {"{": "}", "(": ")", "[": "]"}


def match_close(text, i):
    """Index of the bracket that closes text[i]. Brackets inside literals are ignored."""
    open_c = text[i]
    close_c, depth, j = _PAIRS[open_c], 0, i
    while j < len(text):
        span = _literal_span(text, j)
        if span is not None:
            j = span[1]
            continue
        if text[j] == open_c:
            depth += 1
        elif text[j] == close_c:
            depth -= 1
            if depth == 0:
                return j
        j += 1
    raise ValueError("no %s closes the %s at offset %d" % (close_c, open_c, i))


def collapse_bodies(text, keep_depth):
    """Comment-stripped text with the contents of every brace block deeper than keep_depth dropped:
    with 2 a C# file keeps namespace and class level and each member body becomes {}."""
    out, depth, i = [], 0, 0
    while i < len(text):
        span = _literal_span(text, i)
        if span is not None:
            if depth <= keep_depth:
                out.append(text[i:span[1]])
            i = span[1]
            continue
        ch = text[i]
        if ch == "{":
            depth += 1
            if depth <= keep_depth + 1:
                out.append(ch)
        elif ch == "}":
            if depth <= keep_depth + 1:
                out.append(ch)
            depth -= 1
        elif depth <= keep_depth:
            out.append(ch)
        i += 1
    return "".join(out)


_NOT_TYPES = {"new", "return", "else", "await", "throw", "in", "is", "as", "case", "out", "ref", "yield",
              "goto", "using", "lock", "typeof", "nameof", "sizeof", "default"}


def find_members(src, name):
    """Every method or property declaration called name, each from its first modifier through its
    matching closing brace, comments stripped. Calls, member accesses and object initializers are skipped."""
    s = strip_comments(src)
    b = blank_literals(s)
    found = []
    for m in re.finditer(r"(?<![\w.@])" + re.escape(name) + r"(?!\w)\s*([({])", b):
        k = m.start() - 1
        while k >= 0 and b[k].isspace():
            k -= 1
        if k < 0 or not (_is_word(b[k]) or b[k] in ">]?"):
            continue  # a declaration has a type in front of its name
        w = k
        while w >= 0 and _is_word(b[w]):
            w -= 1
        if b[w + 1:k + 1] in _NOT_TYPES:
            continue
        brace = m.start(1)
        if b[brace] == "(":
            j = match_close(b, brace) + 1
            while j < len(b) and b[j].isspace():
                j += 1
            if j >= len(b) or b[j] != "{":
                continue  # a call, or a member without a block body
            brace = j
        end = match_close(b, brace)
        start = max(b.rfind(";", 0, m.start()), b.rfind("{", 0, m.start()), b.rfind("}", 0, m.start())) + 1
        found.append(s[start:end + 1].strip())
    return found


def member_text(src, name):
    """The one declaration of name (see find_members), or None. Raises ValueError when declared twice."""
    found = find_members(src, name)
    if len(found) > 1:
        raise ValueError("declared %d times" % len(found))
    return found[0] if found else None


def stmt_pattern(stmt):
    """Regex for a statement token by token: any whitespace between tokens, none required around punctuation."""
    toks = re.findall(r"\w+|[^\w\s]", stmt)
    if not toks:
        raise ValueError("empty statement")
    parts = [r"(?<!\w)" if _is_word(toks[0][0]) else "", re.escape(toks[0])]
    for a, b in zip(toks, toks[1:]):
        parts.append(r"\s+" if _is_word(a[-1]) and _is_word(b[0]) else r"\s*")
        parts.append(re.escape(b))
    if _is_word(toks[-1][-1]):
        parts.append(r"(?!\w)")
    return "".join(parts)


def count_stmt(stmt, text):
    return len(re.findall(stmt_pattern(stmt), text))


def remove_stmt(stmt, text):
    return normalize(re.sub(stmt_pattern(stmt), " ", text, count=1))


def first_difference(head, now, context=60, label="HEAD"):
    i, n = 0, min(len(head), len(now))
    while i < n and head[i] == now[i]:
        i += 1
    lo = max(0, i - context)
    return "%s ...%s... | now ...%s..." % (label, head[lo:i + context], now[lo:i + context])


def split_top_level(text, sep=","):
    parts, depth, cur = [], 0, []
    for ch in text:
        if ch in "<([":
            depth += 1
        elif ch in ">)]":
            depth -= 1
        if ch == sep and depth == 0:
            parts.append("".join(cur))
            cur = []
        else:
            cur.append(ch)
    parts.append("".join(cur))
    return parts


def param_types(params):
    params = normalize(params)
    if not params:
        return []
    types = []
    for p in split_top_level(params):
        p = normalize(p.split("=")[0])
        head, _, _ = p.rpartition(" ")
        types.append(normalize(head) if head else p)
    return types


def interface_methods(src, interface):
    """[(return type, name, [parameter types])] declared in the interface body, or None when absent."""
    b = blank_literals(strip_comments(src))
    m = re.search(r"\binterface\s+" + re.escape(interface) + r"\b[^{]*\{", b)
    if not m:
        return None
    body = b[m.end():match_close(b, m.end() - 1)]
    return [(x.group(1), x.group(2), param_types(x.group(3)))
            for x in re.finditer(r"([\w<>\[\],.?]+)\s+(\w+)\s*\(([^)]*)\)\s*;", body)]


def public_methods(src, name):
    """[(return type, [parameter types])] of the public methods called name that have a block body."""
    b = blank_literals(strip_comments(src))
    pattern = (r"\bpublic\s+(?:(?:virtual|override|new|sealed)\s+)*([\w<>\[\],.?]+)\s+" + re.escape(name)
               + r"\s*\(([^)]*)\)\s*\{")
    return [(m.group(1), param_types(m.group(2))) for m in re.finditer(pattern, b)]


def public_members(src, type_name):
    """Names of the public fields, properties, methods and constants declared directly in a class."""
    s = strip_comments(src)
    m = re.search(r"\b(?:class|struct)\s+" + re.escape(type_name) + r"\b[^{]*\{", blank_literals(s))
    if not m:
        return None
    body = s[m.end():match_close(s, m.end() - 1)]
    flat = collapse_bodies(body, 0)  # members of nested types are not members of this type
    pattern = (r"\bpublic\s+(?:(?:static|const|readonly|override|virtual|sealed|abstract|new|event|extern)\s+)*"
               r"[\w<>\[\],.?]+\s+(\w+)\s*(?=[({;=])")
    return {x.group(1) for x in re.finditer(pattern, blank_literals(flat))}


def model_accesses(src):
    """Member names read through _model or model in the code (comments and literals ignored)."""
    return re.findall(r"(?<![\w.])_?model\s*\??\.\s*(\w+)", blank_literals(strip_comments(src)))


def string_literals(src):
    s, found, i = strip_comments(src), [], 0
    while i < len(s):
        span = _literal_span(s, i)
        if span is None:
            i += 1
            continue
        if s[span[0]] == '"':
            found.append(s[i:span[1]])
        i = span[1]
    return found


def const_statements(src):
    flat = normalize(collapse_bodies(strip_comments(src), 2))
    return re.findall(r"\b(?:(?:public|private|internal|protected|new)\s+)*const\s+[^;{}]+;", flat)


def event_names(src):
    b = normalize(blank_literals(strip_comments(src)))
    return ([m.group(2) for m in re.finditer(r"\bevent\s+(.+?)\s+(\w+)\s*[;={]", b)],
            len(re.findall(r"\bpublic\s+static\s+event\b", b)))


def skeleton(src):
    """Namespace and class level of the file, member bodies collapsed to {}, comments stripped, normalized."""
    return normalize(collapse_bodies(strip_comments(src), 2))


# ---------------------------------------------------------------- checks: each returns a list of problems
def _member(src, name, problems):
    try:
        text = member_text(src, name)
    except ValueError as e:
        problems.append("%s: %s" % (name, e))
        return None
    if text is None:
        problems.append("%s: not found" % name)
    return text


def check_unchanged_members(src, skip=()):
    """Every member the change must not touch is byte-equal to HEAD after comments and whitespace."""
    problems = []
    for name, want in UNCHANGED_DIGESTS.items():
        if name in skip:
            continue
        text = _member(src, name, problems)
        if text is not None and digest(text) != want:
            head = normalize(member_text(HEAD_GRASPER, name))
            problems.append("%s: changed since HEAD (%s)" % (name, first_difference(head, normalize(text))))
    return problems


def check_init(src):
    problems = []
    text = _member(src, "Init", problems)
    if text is None:
        return problems
    norm = normalize(text)
    whole = strip_comments(src)
    for stmt in INIT_ADDS:
        n, total = count_stmt(stmt, norm), count_stmt(stmt, whole)
        if n != 1 or total != 1:
            problems.append("Init: %r appears %d times in Init and %d in the file, expected once in Init" % (stmt, n, total))
    if problems:
        return problems
    pos = {s: re.search(stmt_pattern(s), norm).start() for s in INIT_ADDS}
    shaft_anchor = re.search(stmt_pattern(INIT_SHAFT_ANCHOR), norm)
    jaw_anchor = re.search(stmt_pattern(INIT_JAW_ANCHOR), norm)
    if shaft_anchor is None or pos[INIT_SHAFT_ADD] < shaft_anchor.end():
        problems.append("Init: %r must come after the shaft.transform lines" % INIT_SHAFT_ADD)
    if jaw_anchor is None or pos[INIT_UPPER_ADD] < jaw_anchor.end() or pos[INIT_LOWER_ADD] < pos[INIT_UPPER_ADD]:
        problems.append("Init: %r then %r must come after the two MakeJaw lines" % (INIT_UPPER_ADD, INIT_LOWER_ADD))
    rest = norm
    for stmt in INIT_ADDS:
        rest = remove_stmt(stmt, rest)
    if digest(rest) != INIT_DIGEST:
        head = normalize(member_text(HEAD_GRASPER, "Init"))
        problems.append("Init: changed beyond the three _primitives.Add lines (%s)" % first_difference(head, rest))
    return problems


def check_update(src):
    problems = []
    text = _member(src, "Update", problems)
    if text is None:
        return problems
    norm = normalize(text)
    whole = strip_comments(src)
    for stmt in (UPDATE_SELF_HEAL, UPDATE_SET_TINT):
        n, total = count_stmt(stmt, norm), count_stmt(stmt, whole)
        if n != 1 or total != 1:
            problems.append("Update: %r appears %d times in Update and %d in the file, expected once in Update" % (stmt, n, total))
    if problems:
        return problems
    if not re.search(stmt_pattern(UPDATE_GUARD) + r"\s*" + stmt_pattern(UPDATE_SELF_HEAL), norm):
        problems.append("Update: the self-heal line must come directly after %r" % UPDATE_GUARD)
    if not re.search(stmt_pattern(UPDATE_TINT_ANCHOR) + r"\s*" + stmt_pattern(UPDATE_SET_TINT) + r"\s*\}\s*$", norm):
        problems.append("Update: %r must be the last statement, directly after %r" % (UPDATE_SET_TINT, UPDATE_TINT_ANCHOR))
    rest = remove_stmt(UPDATE_SET_TINT, remove_stmt(UPDATE_SELF_HEAL, norm))
    if digest(rest) != UPDATE_DIGEST:
        head = normalize(member_text(HEAD_GRASPER, "Update"))
        problems.append("Update: changed beyond the self-heal and SetTint lines (%s)" % first_difference(head, rest))
    return problems


def check_declaration_and_fields(src):
    problems = []
    b = blank_literals(strip_comments(src))
    m = re.search(r"\bpublic\s+class\s+Grasper\s*:\s*([^{]*)\{", b)
    bases = [normalize(x) for x in m.group(1).split(",")] if m else None
    if bases != CLASS_BASES:
        problems.append("class line: bases are %s, expected %s" % (bases, CLASS_BASES))
    flat = normalize(collapse_bodies(strip_comments(src), 2))
    for field in FIELDS:
        n = len(re.findall(r"(?:^|(?<=[;{}]))\s*" + stmt_pattern(field), flat))
        if n != 1:
            problems.append("field %r declared %d times at class level, expected once (exactly as written)" % (field, n))
    return problems


def check_attach_tool_model(src):
    problems = []
    whole = strip_comments(src)
    n_sig = count_stmt(ATTACH_SIGNATURE, whole)
    n_decl = len(find_members(src, "AttachToolModel"))
    if n_sig != 1 or n_decl != 1:
        return ["AttachToolModel: %r appears %d times and AttachToolModel is declared %d times, expected one each"
                % (ATTACH_SIGNATURE, n_sig, n_decl)]
    text = member_text(src, "AttachToolModel")
    inner = text[text.index("{") + 1:text.rindex("}")]
    for stmt in ATTACH_REQUIRED:
        if count_stmt(stmt, inner) < 1:
            problems.append("AttachToolModel: body lacks %r" % stmt)
    for label, pattern in ATTACH_FORBIDDEN:
        if re.search(pattern, inner):
            problems.append("AttachToolModel: body must not use %s (the loader owns the model; the grasper never moves)" % label)
    if not re.fullmatch(r"\s*" + stmt_pattern(ATTACH_BODY) + r"\s*", inner):
        problems.append("AttachToolModel: body is not exactly the agreed body (%s)" % first_difference(ATTACH_BODY, normalize(inner), label="agreed"))
    return problems


def check_interface_conformance(src, host_src):
    wanted = interface_methods(host_src, "IToolModelHost")
    if not wanted:
        return ["IToolModelHost: no members read from ToolModelHost.cs"]
    problems = []
    for ret, name, types in wanted:
        have = public_methods(src, name)
        if (ret, types) not in have:
            problems.append("IToolModelHost.%s: Grasper needs public %s %s(%s); has %s" % (name, ret, name, ", ".join(types), have))
    return problems


def check_tool_model_api(src, tool_model_src):
    api = public_members(tool_model_src, "ToolModel")
    if not api:
        return ["ToolModel: no public members read from ToolModel.cs"]
    allowed = api | INHERITED_OK
    return ["ToolModel has no public member %r (used as _model.%s or model.%s)" % (x, x, x)
            for x in sorted(set(model_accesses(src))) if x not in allowed]


def check_nothing_else_new(src):
    problems = []
    lits = set(string_literals(src))
    if lits != HEAD_LITERALS:
        problems.append("string literals differ from HEAD: added %s, removed %s"
                        % (sorted(lits - HEAD_LITERALS), sorted(HEAD_LITERALS - lits)))
    b = blank_literals(strip_comments(src))
    for label, pattern in (("Input.", r"\bInput\s*\."), ("KeyCode", r"\bKeyCode\b"),
                           ("LogEvent", r"\bLogEvent\b"), ("TelemetryHub", r"\bTelemetryHub\b")):
        if re.search(pattern, b):
            problems.append("uses %s: no new keys, events or telemetry in this change" % label)
    names, public_static = event_names(src)
    if sorted(names) != HEAD_EVENTS or public_static != len(HEAD_EVENTS):
        problems.append("events are %s (%d public static), expected %s" % (names, public_static, HEAD_EVENTS))
    n = len(re.findall(r"\bAddComponent\s*<", b))
    if n != HEAD_ADD_COMPONENT:
        problems.append("AddComponent< appears %d times, HEAD has %d" % (n, HEAD_ADD_COMPONENT))
    for prop in ("position", "rotation"):
        n = len(re.findall(r"\btransform\s*\.\s*" + prop + r"\s*=(?!=)", b))
        if n != 1:
            problems.append("transform.%s is assigned %d times, HEAD assigns it once (in ApplyPose)" % (prop, n))
    consts = const_statements(src)
    if consts != HEAD_CONSTS:
        problems.append("const lines are %s, HEAD has %s" % (consts, HEAD_CONSTS))
    s = strip_comments(src)
    for m in re.finditer(r"\b_primitives\s*\.\s*(\w+)", blank_literals(s)):
        if m.group(1) not in ("Add", "Count"):
            problems.append("_primitives.%s: only Add (in Init) and Count are agreed" % m.group(1))
    for m in re.finditer(r"\b_primitives\s*\.\s*Add\s*\(", s):
        arg = normalize(s[m.end():match_close(s, m.end() - 1)])
        if "shadow" in arg:
            problems.append("_primitives.Add(%s): the shadow disc must never be in _primitives" % arg)
        elif arg not in PRIMITIVE_ARGS:
            problems.append("_primitives.Add(%s): only the shaft and the two blades are agreed" % arg)
    return problems


def check_skeleton(src):
    """Class outline equals HEAD's once the two fields, AttachToolModel and the new base type are taken out."""
    sk = skeleton(src)
    for stmt in FIELDS + [ATTACH_SIGNATURE + " {}"]:
        sk = remove_stmt(stmt, sk)
    sk = normalize(re.sub(r"\bITelemetryTool\s*,\s*IToolModelHost\b", "ITelemetryTool", sk, count=1))
    if digest(sk) != SKELETON_DIGEST:
        return ["class outline differs from HEAD beyond the agreed change (a using, field, member, modifier or base "
                "type moved): %s" % first_difference(skeleton(HEAD_GRASPER), sk)]
    return []


ALL_CHECKS = [check_unchanged_members, check_init, check_update, check_declaration_and_fields,
              check_attach_tool_model, check_nothing_else_new, check_skeleton]


def run_all(src, host_src, tool_model_src):
    problems = []
    for check in ALL_CHECKS:
        problems += check(src)
    problems += check_interface_conformance(src, host_src)
    problems += check_tool_model_api(src, tool_model_src)
    return problems


# ---------------------------------------------------------------- the agreed change applied to HEAD, in test code
ATTACH_METHOD_SAMPLE = """
        /// <summary>IToolModelHost: owner A's model { or the primitives } (braces in comments are ignored).</summary>
        public bool AttachToolModel(ToolModel model)
        {
            if (_jawUpper == null) return false; /* Init has not run: "no primitives" { */
            _model = model;
            if (model != null) model.AttachTo(transform);
            for (int i = 0; i < _primitives.Count; i++)
                if (_primitives[i] != null) _primitives[i].enabled = model == null;
            return true;
        }
"""


def _replace_once(text, old, new):
    if text.count(old) != 1:
        raise AssertionError("anchor found %d times, expected once: %r" % (text.count(old), old))
    return text.replace(old, new)


def apply_agreed_change(head):
    t = _replace_once(head, "public class Grasper : MonoBehaviour, ITelemetryTool\n",
                      "public class Grasper : MonoBehaviour, ITelemetryTool, IToolModelHost\n")
    t = _replace_once(t, "readonly List<AnatomyStructure> _under = new List<AnatomyStructure>();\n",
                      "readonly List<AnatomyStructure> _under = new List<AnatomyStructure>();\n"
                      "        readonly List<Renderer> _primitives = new List<Renderer>(); // shaft and blades, \"never\" the disc\n"
                      "        ToolModel _model; // owner A's model, or null\n")
    t = _replace_once(t, INIT_SHAFT_ANCHOR + "\n", INIT_SHAFT_ANCHOR + "\n            " + INIT_SHAFT_ADD + "\n")
    t = _replace_once(t, INIT_JAW_ANCHOR + "\n",
                      INIT_JAW_ANCHOR + "\n            " + INIT_UPPER_ADD + "\n            " + INIT_LOWER_ADD + "\n")
    visible_end = "            if (_shadow != null) _shadow.gameObject.SetActive(visible && _shadowOnBoard);\n        }\n"
    t = _replace_once(t, visible_end, visible_end + ATTACH_METHOD_SAMPLE)
    t = _replace_once(t, "if (_jawUpper == null) return; // Init has not run yet\n",
                      "if (_jawUpper == null) return; // Init has not run yet\n"
                      "            // gone or moved without a call { primitives back }\n"
                      "            if (!ReferenceEquals(_model, null) && (_model == null || !_model.transform.IsChildOf(transform)))\n"
                      "                AttachToolModel(null);\n")
    t = _replace_once(t, "            " + UPDATE_TINT_ANCHOR + "\n",
                      "            " + UPDATE_TINT_ANCHOR + "\n            " + UPDATE_SET_TINT + " // same colour\n")
    return t


def _read(path):
    return path.read_text(encoding="utf-8-sig")


# ---------------------------------------------------------------- tests
class HelperSelfTest(unittest.TestCase):
    def test_strip_comments_keeps_literals(self):
        src = 'a = "// not a comment"; // gone\nb = \'/\'; /* { gone } */ c = @"x"" // y"; d = $"{e}";'
        out = strip_comments(src)
        self.assertIn('"// not a comment"', out)
        self.assertIn("'/'", out)
        self.assertIn('@"x"" // y"', out)
        self.assertIn('$"{e}"', out)
        self.assertNotIn("gone", out)

    def test_strip_comments_quote_in_comment(self):
        self.assertEqual("x = 1; \ny = 2;", strip_comments("x = 1; // A's \"model\"\ny = 2;"))

    def test_normalize_and_digest(self):
        self.assertEqual("a b c", normalize("  a \n\t b   c \n"))
        self.assertEqual(digest("a  b"), digest("a\nb"))
        self.assertNotEqual(digest("a b"), digest("ab"))

    def test_member_text_nested_braces_and_literals(self):
        src = """class K {
            int Foo(int x) { if (x > 0) { return Bar("}"); } return '{'; } // Foo() { not this }
            public float Jaw { get { return _jaw; } }
            void Baz() { Foo(1); Jaw.ToString(); }
        }"""
        self.assertEqual('int Foo(int x) { if (x > 0) { return Bar("}"); } return \'{\'; }', member_text(src, "Foo"))
        self.assertEqual("public float Jaw { get { return _jaw; } }", member_text(src, "Jaw"))
        self.assertIsNone(member_text(src, "Bar"))  # only called
        self.assertEqual("void Baz() { Foo(1); Jaw.ToString(); }", normalize(member_text(src, "Baz")))

    def test_member_text_twice_raises(self):
        with self.assertRaises(ValueError):
            member_text("class K { void A() { } void A(int x) { } }", "A")

    def test_match_close_ignores_literal_braces(self):
        text = '{ s = "}"; c = \'}\'; { } }'
        self.assertEqual(len(text) - 1, match_close(text, 0))

    def test_stmt_pattern_whitespace_free(self):
        stmt = "if (!ReferenceEquals(_model, null)) AttachToolModel(null);"
        self.assertEqual(1, count_stmt(stmt, "if(!ReferenceEquals( _model ,null))\n   AttachToolModel(null);"))
        self.assertEqual(0, count_stmt("model.AttachTo(transform)", "_model.AttachTo(transform)"))
        self.assertEqual(0, count_stmt("return true;", "returntrue;"))

    def test_collapse_bodies(self):
        src = 'namespace N { class K { int a = 1; void F() { if (x) { y(); } } string s = "{"; } }'
        self.assertEqual('namespace N { class K { int a = 1; void F() {} string s = "{"; } }', normalize(collapse_bodies(src, 2)))

    def test_parsers(self):
        self.assertEqual([("bool", "AttachToolModel", ["ToolModel"])],
                         interface_methods("public interface IToolModelHost { bool AttachToolModel(ToolModel model); }", "IToolModelHost"))
        self.assertEqual(["Dictionary<string, int>", "out string"], param_types("Dictionary<string, int> d, out string e"))
        members = public_members("class T { struct J { public int Hidden; } public int A; public void B() { } int C; public string D { get; } }", "T")
        self.assertEqual({"A", "B", "D"}, members)
        self.assertEqual(["SetTint", "transform"], model_accesses("_model.SetTint(c); // model.Fake()\nx = model.transform; y = mymodel.Z;"))


class BaselineTest(unittest.TestCase):
    """The embedded constants are what the helpers compute from the embedded HEAD copy."""

    def test_embedded_head_is_git_head(self):
        self.assertEqual(HEAD_SHA256, hashlib.sha256(HEAD_GRASPER.encode("utf-8")).hexdigest())

    def test_digests_match_head(self):
        for name, want in UNCHANGED_DIGESTS.items():
            self.assertEqual(want, digest(member_text(HEAD_GRASPER, name)), name)
        self.assertEqual(INIT_DIGEST, digest(member_text(HEAD_GRASPER, "Init")))
        self.assertEqual(UPDATE_DIGEST, digest(member_text(HEAD_GRASPER, "Update")))
        self.assertEqual(SKELETON_DIGEST, digest(skeleton(HEAD_GRASPER)))

    def test_facts_match_head(self):
        self.assertEqual(HEAD_LITERALS, set(string_literals(HEAD_GRASPER)))
        self.assertEqual((HEAD_EVENTS, 2), event_names(HEAD_GRASPER))
        self.assertEqual(HEAD_ADD_COMPONENT, len(re.findall(r"\bAddComponent\s*<", blank_literals(strip_comments(HEAD_GRASPER)))))
        self.assertEqual(HEAD_CONSTS, const_statements(HEAD_GRASPER))

    def test_head_alone_fails(self):
        # HEAD is not the change: the declaration, Init, Update and AttachToolModel checks must notice.
        self.assertEqual([], check_unchanged_members(HEAD_GRASPER))
        self.assertTrue(check_declaration_and_fields(HEAD_GRASPER))
        self.assertTrue(check_init(HEAD_GRASPER))
        self.assertTrue(check_update(HEAD_GRASPER))
        self.assertTrue(check_attach_tool_model(HEAD_GRASPER))


class PatchedCopyTest(unittest.TestCase):
    """HEAD with the five agreed changes passes every check; each mutation fails the check that guards it."""

    @classmethod
    def setUpClass(cls):
        cls.host = _read(TOOL_MODEL_HOST_CS)
        cls.tool_model = _read(TOOL_MODEL_CS)
        cls.patched = apply_agreed_change(HEAD_GRASPER)

    def assertFails(self, check, src, needle, *extra):
        problems = check(src, *extra)
        self.assertTrue(any(needle in p for p in problems), "%s did not report %r: %s" % (check.__name__, needle, problems))

    def test_patched_copy_passes(self):
        self.assertEqual([], run_all(self.patched, self.host, self.tool_model))

    def test_jaw_getter_changed(self):
        src = _replace_once(self.patched, "public float Jaw { get { return _jaw; } }", "public float Jaw { get { return 1f - _jaw; } }")
        self.assertFails(check_unchanged_members, src, "Jaw: changed")

    def test_destroy_in_attach(self):
        src = _replace_once(self.patched, "            return true;\n", "            Destroy(model);\n            return true;\n")
        self.assertFails(check_attach_tool_model, src, "must not use Destroy")

    def test_keycode_added(self):
        src = _replace_once(self.patched, "            _jaw = Mathf.MoveTowards(",
                            "            if (Input.GetKeyDown(KeyCode.G)) IsActive = !IsActive;\n            _jaw = Mathf.MoveTowards(")
        self.assertFails(check_nothing_else_new, src, "uses KeyCode")
        self.assertFails(check_nothing_else_new, src, "uses Input.")
        self.assertFails(check_update, src, "changed beyond")

    def test_shadow_in_primitives(self):
        src = _replace_once(self.patched, "            _shadow = shadow.transform;\n",
                            "            _shadow = shadow.transform;\n            _primitives.Add(shadow.GetComponent<Renderer>());\n")
        self.assertFails(check_nothing_else_new, src, "shadow disc must never")
        self.assertFails(check_init, src, "changed beyond")

    def test_interface_dropped(self):
        src = _replace_once(self.patched, "ITelemetryTool, IToolModelHost\n", "ITelemetryTool\n")
        self.assertFails(check_declaration_and_fields, src, "class line")

    def test_wrong_parameter_type(self):
        src = _replace_once(self.patched, "public bool AttachToolModel(ToolModel model)", "public bool AttachToolModel(Component model)")
        self.assertFails(check_interface_conformance, src, "IToolModelHost.AttachToolModel", self.host)
        self.assertFails(check_attach_tool_model, src, "expected one each")

    def test_unknown_tool_model_member(self):
        src = _replace_once(self.patched, "            " + UPDATE_SET_TINT, "            if (_model != null) _model.Hide(); " + UPDATE_SET_TINT)
        self.assertFails(check_tool_model_api, src, "'Hide'", self.tool_model)

    def test_set_tint_not_last(self):
        src = _replace_once(self.patched, "            " + UPDATE_SET_TINT + " // same colour\n", "")
        src = _replace_once(src, "            _jawUpperR.material.color = c;\n",
                            "            " + UPDATE_SET_TINT + "\n            _jawUpperR.material.color = c;\n")
        self.assertFails(check_update, src, "must be the last statement")

    def test_self_heal_not_after_guard(self):
        src = _replace_once(self.patched, "            ApplyPose();\n            if (_bite.Count",
                            "            ApplyPose();\n            " + UPDATE_SELF_HEAL + "\n            if (_bite.Count")
        self.assertFails(check_update, src, "appears 2 times")

    def test_model_moved_in_attach(self):
        src = _replace_once(self.patched, "            return true;\n", "            transform.position = Vector3.zero;\n            return true;\n")
        self.assertFails(check_attach_tool_model, src, "must not use .position")
        self.assertFails(check_nothing_else_new, src, "transform.position is assigned 2 times")

    def test_new_literal_event_const(self):
        src = _replace_once(self.patched, '"Blade"', '"Blade2"')
        self.assertFails(check_nothing_else_new, src, "string literals differ")
        src = _replace_once(self.patched, "const float JawOpenAngle = 28f;", "const float JawOpenAngle = 30f;")
        self.assertFails(check_nothing_else_new, src, "const lines")
        src = _replace_once(self.patched, "        public static event Action<Grasper, PegObject> Released;\n",
                            "        public static event Action<Grasper, PegObject> Released;\n        public static event Action<Grasper> ModelShown;\n")
        self.assertFails(check_nothing_else_new, src, "events are")

    def test_extra_field(self):
        src = _replace_once(self.patched, "        ToolModel _model;", "        bool _modelShown;\n        ToolModel _model;")
        self.assertFails(check_skeleton, src, "class outline differs")

    def test_public_field(self):
        src = _replace_once(self.patched, "        ToolModel _model;", "        public ToolModel _model;")
        self.assertFails(check_declaration_and_fields, src, "ToolModel _model;")


class RealGrasperTest(unittest.TestCase):
    """The working unity/Assets/Scripts/Runtime/Grasper.cs."""

    @classmethod
    def setUpClass(cls):
        cls.src = _read(GRASPER_CS)
        cls.host = _read(TOOL_MODEL_HOST_CS)
        cls.tool_model = _read(TOOL_MODEL_CS)

    def assertClean(self, problems):
        self.assertFalse(problems, "\n" + "\n".join(problems))

    def test_api_files_parse(self):
        self.assertEqual([("bool", "AttachToolModel", ["ToolModel"])], interface_methods(self.host, "IToolModelHost"))
        api = public_members(self.tool_model, "ToolModel")
        for name in ("AttachTo", "Park", "SetTint", "ClearTint", "ModelRoot", "Content", "SetJaw"):
            self.assertIn(name, api)
        self.assertNotIn("Node", api)  # a field of the private nested struct

    def test_unchanged_members(self):
        self.assertClean(check_unchanged_members(self.src, skip=LATER_CHANGED_MEMBERS))

    def test_later_changes_are_the_agreed_ones(self):
        for name, (call, _why) in LATER_CHANGED_MEMBERS.items():
            self.assertIn(name, UNCHANGED_DIGESTS)
            text = member_text(self.src, name)
            self.assertIsNotNone(text, name)
            self.assertIn(call, normalize(strip_comments(text)), name)

    def test_init(self):
        self.assertClean(check_init(self.src))

    def test_update(self):
        self.assertClean(check_update(self.src))

    def test_declaration_and_fields(self):
        self.assertClean(check_declaration_and_fields(self.src))

    def test_attach_tool_model(self):
        self.assertClean(check_attach_tool_model(self.src))

    def test_interface_conformance(self):
        self.assertClean(check_interface_conformance(self.src, self.host))

    def test_tool_model_api(self):
        self.assertClean(check_tool_model_api(self.src, self.tool_model))

    def test_nothing_else_new(self):
        self.assertClean(check_nothing_else_new(self.src))

    def test_class_outline(self):
        self.assertClean(check_skeleton(self.src))


# git show e3e1eb8:unity/Assets/Scripts/Runtime/Grasper.cs, byte for byte (see HEAD_SHA256).
HEAD_GRASPER = r'''using System;
using System.Collections.Generic;
using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// A laparoscopic grasper built from primitives. The GameObject origin is the jaw tip.
    /// The shaft always points from a fixed pivot (the port in the abdominal wall) to the tip,
    /// so the reported rotation behaves like a real instrument through a trocar.
    ///
    /// Grasp: when the jaw closes, the nearest PegObject inside the grab sphere at the tip is
    /// parented to the tip (kinematic). A second grasper closing on a held object takes it over,
    /// which is how a mid-air hand-off works; the first grasper then holds nothing and opens.
    ///
    /// The tool itself has no solid collider, so it cannot knock objects off their pegs.
    ///
    /// Anatomy (a loaded case). Contact on pose lines is the structure under the tip (ContactProbe,
    /// sphere of ContactRadius), or the structure this grasper holds for as long as it holds it.
    /// Holding tissue is decided by the scene (GallbladderRetraction calls HoldStructure); the
    /// grasper only remembers it and lets go when the jaw opens. A jaw CLOSING on a structure the
    /// manifest marks critical writes critical_contact:&lt;id&gt;, once per continuous contact
    /// (CriticalContactLatch). A passive touch writes nothing. With no case loaded nothing matches
    /// and none of this costs more than one overlap query per jaw closure.
    /// </summary>
    public class Grasper : MonoBehaviour, ITelemetryTool
    {
        public const float GrabRadius = 0.010f;
        /// <summary>Radius of the sphere at the tip that decides Contact and what a closing jaw bites, meters.</summary>
        public const float ContactRadius = 0.003f;
        const float ShaftLength = 0.30f;
        const float JawLength = 0.010f;
        const float JawOpenAngle = 28f;

        public static event Action<Grasper, PegObject> Grasped;
        public static event Action<Grasper, PegObject> Released;

        /// <summary>Where input wants the tip, world meters. Applied every Update.</summary>
        public Vector3 TargetPosition;
        /// <summary>The port the shaft passes through, world meters. A scene may move it at runtime.</summary>
        public Vector3 Pivot;
        /// <summary>Where ResetTool puts the tip, world meters. A scene may move it at runtime (peg-board value by default).</summary>
        public Vector3 Home { get; set; }
        public bool Closed { get; private set; }
        public PegObject Held { get; private set; }
        /// <summary>The anatomy structure this grasper holds, or null. Set by the scene's grasp logic, cleared when the jaw opens.</summary>
        public AnatomyStructure HeldStructure { get; private set; }
        public bool IsActive; // set by input, only affects tint
        /// <summary>Set each frame by a scene: closing now would take hold of tissue. Only affects tint.</summary>
        public bool GrabHint;

        /// <summary>Draw the depth-cue disc on the peg board under the tip. Off in a case scene, where there is no board.</summary>
        public bool ShadowOnBoard
        {
            get { return _shadowOnBoard; }
            set
            {
                _shadowOnBoard = value;
                if (_shadow != null) _shadow.gameObject.SetActive(value && gameObject.activeSelf);
            }
        }

        /// <summary>Centre of the contact probe: the jaw tip, world meters.</summary>
        public Vector3 TipPosition { get { return transform.position; } }
        /// <summary>Radius of the contact probe, meters.</summary>
        public float TipRadius { get { return ContactRadius; } }

        string _toolId;
        float _jaw = 1f;
        Transform _jawUpper, _jawLower, _shadow;
        Renderer _jawUpperR, _jawLowerR;
        Color _baseColor;
        bool _shadowOnBoard = true;
        readonly CriticalContactLatch _bite = new CriticalContactLatch(); // critical structures the jaw closed on
        readonly List<AnatomyStructure> _under = new List<AnatomyStructure>();

        // ITelemetryTool
        public string ToolId { get { return _toolId; } }
        public Vector3 Position { get { return transform.position; } }
        public Quaternion Rotation { get { return transform.rotation; } }
        public float Jaw { get { return _jaw; } }
        /// <summary>
        /// Structure ID for the pose line: the held structure while holding, else the structure
        /// nearest the tip inside ContactRadius, else null. Peg objects are not anatomy.
        /// Runs one overlap query per call (the hub samples it at 30 Hz while a task is running).
        /// </summary>
        public string Contact
        {
            get
            {
                if (HeldStructure != null) return HeldStructure.Id;
                AnatomyStructure s = ContactProbe.Nearest(transform.position, ContactRadius, null);
                return s != null ? s.Id : null;
            }
        }
        public float? Force { get { return null; } }   // built-in physics reports no usable force

        public void Init(string toolId, Vector3 pivot, Vector3 home, Color color)
        {
            _toolId = toolId;
            Pivot = pivot;
            Home = home;
            TargetPosition = home;
            _baseColor = color;
            name = toolId;

            var rb = gameObject.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;

            // Grab volume. The actual pick uses an overlap query of the same sphere at close time,
            // which is deterministic and does not depend on trigger callback ordering.
            var trigger = gameObject.AddComponent<SphereCollider>();
            trigger.isTrigger = true;
            trigger.radius = GrabRadius;

            // Local +Z points from the pivot to the tip.
            GameObject shaft = PegTransferSceneBuilder.MakePrimitive(PrimitiveType.Cylinder, "Shaft", transform, new Color(0.75f, 0.76f, 0.78f), false);
            shaft.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            shaft.transform.localScale = new Vector3(0.004f, ShaftLength * 0.5f, 0.004f);
            shaft.transform.localPosition = new Vector3(0f, 0f, -JawLength - ShaftLength * 0.5f);

            _jawUpper = MakeJaw("JawUpper", color, out _jawUpperR);
            _jawLower = MakeJaw("JawLower", color, out _jawLowerR);

            // Flat disc on the board under the tip: the only depth cue on a flat screen.
            GameObject shadow = PegTransferSceneBuilder.MakePrimitive(PrimitiveType.Cylinder, toolId + "_shadow", null, new Color(0.05f, 0.05f, 0.05f), false);
            shadow.transform.localScale = new Vector3(0.006f, 0.0001f, 0.006f);
            _shadow = shadow.transform;

            ApplyPose();
        }

        Transform MakeJaw(string jawName, Color color, out Renderer rend)
        {
            var hinge = new GameObject(jawName);
            hinge.transform.SetParent(transform, false);
            hinge.transform.localPosition = new Vector3(0f, 0f, -JawLength);
            GameObject blade = PegTransferSceneBuilder.MakePrimitive(PrimitiveType.Cube, "Blade", hinge.transform, color, false);
            blade.transform.localScale = new Vector3(0.003f, 0.0012f, JawLength);
            blade.transform.localPosition = new Vector3(0f, 0f, JawLength * 0.5f);
            rend = blade.GetComponent<Renderer>();
            return hinge.transform;
        }

        /// <summary>Shows or hides the tool and its board disc (hidden while a case is viewed).</summary>
        public void SetVisible(bool visible)
        {
            gameObject.SetActive(visible);
            if (_shadow != null) _shadow.gameObject.SetActive(visible && _shadowOnBoard);
        }

        public void ToggleJaw() { SetClosed(!Closed); }

        public void SetClosed(bool closed)
        {
            if (closed == Closed) return;
            if (closed)
            {
                // A hidden grasper (swapped out for an instrument, or the explore view) cannot bite.
                if (!gameObject.activeInHierarchy) return;
                // A jaw closing is a tool action. A task that starts on the first action starts here,
                // before the grab and the bite below, so their events land in the new session.
                InstrumentBase.RaiseActionStarted(this);
            }
            Closed = closed;
            ApplyPose(); // grab or release where input put the tip this frame, not one frame behind
            if (closed)
            {
                TryGrab();
                Bite();
            }
            else
            {
                ReleaseHeld();
                HeldStructure = null; // opened on purpose: the scene sees it and writes nothing
                _bite.Clear();
            }
        }

        /// <summary>
        /// The scene's grasp logic decided this closed jaw has hold of the structure. Contact reports
        /// its ID until the jaw opens, ResetTool runs, or LoseStructure is called. Ignored while open.
        /// </summary>
        public void HoldStructure(AnatomyStructure structure)
        {
            if (Closed) HeldStructure = structure;
        }

        /// <summary>
        /// The held structure slipped out of the jaw (not released on purpose). The jaw opens by
        /// itself, as after a hand-off, so the next press grabs again instead of opening.
        /// </summary>
        public void LoseStructure()
        {
            if (HeldStructure == null) return;
            HeldStructure = null;
            Closed = false;
            _bite.Clear();
        }

        /// <summary>Back to the start pose with an open jaw, letting go without raising events.</summary>
        public void ResetTool()
        {
            Held = null;
            HeldStructure = null;
            GrabHint = false;
            _bite.Clear();
            Closed = false;
            _jaw = 1f;
            TargetPosition = Home;
            ApplyPose();
        }

        // Design section 4: a jaw closing on a critical structure is a critical contact. Runs once per
        // closure, right after TryGrab (which synced the physics transforms).
        void Bite()
        {
            ContactProbe.Nearest(transform.position, ContactRadius, _under);
            float now = Time.unscaledTime;
            for (int i = 0; i < _under.Count; i++)
                if (_under[i] != null && _under[i].Critical) _bite.Touch(_under[i], _toolId, now);
            _under.Clear();
        }

        // While the jaw stays closed on what it bit, the contact continues (no second event). It ends
        // when the jaw opens, or 0.25 s after the structure left the probe.
        void KeepBite()
        {
            ContactProbe.Nearest(transform.position, ContactRadius, _under);
            float now = Time.unscaledTime;
            for (int i = 0; i < _under.Count; i++)
                if (_bite.Contains(_under[i])) _bite.Touch(_under[i], _toolId, now);
            _under.Clear();
            _bite.Expire(now);
        }

        PegObject FindCandidate()
        {
            Collider[] hits = Physics.OverlapSphere(transform.position, GrabRadius, ~0, QueryTriggerInteraction.Ignore);
            PegObject best = null;
            float bestDist = float.MaxValue;
            for (int i = 0; i < hits.Length; i++)
            {
                PegObject obj = hits[i].GetComponentInParent<PegObject>();
                if (obj == null || obj == Held) continue;
                float d = (obj.transform.position - transform.position).sqrMagnitude;
                if (d < bestDist) { bestDist = d; best = obj; }
            }
            return best;
        }

        void TryGrab()
        {
            Physics.SyncTransforms(); // tips and held objects are moved through transforms
            PegObject obj = FindCandidate();
            if (obj == null) return;
            obj.Grab(this);
            Held = obj;
            if (Grasped != null) Grasped(this, obj);
        }

        void ReleaseHeld()
        {
            PegObject obj = Held;
            Held = null;
            if (obj == null || obj.Holder != this) return; // nothing held, or handed off already
            obj.Release(this);
            if (Released != null) Released(this, obj);
        }

        void Update()
        {
            if (_jawUpper == null) return; // Init has not run yet

            // The other grasper took the object (hand-off): this one is empty, so it opens again.
            // Otherwise it would stay closed around nothing and the next press would open, not grab.
            if (Held != null && Held.Holder != this)
            {
                Held = null;
                Closed = false;
            }

            ApplyPose();
            if (_bite.Count > 0) KeepBite(); // empty unless the jaw closed on a critical structure

            _jaw = Mathf.MoveTowards(_jaw, Closed ? 0f : 1f, Time.unscaledDeltaTime * 8f);
            float angle = _jaw * JawOpenAngle;
            _jawUpper.localRotation = Quaternion.Euler(-angle, 0f, 0f);
            _jawLower.localRotation = Quaternion.Euler(angle, 0f, 0f);

            // Tint: yellow when closing now would pick something up, brighter when this is the active tool.
            Color c = IsActive ? _baseColor : Color.Lerp(_baseColor, Color.gray, 0.6f);
            if (Held == null && !Closed && (GrabHint || FindCandidate() != null)) c = Color.yellow;
            _jawUpperR.material.color = c;
            _jawLowerR.material.color = c;
        }

        void ApplyPose()
        {
            transform.position = TargetPosition;
            Vector3 dir = TargetPosition - Pivot;
            if (dir.sqrMagnitude > 1e-8f) transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
            if (_shadow != null && _shadowOnBoard)
            {
                // The disc lies on the board, or on the table when the tip is beyond the board edge.
                bool overBoard = Mathf.Abs(TargetPosition.x) <= PegTransferSceneBuilder.BoardWidth * 0.5f
                              && Mathf.Abs(TargetPosition.z) <= PegTransferSceneBuilder.BoardDepth * 0.5f;
                float surfaceY = overBoard ? 0f : -PegTransferSceneBuilder.BoardThickness;
                _shadow.position = new Vector3(TargetPosition.x, surfaceY + 0.0004f, TargetPosition.z);
            }
        }
    }
}
'''


if __name__ == "__main__":
    unittest.main()
