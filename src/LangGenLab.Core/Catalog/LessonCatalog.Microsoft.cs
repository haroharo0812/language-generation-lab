using LangGenLab.Core.Models;

namespace LangGenLab.Core.Catalog;

public static partial class LessonCatalog
{
    private const string CsRef = "https://learn.microsoft.com/dotnet/csharp/";
    private const string VbRef = "https://learn.microsoft.com/dotnet/visual-basic/";
    private const string FsRef = "https://learn.microsoft.com/dotnet/fsharp/";
    private const string TsRef = "https://www.typescriptlang.org/docs/handbook/";
    private const string PsRef = "https://learn.microsoft.com/powershell/module/microsoft.powershell.core/about/";

    // ───────────────────────── C# ─────────────────────────
    private static IEnumerable<Lesson> CSharp()
    {
        yield return L("csharp", LessonTopic.Hello, "最上位レベルのステートメント",
            """
            // 最上位レベルのステートメント（C# 9 以降）: class も Main も書かない
            using System;

            Console.WriteLine("こんにちは、C#");
            Console.WriteLine($"1 + 2 = {1 + 2}");
            """,
            [
                "最上位レベルのステートメントは、プロジェクトの中の 1 つのファイルにだけ書ける。",
                "コンパイラーが Program クラスと入口のメソッド（<Main>$）を自動で作る。書いた文はその中身になる。",
                "$\"…{式}…\" は補間文字列。{ } の中の式を評価して文字列に埋め込む。",
            ],
            [
                N("// 最上位", "コメントは字句解析で「トリビア」として残るが、IL には何も出ない。"),
                N("using System;", "using ディレクティブは名前の省略を許すだけ。IL には型の完全な名前（System.Console）が書かれる。"),
                N("こんにちは", "文字列は ldstr で積み、call で System.Console::WriteLine(string) を呼ぶ。どのオーバーロードを呼ぶかは意味解析で決まる。"),
                N("1 + 2", "1 + 2 は定数なので、コンパイル時に 3 に計算される（定数畳み込み）。IL には 1 と 2 の足し算は出てこない。"),
            ],
            "［メタデータ］に Program クラスと <Main>$ メソッドがあること、［IL］で ldstr の直後に call System.Console::WriteLine が来ること、1 + 2 が ldc.i4.3（3 を積む命令）になっていることを確かめる。",
            CsRef + "fundamentals/program-structure/top-level-statements");

        yield return L("csharp", LessonTopic.Variables, "型・var・定数",
            """
            int count = 3;             // 型を明示する
            var price = 120.5;         // 右辺から double と推論する
            var name = "りんご";        // string と推論する
            const int Tax = 10;        // 定数は使う場所に値が埋め込まれる
            decimal total = (decimal)price * count * (100 + Tax) / 100;
            Console.WriteLine($"{name} を {count} 個: {total} 円");
            """,
            [
                "var は「型を書かなくてよい」だけで、型は右辺からコンパイル時に決まる（動的型付けではない）。",
                "const は値がコンパイル時に決まる定数。局所変数にはならず、使った場所に値が直接入る。",
                "decimal は 10 進の小数。double のような CPU の命令ではなく、System.Decimal の演算子メソッドで計算される。",
            ],
            [
                N("int count", "int は System.Int32 の別名。IL の .locals に int32 として並ぶ。"),
                N("var price", "120.5 は double のリテラルなので、price の型は double（IL では float64）。［意味解析］に「var / 型推論で決まった」と出る。"),
                N("const int Tax", "const は局所変数を作らない。.locals に Tax が無いことを確かめる。"),
                N("decimal total", "(100 + Tax) は定数どうしなので 110 に畳み込まれる。decimal の掛け算・割り算は op_Multiply・op_Division の呼び出しになる。"),
                N("Console.WriteLine", "補間文字列は DefaultInterpolatedStringHandler を使う形に下げられる（Lowering）。"),
            ],
            "［IL］の .locals に int32・float64・string・decimal が並び、Tax が無いこと。ldc.i4.s 110 があること。System.Decimal::op_Multiply の call があること。",
            CsRef + "language-reference/statements/declarations");

        yield return L("csharp", LessonTopic.Control, "for・if・foreach",
            """
            int sum = 0;
            for (int i = 1; i <= 5; i++)
            {
                if (i % 2 == 0)
                {
                    continue;
                }
                sum += i;
            }
            Console.WriteLine(sum);

            foreach (var c in "ABC")
            {
                Console.Write(c);
            }
            """,
            [
                "for は「初期化; 条件; 更新」。IL では条件判定の場所へ飛ぶ分岐命令（br）と、条件が成り立てば戻る分岐命令でできている。",
                "continue は「更新の部分へ飛ぶ」分岐命令になる。",
                "foreach は列挙のパターンを使う文。文字列に対しては、コンパイラーが添字のループ（Length と [i]）に書き換える。",
            ],
            [
                N("for (int i", "IL ではまず条件の場所へ br で飛び、条件が成り立てばループの本体へ戻る形になる。"),
                N("i % 2 == 0", "% は rem 命令。比較の結果で分岐する（Debug では一度 bool に入れてから brfalse）。"),
                N("continue;", "continue は「i++ の場所へ飛ぶ」br 命令になる。"),
                N("sum += i", "sum += i は ldloc・ldloc・add・stloc の 4 命令。"),
                N("foreach", "文字列の foreach は、get_Length と get_Chars（[i]）を使うループに書き換えられる（Lowering）。GetEnumerator は呼ばれない。"),
            ],
            "［IL］の br・blt / ble などの分岐命令と IL_ の飛び先、foreach の部分で System.String::get_Chars と get_Length が呼ばれていることを確かめる。［対応図］で 1 行が複数の IL 命令になる様子を見る。",
            CsRef + "language-reference/statements/iteration-statements");

        yield return L("csharp", LessonTopic.Functions, "メソッド・params・ローカル関数",
            """
            static int Square(int x) => x * x;

            static int Sum(params int[] values)
            {
                int total = 0;
                foreach (var v in values) total += Square(v);
                return total;
            }

            Console.WriteLine(Sum(1, 2, 3));
            """,
            [
                "最上位レベルのステートメントの中に書いたメソッドは「ローカル関数」になる。static を付けると外の変数を取り込めない。",
                "=> の後に式を書く「式形式のメンバー」は、return 文 1 つと同じ。",
                "params は呼び出し側の Sum(1, 2, 3) を、配列を作って渡す形にコンパイラーが書き換える。",
            ],
            [
                N("static int Square", "ローカル関数は、コンパイラーが名前を付けた static メソッド（<<Main>$>g__Square|0_0 のような名前）になる。"),
                N("params int[]", "params の引数は普通の int[]。ParamArrayAttribute が付くだけ。"),
                N("foreach (var v", "配列の foreach は、ldlen で長さを取り、ldelem で要素を読むループになる。"),
                N("Sum(1, 2, 3)", "呼び出し側で newarr（配列の作成）と stelem（要素の代入）が 3 回出てから call する。"),
            ],
            "［メタデータ］でローカル関数がコンパイラーの付けた名前の static メソッドになっていること、［IL］で Sum の呼び出しの前に newarr が出ることを確かめる。",
            CsRef + "programming-guide/classes-and-structs/local-functions");

        yield return L("csharp", LessonTopic.Types, "record（値の等価性を持つ型）",
            """
            var p = new Point(3, 4);
            Console.WriteLine(p);
            Console.WriteLine(p.Length());
            var q = p with { X = 0 };
            Console.WriteLine(q == p);

            record Point(int X, int Y)
            {
                public double Length() => Math.Sqrt(X * X + Y * Y);
            }
            """,
            [
                "record は「中身が同じなら等しい」型。プロパティ・コンストラクター・Equals・GetHashCode・ToString・with 用の複製メソッドをコンパイラーが作る。",
                "最上位レベルのステートメントの後ろに型の宣言を書く（順番の決まり）。",
                "with 式は元の値を複製してから、指定したプロパティだけを書き換える（元の値は変わらない）。",
            ],
            [
                N("new Point(3, 4)", "newobj でコンストラクターを呼んでオブジェクトを作る。"),
                N("Console.WriteLine(p);", "record の ToString は自動生成。中で PrintMembers を呼び「Point { X = 3, Y = 4 }」を作る。"),
                N("p with", "with は <Clone>$ メソッド（コンパイラーが生成）を呼んでから、set_X を呼ぶ形になる。"),
                N("q == p", "== は自動生成された op_Equality の呼び出しになる。"),
                N("record Point", "1 行の宣言から、プロパティ・コンストラクター・Deconstruct などがまとめて生成される。"),
            ],
            "［メタデータ］の Point に、書いていないメソッド（Equals・GetHashCode・ToString・PrintMembers・<Clone>$・Deconstruct・op_Equality）が並ぶことを確かめる。［実行結果］で ToString の形を見る。",
            CsRef + "language-reference/builtin-types/record");

        yield return L("csharp", LessonTopic.Special, "async / await は状態機械になる",
            """
            using System.Threading.Tasks;

            int result = await AddLaterAsync(2, 3);
            Console.WriteLine(result);

            static async Task<int> AddLaterAsync(int a, int b)
            {
                await Task.Delay(10);
                return a + b;
            }
            """,
            [
                "async メソッドは、コンパイラーが「状態機械」の型に書き換える。await のたびに状態を保存して一度戻り、完了したら続きから再開する。",
                "最上位レベルのステートメントに await があると、入口のメソッドは Task を返す形になる。",
                "引数や局所変数は、再開のために状態機械のフィールドに移される。",
            ],
            [
                N("await AddLaterAsync", "最上位の await のために、入口のメソッド自体も状態機械になる。"),
                N("static async Task<int>", "このメソッドの本体は、コンパイラーが作る型（名前に AddLaterAsync と d を含む）の MoveNext メソッドに移る。元のメソッドには状態機械を作って開始するコードだけが残る。"),
                N("await Task.Delay", "await は GetAwaiter・IsCompleted の確認・AwaitUnsafeOnCompleted（未完了なら登録して戻る）に展開される。"),
                N("return a + b", "return は AsyncTaskMethodBuilder の SetResult の呼び出しになる。"),
            ],
            "［メタデータ］に、コンパイラーが作った状態機械の型（<<<Main>$>g__AddLaterAsync|0_0>d）があり、引数 a・b と状態 <>1__state がフィールドになっていることを確かめる。［IL］の MoveNext は、最初に <>1__state を読んで「続きの場所」へ分岐する。Debug ではクラス、最適化あり（Release）では構造体になる。",
            CsRef + "asynchronous-programming/");
    }

