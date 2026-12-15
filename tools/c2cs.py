#!/usr/bin/env python3
"""
c2cs.py - Traducteur C -> C# (unsafe) dédié au moteur de Caprice Forever.

Principe : le code C est analysé par Clang (cible x86_64-pc-windows-msvc, donc
'long' = 32 bits comme sous C++ Builder, pointeurs 64 bits), puis chaque
déclaration est réémise en C# unsafe en conservant les noms d'origine :
  - struct/union C  -> struct C# [StructLayout(Explicit)] (offsets fournis par Clang)
  - fonctions C     -> méthodes statiques de la classe partielle 'Native'
  - globales C      -> mémoire non managée (adresse fixe, comme en C)
  - pointeurs de fonctions -> delegate*<...>
Les macros sont développées (Clang travaille après le préprocesseur).
"""
import clang.cindex as ci, ctypes, sys, os, re, json, collections

K = ci.CursorKind
TK = ci.TypeKind
lib = ci.conf.lib
lib.clang_getCursorBinaryOperatorKind.argtypes = [ci.Cursor]
lib.clang_getCursorBinaryOperatorKind.restype = ctypes.c_int
lib.clang_getCursorUnaryOperatorKind.argtypes = [ci.Cursor]
lib.clang_getCursorUnaryOperatorKind.restype = ctypes.c_int
lib.clang_Cursor_Evaluate.argtypes = [ci.Cursor]
lib.clang_Cursor_Evaluate.restype = ctypes.c_void_p
lib.clang_EvalResult_getKind.argtypes = [ctypes.c_void_p]
lib.clang_EvalResult_getKind.restype = ctypes.c_int
lib.clang_EvalResult_isUnsignedInt.argtypes = [ctypes.c_void_p]
lib.clang_EvalResult_isUnsignedInt.restype = ctypes.c_uint
lib.clang_EvalResult_getAsUnsigned.argtypes = [ctypes.c_void_p]
lib.clang_EvalResult_getAsUnsigned.restype = ctypes.c_ulonglong
lib.clang_EvalResult_getAsLongLong.argtypes = [ctypes.c_void_p]
lib.clang_EvalResult_getAsLongLong.restype = ctypes.c_longlong
lib.clang_EvalResult_getAsDouble.argtypes = [ctypes.c_void_p]
lib.clang_EvalResult_getAsDouble.restype = ctypes.c_double
lib.clang_EvalResult_getAsStr.argtypes = [ctypes.c_void_p]
lib.clang_EvalResult_getAsStr.restype = ctypes.c_char_p
lib.clang_EvalResult_dispose.argtypes = [ctypes.c_void_p]
lib.clang_Cursor_getOffsetOfField.argtypes = [ci.Cursor]
lib.clang_Cursor_getOffsetOfField.restype = ctypes.c_longlong
lib.clang_Cursor_isAnonymousRecordDecl.argtypes = [ci.Cursor]
lib.clang_Cursor_isAnonymousRecordDecl.restype = ctypes.c_uint

BIN = {3: '*', 4: '/', 5: '%', 6: '+', 7: '-', 8: '<<', 9: '>>', 11: '<', 12: '>', 13: '<=', 14: '>=',
       15: '==', 16: '!=', 17: '&', 18: '^', 19: '|', 20: '&&', 21: '||', 22: '=', 23: '*=', 24: '/=',
       25: '%=', 26: '+=', 27: '-=', 28: '<<=', 29: '>>=', 30: '&=', 31: '^=', 32: '|=', 33: ','}
COMPARE = {'<', '>', '<=', '>=', '==', '!='}
LOGIC = {'&&', '||'}
UN = {1: 'post++', 2: 'post--', 3: '++', 4: '--', 5: '&', 6: '*', 7: '+', 8: '-', 9: '~', 10: '!'}

CS_KEYWORDS = set('''abstract as base bool break byte case catch char checked class const continue decimal default
delegate do double else enum event explicit extern false finally fixed float for foreach goto if implicit in int
interface internal is lock long namespace new null object operator out override params private protected public
readonly ref return sbyte sealed short sizeof stackalloc static string struct switch this throw true try typeof
uint ulong unchecked unsafe ushort using virtual void volatile while'''.split())


def ident(n):
    return '@' + n if n in CS_KEYWORDS else n


class Err(Exception):
    pass


def evaluate(c):
    r = lib.clang_Cursor_Evaluate(c)
    if not r:
        return None
    try:
        k = lib.clang_EvalResult_getKind(r)
        if k == 1:  # Int
            if lib.clang_EvalResult_isUnsignedInt(r):
                return lib.clang_EvalResult_getAsUnsigned(r)
            return lib.clang_EvalResult_getAsLongLong(r)
        if k == 2:
            return lib.clang_EvalResult_getAsDouble(r)
        return None
    finally:
        lib.clang_EvalResult_dispose(r)


def loc_key(c):
    l = c.location
    return (l.file.name if l.file else '', l.line, l.column, c.spelling)


# ---------------------------------------------------------------------------
# Types
# ---------------------------------------------------------------------------
PRIM = {
    TK.VOID: 'void', TK.BOOL: 'byte', TK.CHAR_S: 'sbyte', TK.SCHAR: 'sbyte', TK.CHAR_U: 'byte',
    TK.UCHAR: 'byte', TK.SHORT: 'short', TK.USHORT: 'ushort', TK.INT: 'int', TK.UINT: 'uint',
    TK.LONG: 'int', TK.ULONG: 'uint', TK.LONGLONG: 'long', TK.ULONGLONG: 'ulong', TK.FLOAT: 'float',
    TK.DOUBLE: 'double', TK.LONGDOUBLE: 'double', TK.ENUM: 'int', TK.WCHAR: 'ushort', TK.CHAR16: 'ushort',
    TK.INT128: 'Int128', TK.UINT128: 'UInt128',
}
INT_KINDS = {TK.BOOL, TK.CHAR_S, TK.SCHAR, TK.CHAR_U, TK.UCHAR, TK.SHORT, TK.USHORT, TK.INT, TK.UINT,
             TK.LONG, TK.ULONG, TK.LONGLONG, TK.ULONGLONG, TK.ENUM, TK.WCHAR, TK.CHAR16}
UNSIGNED = {'byte', 'ushort', 'uint', 'ulong', 'nuint'}
RANK = {'sbyte': 1, 'byte': 1, 'short': 2, 'ushort': 2, 'int': 3, 'uint': 3, 'long': 4, 'ulong': 4, 'nuint': 4}


