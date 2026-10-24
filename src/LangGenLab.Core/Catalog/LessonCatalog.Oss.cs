using LangGenLab.Core.Models;

namespace LangGenLab.Core.Catalog;

public static partial class LessonCatalog
{
    private const string PyRef = "https://docs.python.org/3/";
    private const string RsRef = "https://doc.rust-lang.org/";
    private const string GoRef = "https://go.dev/ref/spec";
    private const string RbRef = "https://docs.ruby-lang.org/en/master/";
    private const string PhpRef = "https://www.php.net/manual/en/";

    // ───────────────────────── Python ─────────────────────────
    private static IEnumerable<Lesson> Python()
    {
        yield return L("python", LessonTopic.Hello, "上から順に実行されるスクリプト",
            """
            # Python は上から順に実行される。main 関数は必須ではない
            print("こんにちは、Python")
            print(f"1 + 2 = {1 + 2}")
            """,
            [
                "ファイルの最上位に書いた文が、上から順に実行される。",
                "print は組み込み関数。関数の呼び出しは名前の後ろに ( ) を付ける。",
                "f\"…{式}…\" は f 文字列。{ } の中の式を評価して埋め込む。",
            ],
            [
                N("# Python", "# から行末はコメント。tokenize では COMMENT トークンになり、バイトコードには出ない。"),
                N("print(\"こんにちは", "LOAD_NAME print（名前で探す）・LOAD_CONST（文字列）・CALL の命令になる。"),
                N("f\"1 + 2", "1 + 2 はコンパイル時に 3 に畳み込まれる。f 文字列は、値を文字列にする命令と連結の命令になる。"),
            ],
            "［バイトコード］で LOAD_NAME print・LOAD_CONST・CALL の並びと、1 + 2 が 3 として積まれていること（定数畳み込み。3.14 では小さな整数を積む LOAD_SMALL_INT 3）を確かめる。f 文字列は FORMAT_SIMPLE と BUILD_STRING になる。［字句］で行末の NEWLINE トークンも見る。",
            PyRef + "tutorial/introduction.html");

        yield return L("python", LessonTopic.Variables, "名前と値・型ヒント",
            """
            count = 3                 # int（型は値が持つ。変数は名札）
            price = 120.5             # float
            name = "りんご"            # str
            TAX = 10                  # 定数の決まりは無い（大文字は慣習）
            total: float = price * count * (100 + TAX) / 100   # 型ヒントは実行時に検査されない
            print(f"{name} を {count} 個: {total} 円")
            print(type(count), type(total))
            """,
            [
                "変数は「値に付ける名札」。宣言は不要で、型は値のほうが持つ（動的型付け）。",
                "モジュールの最上位の変数は、グローバルの名前の表（辞書）に入る。",
                "total: float の型ヒントは、型検査ツール（mypy など）のための情報。実行時には検査されない。",
            ],
            [
                N("count = 3", "最上位の代入は STORE_NAME（名前の表に入れる）になる。"),
                N("TAX = 10", "Python に定数の宣言は無い。TAX も普通の名前。"),
                N("total: float", "TAX は名前なので、(100 + TAX) は畳み込まれず、実行時に足し算される。"),
                N("type(count)", "type() で、値が持っている型を調べられる。"),
            ],
            "［バイトコード］で STORE_NAME・LOAD_NAME と BINARY_OP（+・*・/）を確かめる。［意味解析］で、最上位の名前がグローバル（モジュールのスコープ）になっていることを見る。Python 3.14 からは型ヒントの評価が遅延され（PEP 649・749）、__annotate__ という別のコードオブジェクトが作られる（3.13 以前は __annotations__ に直接入れる命令になる）。",
            PyRef + "reference/simple_stmts.html#annotated-assignment-statements");

        yield return L("python", LessonTopic.Control, "for・if・match",
            """
            total = 0
            for i in range(1, 6):
                if i % 2 == 0:
                    continue
                total += i
            print(total)

            match total:              # 構造的パターンマッチ（3.10）。match はソフトキーワード
                case 9:
                    print("ちょうど 9")
                case _:
                    print("9 以外")
            """,
            [
                "ブロックは : と字下げで表す。字下げの深さが変わったところに、字句解析が INDENT / DEDENT のトークンを出す。",
                "for は「イテレーター」から値を 1 つずつ取り出す。range(1, 6) は 1〜5。",
                "match / case は 3.10 からの構文。match・case は「ソフトキーワード」で、ほかの場所では変数名にも使える。",
            ],
            [
                N("for i in range", "GET_ITER（イテレーターを作る）と FOR_ITER（次の値を取る。無くなればループの外へ）の命令になる。"),
                N("if i % 2 == 0", "BINARY_OP %・COMPARE_OP == と、条件による分岐（POP_JUMP_IF_FALSE など）。"),
                N("continue", "continue はループの先頭（FOR_ITER）へ戻る分岐命令。"),
                N("match total", "match はソフトキーワード。字句としては NAME で、文の頭にあるときだけキーワードとして解釈される。"),
                N("case _", "_ は「何にでも当てはまる」ワイルドカードのパターン。"),
            ],
            "［字句］で INDENT / DEDENT の見えないトークン、［バイトコード］で FOR_ITER と分岐命令、match が比較と分岐の並びになっていることを確かめる。",
            PyRef + "reference/compound_stmts.html#the-match-statement");

        yield return L("python", LessonTopic.Functions, "関数とクロージャ",
            """
            def square(x):
                return x * x

            def make_counter():
                count = 0
                def increment():
                    nonlocal count     # 外側の関数の変数を書き換える
                    count += 1
                    return count
                return increment

            counter = make_counter()
            counter()
            print(square(4), counter())
            """,
            [
                "def で関数を作る。関数も値（オブジェクト）なので、返したり変数に入れたりできる。",
                "関数の中の関数は、外側の関数の変数を覚えたまま使える（クロージャ）。",
                "外側の変数に代入するには nonlocal を書く（書かないと、内側の新しい局所変数になる）。",
            ],
            [
                N("def square", "関数ごとに別のコードオブジェクトができる。x は局所変数なので LOAD_FAST（番号で読む速い命令）。"),
                N("count = 0", "count は内側の関数からも使われるので「セル変数」になる（MAKE_CELL）。"),
                N("nonlocal count", "シンボル表で、count が increment の「外側の関数の変数（free）」と記録される。"),
                N("count += 1", "セル変数の読み書きは LOAD_DEREF / STORE_DEREF になる。"),
                N("return increment", "内側の関数は、セルを持ったまま作られて返される（MAKE_FUNCTION）。"),
            ],
            "［意味解析］（シンボル表）で count の扱いが関数ごとに違うこと、［バイトコード］で square では局所変数を番号で読む LOAD_FAST 系（3.14 では LOAD_FAST_BORROW）、make_counter には MAKE_CELL、increment では COPY_FREE_VARS と LOAD_DEREF / STORE_DEREF になっていることを確かめる。",
            PyRef + "reference/executionmodel.html#resolution-of-names");

        yield return L("python", LessonTopic.Types, "class・dataclass・継承",
            """
            from dataclasses import dataclass

            @dataclass
            class Point:
                x: int
                y: int

                def length(self) -> float:
                    return (self.x ** 2 + self.y ** 2) ** 0.5

            class Point3D(Point):
                def __init__(self, x, y, z):
                    super().__init__(x, y)
                    self.z = z

            p = Point(3, 4)
            print(p, p.length(), Point3D(1, 2, 3).z)
            """,
            [
                "class 文は「実行される文」。クラスの本体のコードが実行され、その結果からクラスのオブジェクトが作られる。",
                "@dataclass はデコレーター。作ったクラスを受け取り、__init__・__repr__・__eq__ を自動で足して返す（実行時に行われる）。",
                "メソッドの最初の引数 self が、呼び出したインスタンス。",
            ],
            [
                N("from dataclasses", "IMPORT_NAME と IMPORT_FROM の命令になる。"),
                N("@dataclass", "デコレーターは、クラスを作った直後にその関数を呼ぶ命令になる。"),
                N("class Point:", "クラスの本体も別のコードオブジェクトになり、LOAD_BUILD_CLASS で実行されてクラスが作られる。"),
                N("def length", "メソッドも関数。self.x は LOAD_ATTR になる。"),
                N("super().__init__", "super() は、親クラスのメソッドを探す仕組み。"),
            ],
            "［バイトコード］で、クラスの本体（Point・Point3D）が別のコードオブジェクトになっていること、LOAD_BUILD_CLASS とデコレーターの呼び出しを確かめる。",
            PyRef + "library/dataclasses.html");

        yield return L("python", LessonTopic.Special, "ジェネレーターと内包表記",
            """
            def countdown(n):
                while n > 0:
                    yield n            # yield がある関数はジェネレーターになる
                    n -= 1

            squares = [x * x for x in range(5)]           # 内包表記
            evens = {x for x in range(10) if x % 2 == 0}  # 集合の内包表記
            print(list(countdown(3)), squares, sorted(evens))
            """,
            [
                "yield を含む関数を呼ぶと、本体はすぐには実行されず「ジェネレーター」が返る。値を取り出すたびに、前回の yield の続きから動く。",
                "[式 for 変数 in …] は内包表記。リストを作るループを 1 行で書ける。",
                "Python 3.12 から、内包表記は関数として別に作られず、その場にインライン展開される（PEP 709）。",
            ],
            [
                N("def countdown", "RETURN_GENERATOR で始まるコードオブジェクトになる。"),
                N("yield n", "YIELD_VALUE で値を返して一時停止する。次に取り出されると、ここから再開する。"),
                N("squares =", "内包表記はインライン展開され、BUILD_LIST・LIST_APPEND の命令になる（3.12 以降）。"),
                N("evens =", "集合は BUILD_SET・SET_ADD になる。"),
            ],
            "［バイトコード］で countdown の RETURN_GENERATOR・YIELD_VALUE と、内包表記が別のコードオブジェクトにならずに BUILD_LIST・LIST_APPEND として埋め込まれていることを確かめる。",
            PyRef + "reference/expressions.html#yield-expressions");
    }

