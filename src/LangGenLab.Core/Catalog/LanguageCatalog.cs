using LangGenLab.Core.Models;

namespace LangGenLab.Core.Catalog;

/// <summary>
/// 対象の 12 言語の「構造」と「生成の過程」の説明。
/// 各段の説明は、それぞれの公式資料（コンパイラーの設計資料・言語仕様・リファレンス）で確かめた内容だけを書く。
/// キーワードや版などの変わりやすい定義はここに書かず、公式ページから取り込んで DB に持つ（Sources 参照）。
/// </summary>
public static class LanguageCatalog
{
    private static readonly string[] CStyleOperators =
    [
        ">>>=", "<<=", ">>=", "...", "??=", "?.", "??", "=>", "->", "::", "++", "--", "&&", "||", "==", "!=", "<=", ">=",
        "+=", "-=", "*=", "/=", "%=", "&=", "|=", "^=", "<<", ">>", "+", "-", "*", "/", "%", "&", "|", "^", "!", "~",
        "=", "<", ">", "?", ":", ";", ",", ".", "(", ")", "[", "]", "{", "}", "@",
    ];

    public static IReadOnlyList<LanguageInfo> All { get; } = Build();

    public static LanguageInfo Get(string code) =>
        All.FirstOrDefault(l => l.Code == code) ?? throw new ArgumentException($"未知の言語コードです: {code}", nameof(code));

    public static LanguageInfo? Find(string? code) => All.FirstOrDefault(l => l.Code == code);

    private static List<LanguageInfo> Build()
    {
        var list = new List<LanguageInfo>
        {
            CSharp(),
            VisualBasic(),
            FSharp(),
            TypeScript(),
            PowerShell(),
            Java(),
            PlSql(),
            Python(),
            Rust(),
            Go(),
            Ruby(),
            Php(),
        };
        return list;
    }

    private static LanguageInfo CSharp() => new()
    {
        Code = "csharp",
        Name = "C#",
        Vendor = Vendor.Microsoft,
        Provider = "Microsoft（.NET Foundation の OSS コンパイラー Roslyn）",
        Summary = "クラスを中心にしたオブジェクト指向に、関数型の書き方（ラムダ・LINQ・パターン）を足した言語。コンパイラーは IL（中間言語）を作り、実行時に CLR が機械語へ変える。",
        Paradigm = "オブジェクト指向＋関数型＋命令型",
        Typing = "静的型付け（var による型推論あり）・null 許容参照型の注釈",
        GeneratedForm = "IL（共通中間言語）＋メタデータ＋PDB を入れた .dll / .exe",
        Runtime = "CLR（.NET ランタイム）。JIT が初回呼び出し時にメソッド単位で機械語にする",
        RuntimeGroup = "CLR（.NET）",
        FileExtension = ".cs",
        BlockStyle = BlockStyle.Braces,
        Lex = new LexProfile
        {
            LineComments = ["//"],
            BlockComments = [("/*", "*/")],
            StringQuotes = ['"', '\''],
            TripleQuotes = ["\"\"\""],
            IdentifierExtraStart = "_@",
            FallbackOperators = CStyleOperators,
        },
        Pipeline =
        [
            new("source", "ソース", "人が書いた文字", ".cs ファイル", "UTF-8 のテキスト。最上位レベルのステートメントで Main を省略して書くこともできる。", StageView.Source),
            new("lex", "字句解析", "文字の並び", "トークン＋トリビア", "Roslyn の字句解析器が、キーワード・識別子・リテラル・記号に切り分ける。空白やコメントも「トリビア」として捨てずに持つので、元のソースを 1 文字も欠かさず復元できる。", StageView.Tokens),
            new("parse", "構文解析", "トークン", "構文木（SyntaxTree）", "文法どおりに木を組む。誤りがあっても「欠けたトークン」を補って木を作り続ける（エラー回復）ので、エディターは書きかけでも色分けや補完ができる。", StageView.Tree),
            new("bind", "意味解析", "構文木", "シンボル・型の付いた木", "名前がどの宣言を指すか（名前解決）、式の型、オーバーロードの選択を決める。型の誤りはここでエラー（CS0029 など）になる。", StageView.Semantic),
            new("lower", "下げ（Lowering）", "型の付いた木", "単純な形の木", "foreach・using・ラムダ・async/await・yield などを、単純な文とコンパイラーが作るクラス（クロージャ用の DisplayClass、状態機械）に書き換える。", StageView.Generated),
            new("emit", "IL 生成", "単純な形の木", "IL＋メタデータ＋PDB", "スタックマシン用の命令（IL）と、型やメソッドの一覧（メタデータ）を PE ファイルに書く。PDB には「IL の何バイト目がソースの何行目か」（シーケンスポイント）が入る。", StageView.Generated),
            new("run", "実行", ".dll / .exe", "画面への出力など", "CLR が読み込み、メソッドが初めて呼ばれたときに JIT が機械語にする（段階的コンパイルで、よく使うメソッドは後から最適化し直す）。", StageView.Run),
        ],
        RealKind = RealGenerationKind.BuiltIn,
        RealToolLabel = "Roslyn（Microsoft.CodeAnalysis.CSharp）をアプリに同梱",
        OfficialHome = "https://learn.microsoft.com/dotnet/csharp/",
        SemanticPoints = ["名前解決（using・名前空間・スコープ）", "型推論（var・ラムダの引数）", "オーバーロード解決", "null 許容の流れ解析（警告）", "確実な代入（未初期化の検出）"],
        RuntimePoints = ["CLR がアセンブリを読み込む", "JIT（段階的コンパイル）", "ガベージコレクション", "例外処理・型の安全性の検査"],
        SortOrder = 10,
    };