class Translator:
    def __init__(self, defines):
        self.args = ['--target=x86_64-pc-windows-msvc', '-w', '-fms-extensions'] + ['-D' + d for d in defines]
        self.index = ci.Index.create()
        self.records = collections.OrderedDict()   # usr -> cursor
        self.record_names = {}                     # usr -> C# name
        self.typedef_for_record = {}               # usr -> typedef name
        self.funcs = collections.OrderedDict()     # usr -> (cursor, file)
        self.func_decls = {}                       # usr -> cursor (declarations)
        self.globals = collections.OrderedDict()   # usr -> (cursor, file)
        self.enum_consts = collections.OrderedDict()
        self.func_names = {}                       # usr -> C# name
        self.global_names = {}
        self.strings = collections.OrderedDict()   # bytes -> field name
        self.static_locals = collections.OrderedDict()
        self.warnings = []
        self.tus = []
        self.adapters = collections.OrderedDict()

    # ---------------------------------------------------------------- parsing
    def parse(self, path, srcroot):
        tu = self.index.parse(path, args=self.args)
        for d in tu.diagnostics:
            if d.severity >= 3:
                raise Err('clang: %s' % d)
        self.tus.append(tu)
        fname = os.path.relpath(os.path.realpath(path), srcroot)
        for c in tu.cursor.get_children():
            self.collect_top(c, fname)

    def collect_top(self, c, fname):
        if c.kind in (K.STRUCT_DECL, K.UNION_DECL):
            self.collect_record(c)
        elif c.kind == K.TYPEDEF_DECL:
            u = c.underlying_typedef_type.get_canonical()
            if u.kind == TK.RECORD:
                d = u.get_declaration()
                self.collect_record(d)
                usr = d.get_usr()
                if usr not in self.typedef_for_record:
                    self.typedef_for_record[usr] = c.spelling
        elif c.kind == K.ENUM_DECL:
            for e in c.get_children():
                if e.kind == K.ENUM_CONSTANT_DECL:
                    self.enum_consts.setdefault(e.spelling, e.enum_value)
        elif c.kind == K.FUNCTION_DECL:
            usr = c.get_usr()
            if c.is_definition():
                if usr not in self.funcs:
                    self.funcs[usr] = (c, fname)
            else:
                self.func_decls.setdefault(usr, c)
        elif c.kind == K.VAR_DECL:
            usr = c.get_usr()
            # keep definition (with initializer) in priority
            has_init = any(ch.kind not in (K.TYPE_REF,) for ch in c.get_children()) and c.storage_class != ci.StorageClass.EXTERN
            if c.storage_class == ci.StorageClass.EXTERN and not has_init:
                self.globals.setdefault(usr, None)
                return
            prev = self.globals.get(usr)
            if prev is None:
                self.globals[usr] = (c, fname)

    def collect_record(self, d):
        if d is None:
            return
        d = d.canonical if d.canonical else d
        usr = d.get_usr()
        # find a definition
        defn = d.get_definition()
        if defn is None:
            return
        if usr in self.records:
            return
        # nested records first
        for ch in defn.get_children():
            if ch.kind in (K.STRUCT_DECL, K.UNION_DECL):
                self.collect_record(ch)
            if ch.kind == K.FIELD_DECL:
                t = ch.type.get_canonical()
                while t.kind in (TK.CONSTANTARRAY, TK.POINTER):
                    t = (t.get_array_element_type() if t.kind == TK.CONSTANTARRAY else t.get_pointee()).get_canonical()
                if t.kind == TK.RECORD:
                    self.collect_record(t.get_declaration())
        self.records[usr] = defn

    # ---------------------------------------------------------------- names
    def is_anon(self, d):
        return bool(lib.clang_Cursor_isAnonymousRecordDecl(d)) or d.spelling == '' or 'anonymous' in d.spelling or 'unnamed' in d.spelling

    def record_name(self, d):
        d = d.get_definition() or d
        usr = d.get_usr()
        if usr in self.record_names:
            return self.record_names[usr]
        if usr in self.typedef_for_record:
            n = self.typedef_for_record[usr]
        elif not self.is_anon(d):
            n = d.spelling
        else:
            # anonymous: name from parent
            p = d.semantic_parent
            base = self.record_name(p) if p is not None and p.kind in (K.STRUCT_DECL, K.UNION_DECL) else 'anon'
            n = '%s_anon%d_%d' % (base, d.location.line, d.location.column)
        self.record_names[usr] = n
        return n

    def is_tAddress(self, t):
        # walk typedef chain
        seen = 0
        while t.kind in (TK.TYPEDEF, TK.ELABORATED) and seen < 10:
            seen += 1
            if t.kind == TK.ELABORATED:
                t = t.get_named_type()
                continue
            if t.get_typedef_name() == 'tAddress':
                return True
            t = t.get_declaration().underlying_typedef_type
        return False

    def cstype(self, t, param=False):
        if self.is_tAddress(t):
            return 'nuint'
        c = t.get_canonical()
        k = c.kind
        if k in PRIM:
            return PRIM[k]
        if k == TK.POINTER:
            p = c.get_pointee().get_canonical()
            if p.kind in (TK.FUNCTIONPROTO, TK.FUNCTIONNOPROTO):
                return self.fptr(p)
            if p.kind == TK.CONSTANTARRAY:
                return self.cstype(self.scalar_elem(p)[0]) + '*'
            return self.cstype(c.get_pointee()) + '*'
        if k == TK.RECORD:
            return self.record_name(c.get_declaration())
        if k == TK.CONSTANTARRAY:
            return self.cstype(self.scalar_elem(c)[0]) + '*'
        if k == TK.INCOMPLETEARRAY:
            return self.cstype(c.get_array_element_type()) + '*'
        if k in (TK.FUNCTIONPROTO, TK.FUNCTIONNOPROTO):
            return self.fptr(c)
        raise Err('type non géré: %s (%s)' % (t.spelling, k))

    def fptr(self, f):
        args = [self.cstype(a) for a in f.argument_types()] if f.kind == TK.FUNCTIONPROTO else []
        return 'delegate*<%s>' % ', '.join(args + [self.cstype(f.get_result())])

    def scalar_elem(self, t):
        """for (multi-dim) arrays: returns (scalar element type, total count, dims)"""
        dims = []
        c = t.get_canonical()
        while c.kind == TK.CONSTANTARRAY:
            dims.append(c.element_count)
            c = c.get_array_element_type().get_canonical()
        n = 1
        for d in dims:
            n *= d
        return c, n, dims

    # ---------------------------------------------------------------- records
    def emit_records(self):
        out = []
        for usr, d in self.records.items():
            if self.is_anon(d) and usr not in self.typedef_for_record:
                # anonymous records are flattened into their parent when they are anonymous members
                # but a named field of anonymous type still needs a type
                pass
            out.append(self.emit_record(d))
        return '\n'.join(out)

    def is_anon_member(self, d):
        return d is not None and d.kind in (K.STRUCT_DECL, K.UNION_DECL) and bool(lib.clang_Cursor_isAnonymousRecordDecl(d))

    def flat_fields(self, d, outer=None):
        """yield (field_cursor, offset_bits) flattening anonymous struct/union members"""
        for ch in d.get_children():
            if ch.kind == K.FIELD_DECL:
                if outer is None:
                    off = lib.clang_Cursor_getOffsetOfField(ch)
                else:
                    off = outer.type.get_offset(ch.spelling)
                if off < 0:
                    raise Err('offset inconnu %s.%s' % (d.spelling, ch.spelling))
                yield ch, off
            elif self.is_anon_member(ch):
                yield from self.flat_fields(ch, outer if outer is not None else d)

    def emit_record(self, d):
        name = self.record_name(d)
        size = d.type.get_size()
        lines = ['[StructLayout(LayoutKind.Explicit, Size = %d)]' % size,
                 'public unsafe partial struct %s' % name, '{']
        for f, bits in self.flat_fields(d):
            if f.is_bitfield():
                lines.append('  // bitfield %s : %d (offset %d bits) - voir accesseurs manuels' % (f.spelling, f.get_bitfield_width(), bits))
                continue
            off = bits // 8
            t = f.type.get_canonical()
            fname = ident(f.spelling)
            if t.kind == TK.CONSTANTARRAY:
                el, n, dims = self.scalar_elem(t)
                cst = self.cstype(el)
                if el.kind in PRIM and el.kind != TK.ENUM or el.kind == TK.ENUM:
                    lines.append('  [FieldOffset(%d)] public fixed %s %s[%d];%s' % (off, cst, fname, n, '  // C: %s' % f.type.spelling if len(dims) > 1 else ''))
                else:
                    es = el.get_size()
                    for i in range(n):
                        lines.append('  [FieldOffset(%d)] public %s %s_%d;' % (off + i * es, cst, f.spelling, i))
            else:
                lines.append('  [FieldOffset(%d)] public %s %s;' % (off, self.cstype(f.type), fname))
        lines.append('}')
        return '\n'.join(lines) + '\n'

    # ---------------------------------------------------------------- functions
    def assign_names(self):
        used = {}
        for usr, (c, f) in self.funcs.items():
            n = c.spelling
            if n in used and used[n] != usr:
                n = '%s__%s' % (os.path.splitext(os.path.basename(f))[0], n)
            used[n] = usr
            self.func_names[usr] = n
        for usr, v in self.globals.items():
            if v is None:
                continue
            c, f = v
            n = c.spelling
            if n in used and used[n] != usr:
                n = '%s__%s' % (os.path.splitext(os.path.basename(f))[0], n)
            used[n] = usr
            self.global_names[usr] = n

    def func_addr(self, ref, target=None):
        """address of a C function, as a typed C# function pointer"""
        own = self.fptr(ref.type.get_canonical())
        name = self.func_name(ref)
        if target is None or target == own:
            return '((%s)&%s)' % (own, name)
        key = (name, target)
        if key not in self.adapters:
            self.adapters[key] = ('%s__as%d' % (name, len(self.adapters)), ref, target)
        return '((%s)&%s)' % (target, self.adapters[key][0])

    def func_name(self, ref):
        usr = ref.get_usr()
        if usr in self.func_names:
            return self.func_names[usr]
        return ref.spelling  # external function (runtime)

    # ---------------------------------------------------------------- expressions
    def children(self, c):
        return list(c.get_children())

    def strip(self, c):
        """remove parens and implicit no-op casts"""
        while True:
            if c.kind == K.PAREN_EXPR:
                c = self.children(c)[0]
                continue
            if c.kind == K.UNEXPOSED_EXPR:
                ch = self.children(c)
                if len(ch) == 1 and ch[0].type.get_canonical() == c.type.get_canonical():
                    c = ch[0]
                    continue
            return c

    def natural_bool(self, c):
        c = self.strip(c)
        if c.kind == K.BINARY_OPERATOR:
            op = BIN.get(lib.clang_getCursorBinaryOperatorKind(c))
            return op in COMPARE or op in LOGIC
        if c.kind == K.UNARY_OPERATOR:
            return UN.get(lib.clang_getCursorUnaryOperatorKind(c)) == '!'
        return False

    def cond(self, c):
        """expression in boolean context"""
        if self.natural_bool(c):
            return self.expr_raw(c)
        t = c.type.get_canonical()
        e = self.expr(c)
        if t.kind == TK.POINTER:
            return '(%s != null)' % e
        if t.kind in (TK.FLOAT, TK.DOUBLE):
            return '(%s != 0.0)' % e
        return '(%s != 0)' % e

    def expr(self, c):
        """expression in value context"""
        if self.natural_bool(c):
            return '((%s) ? 1 : 0)' % self.expr_raw(c)
        return self.expr_raw(c)

    def lit_int(self, v, cst):
        suf = {'uint': 'u', 'long': 'L', 'ulong': 'UL'}.get(cst, '')
        if cst in ('int', 'long') and v < 0:
            return '(%d%s)' % (v, suf)
        if cst in ('sbyte', 'byte', 'short', 'ushort'):
            return '((%s)%d)' % (cst, v)
        if cst == 'int' and v > 0x7fffffff:
            return 'unchecked((int)0x%X)' % (v & 0xffffffff)
        return '%d%s' % (v, suf)

    def array_ptr(self, c):
        """C# expression giving a pointer to the first scalar element of an array-typed lvalue"""
        c = self.strip(c)
        t = c.type.get_canonical()
        if c.kind == K.MEMBER_REF_EXPR:
            f = c.referenced
            el, n, dims = self.scalar_elem(f.type)
            base = self.member_base(c)
            if el.kind in PRIM:
                return '%s%s' % (base, ident(f.spelling))
            return '(&%s%s_0)' % (base, f.spelling)
        if c.kind == K.ARRAY_SUBSCRIPT_EXPR:
            # sub-array of a multi dimensional array
            a, i = self.children(c)
            inner = self.array_ptr(a) if self.strip(a).type.get_canonical().kind == TK.CONSTANTARRAY else self.expr(a)
            _, n, _ = self.scalar_elem(t)
            return '(%s + (%s) * %d)' % (inner, self.expr(i), n)
        if c.kind == K.DECL_REF_EXPR:
            return self.declref(c)  # locals/globals arrays are already pointers
        if c.kind == K.STRING_LITERAL:
            return self.string_lit(c)
        if c.kind == K.UNARY_OPERATOR and UN.get(lib.clang_getCursorUnaryOperatorKind(c)) == '*':
            # *(T(*)[N]) p
            return '((%s)(%s))' % (self.cstype(self.scalar_elem(t)[0]) + '*', self.expr(self.children(c)[0]))
        if c.kind == K.CSTYLE_CAST_EXPR:
            return self.expr(c)
        raise Err('array_ptr: %s' % c.kind)

    def member_base(self, c):
        """returns 'base.' or 'base->' for a member ref, skipping anonymous intermediate members"""
        ch = self.children(c)
        if not ch:
            raise Err('member sans base')
        b = ch[0]
        # skip implicit anonymous member levels
        arrow = self.is_arrow(c)
        sb = self.strip(b)
        while sb.kind == K.MEMBER_REF_EXPR and sb.referenced is not None and sb.referenced.kind == K.FIELD_DECL and \
                sb.referenced.type.get_canonical().kind == TK.RECORD and \
                self.is_anon_member(sb.referenced.type.get_canonical().get_declaration()):
            arrow = self.is_arrow(sb)
            b = self.children(sb)[0]
            sb = self.strip(b)
        be = self.expr(b)
        return be + ('->' if arrow else '.')

    def is_arrow(self, c):
        ch = self.children(c)
        if not ch:
            return False
        return ch[0].type.get_canonical().kind == TK.POINTER

    def string_lit(self, c):
        s = c.spelling
        data = self.decode_c_string(s)
        if data not in self.strings:
            self.strings[data] = '__str%d' % len(self.strings)
        return self.strings[data]

    def decode_c_string(self, s):
        # s may be concatenation "..." "..."
        out = bytearray()
        for m in re.finditer(r'"((?:[^"\\]|\\.)*)"', s, re.S):
            body = m.group(1)
            i = 0
            while i < len(body):
                ch = body[i]
                if ch == '\\':
                    i += 1
                    e = body[i]
                    if e in 'ntr0abfv\\\'"?' and not (e == '0' and i + 1 < len(body) and body[i + 1] in '01234567'):
                        out.append({'n': 10, 't': 9, 'r': 13, '0': 0, 'a': 7, 'b': 8, 'f': 12, 'v': 11, '\\': 92, "'": 39, '"': 34, '?': 63}[e])
                        i += 1
                    elif e == 'x':
                        j = i + 1
                        while j < len(body) and body[j] in '0123456789abcdefABCDEF':
                            j += 1
                        out.append(int(body[i + 1:j], 16) & 0xff)
                        i = j
                    elif e in '01234567':
                        j = i
                        while j < len(body) and j < i + 3 and body[j] in '01234567':
                            j += 1
                        out.append(int(body[i:j], 8) & 0xff)
                        i = j
                    else:
                        out.append(ord(e))
                        i += 1
                else:
                    out.extend(ch.encode('latin1'))
                    i += 1
        out.append(0)
        return bytes(out)

    def declref(self, c):
        r = c.referenced
        if r is None:
            raise Err('declref sans référence: %s' % c.spelling)
        if r.kind == K.ENUM_CONSTANT_DECL:
            return ident(r.spelling)
        if r.kind == K.FUNCTION_DECL:
            return self.func_addr(r)
        if r.kind in (K.VAR_DECL, K.PARM_DECL):
            if r.kind == K.VAR_DECL and (r.semantic_parent is None or r.semantic_parent.kind == K.TRANSLATION_UNIT):
                usr = r.get_usr()
                n = self.global_names.get(usr, r.spelling)
                if r.type.get_canonical().kind in (TK.CONSTANTARRAY, TK.INCOMPLETEARRAY):
                    return n
                return '(*%s)' % n
            key = loc_key(r)
            if key in self.static_locals:
                n = self.static_locals[key][0]
                if r.type.get_canonical().kind == TK.CONSTANTARRAY:
                    return n
                return '(*%s)' % n
            return self.locals.get(key, ident(r.spelling))
        raise Err('declref %s' % r.kind)

    def expr_raw(self, c):
        k = c.kind
        if k == K.PAREN_EXPR:
            return '(%s)' % self.expr_raw(self.children(c)[0])
        if k == K.INTEGER_LITERAL:
            v = evaluate(c)
            return self.lit_int(v, self.cstype(c.type))
        if k == K.CHARACTER_LITERAL:
            v = evaluate(c)
            return self.lit_int(v, self.cstype(c.type))
        if k == K.FLOATING_LITERAL:
            v = evaluate(c)
            cst = self.cstype(c.type)
            r = repr(float(v))
            if 'inf' in r or 'nan' in r:
                raise Err('float literal')
            return r + ('f' if cst == 'float' else 'd')
        if k == K.STRING_LITERAL:
            return self.string_lit(c)
        if k == K.DECL_REF_EXPR:
            r = c.referenced
            if r is not None and r.kind == K.FUNCTION_DECL:
                return self.func_name(r)  # used for direct calls; decay handled by cast
            return self.declref(c)
        if k == K.MEMBER_REF_EXPR:
            f = c.referenced
            if f.type.get_canonical().kind == TK.CONSTANTARRAY:
                return self.array_ptr(c)
            return self.member_base(c) + ident(f.spelling)
        if k == K.ARRAY_SUBSCRIPT_EXPR:
            a, i = self.children(c)
            sa = self.strip(a)
            if c.type.get_canonical().kind == TK.CONSTANTARRAY:
                return self.array_ptr(c)
            if sa.type.get_canonical().kind == TK.CONSTANTARRAY:
                base = self.array_ptr(sa)
            else:
                base = self.expr(a)
            return '%s[%s]' % (base, self.expr(i))
        if k == K.CALL_EXPR:
            ch = self.children(c)
            fn = ch[0]
            sfn = self.strip(fn)
            args = [self.expr(a) for a in ch[1:]]
            # direct call?
            target = sfn
            if sfn.kind == K.UNEXPOSED_EXPR:
                target = self.strip(self.children(sfn)[0])
            if target.kind == K.DECL_REF_EXPR and target.referenced is not None and target.referenced.kind == K.FUNCTION_DECL:
                name = self.func_name(target.referenced)
                ftype = target.referenced.type
                if ftype.kind == TK.FUNCTIONPROTO and ftype.is_function_variadic():
                    return '%s(%s)' % (name, ', '.join(args))
                return '%s(%s)' % (name, ', '.join(args))
            # call through pointer ((*p)(...) or p(...))
            if target.kind == K.UNARY_OPERATOR and UN.get(lib.clang_getCursorUnaryOperatorKind(target)) == '*':
                target = self.children(target)[0]
            return '%s(%s)' % (self.expr(target), ', '.join(args))
        if k == K.UNEXPOSED_EXPR:
            ch = self.children(c)
            if len(ch) != 1:
                if len(ch) == 0:
                    raise Err('unexposed vide')
                raise Err('unexposed %d enfants' % len(ch))
            return self.cast_expr(c, ch[0])
        if k == K.CSTYLE_CAST_EXPR:
            ch = self.children(c)
            sub = ch[-1]
            if c.type.get_canonical().kind == TK.VOID:
                return self.expr(sub)
            return self.cast_expr(c, sub, explicit=True)
        if k == K.UNARY_OPERATOR:
            return self.unary(c)
        if k in (K.BINARY_OPERATOR, K.COMPOUND_ASSIGNMENT_OPERATOR):
            return self.binary(c)
        if k == K.CONDITIONAL_OPERATOR:
            a, b, d = self.children(c)
            return '(%s ? %s : %s)' % (self.cond(a), self.expr(b), self.expr(d))
        if k == K.CXX_UNARY_EXPR:  # sizeof
            return self.sizeof(c)
        if k == K.INIT_LIST_EXPR:
            raise Err('init list dans une expression')
        if k == K.CSTYLE_CAST_EXPR:
            pass
        raise Err('expression non gérée: %s' % k)

    def sizeof(self, c):
        toks = [t.spelling for t in c.get_tokens()]
        ch = self.children(c)
        # type: sizeof(type) has TYPE_REF child or none; sizeof expr has expr child
        t = None
        if ch and ch[0].kind not in (K.TYPE_REF,):
            t = ch[0].type
        else:
            # find type from tokens is unreliable; use the cursor's argument type via evaluate fallback
            t = None
        if t is None:
            # libclang: sizeof(type) -> no expression child; evaluate gives the 64-bit size
            # Try to reconstruct: the type ref child
            tr = [x for x in ch if x.kind == K.TYPE_REF]
            if tr:
                t = tr[0].type
        if t is None:
            v = evaluate(c)
            self.warnings.append('sizeof évalué en constante (%s:%d) = %s' % (c.location.file, c.location.line, v))
            return '((ulong)%d)' % v
        tc = t.get_canonical()
        if tc.kind == TK.CONSTANTARRAY:
            el, n, _ = self.scalar_elem(tc)
            return '((ulong)(%d * sizeof(%s)))' % (n, self.cstype(el))
        if tc.kind in PRIM or tc.kind == TK.POINTER or tc.kind == TK.RECORD:
            return '((ulong)sizeof(%s))' % self.cstype(t)
        v = evaluate(c)
        return '((ulong)%d)' % v

    def cast_expr(self, c, sub, explicit=False):
        dst = c.type.get_canonical()
        src = sub.type.get_canonical()
        ssub = self.strip(sub)
        if dst == src and not (explicit and self.is_tAddress(c.type) != self.is_tAddress(sub.type)):
            if explicit and self.is_tAddress(c.type):
                return '((nuint)%s)' % self.expr(sub)
            return self.expr_raw(sub) if not self.natural_bool(sub) else self.expr(sub)
        if src.kind in (TK.CONSTANTARRAY, TK.INCOMPLETEARRAY):
            p = self.array_ptr(sub)
            dt = self.cstype(c.type)
            st = self.cstype(self.scalar_elem(src)[0]) + '*'
            return p if dt == st else '((%s)%s)' % (dt, p)
        if src.kind in (TK.FUNCTIONPROTO, TK.FUNCTIONNOPROTO):
            r = ssub.referenced if ssub.kind == K.DECL_REF_EXPR else None
            if r is not None and r.kind == K.FUNCTION_DECL:
                return self.func_addr(r, self.cstype(c.type) if dst.kind == TK.POINTER else None)
            return self.expr(sub)
        dt = self.cstype(c.type)
        if dst.kind == TK.POINTER:
            # null pointer constant
            if src.kind in INT_KINDS:
                v = evaluate(ssub) if ssub.kind in (K.INTEGER_LITERAL,) else None
                if v == 0:
                    return 'null'
                return '((%s)(nuint)(%s))' % (dt, self.expr(sub))
            if src.kind == TK.POINTER:
                st = self.cstype(sub.type)
                if st == dt:
                    return self.expr(sub)
                if st.startswith('delegate*') and dt.startswith('delegate*'):
                    # function pointer cast: use an adapter for a direct function
                    inner = ssub
                    while inner.kind in (K.UNEXPOSED_EXPR, K.PAREN_EXPR, K.CSTYLE_CAST_EXPR) and self.children(inner):
                        inner = self.children(inner)[-1]
                    if inner.kind == K.DECL_REF_EXPR and inner.referenced is not None and inner.referenced.kind == K.FUNCTION_DECL:
                        return self.func_addr(inner.referenced, dt)
                    return '((%s)(void*)%s)' % (dt, self.expr(sub))
                if ssub.kind == K.CSTYLE_CAST_EXPR or ssub.kind == K.UNEXPOSED_EXPR:
                    inner = self.expr(sub)
                    if inner == 'null':
                        return 'null'
                    return '((%s)%s)' % (dt, inner)
                return '((%s)%s)' % (dt, self.expr(sub))
        if dst.kind in INT_KINDS and src.kind == TK.POINTER:
            if dt in ('nuint',):
                return '((nuint)%s)' % self.expr(sub)
            return '((%s)(nuint)%s)' % (dt, self.expr(sub))
        e = self.expr(sub)
        if dst.kind == TK.BOOL:
            return '((%s) ? (byte)1 : (byte)0)' % self.cond(sub)
        st = self.cstype(sub.type)
        if st == dt and not explicit:
            return e
        # constant folding (C silently truncates constants, C# refuses)
        if dt in RANK and self.is_const_tree(ssub) and evaluate(ssub) is not None:
            v = evaluate(ssub)
            bits = {'sbyte': 8, 'byte': 8, 'short': 16, 'ushort': 16, 'int': 32, 'uint': 32, 'long': 64, 'ulong': 64, 'nuint': 64}[dt]
            v &= (1 << bits) - 1
            if dt not in UNSIGNED and v >= (1 << (bits - 1)):
                v -= (1 << bits)
            if dt == 'nuint':
                return '((nuint)%d)' % v
            return self.lit_int(v, dt)
        return '((%s)%s)' % (dt, self.paren(e))

    CONST_KINDS = None

    def is_const_tree(self, c):
        k = c.kind
        if k in (K.INTEGER_LITERAL, K.CHARACTER_LITERAL):
            return True
        if k in (K.PAREN_EXPR, K.UNEXPOSED_EXPR, K.CSTYLE_CAST_EXPR, K.BINARY_OPERATOR, K.UNARY_OPERATOR, K.CONDITIONAL_OPERATOR):
            if k == K.UNARY_OPERATOR and UN.get(lib.clang_getCursorUnaryOperatorKind(c)) in ('&', '*', '++', '--', 'post++', 'post--'):
                return False
            if k == K.BINARY_OPERATOR and BIN.get(lib.clang_getCursorBinaryOperatorKind(c)) in ('=', ','):
                return False
            ch = [x for x in self.children(c) if x.kind != K.TYPE_REF]
            return bool(ch) and all(self.is_const_tree(x) for x in ch) and c.type.get_canonical().kind in INT_KINDS
        if k == K.DECL_REF_EXPR and c.referenced is not None and c.referenced.kind == K.ENUM_CONSTANT_DECL:
            return True
        if k == K.CXX_UNARY_EXPR:
            return False
        return False

    def paren(self, e):
        if re.fullmatch(r'[A-Za-z_@][A-Za-z_0-9]*|\(.*\)|[0-9.]+[uUlLfd]*', e) and (not e.startswith('(') or self.balanced_outer(e)):
            return e
        return '(%s)' % e

    def balanced_outer(self, e):
        d = 0
        for i, ch in enumerate(e):
            if ch == '(':
                d += 1
            elif ch == ')':
                d -= 1
                if d == 0 and i != len(e) - 1:
                    return False
        return True

    def unary(self, c):
        op = UN.get(lib.clang_getCursorUnaryOperatorKind(c))
        sub = self.children(c)[0]
        if op == '!':
            return '!%s' % self.paren(self.cond(sub))
        if op == '&':
            ss = self.strip(sub)
            if ss.kind == K.DECL_REF_EXPR and ss.referenced is not None and ss.referenced.kind == K.FUNCTION_DECL:
                return self.func_addr(ss.referenced)
            if ss.type.get_canonical().kind == TK.CONSTANTARRAY:
                # &array -> pointer to first element (typed as array pointer in C)
                return self.array_ptr(ss)
            e = self.expr(sub)
            m = re.fullmatch(r'\(\*([A-Za-z_][A-Za-z_0-9]*)\)', e)
            if m:
                return m.group(1)
            return '&%s' % self.paren(e)
        if op == '*':
            st = sub.type.get_canonical()
            if st.kind == TK.POINTER and st.get_pointee().get_canonical().kind in (TK.FUNCTIONPROTO, TK.FUNCTIONNOPROTO):
                return self.expr(sub)
            if st.kind == TK.POINTER and st.get_pointee().get_canonical().kind == TK.CONSTANTARRAY:
                return self.expr(sub)
            return '(*%s)' % self.paren(self.expr(sub))
        if op == 'post++':
            return '%s++' % self.paren(self.expr(sub))
        if op == 'post--':
            return '%s--' % self.paren(self.expr(sub))
        if op in ('++', '--'):
            return '%s%s' % (op, self.paren(self.expr(sub)))
        if op == '-':
            t = self.cstype(c.type)
            if t in UNSIGNED:
                return '((%s)(default(%s) - %s))' % (t, t, self.paren(self.expr(sub)))
            return '(-%s)' % self.paren(self.expr(sub))
        if op == '+':
            return self.expr(sub)
        if op == '~':
            t = self.cstype(c.type)
            return '((%s)~%s)' % (t, self.paren(self.expr(sub)))
        raise Err('unaire %s' % op)

    @staticmethod
    def is_function_pointer(t):
        t = t.get_canonical()
        return t.kind == TK.POINTER and t.get_pointee().get_canonical().kind in (TK.FUNCTIONPROTO, TK.FUNCTIONNOPROTO)

    def binary(self, c):
        op = BIN.get(lib.clang_getCursorBinaryOperatorKind(c))
        a, b = self.children(c)
        if op in LOGIC:
            return '(%s %s %s)' % (self.cond(a), op, self.cond(b))
        if op == ',':
            raise Err('opérateur virgule dans une expression')
        lt = self.cstype(a.type)
        if op in ('<<', '>>'):
            return '(%s %s (int)%s)' % (self.paren(self.expr(a)), op, self.paren(self.expr(b)))
        if op in ('<<=', '>>='):
            return '(%s %s (int)%s)' % (self.expr(a), op, self.paren(self.expr(b)))
        if op == '=':
            rhs = self.expr(b)
            if '(nuint)' in rhs and lt in RANK and lt != 'nuint':
                rhs = '((%s)(%s))' % (lt, rhs)
            return '(%s = %s)' % (self.expr(a), rhs)
        if op.endswith('=') and op not in COMPARE:
            # compound assignment: C computes in promoted type then converts back
            bop = op[:-1]
            la = a.type.get_canonical()
            rt = self.cstype(b.type)
            lhs = self.expr(a)
            rhs = self.expr(b)
            if la.kind == TK.POINTER:
                return '(%s %s %s)' % (lhs, op, rhs)
            if lt in RANK and RANK.get(lt, 9) < 3 or (lt in RANK and rt in RANK and lt != rt) or lt in ('float',) and rt != 'float':
                if bop in ('+', '-', '*', '&', '|', '^') and lt in RANK:
                    return '(%s %s (%s)%s)' % (lhs, op, lt, self.paren(rhs))
                return '(%s = (%s)(%s %s %s))' % (lhs, lt, lhs, bop, self.paren(rhs))
            return '(%s %s %s)' % (lhs, op, rhs)
        ea = self.expr(a)
        eb = self.expr(b)
        if op in COMPARE:
            # function pointers are compared as addresses (no CS8909 warning; same result: ldftn gives
            # the stable entry point of a method)
            if self.is_function_pointer(a.type) or self.is_function_pointer(b.type):
                return '((nint)%s %s (nint)%s)' % (self.paren(ea), op, self.paren(eb))
            return '(%s %s %s)' % (ea, op, eb)
        # pointer - pointer: C ptrdiff_t (long long), C# long : same
        return '(%s %s %s)' % (ea, op, eb)

    # ---------------------------------------------------------------- statements
    def stmt(self, c, ind):
        p = '  ' * ind
        k = c.kind
        if k == K.COMPOUND_STMT:
            out = [p + '{']
            for ch in self.children(c):
                out.append(self.stmt(ch, ind + 1))
            out.append(p + '}')
            return '\n'.join(out)
        if k == K.DECL_STMT:
            return '\n'.join(self.decl(d, ind) for d in self.children(c))
        if k == K.RETURN_STMT:
            ch = self.children(c)
            if ch:
                if self.cur_ret == 'void':
                    return p + '{ %s; return; }' % self.expr(ch[0])
                return p + 'return %s;' % self.expr(ch[0])
            return p + 'return;'
        if k == K.IF_STMT:
            ch = self.children(c)
            s = p + 'if (%s)\n%s' % (self.cond(ch[0]), self.block(ch[1], ind))
            if len(ch) > 2:
                s += '\n' + p + 'else\n' + self.block(ch[2], ind)
            return s
        if k == K.WHILE_STMT:
            ch = self.children(c)
            return p + 'while (%s)\n%s' % (self.cond(ch[0]), self.block(ch[1], ind))
        if k == K.DO_STMT:
            ch = self.children(c)
            return p + 'do\n%s\n%swhile (%s);' % (self.block(ch[0], ind), p, self.cond(ch[1]))
        if k == K.FOR_STMT:
            return self.for_stmt(c, ind)
        if k == K.BREAK_STMT:
            return p + 'break;'
        if k == K.CONTINUE_STMT:
            return p + 'continue;'
        if k == K.NULL_STMT:
            return p + ';'
        if k == K.SWITCH_STMT:
            return self.switch(c, ind)
        if k == K.GOTO_STMT:
            return p + 'goto %s;' % self.children(c)[0].spelling
        if k == K.LABEL_STMT:
            ch = self.children(c)
            return p + '%s:\n%s' % (c.spelling, self.stmt(ch[0], ind) if ch else p + ';')
        if k in (K.CASE_STMT, K.DEFAULT_STMT):
            raise Err('case hors switch')
        # expression statement
        return self.expr_stmt(c, ind)

    def expr_stmt(self, c, ind):
        p = '  ' * ind
        s = self.strip(c)
        if s.kind == K.CSTYLE_CAST_EXPR and s.type.get_canonical().kind == TK.VOID:
            inner = self.children(s)[-1]
            si = self.strip(inner)
            if si.kind in (K.DECL_REF_EXPR, K.INTEGER_LITERAL, K.MEMBER_REF_EXPR):
                return p + '// (void)%s;' % si.spelling
            return self.expr_stmt(inner, ind)
        if s.kind == K.BINARY_OPERATOR and BIN.get(lib.clang_getCursorBinaryOperatorKind(s)) == ',':
            a, b = self.children(s)
            return self.expr_stmt(a, ind) + '\n' + self.expr_stmt(b, ind)
        if s.kind == K.CONDITIONAL_OPERATOR:
            a, b, d = self.children(s)
            return p + 'if (%s)\n%s\n%selse\n%s' % (self.cond(a), self.expr_stmt(b, ind + 1), p, self.expr_stmt(d, ind + 1))
        e = self.expr_raw(s) if not self.natural_bool(s) else self.expr(s)
        valid = False
        if s.kind == K.CALL_EXPR:
            valid = True
        elif s.kind == K.UNARY_OPERATOR and UN.get(lib.clang_getCursorUnaryOperatorKind(s)) in ('++', '--', 'post++', 'post--'):
            valid = True
        elif s.kind in (K.BINARY_OPERATOR, K.COMPOUND_ASSIGNMENT_OPERATOR) and BIN.get(lib.clang_getCursorBinaryOperatorKind(s), '').endswith('=') and BIN.get(lib.clang_getCursorBinaryOperatorKind(s)) not in COMPARE:
            valid = True
        if valid:
            if e.startswith('(') and self.balanced_outer(e):
                e = e[1:-1]
            return p + e + ';'
        return p + '_ = %s;' % e

    def block(self, c, ind):
        if c.kind == K.COMPOUND_STMT:
            return self.stmt(c, ind)
        return '  ' * ind + '{\n' + self.stmt(c, ind + 1) + '\n' + '  ' * ind + '}'

    def for_stmt(self, c, ind):
        p = '  ' * ind
        # libclang does not tell which part is missing: use tokens heuristics via children types
        ch = self.children(c)
        body = ch[-1]
        parts = ch[:-1]
        # determine presence of init/cond/inc using source tokens between parentheses
        toks = [t.spelling for t in c.get_tokens()]
        init = cond = inc = None
        try:
            if not toks or toks[0] != 'for':
                raise ValueError('macro')
            i0 = toks.index('(')
            depth = 0
            semis = []
            for i in range(i0, len(toks)):
                if toks[i] == '(':
                    depth += 1
                elif toks[i] == ')':
                    depth -= 1
                    if depth == 0:
                        close = i
                        break
                elif toks[i] == ';' and depth == 1:
                    semis.append(i)
            has_init = semis[0] > i0 + 1
            has_cond = semis[1] > semis[0] + 1
            has_inc = close > semis[1] + 1
        except Exception:
            if len(parts) == 3:
                has_init = has_cond = has_inc = True
            else:
                # heuristique : la condition est la partie 'naturellement booléenne'
                flags = [self.natural_bool(x) for x in parts]
                if len(parts) == 0:
                    has_init = has_cond = has_inc = False
                elif len(parts) == 2 and flags[0] and not flags[1]:
                    has_init, has_cond, has_inc = False, True, True
                elif len(parts) == 2 and flags[1]:
                    has_init, has_cond, has_inc = True, True, False
                elif len(parts) == 1 and flags[0]:
                    has_init, has_cond, has_inc = False, True, False
                else:
                    raise Err('for: impossible de déterminer les parties')
        it = iter(parts)
        if has_init:
            init = next(it)
        if has_cond:
            cond = next(it)
        if has_inc:
            inc = next(it)
        pre = ''
        if init is not None:
            if init.kind == K.DECL_STMT:
                pre = self.stmt(init, ind + 1) + '\n'
                si = ''
            else:
                si = self.for_expr_list(init)
        else:
            si = ''
        sc = self.cond(cond) if cond is not None else ''
        sn = self.for_expr_list(inc) if inc is not None else ''
        s = p + 'for (%s; %s; %s)\n%s' % (si, sc, sn, self.block(body, ind))
        if pre:
            return p + '{\n' + pre + s.replace('\n', '\n  ').replace(p + 'for', p + '  for', 1) + '\n' + p + '}'
        return s

    def for_expr_list(self, c):
        s = self.strip(c)
        if s.kind == K.BINARY_OPERATOR and BIN.get(lib.clang_getCursorBinaryOperatorKind(s)) == ',':
            a, b = self.children(s)
            return self.for_expr_list(a) + ', ' + self.for_expr_list(b)
        e = self.expr_stmt(c, 0).strip()
        if e.startswith('_ = '):
            raise Err('for: expression invalide')
        return e.rstrip(';')

    def switch(self, c, ind):
        p = '  ' * ind
        ch = self.children(c)
        condc = ch[0]
        body = ch[-1]
        ctype = self.cstype(condc.type)
        if body.kind != K.COMPOUND_STMT:
            body_items = [body]
        else:
            body_items = self.children(body)
        sections = []  # list of [labels, stmts]
        cur = None

        def unwrap(st):
            nonlocal cur
            while st.kind in (K.CASE_STMT, K.DEFAULT_STMT):
                if st.kind == K.CASE_STMT:
                    cc = self.children(st)
                    v = evaluate(cc[0])
                    if v is None:
                        raise Err('case non constant')
                    lab = ('case', v)
                    sub = cc[-1]
                else:
                    lab = ('default', None)
                    sub = self.children(st)[0]
                if cur is None or cur[1]:
                    cur = [[lab], []]
                    sections.append(cur)
                else:
                    cur[0].append(lab)
                st = sub
            return st

        pre = []
        for it in body_items:
            st = unwrap(it)
            if cur is None:
                pre.append(st)  # statements before first case (declarations)
                continue
            cur[1].append(st)
        out = []
        for st in pre:
            if st.kind == K.DECL_STMT:
                out.append(self.stmt(st, ind))
            else:
                out.append(p + '// code inaccessible avant le premier case')
        out.append(p + 'switch (%s)' % self.expr(condc))
        out.append(p + '{')

        def labtxt(l):
            if l[0] == 'default':
                return 'default:'
            v = l[1]
            bits = {'sbyte': 8, 'byte': 8, 'short': 16, 'ushort': 16, 'int': 32, 'uint': 32, 'long': 64, 'ulong': 64}[ctype]
            v &= (1 << bits) - 1
            if ctype not in UNSIGNED and v >= (1 << (bits - 1)):
                v -= 1 << bits
            return 'case %s:' % self.lit_int(v, ctype)
        for si, (labels, stmts) in enumerate(sections):
            for l in labels:
                out.append(p + '  ' + labtxt(l))
            out.append(p + '  {')
            for st in stmts:
                if st.kind in (K.CASE_STMT, K.DEFAULT_STMT):
                    raise Err('case imbriqué')
                out.append(self.stmt(st, ind + 2))
            last = stmts[-1] if stmts else None
            ends = last is not None and self.ends_jump(last)
            if not ends:
                if si + 1 < len(sections):
                    nl = sections[si + 1][0][0]
                    out.append(p + '    goto %s;' % ('default' if nl[0] == 'default' else labtxt(nl)[:-1]))
                else:
                    out.append(p + '    break;')
            out.append(p + '  }')
        out.append(p + '}')
        return '\n'.join(out)

    def ends_jump(self, st):
        if st.kind in (K.BREAK_STMT, K.RETURN_STMT, K.GOTO_STMT, K.CONTINUE_STMT):
            return True
        if st.kind == K.COMPOUND_STMT:
            ch = self.children(st)
            return bool(ch) and self.ends_jump(ch[-1])
        return False

    # ---------------------------------------------------------------- declarations
    def get_init(self, d):
        t = d.type.get_canonical()
        ch = [x for x in self.children(d) if x.kind.is_expression() or x.kind == K.INIT_LIST_EXPR]
        if t.kind in (TK.CONSTANTARRAY, TK.INCOMPLETEARRAY):
            ch = [x for x in ch if self.strip(x).kind in (K.INIT_LIST_EXPR, K.STRING_LITERAL)]
            return self.strip(ch[-1]) if ch else None
        return ch[-1] if ch else None

    def decl(self, d, ind):
        p = '  ' * ind
        if d.kind != K.VAR_DECL:
            if d.kind in (K.STRUCT_DECL, K.UNION_DECL, K.ENUM_DECL, K.TYPEDEF_DECL):
                return p + '// déclaration de type locale %s' % d.spelling
            raise Err('decl %s' % d.kind)
        key = loc_key(d)
        t = d.type.get_canonical()
        iv0 = self.get_init(d)
        init = [iv0] if iv0 is not None else []
        if d.storage_class == ci.StorageClass.STATIC:
            name = '%s__%s' % (self.cur_func, d.spelling)
            self.static_locals[key] = (name, d)
            return p + '// static %s -> champ %s' % (d.spelling, name)
        name = ident(d.spelling)
        if name in self.used_names:
            n = 2
            while '%s_%d' % (d.spelling, n) in self.used_names:
                n += 1
            name = '%s_%d' % (d.spelling, n)
        self.used_names.add(name)
        self.locals[key] = name
        if t.kind == TK.CONSTANTARRAY:
            el, n, dims = self.scalar_elem(t)
            cst = self.cstype(el)
            self.hoisted.append('%s* %s = stackalloc %s[%d];' % (cst, name, cst, n))
            out = [p + 'new Span<byte>(%s, %d * sizeof(%s)).Clear();' % (name, n, cst)]
            if init:
                out += self.init_code(t, ('ptr', name, 0), init[0], ind)
            return '\n'.join(out)
        cst = self.cstype(d.type)
        if init:
            iv = init[0]
            if self.strip(iv).kind == K.INIT_LIST_EXPR:
                lines = [p + '%s %s = default;' % (cst, name)]
                lines += self.init_code(t, ('lv', name), iv, ind)
                return '\n'.join(lines)
            e = self.expr(iv)
            if '(nuint)' in e and cst in RANK and cst != 'nuint':
                e = '((%s)(%s))' % (cst, e)
            return p + '%s %s = %s;' % (cst, name, e)
        return p + '%s %s = default;' % (cst, name)

    CHAR_KINDS = (TK.CHAR_S, TK.SCHAR, TK.CHAR_U, TK.UCHAR)

    def fill(self, t, desc, lst, i, out):
        """C initializer semantics (with brace elision). out: list of (target, item, leaf_type)"""
        t = t.get_canonical()
        if t.kind == TK.CONSTANTARRAY:
            el = t.get_array_element_type().get_canonical()
            n = t.element_count
            inner = self.scalar_elem(el)[1] if el.kind == TK.CONSTANTARRAY else 1
            base, off = desc[1], desc[2]
            if i < len(lst) and el.kind in self.CHAR_KINDS and self.strip(lst[i]).kind == K.STRING_LITERAL:
                data = self.decode_c_string(self.strip(lst[i]).spelling)
                for k in range(min(n, len(data))):
                    out.append(('%s[%d]' % (base, off + k), ('raw', data[k]), el))
                return i + 1
            k = 0
            while k < n and i < len(lst):
                it = self.strip(lst[i])
                if el.kind == TK.CONSTANTARRAY:
                    sub = ('ptr', base, off + k * inner)
                elif el.kind == TK.RECORD:
                    sub = ('lv', '%s[%d]' % (base, off + k))
                else:
                    sub = None
                if sub is None:
                    out.append(('%s[%d]' % (base, off + k), it, el))
                    i += 1
                elif it.kind == K.INIT_LIST_EXPR:
                    self.fill(el, sub, self.children(it), 0, out)
                    i += 1
                elif it.kind == K.STRING_LITERAL and el.kind == TK.CONSTANTARRAY:
                    self.fill(el, sub, [it], 0, out)
                    i += 1
                elif el.kind == TK.RECORD and it.type.get_canonical() == el:
                    out.append((sub[1], it, el))
                    i += 1
                else:
                    i = self.fill(el, sub, lst, i, out)
                k += 1
            return i
        if t.kind == TK.RECORD:
            d = t.get_declaration()
            fields = [f for f, _ in self.flat_fields(d) if not f.is_bitfield()]
            if d.kind == K.UNION_DECL:
                fields = fields[:1]
            lv = desc[1]
            for f in fields:
                if i >= len(lst):
                    break
                ft = f.type.get_canonical()
                it = self.strip(lst[i])
                if ft.kind == TK.CONSTANTARRAY:
                    el, n, _ = self.scalar_elem(ft)
                    fdesc = ('ptr', '%s.%s' % (lv, ident(f.spelling)) if el.kind in PRIM else '(&%s.%s_0)' % (lv, f.spelling), 0)
                elif ft.kind == TK.RECORD:
                    fdesc = ('lv', '%s.%s' % (lv, ident(f.spelling)))
                else:
                    out.append(('%s.%s' % (lv, ident(f.spelling)), it, ft))
                    i += 1
                    continue
                if it.kind == K.INIT_LIST_EXPR:
                    self.fill(ft, fdesc, self.children(it), 0, out)
                    i += 1
                elif it.kind == K.STRING_LITERAL and ft.kind == TK.CONSTANTARRAY:
                    self.fill(ft, fdesc, [it], 0, out)
                    i += 1
                elif ft.kind == TK.RECORD and it.type.get_canonical() == ft:
                    out.append((fdesc[1], it, ft))
                    i += 1
                else:
                    i = self.fill(ft, fdesc, lst, i, out)
            return i
        out.append((desc[1], self.strip(lst[i]), t))
        return i + 1

    def init_leaves(self, t, desc, iv):
        out = []
        iv = self.strip(iv)
        if iv.kind == K.INIT_LIST_EXPR:
            self.fill(t, desc, self.children(iv), 0, out)
        else:
            self.fill(t, desc, [iv], 0, out)
        return out

    def leaf_value(self, item, lt):
        """C# expression for an initializer item converted to the leaf type"""
        cst = self.cstype(lt)
        if isinstance(item, tuple):
            v = item[1]
            if cst == 'sbyte' and v >= 128:
                v -= 256
            return str(v)
        if cst in RANK and self.is_const_tree(item) and evaluate(item) is not None:
            v = evaluate(item)
            bits = {'sbyte': 8, 'byte': 8, 'short': 16, 'ushort': 16, 'int': 32, 'uint': 32, 'long': 64, 'ulong': 64, 'nuint': 64}[cst]
            v &= (1 << bits) - 1
            if cst not in UNSIGNED and v >= (1 << (bits - 1)):
                v -= 1 << bits
            return self.lit_int(v, cst)
        if lt.kind in (TK.FLOAT, TK.DOUBLE) and item.kind in (K.INTEGER_LITERAL, K.FLOATING_LITERAL):
            v = evaluate(item)
            return repr(float(v)) + ('f' if cst == 'float' else 'd')
        e = self.expr(item)
        it = self.cstype(item.type) if item.type.kind != TK.INVALID else cst
        if it != cst:
            if lt.kind == TK.POINTER and e == 'null':
                return e
            if cst.startswith('delegate*') or it.startswith('delegate*'):
                return e
            return '((%s)%s)' % (cst, self.paren(e))
        return e

    def init_code(self, t, desc, iv, ind):
        p = '  ' * ind
        return [p + '%s = %s;' % (tg, self.leaf_value(it, lt)) for tg, it, lt in self.init_leaves(t, desc, iv)]

    def emit_function(self, usr, c, fname):
        self.locals = {}
        self.used_names = set()
        self.hoisted = []
        self.cur_func = self.func_names[usr]
        self.cur_ret = self.cstype(c.result_type)
        params = []
        for a in c.get_arguments():
            n = ident(a.spelling) if a.spelling else 'arg%d' % len(params)
            self.locals[loc_key(a)] = n
            self.used_names.add(n)
            params.append('%s %s' % (self.cstype(a.type), n))
        body = [x for x in c.get_children() if x.kind == K.COMPOUND_STMT][0]
        b = self.stmt(body, 2)
        # insert hoisted stackalloc + unchecked
        lines = b.split('\n')
        inner = lines[1:-1]
        hoist = ['      ' + h for h in self.hoisted]
        mods = 'public static'
        inline = ''
        if 'INLINE' in ' '.join(t.spelling for t in list(c.get_tokens())[:3]) or c.is_static_method():
            pass
        src = '%s:%d' % (fname.replace('\\', '/'), c.location.line)
        res = ['  // %s' % src, '  %s %s %s(%s)' % (mods, self.cur_ret, ident(self.cur_func), ', '.join(params)), '  {',
               '    unchecked', '    {'] + hoist + ['  ' + l for l in inner] + ['    }', '  }']
        return '\n'.join(res)

    # ---------------------------------------------------------------- globals
    def alloc_expr(self, cst, n):
        if cst.endswith('*') or cst.startswith('delegate*'):
            return '(%s*)Rt.Alloc<nint>(%d)' % (cst, n)
        return 'Rt.Alloc<%s>(%d)' % (cst, n)

    def emit_storage(self, name, c, iv):
        """unmanaged storage for a global / static local; returns (decl_lines, init_lines)"""
        t = c.type.get_canonical()
        decl_lines, init_lines = [], []
        self.locals = {}
        if t.kind in (TK.CONSTANTARRAY, TK.INCOMPLETEARRAY):
            if t.kind == TK.INCOMPLETEARRAY:
                raise Err('tableau de taille inconnue %s' % name)
            el, n, dims = self.scalar_elem(t)
            cst = self.cstype(el)
            leaves = self.init_leaves(t, ('ptr', name, 0), iv) if iv is not None else []
            simple = el.kind in PRIM and all(isinstance(it, tuple) or (self.is_const_tree(it) and evaluate(it) is not None)
                                                    or (lt.kind in (TK.FLOAT, TK.DOUBLE) and it.kind in (K.INTEGER_LITERAL, K.FLOATING_LITERAL))
                                                    for _, it, lt in leaves)
            if leaves and simple:
                vals = ['0'] * n
                for tg, it, lt in leaves:
                    idx = int(re.search(r'\[(\d+)\]$', tg).group(1))
                    vals[idx] = self.leaf_value(it, lt)
                decl_lines.append('  public static readonly %s* %s = Rt.AllocInit<%s>(new %s[] { %s });  // %s' % (
                    cst, name, cst, cst, ', '.join(vals), c.type.spelling))
            else:
                decl_lines.append('  public static readonly %s* %s = %s;  // %s' % (cst, name, self.alloc_expr(cst, n), c.type.spelling))
                init_lines += ['    %s = %s;' % (tg, self.leaf_value(it, lt)) for tg, it, lt in leaves]
        else:
            cst = self.cstype(c.type)
            decl_lines.append('  public static readonly %s* %s = %s;' % (cst, name, self.alloc_expr(cst, 1)))
            if iv is not None:
                init_lines += self.init_code(t, ('lv', '(*%s)' % name), iv, 2)
        return decl_lines, init_lines

    def emit_global(self, usr, c, fname):
        return self.emit_storage(self.global_names[usr], c, self.get_init(c))


