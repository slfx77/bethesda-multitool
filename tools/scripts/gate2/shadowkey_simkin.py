# SPDX-License-Identifier: 0BSD
"""Shadowkey Simkin script reading for the cut-2 cover tool and gate 2 (2026-10-28): the literal-only rules of
``docs/formats/shadowkey-6r51-script-state-20261028.md`` restated in Python. Nothing here reads, imports or executes BMT's
C# code: which ``.ent`` script fields 6r51.app loads (the character two before the end is '.'), the tokens (comments
dropped outside strings), the member walk (simkin.dll's own tree reader, Emulated 2026-12-18: from the first '{' only
a label character, white space or '[{}' may stand outside brackets, a '[' run ends where its bracket count returns to
zero with a backslash taking the next character, the read stops when the list's '{' closes; a file breaking the rule is
refused and holds no member; a label's run whose first non-space character is '(' is a method
``NAME[ (params) { body } ]`` read from the run's own tokens), every call with its receiver, arguments (integer literals and their sums folded) and enclosing blocks, an
Init method's last unconditional literal of SetSkin (byte), SetScale (s16, replacing the .ent scale), SetModel (s16),
SetName (u16), PlayAnimation and ShowEntity(false), and the level loads with the ``GetPlayer().SetCameraStart`` that
follows each in the same block. Standard library only; clean room, the only reference is the retail text and the
format document."""

MAXIMUM_BYTES = 64 * 1024
MAXIMUM_TOKENS = 100_000
TOLERATED = 'Tolerated: '
GAME_REFUSAL = 'simkin.dll refuses the file: '
SPACE = ' \t\n\r\f\v'
LABEL_MARKS = frozenset('-:/._\\~')
CONDITION_KEYWORDS = {'if', 'while', 'else', 'for', 'switch', 'foreach'}
CONDITION_HEADS = {'if', 'while', 'for', 'switch', 'foreach'}


def loads_script(field):
    return len(field) >= 2 and field[-2] == '.'


def normalize(field):
    out = []
    for c in field:
        if c == '/':
            out.append('\\')
        elif 'A' <= c <= 'Z':
            out.append(chr(ord(c) + 32))
        else:
            out.append(c)
    return ''.join(out)


def tokenize(text, start=0, end=None, line=1):
    """The tokens of text[start:end] alone (a comment or string reaching ``end`` stops there), lines from ``line``."""
    toks = []
    n = len(text) if end is None else end
    i = start
    while i < n:
        if len(toks) > MAXIMUM_TOKENS:
            return None
        c = text[i]
        if c == '\n':
            line += 1; i += 1; continue
        if c in ' \t\r\f\v':
            i += 1; continue
        if c == '/' and i + 1 < n and text[i + 1] == '/':
            while i < n and text[i] not in '\r\n':
                i += 1
            continue
        if c == '/' and i + 1 < n and text[i + 1] == '*':
            close = text.find('*/', i + 2, n)
            close = n if close < 0 else close + 2
            line += text.count('\n', i, close)
            i = close; continue
        if c == '"':
            first = line; buf = []; j = i + 1
            while j < n and text[j] != '"':
                if text[j] == '\\' and j + 1 < n:
                    buf.append(text[j + 1]); j += 2; continue
                if text[j] == '\n':
                    line += 1
                buf.append(text[j]); j += 1
            toks.append(('str', ''.join(buf), first)); i = j + 1; continue
        if c.isalpha() or c == '_':
            j = i
            while j < n and (text[j].isalnum() or text[j] == '_'):
                j += 1
            toks.append(('id', text[i:j], line)); i = j; continue
        if '0' <= c <= '9':
            j = i
            while j < n and (text[j].isalnum() or text[j] == '.'):
                j += 1
            toks.append(('num', text[i:j], line)); i = j; continue
        toks.append(('p', c, line)); i += 1
    return toks if len(toks) <= MAXIMUM_TOKENS else None


def is_p(tok, c):
    return tok[0] == 'p' and tok[1] == c


def is_label_char(c):
    return (c.isascii() and c.isalnum()) or c in LABEL_MARKS