    // ───────────────────────── Rust ─────────────────────────
    private static IEnumerable<Lesson> Rust()
    {
        yield return L("rust", LessonTopic.Hello, "main 関数とマクロ",
            """
            fn main() {
                println!("こんにちは、Rust");
                let x = 1 + 2;
                println!("1 + 2 = {x}");
            }
            """,
            [
                "fn main() が入口。関数は fn で定義する。",
                "名前の後ろに ! が付いた println! はマクロ。コンパイルの早い段階で、普通のコードに展開される。",
                "文字列の {x} は、変数 x を埋め込む書式（Rust 1.58 から使える書き方）。",
            ],
            [
                N("fn main()", "入口の関数。"),
                N("println!(\"こんにちは", "マクロの呼び出し。構文解析のあと、標準出力に書く関数の呼び出しに展開される。"),
                N("let x = 1 + 2", "x の型は i32 と推論される。1 + 2 は定数として畳み込まれる。"),
                N("{x}", "書式文字列の中の {x} も、マクロの展開時に検査される（x が無ければコンパイルエラー）。"),
            ],
            "［生成物］の MIR で、println! が展開されて関数の呼び出しになっていること、LLVM IR で main がどの命令になったかを確かめる（実行環境が無ければ［⑧ 実行環境］で Rust を作成する。手で出すなら rustc --emit=mir,llvm-ir main.rs）。",
            RsRef + "book/ch01-02-hello-world.html",
            """
            【図解（公式資料に沿った説明）。［⑧ 実行環境］で Rust を作成すると、本物の MIR と LLVM IR も見られます】

            ① 字句解析: fn・let は厳格なキーワード。println! は識別子 println と記号 ! の組（マクロ呼び出し）。
            ② マクロ展開: println!(…) は format_args! を使った、標準出力へ書く関数の呼び出しに展開される。
               書式の {x} と変数 x の対応は、ここで検査される。
            ③ HIR・型検査: x の型を i32 と推論する。
            ④ MIR: main は 1 つの基本ブロックの並びになり、1 + 2 は定数伝播で 3 になる。
            ⑤ LLVM: LLVM IR にしてから最適化し、機械語にする。最適化（-O）を付けると、x は変数として残らず定数 3 が直接使われる。
            """);

        yield return L("rust", LessonTopic.Variables, "不変の既定・mut・所有権のムーブ",
            """
            fn main() {
                let count = 3;                  // i32 と推論。let は既定で不変
                let price: f64 = 120.5;
                let mut total = 0.0;            // 書き換えるなら mut
                total += price * count as f64;  // 型変換は as で明示する
                let name = String::from("りんご");
                let label = name;               // 所有権が label に移る（ムーブ）
                // println!("{name}");          // ← ムーブした後なので使えない（E0382）
                println!("{label} を {count} 個: {total} 円");
            }
            """,
            [
                "let の変数は既定で不変。書き換えるものだけに mut を付ける。",
                "数の型は自動で変換されない。as で明示する。",
                "String のようにヒープを使う値は、代入すると「所有権」が移る（ムーブ）。元の変数はもう使えない。",
            ],
            [
                N("let count = 3", "整数リテラルの既定の型は i32。"),
                N("let mut total", "mut の変数だけが再代入できる。"),
                N("count as f64", "as で i32 を f64 に変換する。"),
                N("String::from", "String はヒープに文字を置く型。所有者は 1 つだけ。"),
                N("let label = name", "ムーブ。これ以降 name は使えない。"),
                N("// println!(\"{name}\")", "コメントを外すと、借用チェッカーがムーブ後の使用としてエラー（E0382）にする。"),
            ],
            "所有権の検査は MIR の段階で借用チェッカーが行う。実行時の仕組みではないので、検査に通った後の機械語には所有権の情報は残らない。",
            RsRef + "book/ch04-01-what-is-ownership.html",
            """
            【図解】

            ① 型推論: count は i32、total は 0.0 と price * … から f64 と決まる。
            ② MIR: name と label は同じ String の値を指す。let label = name で「name からのムーブ」が記録され、
               以後の name の使用は借用チェッカーがエラーにする（E0382: borrow of moved value）。
            ③ main の終わりで label がスコープを抜けると、String のメモリを解放する処理（drop）が MIR に自動で入る。
               ガベージコレクターではなく、コンパイラーが解放の場所を決める。
            """);

        yield return L("rust", LessonTopic.Control, "for・if・match",
            """
            fn main() {
                let mut sum = 0;
                for i in 1..=5 {
                    if i % 2 == 0 {
                        continue;
                    }
                    sum += i;
                }
                let size = match sum {
                    0 => "ゼロ",
                    1..=5 => "小さい",
                    _ => "大きい",
                };
                println!("{sum} は{size}");
            }
            """,
            [
                "if・match は式で、値を返す。let size = match … のように使える。",
                "match はすべての場合を書かないとコンパイルエラー（網羅性の検査）。",
                "for は「イテレーター」を回す構文。1..=5 は 5 を含む範囲。",
            ],
            [
                N("for i in 1..=5", "for は HIR で loop と match（Iterator::next の結果が Some か None か）に書き換えられる。"),
                N("if i % 2 == 0", "if の条件は bool でなければならない（数を自動で真偽にしない）。"),
                N("let size = match sum", "match は値を返す式。"),
                N("1..=5 =>", "範囲のパターン。"),
                N("_ =>", "_ で残りすべてを受ける。無いと E0004（網羅していない）になる。"),
            ],
            "［生成物］の MIR で、for が loop と match（Iterator::next の結果で分岐）に書き換わった基本ブロック（bb0・bb1…）を見る。",
            RsRef + "reference/expressions/loop-expr.html",
            """
            【図解】

            ① 脱糖（HIR）: for i in 1..=5 { … } は、おおよそ次の形に書き換えられる（The Rust Reference の説明どおり）。
                 let mut iter = IntoIterator::into_iter(1..=5);
                 loop { match Iterator::next(&mut iter) { Some(i) => { … }, None => break } }
            ② match の網羅性は、型検査の後の段階で調べられる。
            ③ MIR: ループは基本ブロック（bb0・bb1 …）とその間の goto・switchInt になる。
            ④ 最適化した機械語では、範囲のイテレーターは普通のカウンターのループと同じ形になることが多い（ゼロコスト抽象化）。
            """);

        yield return L("rust", LessonTopic.Functions, "関数・式の戻り値・ライフタイム",
            """
            fn square(x: i32) -> i32 {
                x * x                          // 最後の式が戻り値（; を付けない）
            }

            fn longest<'a>(a: &'a str, b: &'a str) -> &'a str {
                if a.len() >= b.len() { a } else { b }
            }

            fn main() {
                let words = vec!["apple", "banana"];
                let total: i32 = (1..=3).map(square).sum();
                println!("{total} {}", longest(words[0], words[1]));
            }
            """,
            [
                "引数と戻り値の型は省略できない（関数の境界では型推論しない）。",
                "ブロックの最後の式（; の無いもの）がブロックの値。return は早く抜けるときに使う。",
                "'a はライフタイム。「戻り値の参照は、引数の参照より長く生きない」ことをコンパイラーに示す。",
            ],
            [
                N("fn square", "i32 を受け取り i32 を返す関数。"),
                N("x * x", "; が無いので、この式の値が戻り値になる。"),
                N("fn longest<'a>", "ライフタイムの注釈は借用チェッカーのための情報で、機械語には残らない。"),
                N("map(square)", "関数をイテレーターの map に渡す。イテレーターの組み合わせは、最適化でループ 1 つにまとめられることが多い。"),
            ],
            "rustc -O でコンパイルすると、map と sum の組み合わせがループに展開される様子をアセンブリで確かめられる。",
            RsRef + "book/ch10-03-lifetime-syntax.html",
            """
            【図解】

            ① 型検査: longest の戻り値のライフタイム 'a は、words[0] と words[1] の両方より長くないことが確かめられる。
            ② 単相化: map・sum はジェネリックな関数。この呼び出しの型（Range<i32>・fn(i32) -> i32）に合わせた実体がコンパイラーによって作られる。
            ③ インライン化（最適化あり）: square は呼び出し元に埋め込まれ、(1..=3).map(square).sum() は 1 + 4 + 9 = 14 まで計算されることもある。
            ④ ライフタイム・型引数は、生成された機械語には残らない。
            """);

        yield return L("rust", LessonTopic.Types, "struct・enum・trait",
            """
            #[derive(Debug, Clone, PartialEq)]
            struct Point {
                x: f64,
                y: f64,
            }

            enum Shape {
                Circle(f64),
                Rect { w: f64, h: f64 },
            }

            trait Area {
                fn area(&self) -> f64;
            }

            impl Area for Shape {
                fn area(&self) -> f64 {
                    match self {
                        Shape::Circle(r) => std::f64::consts::PI * r * r,
                        Shape::Rect { w, h } => w * h,
                    }
                }
            }

            fn main() {
                let p = Point { x: 1.0, y: 2.0 };
                let shapes = [Shape::Circle(1.0), Shape::Rect { w: 2.0, h: 3.0 }];
                println!("{:?} {:.2}", p, shapes.iter().map(|s| s.area()).sum::<f64>());
            }
            """,
            [
                "struct は項目の集まり、enum は「どれか 1 つ」の型（値を持てる）。",
                "trait は「できること」の約束。impl Trait for 型 で、その型に実装する。",
                "#[derive(…)] は、Debug（{:?} で表示）などの実装をコンパイラーに自動で作らせる。",
            ],
            [
                N("#[derive", "derive マクロが、Debug・Clone・PartialEq の impl を生成する。"),
                N("enum Shape", "enum は「どの場合か」を表す番号（判別子）と、その場合の値をまとめた形でメモリに置かれる。"),
                N("trait Area", "トレイトの宣言。"),
                N("impl Area for Shape", "Shape に Area を実装する。"),
                N("match self", "判別子を読んで分岐する。すべての場合を書かないとエラー。"),
            ],
            "トレイトのメソッドを s.area() のように具体的な型で呼ぶと、静的に呼び先が決まる（動的なディスパッチにしたいときは dyn Area を使う）。",
            RsRef + "book/ch10-02-traits.html",
            """
            【図解】

            ① derive マクロの展開: impl Debug for Point { … } などのコードが生成される。
            ② enum Shape のメモリ配置: 判別子（どの場合か）と、Circle なら f64 1 つ、Rect なら f64 2 つの領域を重ねた形。
            ③ s.area() は、s の型が Shape と決まっているので、Shape の area を直接呼ぶ（静的ディスパッチ）。
               dyn Area にすると、関数ポインターの表（vtable）を引いて呼ぶ形になる。
            ④ sum::<f64>() の ::<f64> は「ターボフィッシュ」と呼ばれる、型引数を明示する書き方。
            """);

        yield return L("rust", LessonTopic.Special, "Result と ? 演算子",
            """
            use std::num::ParseIntError;

            fn parse_and_double(text: &str) -> Result<i32, ParseIntError> {
                let n: i32 = text.trim().parse()?;   // ? はエラーなら早めに return する
                Ok(n * 2)
            }

            fn main() {
                match parse_and_double("21") {
                    Ok(v) => println!("結果 {v}"),
                    Err(e) => println!("エラー {e}"),
                }
                if let Err(e) = parse_and_double("abc") {
                    println!("読めません: {e}");
                }
            }
            """,
            [
                "Rust に例外は無い。失敗するかもしれない処理は Result<成功の型, エラーの型> を返す。",
                "? は「成功なら中身を取り出し、失敗ならそのエラーを返して関数を抜ける」。",
                "Result は enum（Ok か Err）なので、match や if let で取り出す。",
            ],
            [
                N("use std::num::ParseIntError", "エラーの型を使えるようにする。"),
                N("-> Result<i32, ParseIntError>", "成功なら i32、失敗なら ParseIntError を返す。"),
                N("parse()?", "? は match に脱糖される（Err なら変換して return、Ok なら中身）。"),
                N("Ok(n * 2)", "成功の値を Ok で包んで返す。"),
                N("if let Err(e)", "Err の場合だけ取り出す書き方。"),
            ],
            "? はマクロではなく言語の演算子で、HIR の段階で match と return に書き換えられる。",
            RsRef + "reference/expressions/operator-expr.html#the-question-mark-operator",
            """
            【図解】

            ① 脱糖（HIR）: expr? は、おおよそ次の形に書き換えられる。
                 match Try::branch(expr) { Continue(v) => v, Break(r) => return FromResidual::from_residual(r) }
               Result では、Ok(v) なら v を取り出し、Err(e) なら Err(From::from(e)) を返す。
            ② 型検査: parse() の戻り値の型 Result<i32, ParseIntError> が、関数の戻り値の型と合うことを確かめる。
            ③ 実行時は、例外のような巻き戻しは起きず、普通の分岐と return になる。
            """);
    }