    private static LanguageInfo VisualBasic() => new()
    {
        Code = "vb",
        Name = "Visual Basic",
        Vendor = Vendor.Microsoft,
        Provider = "Microsoft（Roslyn の Visual Basic コンパイラー）",
        Summary = "英語に近いキーワードで書く .NET 言語。行の終わりが文の終わりで、ブロックは End ～ で閉じる。C# と同じ Roslyn で IL になり、同じ CLR で動く。",
        Paradigm = "オブジェクト指向＋命令型",
        Typing = "静的型付け（Option Strict Off では暗黙の変換を許す）・Option Infer で型推論",
        GeneratedForm = "IL＋メタデータ＋PDB（C# と同じ形式）",
        Runtime = "CLR（.NET ランタイム）＋ Microsoft.VisualBasic ランタイム関数",
        RuntimeGroup = "CLR（.NET）",
        FileExtension = ".vb",
        BlockStyle = BlockStyle.EndKeyword,
        Lex = new LexProfile
        {
            LineComments = ["'", "REM "],
            StringQuotes = ['"'],
            BackslashEscapes = false,
            DoubledQuoteEscapes = true,
            CaseInsensitiveKeywords = true,
            FallbackOperators = ["<>", "<=", ">=", "&=", "+=", "-=", "*=", "/=", "\\=", "^=", "<<", ">>", ":=", "=", "<", ">", "+", "-", "*", "/", "\\", "^", "&", "(", ")", "{", "}", ",", ".", ":", "?", "!"],
        },
        Pipeline =
        [
            new("source", "ソース", "人が書いた文字", ".vb ファイル", "1 行が 1 文。長い文は暗黙の行継続（カンマや演算子の後で改行）か、行末の _ で続ける。", StageView.Source),
            new("lex", "字句解析", "文字の並び", "トークン", "キーワードは大文字小文字を区別しない（If も if も同じ）。改行も「文の終わり」という意味のあるトークンになる。", StageView.Tokens),
            new("parse", "構文解析", "トークン", "構文木（SyntaxTree）", "If ～ End If、Sub ～ End Sub のように、開始文と End 文の組でブロックを作る。", StageView.Tree),
            new("bind", "意味解析", "構文木", "型の付いた木", "Option Strict / Explicit / Infer の設定で、暗黙の型変換や宣言なしの変数を許すかどうかが変わる。", StageView.Semantic),
            new("lower", "下げ（Lowering）", "型の付いた木", "単純な形の木", "For Each・Using・With・ラムダ・Async などを単純な形に書き換える。With は一時変数に置き換わる。", StageView.Generated),
            new("emit", "IL 生成", "単純な形の木", "IL＋メタデータ＋PDB", "C# と同じ形式の IL を出す。VB 固有の関数（CInt など）は IL 命令か Microsoft.VisualBasic の呼び出しになる。", StageView.Generated),
            new("run", "実行", ".dll / .exe", "画面への出力など", "CLR が JIT で機械語にして実行する。C# の部品と自由に混ぜて使える。", StageView.Run),
        ],
        RealKind = RealGenerationKind.BuiltIn,
        RealToolLabel = "Roslyn（Microsoft.CodeAnalysis.VisualBasic）をアプリに同梱",
        OfficialHome = "https://learn.microsoft.com/dotnet/visual-basic/",
        SemanticPoints = ["Option Strict（暗黙の縮小変換の可否）", "Option Explicit（宣言の強制）", "Option Infer（型推論）", "遅延バインディング（Option Strict Off のとき）"],
        RuntimePoints = ["CLR で実行", "Microsoft.VisualBasic の関数群", "My 名前空間（アプリの種類による）"],
        SortOrder = 20,
    };

    private static LanguageInfo FSharp() => new()
    {
        Code = "fsharp",
        Name = "F#",
        Vendor = Vendor.Microsoft,
        Provider = "Microsoft と F# Software Foundation（OSS コンパイラー）",
        Summary = "関数型を中心にした .NET 言語。字下げでブロックを表し、型はほとんど推論で決まる。.NET SDK に入っている F# コンパイラー（fsc）が IL を作る。",
        Paradigm = "関数型＋オブジェクト指向",
        Typing = "静的型付け（Hindley–Milner 系の強い型推論）",
        GeneratedForm = "IL＋メタデータ＋PDB（FSharp.Core を参照）",
        Runtime = "CLR（.NET ランタイム）＋ FSharp.Core",
        RuntimeGroup = "CLR（.NET）",
        FileExtension = ".fs",
        BlockStyle = BlockStyle.Indent,
        Lex = new LexProfile
        {
            LineComments = ["//"],
            BlockComments = [("(*", "*)")],
            StringQuotes = ['"'],
            TripleQuotes = ["\"\"\""],
            IdentifierExtraPart = "_'",
            FallbackOperators = ["|>", "<|", ">>", "<<", "->", "<-", "::", ":=", "<>", "<=", ">=", "||", "&&", "[|", "|]", "=", "<", ">", "+", "-", "*", "/", "%", "|", "(", ")", "[", "]", "{", "}", ",", ";", ".", ":", "@", "!", "?"],
        },
        Pipeline =
        [
            new("source", "ソース", "人が書いた文字", ".fs ファイル", "ファイルの順番に意味がある（後のファイルから前のファイルしか参照できない）。字下げがブロックを表す。", StageView.Source),
            new("lex", "字句解析", "文字の並び", "トークン", "字句解析の後に「LexFilter」が字下げ（オフサイド規則）を読み、見えない begin / end に当たるトークンを補う。", StageView.Tokens),
            new("parse", "構文解析", "トークン", "型なしの構文木", "let・match・パイプライン（|>）などを式の木にする。F# ではほとんどすべてが「式」で、値を返す。", StageView.Tree),
            new("check", "型検査・型推論", "構文木", "型付きの木", "型注釈が無くても、使われ方から型を決める（ジェネリック化も自動）。決められないときはエラーになる。", StageView.Semantic),
            new("optimize", "最適化", "型付きの木", "最適化した木", "Release ではインライン化などをする（このアプリは学習用に最適化なしで作る）。", StageView.Generated),
            new("emit", "IL 生成", "型付きの木", "IL＋メタデータ＋PDB", "モジュールは static クラス、let 関数は static メソッド、判別共用体は入れ子のクラス群になる。", StageView.Generated),
            new("run", "実行", ".dll", "画面への出力など", "CLR が JIT で機械語にして実行する。リストや printf などは FSharp.Core の部品を呼ぶ。", StageView.Run),
        ],
        RealKind = RealGenerationKind.ExternalTool,
        RealToolLabel = ".NET SDK に入っている F# コンパイラー（fsc.dll）",
        OfficialHome = "https://learn.microsoft.com/dotnet/fsharp/",
        SemanticPoints = ["型推論と自動ジェネリック化", "パターンの網羅性チェック（警告）", "ファイル順による参照の制限", "不変が既定（mutable で可変）"],
        RuntimePoints = ["CLR で実行", "FSharp.Core（リスト・Option・非同期など）", "末尾呼び出しの最適化（tail. 命令）"],
        SortOrder = 30,
    };