def split_targs(s):
    out, depth, cur = [], 0, ''
    for ch in s:
        if ch == '<':
            depth += 1
        elif ch == '>':
            depth -= 1
        if ch == ',' and depth == 0:
            out.append(cur.strip())
            cur = ''
        else:
            cur += ch
    out.append(cur.strip())
    return out


def main():
    cfg = json.load(open(sys.argv[1]))
    srcroot = cfg['srcroot']
    defines = [l.strip() for l in open(cfg['defines']) if l.strip()]
    tr = Translator(defines)
    for f in cfg['files']:
        tr.parse(os.path.join(srcroot, f), srcroot)
    tr.assign_names()
    outdir = cfg['out']
    os.makedirs(outdir, exist_ok=True)
    hdr = ('// <auto-generated> Traduit automatiquement depuis le code C de Caprice Forever (c) Frédéric Coste, GPL v3.\n'
           '// Outil : tools/c2cs.py. Ne pas modifier à la main : corriger le traducteur ou ajouter un fichier partiel.\n'
           '#pragma warning disable CS0162, CS0164, CS0168, CS0219, CS8321, CS0649, CS1717\n'
           'using System;\nusing System.Runtime.InteropServices;\n\nnamespace CapriceForever.Core;\n\n')
    errors = []
    # records
    recs = []
    for usr, d in tr.records.items():
        if tr.is_anon_member(d):
            continue
        try:
            recs.append(tr.emit_record(d))
        except Err as e:
            errors.append('record %s: %s' % (d.spelling, e))
    open(os.path.join(outdir, 'Types.g.cs'), 'w').write(hdr + '\n'.join(recs))
    # enums
    en = ['public static unsafe partial class Native', '{']
    for n, v in tr.enum_consts.items():
        en.append('  public const int %s = %d;' % (ident(n), v))
    en.append('}')
    open(os.path.join(outdir, 'Enums.g.cs'), 'w').write(hdr + '\n'.join(en) + '\n')
    # functions grouped by file
    byfile = collections.OrderedDict()
    for usr, (c, f) in tr.funcs.items():
        byfile.setdefault(f, []).append((usr, c))
    for f, lst in byfile.items():
        out = ['public static unsafe partial class Native', '{']
        for usr, c in lst:
            try:
                out.append(tr.emit_function(usr, c, f))
            except Err as e:
                errors.append('%s:%d %s: %s' % (f, c.location.line, c.spelling, e))
                out.append('  // ERREUR de traduction pour %s : %s' % (c.spelling, e))
            out.append('')
        out.append('}')
        base = os.path.splitext(os.path.basename(f))[0]
        open(os.path.join(outdir, base + '.g.cs'), 'w').write(hdr + '\n'.join(out) + '\n')
    # adapters (function pointer casts between different signatures)
    ad = ['public static unsafe partial class Native', '{']
    for (name, target), (aname, ref, _) in tr.adapters.items():
        m = re.match(r'delegate\*<(.*)>$', target)
        targs = split_targs(m.group(1))
        tret = targs[-1]
        targs = targs[:-1]
        own = [tr.cstype(a) for a in ref.type.get_canonical().argument_types()]
        oret = tr.cstype(ref.type.get_canonical().get_result())
        ps = ', '.join('%s a%d' % (t_, i) for i, t_ in enumerate(targs))
        args = ', '.join(('(%s)a%d' % (own[i], i)) if i < len(own) else '' for i in range(min(len(own), len(targs))))
        call = '%s(%s)' % (name, args)
        if tret == 'void':
            body = '%s;' % call
        elif oret == 'void':
            body = '%s; return default;' % call
        else:
            body = 'return (%s)%s;' % (tret, call)
        ad.append('  // adaptateur : %s appelé via %s' % (name, target))
        ad.append('  public static %s %s(%s) { unchecked { %s } }' % (tret, aname, ps, body))
    ad.append('}')
    open(os.path.join(outdir, 'Adapters.g.cs'), 'w').write(hdr + '\n'.join(ad) + '\n')
    # globals, statics, strings
    gl = ['public static unsafe partial class Native', '{']
    inits = []
    for usr, v in tr.globals.items():
        if v is None:
            continue
        c, f = v
        try:
            dl, il = tr.emit_global(usr, c, f)
            gl += dl
            inits += il
        except Err as e:
            errors.append('global %s: %s' % (c.spelling, e))
    for key, (name, d) in list(tr.static_locals.items()):
        try:
            dl, il = tr.emit_storage(name, d, tr.get_init(d))
            gl += dl
            inits += il
        except Err as e:
            errors.append('static %s: %s' % (name, e))
    for data, name in tr.strings.items():
        gl.append('  public static readonly sbyte* %s = (sbyte*)Rt.AllocInit<byte>(new byte[] { %s });  // "%s"' % (
            name, ', '.join(str(b) for b in data), data[:-1].decode('latin1').encode('unicode_escape').decode('ascii').replace('*/', '* /')[:60]))
    gl.append('')
    gl.append('  static Native()')
    gl.append('  {')
    gl.append('    unchecked')
    gl.append('    {')
    gl += ['  ' + l for l in inits]
    gl.append('    }')
    gl.append('  }')
    gl.append('}')
    open(os.path.join(outdir, 'Globals.g.cs'), 'w').write(hdr + '\n'.join(gl) + '\n')
    # external functions used
    ext = sorted(set(c.spelling for usr, c in tr.func_decls.items() if usr not in tr.funcs))
    open(os.path.join(outdir, '..', 'externals.txt'), 'w').write('\n'.join(ext))
    open(os.path.join(outdir, '..', 'errors.txt'), 'w').write('\n'.join(errors + tr.warnings))
    print('records', len(tr.records), 'funcs', len(tr.funcs), 'globals', len(tr.globals), 'strings', len(tr.strings))
    print('errors', len(errors))
    for e in errors[:60]:
        print(' ', e)


if __name__ == '__main__':
    main()