    // ───────────────────────── Go ─────────────────────────
    private static IEnumerable<Lesson> Go()
    {
        yield return L("go", LessonTopic.Hello, "package main と func main",
            """
            package main

            import "fmt"

            func main() {
            	fmt.Println("こんにちは、Go")
            	fmt.Printf("1 + 2 = %d\n", 1+2)
            }
            """,
            [
                "実行できるプログラムは package main に func main() を書く。",
                "使うパッケージは import で書く。使っていない import はコンパイルエラーになる。",
                "Go のソースの書式は gofmt で 1 つに決まる（字下げはタブ）。",
            ],
            [
                N("package main", "このファイルが属するパッケージ。main パッケージだけが実行ファイルになる。"),
                N("import \"fmt\"", "書式付きの入出力のパッケージ。"),
                N("func main()", "入口の関数。{ を次の行に書くと、自動で入るセミコロンのせいでエラーになる。"),
                N("fmt.Println", "パッケージ名.関数名 で呼ぶ。大文字で始まる名前だけが外から使える（公開）。"),
                N("1+2", "1+2 は定数式なので、コンパイル時に 3 になる。"),
            ],
            "［生成物］のアセンブリで fmt.Println の CALL を、［最適化の判断（-m）］で文字列が escapes to heap（ヒープに置かれる）になる理由を確かめる（実行環境が無ければ［⑧ 実行環境］で Go を作成する）。",
            GoRef,
            """
            【図解（公式資料に沿った説明）。［⑧ 実行環境］で Go を作成すると、本物のアセンブリも見られます】

            ① 字句解析: 行末が識別子・リテラル・) などで終わると、自動でセミコロンが入る（仕様の Semicolons）。
               だから func main() の { を次の行に書けない。
            ② 構文解析・型検査（types2）: fmt.Println が fmt パッケージの公開された関数であることを確かめる。1+2 は型なし定数 3。
            ③ IR・最適化: インライン化とエスケープ解析が行われる。Println に渡す値はインターフェース（any）に変換される。
            ④ SSA・機械語: SSA 形式で最適化してから、CPU の命令を選ぶ。
            ⑤ リンク: fmt やランタイム（GC・スケジューラ）を含む、1 つの実行ファイルになる。
            """);

        yield return L("go", LessonTopic.Variables, ":= ・型なし定数・ゼロ値",
            """
            package main

            import "fmt"

            const tax = 10 // 型なし定数: 使う場所の型に合わせて扱われる

            func main() {
            	var count int = 3
            	price := 120.5 // := は宣言と代入（float64 と推論）
            	name := "りんご"
            	total := price * float64(count) * (100 + tax) / 100 // 暗黙の型変換は無い
            	var zero int // 初期値を書かなければゼロ値（0）
            	fmt.Println(name, count, total, zero)
            }
            """,
            [
                "var 名前 型 = 値 か、関数の中なら 名前 := 値（型推論）で宣言する。",
                "型の違う数どうしは計算できない。float64(count) のように変換する。",
                "初期値を書かない変数はゼロ値（数は 0、文字列は \"\"、ポインターは nil）になる。",
                "使っていない局所変数はコンパイルエラーになる。",
            ],
            [
                N("const tax = 10", "型なし定数。float64 の式の中で使えば float64 として扱われる。"),
                N("var count int", "型を明示した宣言。"),
                N("price := 120.5", ":= は関数の中だけで使える短い宣言。"),
                N("float64(count)", "int から float64 への明示の変換。"),
                N("var zero int", "ゼロ値の 0 で初期化される。"),
            ],
            "go build -gcflags=-m main.go で、値がスタックに置かれるかヒープに逃げるか（エスケープ解析の判断）を表示できる。",
            GoRef + "#Constants",
            """
            【図解】

            ① 型検査: tax は型なし定数なので、(100 + tax) は float64 の文脈で 110 として扱われる。
            ② エスケープ解析: fmt.Println にはインターフェースとして値を渡すため、一部の値はヒープに置かれる（-gcflags=-m で「escapes to heap」と表示される）。
            ③ ゼロ値: var zero int は、メモリを 0 で埋めることで初期化される（未初期化の変数は存在しない）。
            """);

        yield return L("go", LessonTopic.Control, "for だけの繰り返し・switch",
            """
            package main

            import "fmt"

            func main() {
            	sum := 0
            	for i := 1; i <= 5; i++ { // Go の繰り返しは for だけ
            		if i%2 == 0 {
            			continue
            		}
            		sum += i
            	}
            	switch { // break を書かなくても次の case に進まない
            	case sum > 5:
            		fmt.Println("5 より大きい", sum)
            	default:
            		fmt.Println("5 以下")
            	}
            	for i := range 3 { // 整数の range（Go 1.22）
            		fmt.Print(i)
            	}
            }
            """,
            [
                "繰り返しは for だけ（while は無い）。for 条件 { } で while の代わりになる。",
                "switch の case は、自動では次の case に進まない（進めたいときだけ fallthrough と書く）。",
                "range 3 のように、整数に range を使える（Go 1.22 から）。",
            ],
            [
                N("for i := 1", "C と同じ 3 つの部分からなる for。条件の括弧は書かない。"),
                N("if i%2 == 0", "if の条件の括弧も書かない。{ } は必須。"),
                N("switch {", "条件を書かない switch は switch true と同じで、if-else の並びの代わりになる。"),
                N("for i := range 3", "0, 1, 2 を順に取る。"),
            ],
            "switch は、case が多いときはコンパイラーが二分探索や飛び先の表を使う形にすることがある。",
            GoRef + "#For_statements",
            """
            【図解】

            ① 構文解析: for・if・switch の木ができる。条件に括弧は不要で、{ } は省略できない。
            ② walk（脱糖）: range 3 は、カウンターを 0 から 2 まで進める普通のループに書き換えられる。
            ③ SSA: ループは基本ブロックと分岐に分かれ、条件の比較は CPU の比較命令と条件付きジャンプになる。
            """);

        yield return L("go", LessonTopic.Functions, "複数の戻り値・error・defer",
            """
            package main

            import (
            	"errors"
            	"fmt"
            )

            func divide(a, b int) (int, error) { // 戻り値を 2 つ返せる
            	if b == 0 {
            		return 0, errors.New("0 では割れません")
            	}
            	return a / b, nil
            }

            func main() {
            	defer fmt.Println("main を抜けるときに実行") // defer は関数の終わりに実行
            	if q, err := divide(10, 2); err == nil {
            		fmt.Println("商", q)
            	}
            	_, err := divide(1, 0)
            	fmt.Println(err)
            }
            """,
            [
                "Go に例外は無い。失敗は error 型の戻り値で返し、呼び出し側が if err != nil で確かめる。",
                "使わない戻り値は _ で受ける。",
                "defer の呼び出しは、関数を抜けるときに（登録と逆の順で）実行される。",
            ],
            [
                N("func divide", "(int, error) の 2 つを返す関数。"),
                N("errors.New", "エラーの値を作る。"),
                N("return a / b, nil", "nil は「エラーなし」。"),
                N("defer fmt.Println", "defer は関数の終わりに実行される。"),
                N("_, err :=", "_ は受け取った値を捨てる。"),
            ],
            "defer は、多くの場合コンパイラーが関数の出口に直接呼び出しを埋め込む（open-coded defer）。",
            GoRef + "#Defer_statements",
            """
            【図解】

            ① 複数の戻り値は、レジスターやスタックで呼び出し元に返される（Go の内部の呼び出し規約）。
            ② defer: コンパイラーは、可能な場合は関数のすべての出口に呼び出しを直接埋め込む（open-coded defer）。
               ループの中の defer などは、実行時に登録する形になる。
            ③ errors.New が作る値は、Error() メソッドを持つ値（error インターフェースを満たす）。
            """);

        yield return L("go", LessonTopic.Types, "struct・メソッド・暗黙のインターフェース",
            """
            package main

            import (
            	"fmt"
            	"math"
            )

            type Shape interface { // メソッドを持てば自動的に満たす（implements は書かない）
            	Area() float64
            }

            type Circle struct{ R float64 }
            type Rect struct{ W, H float64 }

            func (c Circle) Area() float64 { return math.Pi * c.R * c.R }
            func (r Rect) Area() float64   { return r.W * r.H }

            func main() {
            	shapes := []Shape{Circle{1}, Rect{2, 3}}
            	for _, s := range shapes {
            		fmt.Printf("%T %.2f\n", s, s.Area())
            	}
            }
            """,
            [
                "Go にクラスは無い。struct に、レシーバー付きの関数（メソッド）を定義する。",
                "インターフェースは「そのメソッドを持っていれば満たす」。implements の宣言は不要（暗黙の実装）。",
                "インターフェースの値は「型の情報」と「値」の組を持つ。",
            ],
            [
                N("type Shape interface", "Area() float64 を持つ型はすべて Shape として使える。"),
                N("type Circle struct", "項目 R を持つ構造体。"),
                N("func (c Circle) Area()", "レシーバー c を持つメソッド。"),
                N("[]Shape{", "Circle と Rect をインターフェースの値として 1 つのスライスに入れる。"),
                N("s.Area()", "インターフェース経由の呼び出しは、型ごとのメソッドの表（itab）を引いて呼ぶ（動的ディスパッチ）。"),
            ],
            "%T で、インターフェースの中の本当の型（main.Circle など）を表示できる。",
            GoRef + "#Interface_types",
            """
            【図解】

            ① 型検査: Circle と Rect が Area() float64 を持つので、Shape を満たすと判断する（宣言は不要）。
            ② インターフェースの値: 「型とメソッドの表（itab）へのポインター」と「値へのポインター」の 2 語でできている。
            ③ s.Area() は itab から関数のアドレスを読んで呼ぶ。具体的な型が分かる場合は、コンパイラーが直接呼び出しに置き換えること（脱仮想化）もある。
            """);

        yield return L("go", LessonTopic.Special, "ゴルーチンとチャネル",
            """
            package main

            import (
            	"fmt"
            	"sync"
            )

            func main() {
            	results := make(chan int)
            	var wg sync.WaitGroup
            	for i := 1; i <= 3; i++ {
            		wg.Add(1)
            		go func(n int) { // go でゴルーチンを起動（軽いスレッドのようなもの）
            			defer wg.Done()
            			results <- n * n // チャネルに送る
            		}(i)
            	}
            	go func() { wg.Wait(); close(results) }()
            	sum := 0
            	for v := range results { // 閉じられるまで受け取る
            		sum += v
            	}
            	fmt.Println("合計", sum)
            }
            """,
            [
                "go 関数呼び出し で、ゴルーチン（Go のランタイムが管理する軽い実行単位）を起動する。",
                "チャネル（chan）で値を送受信する。送る側は ch <- 値、受け取る側は <-ch か for range。",
                "sync.WaitGroup で、ゴルーチンがすべて終わるのを待つ。",
            ],
            [
                N("make(chan int)", "バッファーの無いチャネル。送る側と受け取る側がそろうまで待つ。"),
                N("go func(n int)", "無名関数をゴルーチンとして起動する。引数 n にその時点の i を渡す。"),
                N("results <- n * n", "チャネルへの送信。"),
                N("close(results)", "全員の送信が終わったら閉じる。閉じると for range が終わる。"),
                N("for v := range results", "チャネルが閉じられるまで受け取り続ける。"),
            ],
            "ゴルーチンは OS のスレッドより軽く、Go のランタイムのスケジューラが少数のスレッドに割り当てて動かす。",
            GoRef + "#Go_statements",
            """
            【図解】

            ① go 文は、ランタイムの関数（newproc）の呼び出しにコンパイルされ、新しいゴルーチンが実行待ちの列に入る。
            ② チャネルの送受信は、ランタイムの関数（chansend・chanrecv）の呼び出しになる。相手がいなければゴルーチンを止めて、別のゴルーチンに切り替える。
            ③ 無名関数が wg や results を使うので、それらはエスケープ解析でヒープに置かれる（-gcflags=-m で確かめられる）。
            ④ スケジューラは M:N 方式（多数のゴルーチンを少数の OS スレッドで動かす）。
            """);
    }