    private static LanguageInfo TypeScript() => new()
    {
        Code = "typescript",
        Name = "TypeScript",
        Vendor = Vendor.Microsoft,
        Provider = "Microsoft（OSS。TypeScript 7 からコンパイラーは Go 製のネイティブ版）",
        Summary = "JavaScript に型を足した言語。コンパイラー（tsc）は型を検査したあと型注釈を消して JavaScript を出す。実行するのは JavaScript エンジン。",
        Paradigm = "オブジェクト指向＋関数型（JavaScript と同じ）",
        Typing = "静的型付け（構造的部分型・型推論）。実行時には型が残らない",
        GeneratedForm = "JavaScript（.js）＋型宣言（.d.ts）＋ソースマップ（.js.map）",
        Runtime = "JavaScript エンジン（Node.js やブラウザーの V8 など）",
        RuntimeGroup = "JavaScript エンジン",
        FileExtension = ".ts",
        BlockStyle = BlockStyle.Braces,
        Lex = new LexProfile
        {
            LineComments = ["//"],
            BlockComments = [("/*", "*/")],
            StringQuotes = ['"', '\'', '`'],
            IdentifierExtraStart = "_$",
            IdentifierExtraPart = "_$",
            FallbackOperators = [.. new[] { "===", "!==", "**=", "**" }, .. CStyleOperators],
        },
        Pipeline =
        [
            new("source", "ソース", "人が書いた文字", ".ts ファイル", "JavaScript の文法に型注釈（: number など）・interface・型エイリアスを足したもの。", StageView.Source),
            new("scan", "字句解析（Scanner）", "文字の並び", "トークン", "キーワードの多くは「文脈によってだけキーワード」になる（type・as など）。", StageView.Tokens),
            new("parse", "構文解析（Parser）", "トークン", "構文木（SourceFile）", "JavaScript の式・文と、型の書き方を 1 つの木にする。", StageView.Tree),
            new("bind", "結合（Binder）", "構文木", "シンボル表", "宣言をシンボルにまとめ、スコープと「どの宣言を指すか」をつなぐ。", StageView.Semantic),
            new("check", "型検査（Checker）", "木＋シンボル", "型の誤りの一覧", "型を推論し、代入や呼び出しが型として正しいかを調べる。エラーがあっても既定では JavaScript は出す。", StageView.Semantic),
            new("emit", "出力（Emitter）", "型付きの木", ".js / .d.ts / .js.map", "型注釈・interface を消し、enum などの実体があるものは JavaScript のコードにする。target の版に合わせて新しい構文を書き換える。", StageView.Generated),
            new("run", "実行", ".js", "画面への出力など", "JavaScript エンジンが読み込んで実行する（V8 はインタープリターで始め、よく動く関数を JIT で機械語にする）。", StageView.Run),
        ],
        RealKind = RealGenerationKind.ExternalTool,
        RealToolLabel = "TypeScript コンパイラー（tsc）と Node.js。［⑧ 実行環境］で作成できる",
        OfficialHome = "https://www.typescriptlang.org/docs/",
        SemanticPoints = ["構造的部分型（形が合えば代入できる）", "型推論・制御フローによる絞り込み", "strict オプションで検査の強さが変わる", "型は実行時に消える（型消去）"],
        RuntimePoints = ["JavaScript エンジンで実行", "型の検査は実行時には行われない", "ソースマップでデバッガーが .ts の行を表示"],
        SortOrder = 40,
    };

