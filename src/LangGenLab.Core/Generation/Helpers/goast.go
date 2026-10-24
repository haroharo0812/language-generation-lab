// コード生成ラボの補助プログラム: Go 本物の字句（go/scanner）・構文木（go/ast）・型（go/types）を JSON で書き出す。
// 使い方: goast main.go （初回だけ go build でこのファイルを実行ファイルにして、以後は使い回す）
package main

import (
	"encoding/json"
	"fmt"
	"go/ast"
	"go/importer"
	"go/parser"
	"go/scanner"
	"go/token"
	"go/types"
	"os"
	"reflect"
	"runtime"
	"sort"
	"strings"
)

type node struct {
	K string  `json:"k"`
	L string  `json:"l"`
	S int     `json:"s"`
	E int     `json:"e"`
	C []*node `json:"c"`
}

type errInfo struct {
	Msg  string `json:"msg"`
	Line int    `json:"line"`
}

type output struct {
	Version string   `json:"version"`
	Tokens  [][]any  `json:"tokens"`
	Ast     *node    `json:"ast"`
	Symbols []string `json:"symbols"`
	Error   *errInfo `json:"error"`
}

func main() {
	path := os.Args[1]
	src, err := os.ReadFile(path)
	if err != nil {
		fmt.Fprintln(os.Stderr, err)
		os.Exit(2)
	}

	out := output{Version: runtime.Version(), Tokens: [][]any{}, Symbols: []string{}}

	// 字句: 改行のところで自動で入るセミコロン（lit が "\n"）も、見えるように残す
	fset := token.NewFileSet()
	file := fset.AddFile("main.go", -1, len(src))
	var s scanner.Scanner
	s.Init(file, src, nil, scanner.ScanComments)
	for {
		pos, tok, lit := s.Scan()
		if tok == token.EOF {
			break
		}
		p := fset.Position(pos)
		kind := tok.String()
		text := lit
		switch {
		case tok.IsKeyword():
			kind = "keyword"
			text = tok.String()
		case tok == token.SEMICOLON && lit == "\n":
			kind = "auto-semicolon"
			text = "⟨;⟩"
		case tok.IsOperator():
			kind = "operator"
			text = tok.String()
		}
		out.Tokens = append(out.Tokens, []any{kind, text, p.Line, p.Column})
	}

	// 構文木
	tree := token.NewFileSet()
	f, err := parser.ParseFile(tree, "main.go", src, parser.ParseComments)
	if err != nil {
		line := 1
		if list, ok := err.(scanner.ErrorList); ok && len(list) > 0 {
			line = list[0].Pos.Line
		}
		out.Error = &errInfo{Msg: err.Error(), Line: line}
	}
	if f != nil {
		out.Ast = walk(tree, f)
	}

	// 型: 名前ごとに、何の種類で、どの型になったか（型推論の結果も見える）
	if f != nil && err == nil {
		info := &types.Info{Defs: map[*ast.Ident]types.Object{}}
		conf := types.Config{Importer: importer.Default(), Error: func(error) {}}
		_, _ = conf.Check("main", tree, []*ast.File{f}, info)
		type def struct {
			line, col int
			text      string
		}
		var defs []def
		for id, obj := range info.Defs {
			if obj == nil {
				continue
			}
			p := tree.Position(id.Pos())
			defs = append(defs, def{p.Line, p.Column, fmt.Sprintf("%d 行: %s %s の型 %s", p.Line, kindOf(obj), id.Name, obj.Type())})
		}
		sort.Slice(defs, func(i, j int) bool {
			if defs[i].line != defs[j].line {
				return defs[i].line < defs[j].line
			}
			return defs[i].col < defs[j].col
		})
		for _, d := range defs {
			out.Symbols = append(out.Symbols, d.text)
		}
	}

	enc := json.NewEncoder(os.Stdout)
	enc.SetEscapeHTML(false)
	_ = enc.Encode(out)
}

func kindOf(obj types.Object) string {
	switch o := obj.(type) {
	case *types.Func:
		return "関数"
	case *types.Const:
		return "定数"
	case *types.TypeName:
		return "型名"
	case *types.PkgName:
		return "パッケージ"
	case *types.Var:
		if o.IsField() {
			return "フィールド"
		}
		return "変数"
	case *types.Label:
		return "ラベル"
	default:
		return "名前"
	}
}

func walk(fset *token.FileSet, root ast.Node) *node {
	var stack []*node
	var top *node
	ast.Inspect(root, func(n ast.Node) bool {
		if n == nil {
			stack = stack[:len(stack)-1]
			return false
		}
		switch n.(type) {
		case *ast.CommentGroup, *ast.Comment:
			return false
		}
		nd := &node{
			K: strings.TrimPrefix(reflect.TypeOf(n).String(), "*ast."),
			L: label(n),
			S: fset.Position(n.Pos()).Line,
			E: fset.Position(n.End()).Line,
			C: []*node{},
		}
		if len(stack) == 0 {
			top = nd
		} else {
			parent := stack[len(stack)-1]
			parent.C = append(parent.C, nd)
		}
		stack = append(stack, nd)
		return true
	})
	return top
}

func label(n ast.Node) string {
	switch x := n.(type) {
	case *ast.File:
		return x.Name.Name
	case *ast.Ident:
		return x.Name
	case *ast.BasicLit:
		if len(x.Value) > 60 {
			return x.Value[:60]
		}
		return x.Value
	case *ast.FuncDecl:
		return x.Name.Name
	case *ast.BinaryExpr:
		return x.Op.String()
	case *ast.UnaryExpr:
		return x.Op.String()
	case *ast.AssignStmt:
		return x.Tok.String()
	case *ast.IncDecStmt:
		return x.Tok.String()
	case *ast.GenDecl:
		return x.Tok.String()
	case *ast.BranchStmt:
		return x.Tok.String()
	case *ast.SelectorExpr:
		return x.Sel.Name
	case *ast.ImportSpec:
		return x.Path.Value
	case *ast.RangeStmt:
		return x.Tok.String()
	}
	return ""
}