    // ───────────────────────── Visual Basic ─────────────────────────
    private static IEnumerable<Lesson> VisualBasic()
    {
        yield return L("vb", LessonTopic.Hello, "Module と Sub Main",
            """
            Module Program
                Sub Main()
                    Console.WriteLine("こんにちは、Visual Basic")
                    Dim message As String = "1 + 2 = " & (1 + 2)
                    Console.WriteLine(message)
                End Sub
            End Module
            """,
            [
                "Module は「全部が共有（static）のクラス」。IL では普通のクラスに StandardModule 属性が付いたものになる。",
                "行の終わりが文の終わり。ブロックは Sub ～ End Sub のように開始と End の組で書く。",
                "& は文字列の連結。数値も文字列に変えてつなぐ（Option Strict On でも & は許される）。",
            ],
            [
                N("Module Program", "Module はインスタンスを作れないクラスになり、中のメソッドは static になる。"),
                N("Sub Main()", "Sub Main が入口のメソッド（エントリポイント）になる。"),
                N("こんにちは", "ldstr で文字列を積み、call で System.Console::WriteLine を呼ぶ。C# と同じ IL になる。"),
                N("Dim message", "(1 + 2) はコンパイル時に 3 になるが、& の連結は実行時に行われる。3 を Conversions.ToString で文字列にしてから String.Concat でつなぐ。"),
                N("End Module", "End Module で Module のブロックが閉じる。"),
            ],
            "［メタデータ］で Program が static メソッドだけのクラスになっていること（コンストラクターも無い）、［IL］で ldc.i4.3 の後に Microsoft.VisualBasic.CompilerServices.Conversions::ToString と String::Concat が呼ばれていることを確かめる。C# の補間文字列とは別の方法で文字列を作っている。",
            VbRef + "language-reference/statements/module-statement");

        yield return L("vb", LessonTopic.Variables, "Dim・型推論・Const",
            """
            Module Program
                Sub Main()
                    Dim count As Integer = 3
                    Dim price = 120.5          ' Option Infer On なので Double と推論する
                    Dim name = "りんご"
                    Const Tax As Integer = 10
                    Dim total As Decimal = CDec(price) * count * (100 + Tax) / 100
                    Console.WriteLine($"{name} を {count} 個: {total} 円")
                End Sub
            End Module
            """,
            [
                "Dim で変数を宣言する。As で型を書くか、Option Infer On なら右辺から推論させる。",
                "このアプリは Option Strict On でコンパイルする。暗黙の縮小変換（Double → Integer など）はエラーになる。",
                "CDec などの変換関数は、コンパイラーが IL の変換命令や Decimal の変換メソッドの呼び出しにする。",
            ],
            [
                N("Dim count", "Integer は System.Int32。IL の .locals に int32 で並ぶ。"),
                N("Dim price", "' から行末まではコメント。120.5 は Double のリテラルなので、price は Double（float64）になる。"),
                N("Const Tax", "Const は局所変数にならず、使う場所に 10 が埋め込まれる。"),
                N("CDec(price)", "CDec は Decimal への変換（newobj で Decimal を作る）。(100 + Tax) は 110 に畳み込まれる。Decimal の計算は Decimal.Multiply・Decimal.Divide の呼び出しになる。"),
                N("Console.WriteLine($", "VB にも $\"…\" の補間文字列がある（VB 14 から）。"),
            ],
            "［IL］の .locals（int32・float64・string・System.Decimal）に Tax が無いこと、ldc.i4.s 110、そして VB は C# と違い System.Decimal::Multiply / Divide（共有メソッド）を呼んでいることを確かめる。同じ CLR でも、言語ごとにコンパイラーの選ぶ IL が違う。",
            VbRef + "language-reference/statements/dim-statement");

        yield return L("vb", LessonTopic.Control, "For・If・Select Case",
            """
            Module Program
                Sub Main()
                    Dim sum As Integer = 0
                    For i As Integer = 1 To 5
                        If i Mod 2 = 0 Then
                            Continue For
                        End If
                        sum += i
                    Next
                    Console.WriteLine(sum)
                    Select Case sum
                        Case Is > 5
                            Console.WriteLine("5 より大きい")
                        Case Else
                            Console.WriteLine("5 以下")
                    End Select
                End Sub
            End Module
            """,
            [
                "For ～ To ～ Next は「上限を含む」繰り返し。上限の式はループの前に 1 回だけ評価される。",
                "If ～ Then ～ End If。Then の後に改行するとブロック、同じ行に文を書くと 1 行の If になる。",
                "Select Case は、条件の書き方（Is > 5・範囲 To・複数の値）を Case に並べられる。",
            ],
            [
                N("For i As Integer", "For はカウンター変数を進めて上限と比べる、分岐命令のループになる。"),
                N("i Mod 2 = 0", "Mod は IL の rem 命令。= は比較（代入ではない）。"),
                N("Continue For", "Continue For は「Next の場所へ飛ぶ」分岐命令になる。"),
                N("Select Case sum", "Select Case は比較と分岐の並びにコンパイルされる。"),
                N("Case Is > 5", "Case Is > 5 は sum > 5 の比較になる。"),
            ],
            "［IL］で For が分岐命令（bgt / ble など）のループになっていること、Select Case が比較と分岐の並びになっていることを確かめる。",
            VbRef + "language-reference/statements/for-next-statement");

        yield return L("vb", LessonTopic.Functions, "Function・Sub・ByRef",
            """
            Module Program
                Function Square(x As Integer) As Integer
                    Return x * x
                End Function

                Sub Show(ByVal label As String, ByRef counter As Integer)
                    counter += 1
                    Console.WriteLine($"{label}: {counter}")
                End Sub

                Sub Main()
                    Dim n As Integer = 0
                    Show("1 回目", n)
                    Show("2 回目", n)
                    Console.WriteLine(Square(n + 1))
                End Sub
            End Module
            """,
            [
                "Function は値を返す手続き、Sub は値を返さない手続き。",
                "ByVal は値のコピーを渡す（既定）。ByRef は変数そのものの場所（参照）を渡し、呼ばれた側の変更が呼び出し元に残る。",
                "ByRef の引数は、IL では「int32&」（参照）の型になる。",
            ],
            [
                N("Function Square", "Function は戻り値の型（As Integer）を持つ static メソッドになる。"),
                N("ByRef counter", "ByRef の引数の型は int32&。値ではなく変数の場所を受け取る。"),
                N("counter += 1", "参照の先を読む ldind.i4 と、書き込む stind.i4 の命令になる。"),
                N("Show(\"1 回目\", n)", "呼び出し側は ldloca（局所変数の場所）を渡す。値を渡す ldloc ではない。"),
                N("Square(n + 1)", "Square の戻り値をそのまま WriteLine に渡す。"),
            ],
            "［メタデータ］で Show の 2 つ目の引数が int32& になっていること、［IL］の呼び出し側で ldloca が使われていること、［実行結果］で n が 2 まで増えることを確かめる。",
            VbRef + "programming-guide/language-features/procedures/passing-arguments-by-value-and-by-reference");

        yield return L("vb", LessonTopic.Types, "Class・プロパティ・コンストラクター",
            """
            Public Class Account
                Public ReadOnly Property Owner As String
                Private _balance As Decimal

                Public Sub New(owner As String)
                    Me.Owner = owner
                End Sub

                Public Sub Deposit(amount As Decimal)
                    If amount <= 0 Then Throw New ArgumentException("金額は正の数")
                    _balance += amount
                End Sub

                Public ReadOnly Property Balance As Decimal
                    Get
                        Return _balance
                    End Get
                End Property
            End Class

            Module Program
                Sub Main()
                    Dim a As New Account("佐藤")
                    a.Deposit(1000D)
                    Console.WriteLine($"{a.Owner}: {a.Balance}")
                End Sub
            End Module
            """,
            [
                "Sub New がコンストラクター。Me は自分自身（C# の this）。",
                "自動実装のプロパティ（Property Owner As String）は、コンパイラーが隠しフィールド（_Owner）と get メソッドを作る。",
                "Get ～ End Get を書いたプロパティは、get_Balance というメソッドになる。",
            ],
            [
                N("ReadOnly Property Owner", "自動実装のプロパティ。隠しフィールド _Owner と get_Owner が生成される。"),
                N("Public Sub New", "Sub New は .ctor（コンストラクター）になる。"),
                N("Throw New", "1 行の If。Throw は newobj で例外を作り、throw 命令で投げる。"),
                N("Get", "Get ブロックは get_Balance メソッドの本体になる。"),
                N("Dim a As New", "As New は宣言と newobj を 1 行で書く書き方。"),
            ],
            "［メタデータ］の Account に .field _Owner・_balance と、.ctor・get_Owner・get_Balance・Deposit が並ぶことを確かめる。",
            VbRef + "programming-guide/language-features/objects-and-classes/");

        yield return L("vb", LessonTopic.Special, "クエリ式（LINQ）",
            """
            Module Program
                Sub Main()
                    Dim scores = {72, 95, 58, 88}
                    Dim passed = From s In scores
                                 Where s >= 60
                                 Order By s Descending
                                 Select s
                    For Each s In passed
                        Console.WriteLine(s)
                    Next
                End Sub
            End Module
            """,
            [
                "From ～ Where ～ Select のクエリ式は、コンパイラーが Enumerable.Where・OrderByDescending などのメソッド呼び出しとラムダに書き換える。",
                "クエリ式の途中の改行は、暗黙の行継続として許される。",
                "クエリは「書いた時点」では実行されず、For Each で取り出すときに実行される（遅延実行）。",
            ],
            [
                N("{72, 95, 58, 88}", "配列リテラル。newarr と、要素をまとめて初期化する命令になる。"),
                N("From s In scores", "クエリ式の始まり。ここから Select までが 1 つの式。"),
                N("Where s >= 60", "Where の条件は、コンパイラーが作るラムダ（_Lambda$__ のようなメソッド）になり、Enumerable.Where に渡される。"),
                N("Order By s Descending", "Enumerable.OrderByDescending の呼び出しになる。"),
                N("For Each s In passed", "ここで初めてクエリが実行される（GetEnumerator・MoveNext・Current）。"),
            ],
            "［IL］で System.Linq.Enumerable::Where や OrderByDescending の呼び出しがあり、［メタデータ］にコンパイラーが作ったラムダ用のクラス（_Closure$__）があることを確かめる。",
            VbRef + "programming-guide/concepts/linq/");
    }