    private static LanguageInfo PowerShell() => new()
    {
        Code = "powershell",
        Name = "PowerShell",
        Vendor = Vendor.Microsoft,
        Provider = "Microsoft（PowerShell 7 は OSS）",
        Summary = "コマンドを | でつないでオブジェクトを流すシェル言語。スクリプトは構文木（AST）になり、.NET の上で実行される。",
        Paradigm = "パイプライン＋命令型（.NET オブジェクトを扱う）",
        Typing = "動的型付け（[int] などの型制約・型変換も書ける）",
        GeneratedForm = "AST（構文木）→ 内部で LINQ 式ツリー → .NET のデリゲート",
        Runtime = "PowerShell エンジン（.NET 上）。コマンドの探索とパイプラインを実行する",
        RuntimeGroup = "CLR（.NET）",
        FileExtension = ".ps1",
        BlockStyle = BlockStyle.Braces,
        Lex = new LexProfile
        {
            LineComments = ["#"],
            BlockComments = [("<#", "#>")],
            StringQuotes = ['"', '\''],
            BackslashEscapes = false,
            DoubledQuoteEscapes = true,
            CaseInsensitiveKeywords = true,
            SigilPrefixes = "$",
            IdentifierExtraPart = "_-:",
            FallbackOperators = ["-eq", "-ne", "-gt", "-ge", "-lt", "-le", "-like", "-match", "-and", "-or", "-not", "-f", "+=", "-=", "++", "--", "..", "::", "|", "=", "+", "-", "*", "/", "%", "(", ")", "[", "]", "{", "}", ",", ";", ".", "@", "!"],
        },
        Pipeline =
        [
            new("source", "ソース", "人が書いた文字", ".ps1 ファイル", "コマンド（動詞-名詞）と式を混ぜて書く。キーワードもコマンド名も大文字小文字を区別しない。", StageView.Source),
            new("token", "字句解析（Tokenizer）", "文字の並び", "トークン", "同じ文字でも「コマンドの引数」か「式」かで読み方が変わる（引数モードと式モード）。", StageView.Tokens),
            new("parse", "構文解析（Parser）", "トークン", "AST（ScriptBlockAst）", "パイプライン・コマンド・式・文を木にする。この木は System.Management.Automation.Language で公開されている。", StageView.Tree),
            new("check", "意味チェック", "AST", "誤りの一覧", "文法としては読めても許されない書き方（例: 代入できない左辺）を調べる。", StageView.Semantic),
            new("compile", "コンパイル", "AST", "LINQ 式ツリー → デリゲート", "AST を .NET の式ツリーに変換する。最初は軽い解釈実行で動かし、何度も実行されるブロックは IL にコンパイルして速くする。", StageView.Generated),
            new("run", "実行", "デリゲート", "パイプラインを流れるオブジェクト", "コマンド名を関数・コマンドレット・外部プログラムの順で探し、パイプラインでオブジェクトを 1 つずつ渡す。", StageView.Run),
        ],
        RealKind = RealGenerationKind.ExternalTool,
        RealToolLabel = "PowerShell 7（pwsh）の公開パーサー",
        OfficialHome = "https://learn.microsoft.com/powershell/scripting/",
        SemanticPoints = ["動的スコープ（呼び出し元の変数が見える）", "型変換（[int]'42' など）", "Set-StrictMode で未定義変数をエラーに"],
        RuntimePoints = ["コマンドの探索（関数→コマンドレット→外部 exe）", "パイプラインでオブジェクトを順に処理", ".NET の型とメソッドをそのまま使える"],
        SortOrder = 50,
    };

    private static LanguageInfo Java() => new()
    {
        Code = "java",
        Name = "Java",
        Vendor = Vendor.Oracle,
        Provider = "Oracle（仕様 JLS/JVMS を管理。実装の本体は OSS の OpenJDK）",
        Summary = "クラスを単位にしたオブジェクト指向言語。javac が .class（バイトコード）を作り、JVM がどの OS でも同じように実行する。",
        Paradigm = "オブジェクト指向＋関数型（ラムダ・ストリーム）",
        Typing = "静的型付け（var による局所変数の型推論あり）",
        GeneratedForm = ".class（定数プール＋バイトコード＋行番号表など）",
        Runtime = "JVM（クラスローダー → 検証 → インタープリター → JIT（C1/C2））",
        RuntimeGroup = "JVM",
        FileExtension = ".java",
        BlockStyle = BlockStyle.Braces,
        Lex = new LexProfile
        {
            LineComments = ["//"],
            BlockComments = [("/*", "*/")],
            StringQuotes = ['"', '\''],
            TripleQuotes = ["\"\"\""],
            IdentifierExtraStart = "_$",
            IdentifierExtraPart = "_$",
            FallbackOperators = CStyleOperators,
        },
        Pipeline =
        [
            new("source", "ソース", "人が書いた文字", ".java ファイル", "public なクラスはファイル名と同じ名前にする決まり（JLS 7.6）。", StageView.Source),
            new("lex", "字句解析", "文字の並び", "トークン", "最初に \\uXXXX の Unicode エスケープを文字に戻してから、トークンに切り分ける（JLS 第 3 章）。", StageView.Tokens),
            new("parse", "構文解析", "トークン", "構文木（JCTree）", "javac の木は com.sun.source.tree として公開されていて、外から読める。", StageView.Tree),
            new("attr", "意味解析", "構文木", "型の付いた木", "シンボルの登録（Enter）・型付け（Attr）・流れの検査（Flow：到達できない文や未初期化の変数）を行う。", StageView.Semantic),
            new("lower", "脱糖（Lower）", "型の付いた木", "単純な形の木", "拡張 for・内部クラス・enum の switch・オートボクシングなどを単純な形に書き換える。ラムダは invokedynamic で実行時に結び付ける形になる。", StageView.Generated),
            new("gen", "バイトコード生成", "単純な形の木", ".class ファイル", "スタックマシンの命令（iload・iadd など）と定数プール、行番号表（LineNumberTable）を書く。", StageView.Generated),
            new("run", "実行", ".class", "画面への出力など", "JVM がクラスを読み込み、バイトコードを検証してから実行する。よく動くメソッドは JIT（C1 → C2）が機械語にする。", StageView.Run),
        ],
        RealKind = RealGenerationKind.ExternalTool,
        RealToolLabel = "JDK の javac（構文木）・javac -g と javap（バイトコード）",
        OfficialHome = "https://docs.oracle.com/javase/specs/",
        SemanticPoints = ["名前解決（import・パッケージ）", "型検査とオーバーロード解決", "確実な代入（JLS 第 16 章）", "検査例外の throws 漏れの検出"],
        RuntimePoints = ["クラスローダー", "バイトコード検証（StackMapTable）", "インタープリター＋JIT（C1/C2）", "ガベージコレクション"],
        SortOrder = 60,
    };