def line_of(text, offset):
    return text.count('\n', 0, offset) + 1


def game_tree(text, first):
    """simkin.dll's tree reader from the list's '{' at ``first``: (refusal, members, end). A member is
    (label, label line, run start, run end) with the run's text between its brackets; ``end`` is just past the '}'
    closing the list. Written from the rule in docs/formats/reference/shadowkey.md, not from any code."""
    depth, i, n = 1, first + 1, len(text)
    label = None
    members = []
    while i < n:
        c = text[i]
        if c in SPACE:
            i += 1
        elif c == '[':
            opened, count = i, 1
            i += 1
            while i < n and count:
                if text[i] == '\\':
                    i += 2
                    continue
                if text[i] == '[':
                    count += 1
                elif text[i] == ']':
                    count -= 1
                i += 1
            if count:
                return f"the file ends inside the '[' on line {line_of(text, opened)}", [], None
            if depth == 1 and label is not None:
                members.append((label[0], label[1], opened + 1, i - 1))
            label = None
        elif c == '{':
            depth += 1
            label = None
            i += 1
        elif c == '}':
            depth -= 1
            label = None
            i += 1
            if depth == 0:
                return None, members, i
        elif is_label_char(c):
            j = i
            while j < n and is_label_char(text[j]):
                j += 1
            label = (text[i:j], line_of(text, i))
            i = j
        else:
            return f'{c!r} outside brackets on line {line_of(text, i)}', [], None
    return "the file ends inside an open '{'", [], None


def parse(data, name='script'):
    """Returns dict(parsed, refusal, methods [(name, params, line, calls)], notes)."""
    if len(data) > MAXIMUM_BYTES:
        return {'parsed': False, 'refusal': 'budget', 'methods': [], 'notes': []}
    text = data.decode('latin-1')
    if tokenize(text) is None:
        return {'parsed': False, 'refusal': 'tokens', 'methods': [], 'notes': []}
    first = text.find('{')
    if first < 0:
        return {'parsed': False, 'refusal': "no '{'", 'methods': [], 'notes': []}
    refusal, members, _ = game_tree(text, first)
    if refusal is not None:
        return {'parsed': False, 'refusal': GAME_REFUSAL + refusal, 'methods': [], 'notes': []}
    notes, methods = [], []
    for label, line, a, b in members:
        if text[a:b].lstrip(SPACE).startswith('('):
            read_method(tokenize(text, a, b, line_of(text, a)), ('id', label, line), methods, notes)
    if not methods:
        return {'parsed': False, 'refusal': 'no method', 'methods': [], 'notes': notes}
    return {'parsed': True, 'refusal': None, 'methods': methods, 'notes': notes}


def read_method(toks, name_tok, methods, notes):
    """One method member from its run's tokens (the first is its '(')."""
    n = len(toks)
    params = []
    j = 1
    while j < n and not is_p(toks[j], ')'):
        if toks[j][0] == 'id':
            params.append(toks[j][1])
        j += 1
    if j >= n:
        notes.append(TOLERATED + 'params to the end of the member')
        return
    j += 1
    if j >= n or not is_p(toks[j], '{'):
        notes.append('no body')
        return
    body_start = j
    depth = 0
    while j < n:
        if is_p(toks[j], '{'):
            depth += 1
        elif is_p(toks[j], '}'):
            depth -= 1
            if depth == 0:
                break
        j += 1
    ended = j >= n
    body = toks[body_start + 1:(n if ended else j)]
    if any(m[0] == name_tok[1] for m in methods):
        notes.append('later member')
    else:
        methods.append((name_tok[1], params, name_tok[2], calls(body, params)))
    if ended:
        notes.append(TOLERATED + 'body to the end of the member')


def calls(body, params):
    res = []
    stack = []
    nxt = 0
    pending = None
    for k, t in enumerate(body):
        if t[0] == 'id' and t[1] in CONDITION_KEYWORDS:
            pending = t[1]
        if is_p(t, '{'):
            nxt += 1
            stack.append((nxt, pending or 'block', k))
            pending = None
        elif is_p(t, '}'):
            if stack:
                stack.pop()
        elif t[0] == 'id' and k + 1 < len(body) and is_p(body[k + 1], '(') and t[1] not in CONDITION_HEADS:
            res.append(call(body, k, stack, params, len(res)))
    return res