    // ───────────────────────── F# ─────────────────────────
    private static IEnumerable<Lesson> FSharp()
    {
        yield return L("fsharp", LessonTopic.Hello, "上から順に実行されるコード",
            """
            // F# はファイルの上から順に実行される（最後のファイルの最上位のコードが入口）
            printfn "こんにちは、F#"
            let message = sprintf "1 + 2 = %d" (1 + 2)
            printfn "%s" message
            """,
            [
                "[<EntryPoint>] を書かない場合、最後のファイルの最上位のコードが、そのままプログラムの入口になる。",
                "printfn・sprintf の書式（%d・%s）は型が検査される。%d に文字列を渡すとコンパイルエラー。",
                "関数の呼び出しは括弧ではなく空白で区切る（sprintf \"…\" (1 + 2)）。",
            ],
            [
                N("// F#", "コメント。字句解析で捨てられ、IL には出ない。"),
                N("printfn \"こんにちは", "printfn は FSharp.Core の関数。書式の文字列は PrintfFormat という型の値になる。"),
                N("let message", "最上位の let は、モジュールの static なプロパティ（裏でフィールド）になる。"),
                N("printfn \"%s\"", "%s には string の値だけを渡せる（型検査）。"),
            ],
            "［メタデータ］の <StartupCode$Program> 型に、最上位のコードを実行するメソッド（main@）ができていること、message がモジュールのプロパティになっていることを確かめる。",
            FsRef + "language-reference/functions/entry-point");

        yield return L("fsharp", LessonTopic.Variables, "let・型推論・mutable",
            """
            let count = 3                  // int と推論する。let は既定で不変
            let price = 120.5              // float（.NET の Double）
            let mutable total = 0.0        // 書き換えるなら mutable
            total <- price * float count   // 暗黙の型変換はしない。float で明示する
            printfn "合計 %.1f" total
            let name: string = "りんご"      // 型注釈を書くこともできる
            printfn "%s を %d 個" name count
            """,
            [
                "let で名前に値を結び付ける。既定では書き換えられない（不変）。",
                "書き換えたい値には mutable を付け、<- で代入する（= は比較）。",
                "F# は int と float を自動で変換しない。float count のように変換関数を明示する。",
            ],
            [
                N("let count", "count の型は int と推論される。"),
                N("let mutable total", "mutable の値は書き換え可能なフィールドになる。"),
                N("total <-", "<- が代入。float count は int → float の変換（IL の conv.r8）。"),
                N("let name: string", "型注釈は「: 型」と書く。"),
            ],
            "［IL］で float count が conv.r8（整数を 8 バイトの浮動小数に変換する命令）になっていることを確かめる。",
            FsRef + "language-reference/values/");

        yield return L("fsharp", LessonTopic.Control, "match・for・if",
            """
            let describe n =
                match n % 3, n % 5 with
                | 0, 0 -> "FizzBuzz"
                | 0, _ -> "Fizz"
                | _, 0 -> "Buzz"
                | _ -> string n

            for i in 1 .. 15 do
                printfn "%s" (describe i)

            let mutable sum = 0
            for i in 1 .. 5 do
                if i % 2 = 1 then sum <- sum + i
            printfn "奇数の合計 %d" sum
            """,
            [
                "match はパターンで分岐する式。すべての場合を書かないと警告（網羅性チェック）が出る。",
                "n % 3, n % 5 のように組（タプル）にして、2 つの値をまとめて照合できる。",
                "if は式。else の無い if は、値を返さない（unit）場合だけ書ける。",
            ],
            [
                N("match n % 3", "組のパターン照合。コンパイラーが比較と分岐の並びに変換する（組の値を実際に作らないことも多い）。"),
                N("| _ -> string n", "_ は「何にでも当てはまる」パターン。最後に置いて残りの場合を受ける。"),
                N("for i in 1 .. 15 do", "1 .. 15 の範囲の for は、単純なカウンターのループにコンパイルされる。"),
                N("if i % 2 = 1", "= は比較。代入は <-。"),
            ],
            "［IL］で describe が rem と分岐命令の並びになっていること、for が単純なループ（ブランチ命令）になっていることを確かめる。",
            FsRef + "language-reference/match-expressions");

        yield return L("fsharp", LessonTopic.Functions, "カリー化・部分適用・パイプライン",
            """
            let square x = x * x                      // int -> int と推論
            let add x y = x + y                       // カリー化: int -> int -> int
            let add10 = add 10                        // 部分適用で新しい関数を作る
            let result =
                [1; 2; 3]
                |> List.map square                    // パイプライン
                |> List.sum
            printfn "%d %d" (add10 5) result
            let rec factorial n = if n <= 1 then 1 else n * factorial (n - 1)
            printfn "%d" (factorial 5)
            """,
            [
                "F# の関数は「引数を 1 つずつ受け取る」形（カリー化）。add 10 のように一部だけ渡すと、残りを待つ関数になる（部分適用）。",
                "x |> f は f x と同じ。データの流れの順に書ける。",
                "自分を呼ぶ関数には rec を付ける。",
            ],
            [
                N("let square x", "引数が全部そろった呼び出しは、普通の static メソッドの呼び出しになる。"),
                N("let add10", "部分適用は、残りの引数を待つ関数オブジェクト（FSharpFunc を継承したクラス）になる。"),
                N("|> List.map square", "square を関数の値として渡すため、square を包む関数オブジェクトが作られる。"),
                N("let rec factorial", "rec は再帰の宣言。factorial は自分自身を呼ぶ static メソッドになる。"),
            ],
            "［メタデータ］にコンパイラーが作った関数オブジェクトのクラス（FSharpFunc を継承）があることと、［IL］で factorial が自分を call していることを確かめる。",
            FsRef + "language-reference/functions/");

        yield return L("fsharp", LessonTopic.Types, "レコードと判別共用体",
            """
            type Shape =
                | Circle of radius: float
                | Rect of width: float * height: float

            type Point = { X: int; Y: int }

            let area shape =
                match shape with
                | Circle r -> System.Math.PI * r * r
                | Rect (w, h) -> w * h

            let p = { X = 1; Y = 2 }
            let moved = { p with X = 10 }
            printfn "%A" moved
            printfn "%.2f" (area (Circle 1.0))
            printfn "%.2f" (area (Rect (2.0, 3.0)))
            """,
            [
                "判別共用体（| Circle | Rect）は「どれか 1 つ」の型。match で場合ごとに取り出す。",
                "レコード（{ X: int; Y: int }）は不変で、中身が同じなら等しい。{ p with X = 10 } で一部だけ変えた複製を作る。",
                "どちらも、等価性・比較・表示のメソッドをコンパイラーが自動で作る。",
            ],
            [
                N("type Shape", "判別共用体は、基底のクラス Shape と、場合ごとの入れ子のクラス（Circle・Rect）になる。"),
                N("type Point", "レコードは、プロパティとコンストラクターと Equals などを持つクラスになる。"),
                N("match shape with", "どの場合かを表す番号（Tag）を読んで分岐する。"),
                N("{ p with X = 10 }", "with は新しいレコードを作る（元の p は変わらない）。"),
            ],
            "［メタデータ］で Shape の中に Circle・Rect の入れ子の型と Tag があること、Point に Equals・CompareTo などが自動で並ぶことを確かめる。",
            FsRef + "language-reference/discriminated-unions");

        yield return L("fsharp", LessonTopic.Special, "単位（Units of Measure）と計算式",
            """
            [<Measure>] type m
            [<Measure>] type s

            let distance = 100.0<m>
            let time = 9.58<s>
            let speed = distance / time            // float<m/s> と推論する
            printfn "%.2f m/s" (float speed)
            // let wrong = distance + time         // ← 単位が違うのでコンパイルエラー（FS0001）

            let squares = seq { for i in 1 .. 5 -> i * i }   // 計算式（遅延シーケンス）
            printfn "%A" (List.ofSeq squares)
            """,
            [
                "単位（<m>・<s>）は型検査だけで使われ、IL には残らない。実行時はただの float（float64）。",
                "単位の違う値を足すと、型エラー（FS0001）になる。コメントを外して確かめられる。",
                "seq { … } は計算式。要素を必要になったときに 1 つずつ作る（遅延評価）。",
            ],
            [
                N("[<Measure>] type m", "単位の型。実行時の実体は持たない。"),
                N("let speed", "割り算の結果の単位 m/s も推論される。"),
                N("(float speed)", "float で単位を外して、ただの数として表示する。"),
                N("// let wrong", "この行のコメントを外して生成すると、型の誤りとして止まる。"),
                N("seq {", "seq 式は、状態を持つ列挙用のクラス（状態機械）にコンパイルされる。"),
            ],
            "［IL］で distance・time・speed が float64 として扱われ、計算に単位の情報が使われていないこと（値の単位は型検査だけで消える）を確かめる。単位の宣言 m・s 自体は［メタデータ］に空のクラスとして残る。seq 式は GeneratedSequenceBase を継承したクラス（squares@10 など）になり、pc フィールドで「どこまで進んだか」を覚える。",
            FsRef + "language-reference/units-of-measure");
    }