    private static LanguageInfo PlSql() => new()
    {
        Code = "plsql",
        Name = "PL/SQL",
        Vendor = Vendor.Oracle,
        Provider = "Oracle（Oracle Database に組み込み）",
        Summary = "SQL に手続き（変数・条件・繰り返し・例外）を足した、Oracle Database の中で動く言語。コンパイル結果はデータベースの中に保存される。",
        Paradigm = "手続き型（ブロック構造）＋ SQL",
        Typing = "静的型付け（%TYPE・%ROWTYPE で表の列の型に合わせられる）",
        GeneratedForm = "DIANA（属性付きの木）と、システムコード（解釈実行用）または機械語（NATIVE）",
        Runtime = "Oracle Database の PL/SQL エンジン（SQL 文は SQL エンジンに渡す）",
        RuntimeGroup = "Oracle Database",
        FileExtension = ".sql",
        BlockStyle = BlockStyle.EndKeyword,
        Lex = new LexProfile
        {
            LineComments = ["--"],
            BlockComments = [("/*", "*/")],
            StringQuotes = ['\''],
            BackslashEscapes = false,
            DoubledQuoteEscapes = true,
            CaseInsensitiveKeywords = true,
            IdentifierExtraPart = "_$#",
            FallbackOperators = [":=", "=>", "||", "..", "<>", "!=", "<=", ">=", "**", "=", "<", ">", "+", "-", "*", "/", "(", ")", ",", ";", ".", "%", ":", "@"],
        },
        Pipeline =
        [
            new("source", "ソース", "人が書いた文字", "CREATE PROCEDURE などの文", "DECLARE（宣言部）・BEGIN（実行部）・EXCEPTION（例外処理部）・END のブロックで書く。", StageView.Source),
            new("lex", "字句解析", "文字の並び", "トークン", "予約語・キーワードは大文字小文字を区別しない。V$RESERVED_WORDS で一覧を見られる。", StageView.Tokens),
            new("parse", "構文解析", "トークン", "構文木", "ブロック・文・式を木にする。PL/SQL は Ada を元にした言語で、文法も Ada に似ている。", StageView.Tree),
            new("semantic", "意味解析", "構文木", "名前の解決された木", "表・列・ほかのプログラム単位を名前解決し、依存関係をデータディクショナリに記録する（参照先が変わると INVALID になる）。", StageView.Semantic),
            new("diana", "中間表現（DIANA）", "名前の解決された木", "DIANA", "公式資料にある通り、Ada 由来の木構造の中間言語 DIANA に変換し、データベースに保存する。", StageView.Generated),
            new("codegen", "コード生成", "DIANA", "システムコード／機械語", "PLSQL_CODE_TYPE が INTERPRETED（既定）なら PL/SQL のバイトコードに、NATIVE なら機械語にする。", StageView.Generated),
            new("run", "格納と実行", "格納されたコード", "結果・表の更新", "呼ばれると PL/SQL エンジンが実行し、中の SQL 文は SQL エンジンに渡す（行ごとに往復すると遅いので BULK COLLECT・FORALL でまとめる）。", StageView.Run),
        ],
        RealKind = RealGenerationKind.ExternalTool,
        RealToolLabel = "Oracle AI Database Free（Docker のコンテナー）の PL/SQL コンパイラーと PL/Scope。［⑧ 実行環境］で作成できる",
        OfficialHome = "https://docs.oracle.com/en/database/oracle/oracle-database/26/lnpls/",
        ManualCommand = "-- Oracle Database に接続して確認する公式の方法\nALTER SESSION SET PLSQL_CODE_TYPE = 'NATIVE';   -- 次のコンパイルを機械語にする\nSELECT name, type, plsql_code_type FROM user_plsql_object_settings;\nSELECT * FROM user_errors;                      -- SHOW ERRORS と同じ内容\nSELECT keyword, reserved FROM v$reserved_words; -- 予約語の一覧",
        SemanticPoints = ["表・列の名前解決と依存関係の記録", "%TYPE・%ROWTYPE による型の追従", "例外の宣言と伝播", "定義者権限／実行者権限（AUTHID）"],
        RuntimePoints = ["PL/SQL エンジンと SQL エンジンの切り替え", "INTERPRETED（バイトコード）か NATIVE（機械語）", "パッケージの状態はセッションごと"],
        SortOrder = 70,
    };