def call(body, k, stack, params, ordinal):
    receiver = ''
    if k >= 1 and is_p(body[k - 1], '.'):
        parts = []
        depth = 0
        m = k - 2
        while m >= 0:
            x = body[m]
            if is_p(x, ')'):
                depth += 1
            if is_p(x, '('):
                if depth == 0:
                    break
                depth -= 1
            if depth == 0 and x[0] == 'p' and x[1] in (';', '{', '}', '=', ',', '!'):
                break
            parts.append(x[1])
            m -= 1
        receiver = ''.join(reversed(parts))
    args = []
    cur = []
    level = 1
    j = k + 2
    while j < len(body):
        x = body[j]
        if is_p(x, '('):
            level += 1
        if is_p(x, ')'):
            level -= 1
            if level == 0:
                break
        if is_p(x, ',') and level == 1:
            args.append(argument(cur)); cur = []
        else:
            cur.append(x)
        j += 1
    if cur:
        args.append(argument(cur))
    conditional = any(b[1] in CONDITION_KEYWORDS for b in stack)
    label = parameter = None
    outer = []
    for bid, kind, opn in reversed(stack):
        if kind == 'block':
            continue
        cond = condition(body, opn)
        if label is None and kind == 'if' and cond is not None:
            test = label_test(cond, params)
            if test:
                parameter, label = test
                continue
        outer.append(kind if cond is None else kind + '( ' + text(cond) + ' )')
    return {'receiver': receiver, 'method': body[k][1], 'args': args, 'line': body[k][2], 'conditional': conditional,
            'block': stack[-1][0] if stack else 0, 'ordinal': ordinal, 'guard': label, 'param': parameter,
            'outer': outer}


def condition(body, opn):
    end = opn - 1
    if end < 0 or not is_p(body[end], ')'):
        return None
    depth = 0
    m = end
    while m >= 0:
        if is_p(body[m], ')'):
            depth += 1
        elif is_p(body[m], '('):
            depth -= 1
            if depth == 0:
                return body[m + 1:end]
        m -= 1
    return None


def label_test(cond, params):
    compared = [t for t in cond if not is_p(t, '=')]
    equals = len(cond) - len(compared)
    if len(compared) != 2 or not 1 <= equals <= 2:
        return None
    a, b = compared
    ident, txt = (a, b) if a[0] == 'id' and b[0] == 'str' else (b, a)
    if ident[0] != 'id' or txt[0] != 'str' or not any(p.lower() == ident[1].lower() for p in params):
        return None
    return ident[1], txt[1]


def argument(toks):
    if len(toks) == 1 and toks[0][0] == 'str':
        return ('String', 0, toks[0][1])
    if len(toks) == 1 and toks[0][0] == 'id' and toks[0][1].lower() in ('true', 'false'):
        return ('Boolean', 1 if toks[0][1].lower() == 'true' else 0, toks[0][1])
    folded = fold(toks)
    if folded is not None:
        return ('Integer', folded, '')
    return ('Expression', 0, text(toks))


def fold(toks):
    k = 0
    total = 0
    op = 1
    expect = True
    while k < len(toks):
        if expect:
            sign = 1
            if is_p(toks[k], '-') or is_p(toks[k], '+'):
                sign = -1 if is_p(toks[k], '-') else 1
                k += 1
            if k >= len(toks) or toks[k][0] != 'num' or not toks[k][1].isdigit() or not toks[k][1].isascii():
                return None
            total += op * sign * int(toks[k][1])
            if not -(1 << 63) <= total < (1 << 63):
                return None
            k += 1
            expect = False
        else:
            if not (is_p(toks[k], '+') or is_p(toks[k], '-')):
                return None
            op = -1 if is_p(toks[k], '-') else 1
            k += 1
            expect = True
    return None if expect else total


