# コード生成ラボの補助スクリプト: CPython 本物の字句・構文木・シンボル表・バイトコードを JSON で書き出す。
# 使い方: python -I -X utf8 pyhelper.py lesson.py
import ast
import dis
import io
import json
import symtable
import sys
import tokenize


def main(path):
    with open(path, encoding="utf-8") as f:
        source = f.read()
    out = {"version": sys.version.split()[0], "tokens": [], "ast": None, "symbols": [], "code": [], "error": None}

    try:
        for t in tokenize.generate_tokens(io.StringIO(source).readline):
            out["tokens"].append([tokenize.tok_name[t.type], t.string, t.start[0], t.start[1]])
    except (tokenize.TokenError, SyntaxError) as e:
        out["error"] = {"msg": str(e), "line": getattr(e, "lineno", 1) or 1}

    try:
        tree = ast.parse(source, filename="lesson.py")
    except SyntaxError as e:
        out["error"] = {"msg": e.msg, "line": e.lineno or 1}
        print(json.dumps(out, ensure_ascii=False))
        return

    out["ast"] = walk(tree)

    table = symtable.symtable(source, "lesson.py", "exec")
    collect(table, out["symbols"])

    code = compile(source, "lesson.py", "exec")
    out["code"] = disassemble(code)
    print(json.dumps(out, ensure_ascii=False))


def label(node):
    for name in ("name", "id", "attr", "arg", "module"):
        value = getattr(node, name, None)
        if isinstance(value, str):
            return value
    if isinstance(node, ast.Constant):
        return repr(node.value)[:60]
    if isinstance(node, (ast.BinOp, ast.UnaryOp, ast.BoolOp)):
        return type(node.op).__name__
    if isinstance(node, ast.Compare):
        return ", ".join(type(o).__name__ for o in node.ops)
    return ""


def walk(node):
    return {
        "k": type(node).__name__,
        "l": label(node),
        "s": getattr(node, "lineno", 0) or 0,
        "e": getattr(node, "end_lineno", 0) or 0,
        "c": [walk(child) for child in ast.iter_child_nodes(node)],
    }


def collect(table, facts):
    scope = table.get_name()
    for symbol in table.get_symbols():
        kinds = []
        if symbol.is_parameter():
            kinds.append("引数")
        if symbol.is_global():
            kinds.append("グローバル")
        if symbol.is_local():
            kinds.append("局所")
        if symbol.is_free():
            kinds.append("外側の関数の変数（クロージャ）")
        if symbol.is_imported():
            kinds.append("import")
        if symbol.is_assigned():
            kinds.append("代入あり")
        if symbol.is_referenced():
            kinds.append("参照あり")
        facts.append(f"スコープ {scope}（{table.get_type()}）の {symbol.get_name()}: {'・'.join(kinds)}")
    for child in table.get_children():
        collect(child, facts)


def disassemble(code):
    instructions = []
    for ins in dis.get_instructions(code):
        line = ins.positions.lineno if ins.positions is not None else None
        arg = ins.argrepr if ins.argrepr else ("" if ins.arg is None else str(ins.argval))
        instructions.append([ins.offset, ins.opname, arg, line])
    result = [{"name": code.co_qualname, "ins": instructions}]
    for const in code.co_consts:
        if hasattr(const, "co_code"):
            result.extend(disassemble(const))
    return result


if __name__ == "__main__":
    main(sys.argv[1])