    private static LanguageInfo Python() => new()
    {
        Code = "python",
        Name = "Python",
        Vendor = Vendor.Oss,
        Provider = "Python Software Foundation（標準実装 CPython）",
        Summary = "字下げでブロックを表す動的型付けの言語。CPython はソースをバイトコードにコンパイルし、仮想機械（評価ループ）が 1 命令ずつ実行する。",
        Paradigm = "オブジェクト指向＋手続き型＋関数型",
        Typing = "動的型付け（型ヒントは実行時に検査されない）",
        GeneratedForm = "コードオブジェクト（バイトコード）。import すると .pyc にキャッシュ",
        Runtime = "CPython の評価ループ（特化型の適応インタープリター。3.13 以降は実験的な JIT も）",
        RuntimeGroup = "CPython VM",
        FileExtension = ".py",
        BlockStyle = BlockStyle.Indent,
        Lex = new LexProfile
        {
            LineComments = ["#"],
            StringQuotes = ['"', '\''],
            TripleQuotes = ["\"\"\"", "'''"],
            FallbackOperators = ["**=", "//=", ">>=", "<<=", "->", ":=", "**", "//", "==", "!=", "<=", ">=", "+=", "-=", "*=", "/=", "%=", "&=", "|=", "^=", "<<", ">>", "+", "-", "*", "/", "%", "@", "&", "|", "^", "~", "=", "<", ">", "(", ")", "[", "]", "{", "}", ",", ":", ".", ";"],
        },
        Pipeline =
        [
            new("source", "ソース", "人が書いた文字", ".py ファイル", "字下げ（インデント）がブロックを表す。文の終わりは改行。", StageView.Source),
            new("tokenize", "字句解析", "文字の並び", "トークン（INDENT/DEDENT を含む）", "字下げの深さが変わったところに INDENT・DEDENT という見えないトークンを出す。これで { } の代わりになる。", StageView.Tokens),
            new("parse", "構文解析（PEG）", "トークン", "AST", "Python 3.9 からは PEG パーサー。文法は Grammar/python.gram に書かれ、ast モジュールで木を見られる。", StageView.Tree),
            new("symtable", "シンボル表", "AST", "変数のスコープ", "各変数が局所・グローバル・クロージャのどれかを決める（LOAD_FAST か LOAD_GLOBAL かがここで決まる）。", StageView.Semantic),
            new("compile", "コンパイル", "AST＋シンボル表", "コードオブジェクト", "制御フローグラフを作って最適化し、バイトコードと定数・名前の表を持つコードオブジェクトにする。", StageView.Generated),
            new("eval", "評価ループ", "バイトコード", "画面への出力など", "仮想機械が命令を 1 つずつ実行する。よく通る命令は型に合わせた専用命令に置き換えて速くする（3.11 以降）。", StageView.Run),
        ],
        RealKind = RealGenerationKind.ExternalTool,
        RealToolLabel = "Python（ast・symtable・dis モジュール）",
        OfficialHome = "https://docs.python.org/3/reference/",
        SemanticPoints = ["スコープは関数単位（LEGB の順に探す）", "global / nonlocal で書き換え先を指定", "型ヒントは実行時に検査しない"],
        RuntimePoints = ["評価ループ（スタックマシン）", "参照カウント＋循環ガベージコレクション", "特化型の適応インタープリター（3.11 以降）"],
        SortOrder = 80,
    };

    private static LanguageInfo Rust() => new()
    {
        Code = "rust",
        Name = "Rust",
        Vendor = Vendor.Oss,
        Provider = "Rust Foundation・Rust プロジェクト",
        Summary = "ガベージコレクションなしでメモリの安全を保証する言語。所有権と借用をコンパイル時に検査し、LLVM で機械語にする。",
        Paradigm = "手続き型＋関数型＋トレイトによる抽象化",
        Typing = "静的型付け（強い型推論・所有権と借用・ライフタイム）",
        GeneratedForm = "ネイティブの実行ファイル（機械語）。途中に HIR・MIR・LLVM IR",
        Runtime = "OS の上で直接（ガベージコレクターは無い）",
        RuntimeGroup = "ネイティブ（機械語）",
        FileExtension = ".rs",
        BlockStyle = BlockStyle.Braces,
        Lex = new LexProfile
        {
            LineComments = ["//"],
            BlockComments = [("/*", "*/")],
            StringQuotes = ['"'],
            FallbackOperators = ["..=", "...", "<<=", ">>=", "::", "->", "=>", "..", "==", "!=", "<=", ">=", "&&", "||", "+=", "-=", "*=", "/=", "%=", "^=", "&=", "|=", "<<", ">>", "+", "-", "*", "/", "%", "^", "!", "&", "|", "=", "<", ">", "@", ".", ",", ";", ":", "#", "$", "?", "~", "(", ")", "[", "]", "{", "}", "'"],
        },
        Pipeline =
        [
            new("source", "ソース", "人が書いた文字", ".rs ファイル（クレート）", "クレート（コンパイルの単位）ごとにまとめてコンパイルする。", StageView.Source),
            new("lex", "字句解析", "文字の並び", "トークン木", "トークンを括弧で入れ子にした「トークン木」にする（マクロはこの単位で入力を受け取る）。", StageView.Tokens),
            new("parse", "構文解析・マクロ展開", "トークン木", "AST", "AST を作り、println! などのマクロを展開し、名前を解決する。", StageView.Tree),
            new("hir", "HIR・型検査", "AST", "HIR（型付き）", "for ループなどを単純な形にした高水準 IR（HIR）で、型推論・トレイトの解決を行う。", StageView.Semantic),
            new("mir", "MIR・借用検査", "HIR", "MIR（制御フローグラフ）", "中水準 IR（MIR）で借用チェッカーが所有権・借用・ライフタイムを検査する。ここが Rust の安全性の要。", StageView.Semantic),
            new("llvm", "コード生成（LLVM）", "MIR", "LLVM IR → 機械語", "ジェネリクスを型ごとに実体化（単相化）し、LLVM IR にして LLVM が最適化と機械語化を行う。", StageView.Generated),
            new("run", "リンク・実行", "オブジェクトファイル", "実行ファイル", "リンカーが 1 つの実行ファイルにまとめる。実行時の仕組みはごく小さい。", StageView.Run),
        ],
        RealKind = RealGenerationKind.ExternalTool,
        RealToolLabel = "rustc（MIR と LLVM IR）。［⑧ 実行環境］で rustup から作成できる",
        OfficialHome = "https://doc.rust-lang.org/reference/",
        ManualCommand = "rustc --emit=mir,llvm-ir,asm main.rs   # MIR・LLVM IR・アセンブリを出す\nrustc main.rs && ./main                # 実行ファイルを作って動かす",
        SemanticPoints = ["所有権（値の持ち主は 1 つ）", "借用（& と &mut の規則）", "ライフタイム", "トレイトの解決と単相化"],
        RuntimePoints = ["機械語をそのまま実行", "ガベージコレクターなし（スコープを抜けると解放）", "panic で巻き戻し"],
        SortOrder = 90,
    };