    // ───────────────────────── TypeScript ─────────────────────────
    private static IEnumerable<Lesson> TypeScript()
    {
        yield return L("typescript", LessonTopic.Hello, "型注釈は JavaScript で消える",
            """
            // TypeScript はコンパイルで JavaScript になり、JavaScript エンジンが実行する
            const greeting: string = "こんにちは、TypeScript";
            console.log(greeting);
            console.log(`1 + 2 = ${1 + 2}`);
            """,
            [
                "TypeScript のコードは、型の部分を取り除けば JavaScript になるように作られている。",
                "コンパイラー（tsc）は型を検査したあと、型注釈（: string）を消して JavaScript を出す。",
                "`…${式}…` はテンプレートリテラル（JavaScript の機能）。target が ES2015 以降ならそのまま残る。",
            ],
            [
                N("// TypeScript", "コメントは既定では JavaScript にも残る。"),
                N("const greeting: string", ": string は型注釈。JavaScript には残らない。"),
                N("console.log(greeting)", "console.log はそのまま。型の検査だけ受けて、変換はされない。"),
                N("`1 + 2", "テンプレートリテラルはそのまま出力される（target を古くすると文字列の連結に書き換えられる）。"),
            ],
            "［JavaScript］で : string が消えていること、ソースマップで各行が .ts の同じ行に対応していることを［対応図］で確かめる。",
            TsRef + "typescript-in-5-minutes.html");

        yield return L("typescript", LessonTopic.Variables, "型注釈・推論・配列とタプル",
            """
            let count: number = 3;
            const price = 120.5;                         // number と推論する
            const name = "りんご";
            let tags: string[] = ["果物", "赤"];
            let pair: [string, number] = [name, count];  // タプル型
            const total = price * count;
            console.log(`${pair[0]} を ${pair[1]} 個: ${total} 円 ${tags.join("/")}`);
            """,
            [
                "let は再代入できる変数、const は再代入できない変数（JavaScript と同じ）。",
                "数は整数も小数も number 1 種類（JavaScript の数は 64 ビットの浮動小数）。",
                "[string, number] は「1 番目が string、2 番目が number」と決まった配列（タプル型）。実行時はただの配列。",
            ],
            [
                N("let count: number", "number は実行時には JavaScript の数。型注釈は消える。"),
                N("const price", "型注釈が無くても、120.5 から number と推論する。"),
                N("string[]", "配列の型。実行時は普通の配列。"),
                N("[string, number]", "タプル型も実行時は普通の配列になる。"),
            ],
            "［JavaScript］で型注釈がすべて消え、値と式だけが残っていることを確かめる。［.d.ts］は「型だけ」の情報になる。",
            TsRef + "2/everyday-types.html");

        yield return L("typescript", LessonTopic.Control, "制御フローによる型の絞り込み",
            """
            let sum = 0;
            for (let i = 1; i <= 5; i++) {
              if (i % 2 === 0) continue;
              sum += i;
            }
            console.log(sum);

            function label(value: string | number): string {
              if (typeof value === "string") {
                return value.toUpperCase();      // ここでは string に絞り込まれる
              }
              return value.toFixed(1);            // ここでは number
            }
            console.log(label("abc"), label(3));
            """,
            [
                "string | number は「どちらか」を表すユニオン型。",
                "typeof value === \"string\" で分岐すると、その中では value が string として扱われる（制御フローによる絞り込み）。",
                "絞り込みは型検査だけの仕組みで、JavaScript には if 文がそのまま残る。",
            ],
            [
                N("for (let i", "for 文は JavaScript と同じなので、そのまま出力される。"),
                N("i % 2 === 0", "=== は型を変換しない比較（JavaScript の厳密等価）。"),
                N("string | number", "ユニオン型。JavaScript では引数 value の型注釈ごと消える。"),
                N("typeof value === \"string\"", "この条件で、型検査器（Checker）が分岐の中の型を string に絞り込む。"),
                N("value.toFixed(1)", "ここまで来るのは string でない場合なので、number のメソッドを呼べる。"),
            ],
            "［JavaScript］で function label(value) と型注釈が消え、if 文はそのまま残っていることを確かめる。",
            TsRef + "2/narrowing.html");

        yield return L("typescript", LessonTopic.Functions, "関数の型・既定値・ジェネリクス",
            """
            function square(x: number): number {
              return x * x;
            }
            const add = (a: number, b: number = 10): number => a + b;   // 既定値つきの引数
            function sum(...values: number[]): number {
              return values.reduce((acc, v) => acc + v, 0);
            }
            function identity<T>(value: T): T {                        // ジェネリック関数
              return value;
            }
            console.log(square(4), add(5), sum(1, 2, 3), identity<string>("ok"));
            """,
            [
                "引数と戻り値に型を書く。戻り値は推論にまかせることもできる。",
                "既定値（b = 10）と残余引数（...values）は JavaScript の機能。",
                "<T> は型引数。呼び出しの identity<string>(…) の <string> も JavaScript では消える。",
            ],
            [
                N("function square", "型注釈を除けば、JavaScript の関数そのもの。"),
                N("const add", "アロー関数と既定値は ES2015 の機能なので、target が ES2022 ならそのまま残る。"),
                N("...values", "残余引数。実行時は配列。"),
                N("function identity<T>", "型引数 <T> は消え、function identity(value) になる。"),
                N("identity<string>", "呼び出し側の <string> も消える。"),
            ],
            "［JavaScript］で <T> と <string> が消えていることを確かめる。［.d.ts］には関数の型（declare function identity<T>(value: T): T;）だけが残る。",
            TsRef + "2/functions.html");

        yield return L("typescript", LessonTopic.Types, "interface・class・構造的部分型",
            """
            interface Shape {
              area(): number;
            }
            class Circle implements Shape {
              constructor(private readonly radius: number) {}
              area(): number {
                return Math.PI * this.radius ** 2;
              }
            }
            type Point = { x: number; y: number };
            const origin: Point = { x: 0, y: 0 };
            const shapes: Shape[] = [new Circle(1), { area: () => 2 }];   // 形が合えば代入できる
            console.log(shapes.map(s => s.area().toFixed(2)), origin);
            """,
            [
                "interface と type は型だけの宣言。JavaScript には何も出ない。",
                "TypeScript は「名前」ではなく「形」で型を比べる（構造的部分型）。area() を持つオブジェクトなら、クラスでなくても Shape に入れられる。",
                "コンストラクターの引数に private readonly を付けると、同じ名前のプロパティの宣言と代入をまとめて書ける（パラメータープロパティ）。",
            ],
            [
                N("interface Shape", "interface は JavaScript に出力されない。"),
                N("implements Shape", "implements は検査のためだけ。JavaScript の class には残らない。"),
                N("private readonly radius", "パラメータープロパティは、this.radius = radius という代入に展開される（TypeScript 独自の構文）。"),
                N("type Point", "型エイリアスも JavaScript には出ない。"),
                N("{ area: () => 2 }", "クラスのインスタンスではないが、形が合うので Shape[] に入れられる。"),
            ],
            "［JavaScript］で interface・type・implements が丸ごと消え、パラメータープロパティが「radius; のフィールド宣言（ES2022 のクラスフィールド）」と「this.radius = radius の代入」になっていることを確かめる。",
            TsRef + "2/objects.html");

        yield return L("typescript", LessonTopic.Special, "enum は実体が残り、型は消える",
            """
            enum Color { Red, Green, Blue }            // 実行時にもオブジェクトとして残る
            const enum Size { Small = 1, Large = 3 }   // const enum は値が埋め込まれ、実体は残らない
            type Direction = "up" | "down";            // 型だけ。JavaScript には何も出ない
            const c: Color = Color.Green;
            const s = Size.Large;
            const d: Direction = "up";
            console.log(c, Color[c], s, d);
            """,
            [
                "enum は TypeScript の機能の中で珍しく、実行時のコード（オブジェクト）を作る。値から名前を引く逆引き（Color[1]）もできる。",
                "const enum は、使った場所に値（3）が直接書かれ、オブジェクトは作られない。",
                "\"up\" | \"down\" のような文字列リテラルのユニオン型は、型検査だけで消える。",
            ],
            [
                N("enum Color", "Color[Color[\"Red\"] = 0] = \"Red\" のような、名前と値を双方向に登録するコードになる。"),
                N("const enum Size", "const enum の宣言そのものは JavaScript に出ない。"),
                N("type Direction", "型だけなので、出力には何も出ない。"),
                N("const s = Size.Large", "Size.Large は 3 に置き換えられる（コメントで元の名前が残る）。"),
            ],
            "［JavaScript］で enum Color が関数で包んだオブジェクトの組み立てになり、Size.Large が 3 になっていること、type Direction がどこにも無いことを確かめる。［対応図］で enum の 1 行が JavaScript の数行に広がる様子を見る。",
            TsRef + "enums.html");
    }

