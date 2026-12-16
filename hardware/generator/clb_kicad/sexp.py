"""Minimal S-expression reader/writer for KiCad files.

Quoted strings are ``Q`` objects, everything else (keywords, numbers) is ``Sym``.
"""
from __future__ import annotations


class Sym(str):
    """An unquoted atom: a keyword or a number."""


class Q(str):
    """A quoted string."""


def parse(text: str):
    pos = 0
    n = len(text)
    stack: list[list] = [[]]
    while pos < n:
        c = text[pos]
        if c in " \t\r\n":
            pos += 1
        elif c == "(":
            stack.append([])
            pos += 1
        elif c == ")":
            done = stack.pop()
            stack[-1].append(done)
            pos += 1
        elif c == '"':
            pos += 1
            out = []
            while text[pos] != '"':
                if text[pos] == "\\":
                    pos += 1
                    out.append({"n": "\n", "t": "\t"}.get(text[pos], text[pos]))
                else:
                    out.append(text[pos])
                pos += 1
            pos += 1
            stack[-1].append(Q("".join(out)))
        else:
            start = pos
            while pos < n and text[pos] not in ' \t\r\n()"':
                pos += 1
            stack[-1].append(Sym(text[start:pos]))
    assert len(stack) == 1, "unbalanced parentheses"
    return stack[0][0] if len(stack[0]) == 1 else stack[0]


def fmt_num(v: float) -> str:
    s = f"{v:.4f}".rstrip("0").rstrip(".")
    return "0" if s in ("-0", "") else s


def atom(v) -> str:
    if isinstance(v, Q):
        return '"' + v.replace("\\", "\\\\").replace('"', '\\"').replace("\n", "\\n") + '"'
    if isinstance(v, Sym):
        return str(v)
    if isinstance(v, bool):
        return "yes" if v else "no"
    if isinstance(v, (int, float)):
        return fmt_num(float(v)) if isinstance(v, float) else str(v)
    if isinstance(v, str):  # plain str = quoted
        return atom(Q(v))
    raise TypeError(f"cannot write {v!r}")


def dumps(node, indent: int = 0) -> str:
    if not isinstance(node, list):
        return atom(node)
    tab = "\t" * indent
    if not any(isinstance(x, list) for x in node):
        return tab + "(" + " ".join(atom(x) for x in node) + ")"
    head = []
    i = 0
    while i < len(node) and not isinstance(node[i], list):
        head.append(atom(node[i]))
        i += 1
    lines = [tab + "(" + " ".join(head)]
    for x in node[i:]:
        if isinstance(x, list):
            lines.append(dumps(x, indent + 1))
        else:
            lines.append("\t" * (indent + 1) + atom(x))
    lines.append(tab + ")")
    return "\n".join(lines)


def find(node: list, key: str):
    """First child list whose head is ``key``."""
    for x in node:
        if isinstance(x, list) and x and x[0] == key:
            return x
    return None


def find_all(node: list, key: str):
    return [x for x in node if isinstance(x, list) and x and x[0] == key]


def S(*items):
    """Builds a list node; the first item becomes a keyword."""
    return [Sym(items[0]), *items[1:]]