    private static LanguageInfo Go() => new()
    {
        Code = "go",
        Name = "Go",
        Vendor = Vendor.Oss,
        Provider = "Go プロジェクト（Google 発の OSS）",
        Summary = "小さな文法と速いコンパイルを重視した言語。ゴルーチンとチャネルで並行処理を書く。ランタイム（GC・スケジューラ）ごと 1 つの実行ファイルになる。",
        Paradigm = "手続き型＋インターフェースによる抽象化＋並行処理",
        Typing = "静的型付け（:= で型推論・ジェネリクスあり）",
        GeneratedForm = "ネイティブの実行ファイル（静的リンク、Go ランタイムを同梱）",
        Runtime = "Go ランタイム（ガベージコレクター・ゴルーチンのスケジューラ）",
        RuntimeGroup = "ネイティブ（機械語）",
        FileExtension = ".go",
        BlockStyle = BlockStyle.Braces,
        Lex = new LexProfile
        {
            LineComments = ["//"],
            BlockComments = [("/*", "*/")],
            StringQuotes = ['"', '`', '\''],
            FallbackOperators = CStyleOperators,
        },
        Pipeline =
        [
            new("source", "ソース", "人が書いた文字", ".go ファイル（パッケージ）", "パッケージ単位でコンパイルする。書式は gofmt で 1 つに決まる。", StageView.Source),
            new("scan", "字句解析", "文字の並び", "トークン", "行末に自動でセミコロンを入れる規則がある（仕様の Semicolons）。だから { を次の行に書けない。", StageView.Tokens),
            new("parse", "構文解析", "トークン", "構文木", "cmd/compile の syntax パッケージが木を作る。", StageView.Tree),
            new("types", "型検査", "構文木", "型の付いた木", "types2 パッケージが型を検査する（ジェネリクスの型引数もここで推論）。", StageView.Semantic),
            new("ir", "IR・最適化", "型の付いた木", "IR", "インライン化と、エスケープ解析（値をスタックに置けるか、ヒープに逃がすか）を行う。walk で式の評価順を決め、単純な形にする。", StageView.Semantic),
            new("ssa", "SSA・機械語", "IR", "SSA → 機械語", "静的単一代入（SSA）形式にして最適化し、規則に沿って CPU の命令を選ぶ。", StageView.Generated),
            new("link", "リンク・実行", "オブジェクト", "実行ファイル", "ランタイムを含めて 1 つの実行ファイルにする。起動するとランタイムが main ゴルーチンを動かす。", StageView.Run),
        ],
        RealKind = RealGenerationKind.ExternalTool,
        RealToolLabel = "go（go/ast・go/types とアセンブリ）。［⑧ 実行環境］で作成できる",
        OfficialHome = "https://go.dev/ref/spec",
        ManualCommand = "go build -gcflags=-S main.go     # 生成したアセンブリを表示\ngo build -gcflags=-m main.go     # インライン化・エスケープ解析の判断を表示\ngo run main.go                   # 実行",
        SemanticPoints = ["型検査（types2）", "エスケープ解析（スタックかヒープか）", "インターフェースは暗黙に満たす", "未使用の変数・import はエラー"],
        RuntimePoints = ["ゴルーチンのスケジューラ（M:N）", "並行ガベージコレクター", "チャネルによる通信"],
        SortOrder = 100,
    };