    // ───────────────────────── PowerShell ─────────────────────────
    private static IEnumerable<Lesson> PowerShell()
    {
        yield return L("powershell", LessonTopic.Hello, "コマンドと式",
            """
            # PowerShell では「動詞-名詞」のコマンドと式を混ぜて書く
            Write-Output "こんにちは、PowerShell"
            "1 + 2 = $(1 + 2)"            # 文字列だけの行も、出力として流れる
            Get-Date -Format 'yyyy-MM-dd' | ForEach-Object { "今日は $_" }
            """,
            [
                "Write-Output のような「動詞-名詞」がコマンド（コマンドレット）。引数は空白で区切り、-Format のような名前付きで渡す。",
                "値だけの行（\"…\"）は、そのまま出力（パイプライン）に流れる。",
                "| はパイプライン。前のコマンドの出力（オブジェクト）を、次のコマンドに 1 つずつ渡す。",
            ],
            [
                N("# PowerShell", "# から行末はコメント。"),
                N("Write-Output", "CommandAst（コマンドの呼び出し）になる。引数の文字列は StringConstantExpressionAst。"),
                N("$(1 + 2)", "\" \" の中の $( ) は部分式。ExpandableStringExpressionAst の中に式の木が入る。"),
                N("| ForEach-Object", "PipelineAst の中に 2 つの CommandAst が並ぶ。{ } は ScriptBlockExpressionAst。"),
            ],
            "［構文木］で PipelineAst の下に CommandAst が並ぶこと、［トークン］で Write-Output が Generic（コマンド名）、-Format が Parameter と分類されていることを確かめる。",
            PsRef + "about_command_syntax");

        yield return L("powershell", LessonTopic.Variables, "変数・型制約・展開",
            """
            $count = 3                      # 型は値から決まる（Int32）
            [double]$price = 120.5          # 型制約: 以後も double に変換して入れる
            $name = 'りんご'                 # ' ' の中は展開しない
            $total = $price * $count
            "$name を $count 個: $total 円"   # " " の中は変数を展開する
            $count.GetType().FullName       # .NET の型がそのまま見える
            """,
            [
                "変数は $ で始まる。宣言は不要で、値に応じた .NET の型になる。",
                "[double]$price のように型を付けると、以後の代入もその型に変換される（型制約）。",
                "\" \" の中の $変数 は展開され、' ' の中はそのままの文字になる。",
            ],
            [
                N("$count = 3", "AssignmentStatementAst。左辺は VariableExpressionAst。"),
                N("[double]$price", "ConvertExpressionAst（型制約）。TypeConstraintAst に double が入る。"),
                N("$name = 'りんご'", "' ' は展開しない文字列（StringLiteral）。"),
                N("\"$name を", "\" \" は展開する文字列（StringExpandable）。中の変数が木の子になる。"),
                N("GetType()", ".NET のメソッドをそのまま呼べる（InvokeMemberExpressionAst）。"),
            ],
            "［トークン］で ' ' が StringLiteral、\" \" が StringExpandable と分類されていること、［構文木］で ConvertExpressionAst を確かめる。",
            PsRef + "about_variables");

        yield return L("powershell", LessonTopic.Control, "foreach・if・switch",
            """
            $sum = 0
            foreach ($i in 1..5) {
                if ($i % 2 -eq 0) { continue }
                $sum += $i
            }
            "合計: $sum"
            switch ($sum) {
                { $_ -gt 5 } { '5 より大きい' }
                default { '5 以下' }
            }
            """,
            [
                "比較演算子は -eq・-gt・-lt などの英字（> はファイルへのリダイレクトなので使えない）。",
                "1..5 は範囲演算子で、1 から 5 の配列を作る。",
                "switch の条件には、値のほか { } のスクリプトブロック（$_ が対象の値）を書ける。",
            ],
            [
                N("foreach ($i in 1..5)", "ForEachStatementAst。1..5 は BinaryExpressionAst（演算子 DotDot）。"),
                N("-eq 0", "-eq は演算子のトークン（Ieq）。大文字小文字を区別しない比較。"),
                N("$sum += $i", "+= は AssignmentStatementAst（演算子 PlusEquals）。"),
                N("switch ($sum)", "SwitchStatementAst。条件と処理の組が並ぶ。"),
            ],
            "［構文木］で ForEachStatementAst・IfStatementAst・SwitchStatementAst の入れ子を確かめる。［トークン］で -eq・-gt が演算子として読まれていることを見る。",
            PsRef + "about_switch");

        yield return L("powershell", LessonTopic.Functions, "関数・param・出力が戻り値",
            """
            function Get-Square {
                param([int]$Value)
                $Value * $Value              # return を書かなくても、出力したものが戻り値
            }
            function Add-Number([int]$A, [int]$B = 10) {
                return $A + $B
            }
            Get-Square -Value 4
            Add-Number -A 5
            1..3 | ForEach-Object { Get-Square -Value $_ }
            """,
            [
                "関数の中で出力した値（式だけの行）は、すべて戻り値になる。return は「出力して抜ける」。",
                "引数は param( ) か、関数名の後ろの ( ) に書く。呼び出しは -名前 値 の形（括弧とカンマは使わない）。",
                "関数もコマンドと同じように、パイプラインの中で使える。",
            ],
            [
                N("function Get-Square", "FunctionDefinitionAst。本体は ScriptBlockAst。"),
                N("param([int]$Value)", "ParamBlockAst。[int] の型制約が付いた引数。"),
                N("$Value * $Value", "式だけの文は、結果がそのまま出力される。"),
                N("[int]$B = 10", "既定値つきの引数。"),
                N("Get-Square -Value 4", "呼び出しは CommandAst。-Value は CommandParameterAst。"),
            ],
            "［構文木］で FunctionDefinitionAst の中の ParamBlockAst、呼び出し側の CommandParameterAst を確かめる。［実行結果］で 16・15・1 4 9 が出ることを見る。",
            PsRef + "about_functions");

        yield return L("powershell", LessonTopic.Types, "class（PowerShell 5 以降）",
            """
            class Account {
                [string]$Owner
                hidden [decimal]$Balance = 0

                Account([string]$owner) { $this.Owner = $owner }

                [void] Deposit([decimal]$amount) {
                    if ($amount -le 0) { throw '金額は正の数' }
                    $this.Balance += $amount
                }

                [string] ToString() { return "$($this.Owner): $($this.Balance)" }
            }
            $a = [Account]::new('佐藤')
            $a.Deposit(1000)
            $a.ToString()
            """,
            [
                "class で .NET の型を定義できる。プロパティには型を書き、メソッドは戻り値の型を書く。",
                "クラスのメソッドでは、値を返すのに return が必要（関数と違い、出力が戻り値にはならない）。",
                "PowerShell の class は実行時に本物の .NET の型として作られる。",
            ],
            [
                N("class Account", "TypeDefinitionAst。メンバーは PropertyMemberAst と FunctionMemberAst。"),
                N("hidden [decimal]", "hidden は一覧表示や補完に出さないための修飾子。"),
                N("Account([string]$owner)", "クラス名と同じ名前のメソッドがコンストラクター。"),
                N("[void] Deposit", "戻り値の型 [void] のメソッド。"),
                N("[Account]::new", "静的メソッド new でインスタンスを作る。"),
            ],
            "［構文木］で TypeDefinitionAst の下に PropertyMemberAst・FunctionMemberAst が並ぶことを確かめる。",
            PsRef + "about_classes");

        yield return L("powershell", LessonTopic.Special, "パイプラインを流れるのはオブジェクト",
            """
            # パイプラインには「文字」ではなく「オブジェクト」が流れる
            $items = @(
                [pscustomobject]@{ Name = 'りんご'; Price = 120 }
                [pscustomobject]@{ Name = 'みかん'; Price = 80 }
                [pscustomobject]@{ Name = 'ぶどう'; Price = 300 }
            )
            $items |
                Where-Object Price -ge 100 |
                Sort-Object Price -Descending |
                Select-Object -ExpandProperty Name
            """,
            [
                "Unix のシェルのパイプは文字列を流すが、PowerShell はプロパティを持つオブジェクトを流す。",
                "Where-Object・Sort-Object は、文字を切り出さずにプロパティ（Price）の名前で処理できる。",
                "| の後で改行すると、次の行に続けて書ける。",
            ],
            [
                N("[pscustomobject]@{", "ハッシュテーブル（HashtableAst）を型変換して、プロパティを持つオブジェクトにする。"),
                N("$items |", "PipelineAst の始まり。行末の | で次の行に続く。"),
                N("Where-Object Price -ge 100", "簡易構文の Where-Object。Price・-ge・100 はコマンドの引数として読まれる（引数モード）。"),
                N("Sort-Object Price", "プロパティ名で並べ替える。"),
            ],
            "［構文木］で 1 つの PipelineAst に 4 つの要素（式と 3 つの CommandAst）が並ぶことを確かめる。［トークン］で -ge が演算子ではなくパラメーター（Parameter）として読まれていることに注目する（引数モード）。",
            PsRef + "about_pipelines");
    }
}