    // ───────────────────────── Ruby ─────────────────────────
    private static IEnumerable<Lesson> Ruby()
    {
        yield return L("ruby", LessonTopic.Hello, "すべてがメソッド呼び出し",
            """
            # Ruby は上から順に実行される。puts はメソッド呼び出し
            puts "こんにちは、Ruby"
            puts "1 + 2 = #{1 + 2}"
            """,
            [
                "ファイルの上から順に実行される。メソッド呼び出しの括弧は省略できる。",
                "\"…#{式}…\" で式を埋め込む（\" \" の中だけ。' ' の中は埋め込まない）。",
                "1 + 2 も、実は 1 というオブジェクトの + メソッドの呼び出し（1.+(2)）。",
            ],
            [
                N("# Ruby", "コメント。"),
                N("puts \"こんにちは", "puts は Kernel のメソッド。self（トップレベルのオブジェクト）に対する呼び出しになる。"),
                N("#{1 + 2}", "埋め込みの式。1 + 2 は + メソッドの呼び出し（YARV では専用の命令 opt_plus になる）。"),
            ],
            "［生成物］の YARV 命令列で、puts が putself と opt_send_without_block（メソッド呼び出し）になることを確かめる（実行環境が無ければ［⑧ 実行環境］で Ruby を作成する）。",
            RbRef + "syntax/literals_rdoc.html",
            """
            【図解（公式資料に沿った説明）。［⑧ 実行環境］で Ruby を作成すると、本物の YARV 命令列も見られます】

            ① 構文解析（Ruby 3.4 から既定は Prism）: puts "…" は、引数 1 つのメソッド呼び出しの木になる。
            ② コンパイル: YARV の命令列（ISeq）になる。puts "こんにちは、Ruby" は、おおよそ
                 putself（レシーバーを積む） → 文字列を積む → opt_send_without_block（puts を呼ぶ）
               の並びになり、最後は leave で終わる。
            ③ 1 + 2 は、整数どうしの足し算用に特化した命令 opt_plus になる（Integer#+ が再定義されていなければ速い経路で計算）。
            ④ 実行: YARV がスタックマシンとして命令を順に実行する。
            """);

        yield return L("ruby", LessonTopic.Variables, "局所変数・定数・すべてがオブジェクト",
            """
            count = 3                  # 局所変数（宣言は不要）
            price = 120.5
            name = "りんご"
            TAX = 10                   # 大文字で始まる名前は定数
            total = price * count * (100 + TAX) / 100
            puts "#{name} を #{count} 個: #{total} 円"
            puts count.class, total.class   # 値はすべてオブジェクト
            """,
            [
                "小文字で始まる名前は局所変数。最初の代入で作られる。",
                "大文字で始まる名前は定数。再代入すると警告が出る。",
                "3 も 120.5 もオブジェクト。.class でクラス（Integer・Float）が分かる。",
            ],
            [
                N("count = 3", "局所変数は、命令列の中では番号（局所変数の表）で扱われる（setlocal / getlocal）。"),
                N("TAX = 10", "定数の代入（setconstant）。"),
                N("price * count", "Float#* の呼び出し。Integer の count は Float に合わせて計算される。"),
                N("count.class", "どの値もオブジェクトなので、メソッドを呼べる。"),
            ],
            "ruby --dump=insns で、局所変数の表（local table）と getlocal / setlocal を確かめられる。",
            RbRef + "syntax/assignment_rdoc.html",
            """
            【図解】

            ① コンパイル時に、このファイル（トップレベル）の局所変数の表に count・price・name・total が登録される。
            ② 代入は setlocal、参照は getlocal（局所変数の表の番号を使う）。定数は setconstant / opt_getconstant_path。
            ③ 演算子（* + /）は、すべてメソッド呼び出し。よく使うものは opt_mult・opt_plus・opt_div などの特化命令になる。
            """);

        yield return L("ruby", LessonTopic.Control, "ブロック付きの each・case",
            """
            sum = 0
            (1..5).each do |i|
              next if i.even?          # 後置の if
              sum += i
            end
            puts sum

            result = case sum
                     when 0 then "ゼロ"
                     when 1..5 then "小さい"
                     else "大きい"
                     end
            puts result
            """,
            [
                "繰り返しは、each などのメソッドに「ブロック」（do |i| ～ end）を渡して書くのが普通。",
                "next はブロックの中で「次の回へ」（ほかの言語の continue）。",
                "case / when は === メソッドで照合する。範囲（1..5）なら「含まれるか」を調べる。",
            ],
            [
                N("(1..5).each do |i|", "Range の each メソッドにブロックを渡す。ブロックは別の命令列（ISeq）になる。"),
                N("next if i.even?", "後置の if。even? のように ? で終わるメソッドは真偽を返す慣習。"),
                N("sum += i", "ブロックの外の局所変数 sum を書き換えられる（ブロックはクロージャ）。"),
                N("case sum", "case も値を返す式。"),
                N("when 1..5", "1..5 === sum の呼び出しになる。"),
            ],
            "ブロックは別の命令列としてコンパイルされ、外側の変数には「1 段外の局所変数」として触る。",
            RbRef + "syntax/control_expressions_rdoc.html",
            """
            【図解】

            ① (1..5).each do … end は、Range のオブジェクトに each を送る命令（send）で、ブロックの命令列を渡す。
            ② ブロックの中から外の sum に触るときは、getlocal / setlocal に「何段外か」（level 1）を付けて読む。
            ③ case / when は、各 when の値の === を順に呼ぶ命令列になる（整数や記号だけなら、表で一気に分岐する特化命令 opt_case_dispatch も使われる）。
            """);

        yield return L("ruby", LessonTopic.Functions, "メソッド・キーワード引数・ラムダ",
            """
            def square(x)
              x * x                    # 最後に評価した値が戻り値
            end

            def greet(name, greeting: "こんにちは")   # キーワード引数
              "#{greeting}、#{name}"
            end

            twice = ->(n) { n * 2 }   # ラムダ
            puts square(4), greet("Ruby"), twice.call(21)
            puts [1, 2, 3].map { |n| square(n) }.sum
            """,
            [
                "def ～ end でメソッドを定義する。最後に評価した値が戻り値（return は省略できる）。",
                "greeting: \"こんにちは\" は既定値つきのキーワード引数。呼び出しで greeting: \"…\" と名前で渡す。",
                "->(n) { … } はラムダ（関数オブジェクト）。.call で呼ぶ。",
            ],
            [
                N("def square(x)", "メソッドの定義も「実行される文」。実行されたときにメソッドが登録される。"),
                N("greeting:", "キーワード引数。"),
                N("->(n)", "ラムダは Proc のオブジェクト。"),
                N("map { |n| square(n) }", "{ } のブロックを map に渡す。"),
            ],
            "メソッドの本体は別の命令列になり、定義の文を実行したときにクラス（ここでは Object）に登録される。",
            RbRef + "syntax/methods_rdoc.html",
            """
            【図解】

            ① def square は、メソッドの本体の命令列を作り、実行時に definemethod 命令で Object に登録する。
            ② 呼び出し square(4) は、メソッドを探してから呼ぶ。探した結果は呼び出し場所ごとのキャッシュに保存され、2 回目からは速い。
            ③ ラムダとブロックは、どちらも外側の局所変数を覚えたクロージャ。
            """);

        yield return L("ruby", LessonTopic.Types, "class・インスタンス変数・attr_reader",
            """
            class Account
              attr_reader :owner, :balance        # 読み取り用のメソッドを自動で作る

              def initialize(owner)
                @owner = owner                    # @ で始まるのはインスタンス変数
                @balance = 0
              end

              def deposit(amount)
                raise ArgumentError, "金額は正の数" unless amount.positive?
                @balance += amount
                self
              end

              def to_s = "#{owner}: #{balance}"   # 1 行のメソッド定義（Ruby 3.0）
            end

            puts Account.new("佐藤").deposit(1000)
            """,
            [
                "class ～ end でクラスを定義する。initialize がコンストラクター（new で呼ばれる）。",
                "@ で始まる変数はインスタンス変数。外からは直接読めないので、attr_reader で読み取り用のメソッドを作る。",
                "def 名前 = 式 は、1 行で書けるメソッド定義（エンドレスメソッド）。",
            ],
            [
                N("attr_reader", "attr_reader は「メソッドを作るメソッド」。クラスの定義の実行中に呼ばれる。"),
                N("def initialize", "Account.new で呼ばれる初期化のメソッド。"),
                N("@owner = owner", "インスタンス変数への代入（setinstancevariable）。"),
                N("raise ArgumentError", "例外を発生させる。unless は「でなければ」。"),
                N("def to_s =", "エンドレスメソッド。end が要らない。"),
            ],
            "class 文の本体も命令列として実行され、その中で attr_reader や def が順に実行されてメソッドが登録される。",
            RbRef + "syntax/modules_and_classes_rdoc.html",
            """
            【図解】

            ① class Account は、クラスを作る（または開く）命令と、本体の命令列の実行になる。
            ② 本体の実行中に attr_reader（Module のメソッド）が呼ばれ、owner・balance のメソッドが作られる。
            ③ インスタンス変数は getinstancevariable / setinstancevariable 命令で読み書きされる（オブジェクトの「形」ごとのキャッシュで速くなる）。
            ④ puts は to_s を呼んで文字列にする。
            """);

        yield return L("ruby", LessonTopic.Special, "オープンクラスと yield",
            """
            class Integer                  # 既存のクラスにメソッドを足せる（オープンクラス）
              def double = self * 2
            end

            def repeat(times)
              times.times { |i| yield i }  # 呼び出し側のブロックを実行する
            end

            repeat(3) { |i| puts "#{i} 回目" }
            puts 21.double
            puts [3, 1, 2].sort.map(&:double).inspect
            """,
            [
                "Ruby のクラスは「開いて」いて、標準のクラス（Integer など）にも後からメソッドを足せる。",
                "yield は、メソッドに渡されたブロックを呼び出す。",
                "&:double は「各要素の double メソッドを呼ぶブロック」の短い書き方。",
            ],
            [
                N("class Integer", "既存の Integer クラスを開いて、メソッドを足す。"),
                N("def double", "すべての整数で 21.double のように使える。"),
                N("yield i", "呼び出し側から渡されたブロックに i を渡して実行する（invokeblock 命令）。"),
                N("map(&:double)", "記号 :double を to_proc でブロックに変えて渡す。"),
            ],
            "メソッドの探索は実行時に行われるので、後から足したメソッドもすぐに使える（代わりに、メソッドの探索結果のキャッシュは無効化される）。",
            RbRef + "syntax/calling_methods_rdoc.html",
            """
            【図解】

            ① class Integer は新しいクラスを作らず、既存の Integer を開く。def double で Integer にメソッドが登録される。
            ② メソッドの定義が増えると、それまでの探索結果のキャッシュは無効になり、次の呼び出しで探し直す。
            ③ yield は invokeblock 命令になり、呼び出し側のブロック（別の命令列）を実行する。
            ④ YJIT を有効にした場合、よく呼ばれる 21.double などは機械語に変換される。
            """);
    }

