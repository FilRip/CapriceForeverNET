# Small lexer of C# source: finds the string literals (regular, verbatim, interpolated, raw) with their exact
# positions, skipping comments and character literals. Used by i18n_extract.py.
import re

class Lit:
    def __init__(self, start, end, raw, kind, parts):
        self.start, self.end, self.raw, self.kind = start, end, raw, kind
        # parts: list of ("text", str) and ("expr", expr_source, format_suffix) for interpolated strings
        self.parts = parts

def _read_regular(s, i):
    # s[i] == '"'; returns end index (after closing quote) and decoded text
    j = i + 1
    out = []
    while j < len(s):
        c = s[j]
        if c == '\\':
            out.append(s[j:j + 2]); j += 2; continue
        if c == '"':
            return j + 1, ''.join(out)
        if c == '\n':
            raise ValueError('newline in string at %d' % i)
        out.append(c); j += 1
    raise ValueError('unterminated string at %d' % i)

def _read_verbatim(s, i):
    # s[i:i+2] == '@"'
    j = i + 2
    out = []
    while j < len(s):
        if s[j] == '"':
            if j + 1 < len(s) and s[j + 1] == '"':
                out.append('""'); j += 2; continue
            return j + 1, ''.join(out)
        out.append(s[j]); j += 1
    raise ValueError('unterminated verbatim at %d' % i)

def _skip_char(s, i):
    j = i + 1
    while j < len(s):
        if s[j] == '\\': j += 2; continue
        if s[j] == "'": return j + 1
        j += 1
    return j

def _read_interp(s, i, verbatim):
    # s[i] is the opening quote of $"..." or $@"..."
    j = i + 1
    parts = []
    text = []
    while j < len(s):
        c = s[j]
        if c == '\\' and not verbatim:
            text.append(s[j:j + 2]); j += 2; continue
        if c == '"':
            if verbatim and j + 1 < len(s) and s[j + 1] == '"':
                text.append('""'); j += 2; continue
            if text: parts.append(('text', ''.join(text)))
            return j + 1, parts
        if c == '{':
            if j + 1 < len(s) and s[j + 1] == '{':
                text.append('{{'); j += 2; continue
            if text: parts.append(('text', ''.join(text))); text = []
            # expression up to the matching } at depth 0 (skipping nested strings)
            k = j + 1; depth = 0; expr_start = k; fmt_at = None
            while k < len(s):
                d = s[k]
                if d in '([{': depth += 1
                elif d in ')]': depth -= 1
                elif d == '}':
                    if depth == 0: break
                    depth -= 1
                elif d == '"':
                    k = _skip_any_string(s, k); continue
                elif d == "'":
                    k = _skip_char(s, k); continue
                elif d == ':' and depth == 0 and fmt_at is None:
                    # a format specifier, unless it is the ':' of a ?: (a '?' before at depth 0)
                    if '?' not in s[expr_start:k]:
                        fmt_at = k
                elif d == ',' and depth == 0 and fmt_at is None:
                    fmt_at = k
                k += 1
            expr = s[expr_start:fmt_at if fmt_at else k]
            fmt = s[fmt_at:k] if fmt_at else ''
            parts.append(('expr', expr, fmt))
            j = k + 1; continue
        if c == '}' and j + 1 < len(s) and s[j + 1] == '}':
            text.append('}}'); j += 2; continue
        text.append(c); j += 1
    raise ValueError('unterminated interpolated string at %d' % i)

def _skip_any_string(s, k):
    if s.startswith('$@"', k) or s.startswith('@$"', k): return _read_interp(s, k + 2, True)[0]
    if s.startswith('$"', k): return _read_interp(s, k + 1, False)[0]
    if s.startswith('@"', k): return _read_verbatim(s, k)[0]
    return _read_regular(s, k)[0]

def literals(s):
    """All the string literals of a C# source, with nested ones of interpolations listed too (outer first)."""
    res = []
    i = 0
    n = len(s)
    while i < n:
        c = s[i]
        if s.startswith('//', i):
            j = s.find('\n', i); i = n if j < 0 else j; continue
        if s.startswith('/*', i):
            j = s.find('*/', i + 2); i = n if j < 0 else j + 2; continue
        if c == "'":
            i = _skip_char(s, i); continue
        if s.startswith('"""', i) or s.startswith('$"""', i):
            j = s.find('"""', i + (4 if c == '$' else 3)); i = j + 3; continue
        if s.startswith('$@"', i) or s.startswith('@$"', i):
            e, parts = _read_interp(s, i + 2, True)
            res.append(Lit(i, e, s[i:e], 'interp_verbatim', parts)); i = e; continue
        if s.startswith('$"', i):
            e, parts = _read_interp(s, i + 1, False)
            res.append(Lit(i, e, s[i:e], 'interp', parts)); i = e; continue
        if s.startswith('@"', i):
            e, t = _read_verbatim(s, i)
            res.append(Lit(i, e, s[i:e], 'verbatim', [('text', t)])); i = e; continue
        if c == '"':
            e, t = _read_regular(s, i)
            res.append(Lit(i, e, s[i:e], 'regular', [('text', t)])); i = e; continue
        # identifiers containing digits/letters: skip quickly
        i += 1
    return res