def text(toks):
    out = []
    for t in toks:
        if t[0] == 'str':
            out.append('"' + t[1] + '"')
        elif is_p(t, ','):
            out.append(', ')
        elif is_p(t, '='):
            out.append(' = ')
        else:
            out.append(t[1])
    return ''.join(out).replace(' =  = ', ' == ')


def method(script, name):
    for m in script['methods']:
        if m[0].lower() == name.lower():
            return m
    return None


def s16(v):
    v &= 0xFFFF
    return v - 0x10000 if v & 0x8000 else v


def init_state(script):
    """(skin, scale, scaleExpression, model, nameId, nameRefusal, play, hidden, notes) as ShadowkeyInitState.FromScript."""
    m = method(script, 'Init')
    st = {'skin': None, 'scale': None, 'scaleExpr': None, 'model': None, 'name': None, 'nameRefusal': None,
          'play': None, 'hidden': False, 'notes': 0}
    if m is None:
        st['notes'] = 1
        return st
    setters = {'SetSkin', 'SetScale', 'SetModel', 'SetName', 'PlayAnimation', 'ShowEntity'}
    recorded = {'PlayAnimationOffset', 'SetIdleAnimation', 'SetMob', 'SetAttachedWeapon'}
    for c in m[3]:
        if c['receiver'] != '':
            continue
        setter = c['method'] in setters
        if not setter and c['method'] not in recorded:
            continue
        if c['conditional'] or not setter or not c['args']:
            st['notes'] += 1
            continue
        kind, value, txt = c['args'][0]
        integer = kind == 'Integer'
        name = c['method']
        if name == 'SetSkin' and integer:
            st['skin'] = value & 0xFF
        elif name == 'SetScale' and integer:
            st['scale'] = s16(value); st['scaleExpr'] = None
        elif name == 'SetScale' and kind == 'Expression':
            st['scale'] = None; st['scaleExpr'] = txt
        elif name == 'SetModel' and integer:
            st['model'] = s16(value)
        elif name == 'SetName' and integer:
            st['name'] = value & 0xFFFF; st['nameRefusal'] = None
        elif name == 'SetName' and kind == 'String':
            st['nameRefusal'] = True
        elif name == 'PlayAnimation' and integer:
            st['play'] = ((value + (1 << 31)) % (1 << 32)) - (1 << 31)
        elif name == 'ShowEntity' and kind in ('Boolean', 'Integer'):
            st['hidden'] = value == 0
        else:
            st['notes'] += 1
    return st


def find_loads(script, source):
    loads = []
    for name, params, line, cs in script['methods']:
        for i, c in enumerate(cs):
            kind = load_kind(c)
            if kind is None:
                continue
            dest = c['args'][0][2]
            arrival = None
            for later in cs[i + 1:]:
                if later['block'] != c['block']:
                    continue
                if load_kind(later) is not None:
                    break
                if later['method'] != 'SetCameraStart' or later['receiver'] != 'GetPlayer()':
                    continue
                if len(later['args']) != 6 or any(a[0] != 'Integer' for a in later['args']):
                    break
                a = [x[1] for x in later['args']]
                arrival = {'source': source, 'method': name, 'line': later['line'], 'loadLine': c['line'],
                           'dest': dest, 'kind': kind, 'receiver': c['receiver'], 'x': a[0], 'y': a[1], 'z': s16(a[2]),
                           'pitch': a[3], 'yaw': a[4], 'roll': a[5], 'guard': c['guard'], 'outer': c['outer']}
                break
            loads.append({'source': source, 'method': name, 'line': c['line'], 'dest': dest, 'kind': kind,
                          'receiver': c['receiver'], 'guard': c['guard'], 'outer': c['outer'], 'arrival': arrival})
    return loads


def load_kind(c):
    if not c['args'] or c['args'][0][0] != 'String' or (c['receiver'] != '' and c['receiver'] != 'Level'):
        return None
    return {'LoadLevel': 'LoadLevel', 'ForceLoadLevel': 'ForceLoadLevel'}.get(c['method'])