    private static LanguageInfo Ruby() => new()
    {
        Code = "ruby",
        Name = "Ruby",
        Vendor = Vendor.Oss,
        Provider = "Ruby コミュニティ（標準実装 CRuby）",
        Summary = "すべてが値（オブジェクト）で、ブロック付きのメソッド呼び出しを多用する言語。CRuby はソースを YARV の命令列にして仮想機械で実行する。",
        Paradigm = "純粋なオブジェクト指向＋ブロック（関数型の書き方）",
        Typing = "動的型付け（ダックタイピング）",
        GeneratedForm = "YARV 命令列（InstructionSequence）",
        Runtime = "YARV 仮想機械（YJIT などの JIT で機械語にもできる）",
        RuntimeGroup = "YARV（Ruby VM）",
        FileExtension = ".rb",
        BlockStyle = BlockStyle.EndKeyword,
        Lex = new LexProfile
        {
            LineComments = ["#"],
            BlockComments = [("=begin", "=end")],
            StringQuotes = ['"', '\''],
            SigilPrefixes = "@$:",
            IdentifierExtraPart = "_?!",
            FallbackOperators = ["**=", "<=>", "===", "...", "&&=", "||=", "**", "==", "!=", "=~", "!~", "<=", ">=", "&&", "||", "<<", ">>", "+=", "-=", "*=", "/=", "..", "::", "->", "=>", "&.", "+", "-", "*", "/", "%", "=", "<", ">", "!", "&", "|", "^", "~", "?", ":", ",", ".", ";", "(", ")", "[", "]", "{", "}"],
        },
        Pipeline =
        [
            new("source", "ソース", "人が書いた文字", ".rb ファイル", "括弧を省略したメソッド呼び出しや、do ～ end のブロックを多用する。", StageView.Source),
            new("parse", "字句解析・構文解析", "文字の並び", "構文木", "Ruby 3.4 から既定のパーサーは Prism。字句解析と構文解析が密接に連携する（同じ記号でも文脈で意味が変わるため）。", StageView.Tokens),
            new("ast", "構文木", "トークン", "AST", "ruby --dump=parsetree で木を見られる。", StageView.Tree),
            new("compile", "コンパイル", "AST", "YARV 命令列", "putobject・send・leave などのスタックマシン命令の列（ISeq）にする。ruby --dump=insns で見られる。", StageView.Generated),
            new("run", "VM 実行", "命令列", "画面への出力など", "YARV が命令を順に実行する。--yjit を付けると、よく動くメソッドを JIT で機械語にする。", StageView.Run),
        ],
        RealKind = RealGenerationKind.ExternalTool,
        RealToolLabel = "ruby（Prism の構文木と YARV 命令列）。［⑧ 実行環境］で作成できる",
        OfficialHome = "https://docs.ruby-lang.org/en/master/",
        ManualCommand = "ruby --dump=insns main.rb       # YARV の命令列を表示\nruby --dump=parsetree main.rb   # 構文木を表示\nruby --yjit main.rb             # YJIT を有効にして実行",
        SemanticPoints = ["ほぼすべてが実行時に決まる（メソッドの探索も実行時）", "オープンクラス（既存のクラスにも後から追加できる）", "ブロックとクロージャ"],
        RuntimePoints = ["YARV スタックマシン", "メソッドキャッシュ", "GVL（グローバル VM ロック）", "YJIT"],
        SortOrder = 110,
    };

    private static LanguageInfo Php() => new()
    {
        Code = "php",
        Name = "PHP",
        Vendor = Vendor.Oss,
        Provider = "The PHP Group（標準実装 Zend Engine）",
        Summary = "Web のサーバー側で広く使われる言語。Zend Engine がソースを opcode（命令列）にして実行し、OPcache が opcode を共有メモリに保存して使い回す。",
        Paradigm = "手続き型＋オブジェクト指向",
        Typing = "動的型付け（型宣言を書けば実行時に検査。strict_types で厳密に）",
        GeneratedForm = "opcode の配列（op_array）。OPcache が共有メモリに保存",
        Runtime = "Zend VM（PHP 8 から JIT もある）",
        RuntimeGroup = "Zend VM",
        FileExtension = ".php",
        BlockStyle = BlockStyle.Braces,
        Lex = new LexProfile
        {
            LineComments = ["//", "#"],
            BlockComments = [("/*", "*/")],
            StringQuotes = ['"', '\''],
            CaseInsensitiveKeywords = true,
            SigilPrefixes = "$",
            FallbackOperators = ["<?php", "?>", "===", "!==", "<=>", "**=", "??=", "?->", "...", "**", "??", "==", "!=", "<>", "<=", ">=", "&&", "||", "++", "--", "+=", "-=", "*=", "/=", ".=", "%=", "->", "=>", "::", "<<", ">>", "+", "-", "*", "/", "%", ".", "=", "<", ">", "!", "&", "|", "^", "~", "?", ":", ",", ";", "(", ")", "[", "]", "{", "}", "@"],
        },
        Pipeline =
        [
            new("source", "ソース", "人が書いた文字", ".php ファイル", "<?php から後が PHP のコード。それより前は HTML としてそのまま出力される。", StageView.Source),
            new("lex", "字句解析", "文字の並び", "トークン", "re2c で作られた字句解析器がトークンにする（token_get_all() で同じ結果を見られる）。", StageView.Tokens),
            new("parse", "構文解析", "トークン", "AST", "PHP 7 から、構文解析の結果をいったん AST にしてからコンパイルする。", StageView.Tree),
            new("compile", "コンパイル", "AST", "opcode の配列", "ECHO・ADD・ASSIGN・JMPZ などの命令の列（op_array）にする。", StageView.Generated),
            new("opcache", "OPcache", "opcode", "最適化した opcode（共有メモリ）", "一度コンパイルした結果を共有メモリに置き、次のリクエストではコンパイルを省く。", StageView.Generated),
            new("run", "実行", "opcode", "画面（HTML）への出力", "Zend VM が opcode を実行する。PHP 8 からは JIT で機械語にもできる。", StageView.Run),
        ],
        RealKind = RealGenerationKind.ExternalTool,
        RealToolLabel = "php（字句と Zend VM の opcode）。［⑧ 実行環境］で作成できる",
        OfficialHome = "https://www.php.net/manual/en/langref.php",
        ManualCommand = "phpdbg -n -p* main.php   # コンパイルした opcode を表示（各命令にソースの行 L が付く。phpdbg は PHP に同梱）\nphp main.php             # 実行",
        SemanticPoints = ["変数は $ で始まり宣言は不要", "型宣言は実行時に検査（declare(strict_types=1) で厳密に）", "名前空間とオートロード"],
        RuntimePoints = ["リクエストごとに最初から実行（共有しない）", "OPcache で opcode を使い回す", "参照カウント＋循環ガベージコレクション", "JIT（PHP 8 以降）"],
        SortOrder = 120,
    };
}