    // ───────────────────────── PHP ─────────────────────────
    private static IEnumerable<Lesson> Php()
    {
        yield return L("php", LessonTopic.Hello, "<?php と echo",
            """
            <?php
            // <?php から後が PHP のコード
            echo "こんにちは、PHP\n";
            echo "1 + 2 = " . (1 + 2) . "\n";
            """,
            [
                "<?php から後が PHP のコード。それより前の文字は、そのまま出力される（HTML に埋め込むため）。",
                "echo は言語構文（関数ではない）。. は文字列の連結。",
                "文の終わりには ; が必要。",
            ],
            [
                N("<?php", "PHP モードの開始。字句解析では T_OPEN_TAG というトークンになる。"),
                N("// <?php", "コメント。"),
                N("echo \"こんにちは", "ECHO 命令になる。"),
                N("(1 + 2)", "\"1 + 2 = \" . (1 + 2) . \"\\n\" は、すべて定数なのでコンパイル時に 1 つの文字列にまとめられる。"),
            ],
            "［生成物］の opcode で、echo が ECHO 命令に、文字列の連結が CONCAT（またはコンパイル時の連結）になることを確かめる（実行環境が無ければ［⑧ 実行環境］で PHP を作成する）。",
            PhpRef + "language.basic-syntax.phptags.php",
            """
            【図解（公式資料に沿った説明）。［⑧ 実行環境］で PHP を作成すると、本物の opcode も見られます】

            ① 字句解析: <?php が T_OPEN_TAG、echo が T_ECHO、"…" が T_CONSTANT_ENCAPSED_STRING などに分かれる（token_get_all() で同じ結果が見られる）。
            ② 構文解析: AST（抽象構文木）になる（PHP 7 から）。
            ③ コンパイル: AST を opcode の配列（op_array）にする。
                 ECHO 'こんにちは、PHP\n'
                 ECHO '1 + 2 = 3\n'      ← 定数の計算と連結はコンパイル時に済む
                 RETURN 1
            ④ OPcache: 有効なら、opcode を共有メモリに保存し、次のリクエストではコンパイルを省く。
            """);

        yield return L("php", LessonTopic.Variables, "$変数・定数・strict_types",
            """
            <?php
            declare(strict_types=1);          // 型宣言の検査を厳密にする

            const TAX = 10;
            $count = 3;                       // 変数は $ で始まり、宣言は不要
            $price = 120.5;
            $name = "りんご";
            $total = $price * $count * (100 + TAX) / 100;
            echo "{$name} を {$count} 個: {$total} 円\n";   // " " の中は変数を展開する
            var_dump($count, $total);
            """,
            [
                "変数は $ で始まる。宣言は不要で、型は値のほうが持つ。",
                "const で定数を作る（$ は付けない）。",
                "declare(strict_types=1) は、そのファイルの関数呼び出しで、型宣言に合わない値を自動変換せずにエラーにする。",
            ],
            [
                N("declare(strict_types=1)", "ファイルの先頭に書く。そのファイルからの呼び出しに効く。"),
                N("const TAX", "コンパイル時の定数。"),
                N("$count = 3", "関数の局所変数（この場合はファイルの最上位）は、opcode の中では番号付きの CV（コンパイル済み変数）になる。"),
                N("\"{$name}", "\" \" の中の変数の展開は、連結（ROPE_INIT・ROPE_ADD など）の命令になる。"),
                N("var_dump", "値と型を表示する関数（int(3)・float(361.5) など）。"),
            ],
            "opcode では、$count などの変数は CV0($count) のような番号付きの「コンパイル済み変数」として扱われる。",
            PhpRef + "language.variables.basics.php",
            """
            【図解】

            ① コンパイル時に、このファイルで使う変数 $count・$price・$name・$total に番号（CV0〜CV3）が振られる。
            ② 代入は ASSIGN CV0($count) 3 のような命令になる。
            ③ 掛け算・割り算は MUL・DIV の命令。(100 + TAX) は、TAX が同じファイルの const ならコンパイル時に 110 になることがある。
            ④ " " の展開は ROPE_INIT・ROPE_ADD・ROPE_END（文字列を効率よくつなぐ命令）になる。
            """);

        yield return L("php", LessonTopic.Control, "for・if・match 式",
            """
            <?php
            $sum = 0;
            for ($i = 1; $i <= 5; $i++) {
                if ($i % 2 === 0) {
                    continue;
                }
                $sum += $i;
            }
            echo $sum, "\n";

            echo match (true) {               // match 式（PHP 8.0）は厳密比較（===）
                $sum > 5 => "5 より大きい\n",
                default => "5 以下\n",
            };
            """,
            [
                "for・if は C と同じ書き方。=== は型も含めて等しいかを比べる（== は型を変換してから比べる）。",
                "match 式（PHP 8.0）は値を返し、=== で比較する。どれにも当たらないと UnhandledMatchError。",
                "echo はカンマで区切って複数の値を出力できる。",
            ],
            [
                N("for ($i = 1", "for は、条件の比較（IS_SMALLER_OR_EQUAL）と条件付きジャンプ（JMPNZ など）の命令になる。"),
                N("$i % 2 === 0", "MOD と IS_IDENTICAL の命令。"),
                N("continue;", "continue は $i++ の場所へ飛ぶ JMP になる。"),
                N("match (true)", "match(true) は、各条件を順に === true と比べる書き方。"),
            ],
            "opcode では、ループは JMP（無条件ジャンプ）と JMPZ / JMPNZ（条件付きジャンプ）で表される。",
            PhpRef + "control-structures.match.php",
            """
            【図解】

            ① for は、初期化 → JMP（条件へ） → 本体 → 更新（PRE_INC） → 条件（IS_SMALLER_OR_EQUAL） → JMPNZ（本体へ戻る）の並びになる。
            ② match は MATCH 命令（値ごとの飛び先の表）か、比較とジャンプの並びになる。どれにも当たらない場合は MATCH_ERROR。
            ③ OPcache の最適化を有効にすると、不要なジャンプの削除などが行われる（opt_debug_level=0x20000 で最適化後を表示）。
            """);

        yield return L("php", LessonTopic.Functions, "型宣言・既定値・アロー関数・名前付き引数",
            """
            <?php
            declare(strict_types=1);

            function square(int $x): int
            {
                return $x * $x;
            }

            function greet(string $name, string $greeting = "こんにちは"): string
            {
                return "{$greeting}、{$name}";
            }

            $twice = fn(int $n): int => $n * 2;   // アロー関数（PHP 7.4）
            echo square(4), " ", greet(name: "PHP"), " ", $twice(21), "\n";   // 名前付き引数（PHP 8.0）
            """,
            [
                "引数と戻り値に型を宣言できる。strict_types=1 なら、型が合わない値を渡すと TypeError。",
                "fn(…) => 式 はアロー関数。外側の変数を自動で取り込む。",
                "名前付き引数（name: \"PHP\"）で、引数を名前で渡せる（PHP 8.0）。",
            ],
            [
                N("function square", "関数ごとに別の op_array（opcode の配列）ができる。"),
                N("string $greeting = \"こんにちは\"", "既定値つきの引数（RECV_INIT 命令）。"),
                N("fn(int $n)", "アロー関数はクロージャのオブジェクト（Closure）になる。"),
                N("greet(name: \"PHP\")", "名前付き引数の呼び出し。"),
            ],
            "ユーザー定義の関数の呼び出しは、INIT_FCALL（呼び出しの準備）・SEND_VAL（引数を渡す）・DO_UCALL（呼び出し）の命令になる。",
            PhpRef + "functions.arguments.php",
            """
            【図解】

            ① square・greet は、それぞれ別の op_array にコンパイルされる。引数は RECV / RECV_INIT 命令で受け取る。
            ② 呼び出し square(4) は INIT_FCALL → SEND_VAL 4 → DO_UCALL の並びになる（組み込み関数なら DO_ICALL）。
            ③ strict_types=1 なので、引数の型の検査で int 以外は TypeError になる。
            ④ アロー関数は DECLARE_LAMBDA_FUNCTION で Closure のオブジェクトを作り、外側の変数を値として取り込む。
            """);

        yield return L("php", LessonTopic.Types, "interface・class・enum",
            """
            <?php
            interface Shape
            {
                public function area(): float;
            }

            final class Circle implements Shape
            {
                public function __construct(private readonly float $radius) {}   // コンストラクターのプロモーション

                public function area(): float
                {
                    return M_PI * $this->radius ** 2;
                }
            }

            enum Size: string                  // 列挙型（PHP 8.1）
            {
                case Small = 'S';
                case Large = 'L';
            }

            echo (new Circle(1.0))->area(), " ", Size::Large->value, "\n";
            """,
            [
                "interface・class・implements は Java に近い書き方。final を付けたクラスは継承できない。",
                "コンストラクターの引数に private readonly を付けると、プロパティの宣言と代入をまとめて書ける（PHP 8.0 / 8.1）。",
                "enum（PHP 8.1）は列挙型。値を持つ enum（Backed Enum）は ->value で値を取り出せる。",
            ],
            [
                N("interface Shape", "インターフェースの宣言。"),
                N("final class Circle", "クラスの宣言。コンパイル時（またはファイルの読み込み時）に登録される。"),
                N("private readonly float $radius", "コンストラクターのプロモーション。readonly は一度だけ代入できるプロパティ。"),
                N("enum Size", "列挙型。case ごとにオブジェクトが 1 つだけ作られる。"),
                N("Size::Large->value", "Backed Enum の値（'L'）。"),
            ],
            "クラスのメソッドも、それぞれ別の op_array にコンパイルされる。",
            PhpRef + "language.enumerations.php",
            """
            【図解】

            ① クラス・インターフェース・enum の宣言は、コンパイル時にクラスの表に登録される（条件の中などにある場合は実行時の DECLARE_CLASS 命令）。
            ② プロモーションされた引数は、コンストラクターの中の「プロパティへの代入」としてコンパイルされる。
            ③ $this->radius は FETCH_OBJ_R 命令で読む。** は POW 命令。
            ④ enum の case は、enum クラスの定数のように扱われ、最初に使われたときにオブジェクトが作られる。
            """);

        yield return L("php", LessonTopic.Special, "順序付きの連想配列とジェネレーター",
            """
            <?php
            // PHP の配列は「順序付きの連想配列」。リストも辞書も同じ型
            $prices = ['りんご' => 120, 'みかん' => 80, 'ぶどう' => 300];
            $prices['もも'] = 250;
            arsort($prices);                   // 値の大きい順に並べ替え（キーは保つ）

            function evens(int $max): Generator
            {
                for ($i = 0; $i <= $max; $i += 2) {
                    yield $i;                  // ジェネレーター
                }
            }

            foreach ($prices as $name => $price) {
                echo "{$name}: {$price}\n";
            }
            echo implode(',', iterator_to_array(evens(6))), "\n";
            """,
            [
                "PHP の配列は 1 つの型で、リスト（0, 1, 2 …の添字）にも連想配列（文字列のキー）にもなる。入れた順番を覚えている。",
                "配列は値として扱われ、代入するとコピーされる（実際には書き込むまでコピーを遅らせる＝コピーオンライト）。",
                "yield を含む関数はジェネレーターになり、foreach で 1 つずつ値を取り出せる。",
            ],
            [
                N("$prices = [", "連想配列のリテラル。定数だけの配列は、コンパイル時に完成した配列として用意される。"),
                N("$prices['もも']", "キーを指定して追加する（ASSIGN_DIM 命令）。"),
                N("arsort($prices)", "値で並べ替える。引数は参照渡しなので、元の配列が並べ替わる。"),
                N("yield $i", "GENERATOR_CREATE で始まり、YIELD で値を返して一時停止する。"),
                N("foreach ($prices", "FE_RESET_R・FE_FETCH_R の命令で 1 つずつ取り出す。"),
            ],
            "PHP の配列（内部では HashTable）は、キーの順番を保つハッシュ表。添字だけのリストは、より小さい「packed array」の形で持たれる。",
            PhpRef + "language.types.array.php",
            """
            【図解】

            ① [ 'りんご' => 120, … ] は定数だけの配列なので、コンパイル時に完成した配列が定数として用意される。
            ② $prices['もも'] = 250 で書き込むとき、配列がほかと共有されていれば、ここで初めてコピーされる（コピーオンライト）。
            ③ evens は、呼ばれると GENERATOR_CREATE でジェネレーターのオブジェクトを返し、本体は foreach で値を取り出すたびに少しずつ進む。
            ④ foreach は FE_RESET_R（反復の準備）と FE_FETCH_R（次の要素）の命令になる。
            """);
    }
}
