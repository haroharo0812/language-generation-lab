using LangGenLab.Core.Models;

namespace LangGenLab.Core.Catalog;

public static partial class LessonCatalog
{
    private const string Jls = "https://docs.oracle.com/javase/specs/jls/se25/html/";
    private const string PlsqlRef = "https://docs.oracle.com/en/database/oracle/oracle-database/26/lnpls/";

    // ───────────────────────── Java ─────────────────────────
    private static IEnumerable<Lesson> Java()
    {
        yield return L("java", LessonTopic.Hello, "クラスと main メソッド",
            """
            public class Main {
                public static void main(String[] args) {
                    System.out.println("こんにちは、Java");
                    System.out.println("1 + 2 = " + (1 + 2));
                }
            }
            """,
            [
                "Java のコードはクラスの中に書く。public なクラスの名前はファイル名と同じにする（Main.java）。",
                "public static void main(String[] args) が入口のメソッド。",
                "\"1 + 2 = \" + (1 + 2) は定数式なので、コンパイル時に 1 つの文字列 \"1 + 2 = 3\" になる（JLS 15.29）。",
            ],
            [
                N("public class Main", "1 つのクラスが 1 つの .class ファイルになる。"),
                N("public static void main", "main メソッド。バイトコードでは static メソッド main([Ljava/lang/String;)V になる。"),
                N("こんにちは", "getstatic で System.out を取り、ldc で文字列を積み、invokevirtual で println を呼ぶ。"),
                N("1 + 2 =", "定数式なので、ldc \"1 + 2 = 3\" の 1 命令になる。足し算の命令は出ない。"),
            ],
            "［バイトコード］で getstatic・ldc・invokevirtual の 3 命令の組と、2 つ目の println の前の ldc が \"1 + 2 = 3\"（連結済み）になっていることを確かめる。［定数プール］で文字列とメソッドの参照を見る。",
            Jls + "jls-12.html#jls-12.1.4");

        yield return L("java", LessonTopic.Variables, "型・var・定数・文字列の連結",
            """
            public class Main {
                static final int TAX = 10;               // 定数: 使う場所に値が埋め込まれる
                public static void main(String[] args) {
                    int count = 3;
                    double price = 120.5;
                    var name = "りんご";                  // var: 局所変数の型推論（Java 10）
                    long big = 10_000_000_000L;          // 桁区切りの _ と L 接尾辞
                    double total = price * count * (100 + TAX) / 100;
                    System.out.println(name + " を " + count + " 個: " + total + " 円 " + big);
                }
            }
            """,
            [
                "基本型（int・double・long など）とクラス型（String など）がある。基本型はオブジェクトではない。",
                "static final で初期値が定数式のフィールドは「定数変数」。使った場所に値がコンパイル時に埋め込まれる。",
                "文字列の + は、Java 9 から invokedynamic（StringConcatFactory）で実行時に組み立てる形にコンパイルされる（JEP 280）。",
            ],
            [
                N("static final int TAX", "定数変数。使う側のバイトコードに 10 が直接入る。"),
                N("int count = 3", "局所変数は番号（スロット）で扱われる。iconst_3 と istore。"),
                N("var name", "var は型を書かないだけで、name の型は String に決まる。"),
                N("10_000_000_000L", "long の定数は定数プールに入り、ldc2_w で積まれる。"),
                N("(100 + TAX)", "100 + TAX は定数 110 に畳み込まれ、double の式の中なので 110.0 として定数プールに入る。int の count は i2d で double に変換される。"),
                N("System.out.println(name", "文字列の連結は invokedynamic makeConcatWithConstants の 1 命令になる。"),
            ],
            "［バイトコード］で ldc2_w の double 110.0（TAX の足し算はコンパイル時に済んでいる）、i2d（int → double の変換）、invokedynamic の makeConcatWithConstants を確かめる。",
            Jls + "jls-4.html#jls-4.12.4");

        yield return L("java", LessonTopic.Control, "for・if・switch 式・拡張 for",
            """
            public class Main {
                public static void main(String[] args) {
                    int sum = 0;
                    for (int i = 1; i <= 5; i++) {
                        if (i % 2 == 0) continue;
                        sum += i;
                    }
                    System.out.println(sum);
                    String size = switch (sum) {          // switch 式（Java 14）
                        case 9 -> "ちょうど 9";
                        default -> "9 以外";
                    };
                    System.out.println(size);
                    for (char c : "ABC".toCharArray()) System.out.print(c);
                }
            }
            """,
            [
                "for・if は C# とほぼ同じ書き方。バイトコードでは比較つきの分岐命令（if_icmpgt など）になる。",
                "switch 式（->）は値を返す。フォールスルー（下の case に落ちること）が無い。",
                "拡張 for（for (x : 配列)）は、コンパイラーが添字のループに書き換える（脱糖）。",
            ],
            [
                N("for (int i = 1", "条件の i <= 5 は、if_icmpgt（i > 5 なら抜ける）の分岐命令になる。"),
                N("if (i % 2 == 0) continue", "irem（余り）と ifne の分岐。continue は i++ の場所への goto になる。"),
                N("sum += i", "iinc ではなく iload・iadd・istore（足すのが変数なので）。i++ は iinc 1 命令。"),
                N("switch (sum)", "整数の switch は lookupswitch（または tableswitch）命令になる。"),
                N("for (char c :", "配列の拡張 for は、配列の長さ（arraylength）と添字の読み出し（caload）のループに書き換えられる。"),
            ],
            "［バイトコード］で if_icmpgt・goto・iinc、switch の lookupswitch、拡張 for の arraylength と caload を確かめる。［対応図］で 1 行から複数の命令ができる様子を見る。",
            Jls + "jls-14.html#jls-14.14.2");

        yield return L("java", LessonTopic.Functions, "static メソッド・可変長引数・ラムダ",
            """
            public class Main {
                static int square(int x) { return x * x; }

                static int sum(int... values) {          // 可変長引数は配列になる
                    int total = 0;
                    for (int v : values) total += square(v);
                    return total;
                }

                public static void main(String[] args) {
                    System.out.println(sum(1, 2, 3));
                    java.util.function.IntUnaryOperator twice = x -> x * 2;   // ラムダ
                    System.out.println(twice.applyAsInt(21));
                }
            }
            """,
            [
                "static メソッドはインスタンスを作らずに呼べる。invokestatic 命令で呼ばれる。",
                "可変長引数（int...）は、呼び出し側で配列を作って渡す形にコンパイルされる。",
                "ラムダは匿名クラスにはならず、private static なメソッド（lambda$main$0）と invokedynamic で実行時に結び付けられる。",
            ],
            [
                N("static int square", "iload_0・iload_0・imul・ireturn の 4 命令になる。"),
                N("int... values", "引数の型は int[]（記述子では [I）。"),
                N("sum(1, 2, 3)", "呼び出し側で newarray int と iastore が 3 回出てから invokestatic sum。"),
                N("x -> x * 2", "invokedynamic（LambdaMetafactory）で IntUnaryOperator のオブジェクトを作る。本体は lambda$main$0 メソッドになる。"),
            ],
            "［バイトコード］で newarray と iastore、invokedynamic、そして lambda$main$0 という名前の private static メソッドがあることを確かめる。",
            Jls + "jls-15.html#jls-15.27");

        yield return L("java", LessonTopic.Types, "record・sealed・パターンの switch",
            """
            public class Main {
                record Point(int x, int y) {               // record（Java 16）
                    double length() { return Math.sqrt(x * x + y * y); }
                }

                sealed interface Shape permits Circle, Square {}
                record Circle(double r) implements Shape {}
                record Square(double side) implements Shape {}

                static double area(Shape s) {
                    return switch (s) {                    // パターンマッチの switch（Java 21）
                        case Circle c -> Math.PI * c.r() * c.r();
                        case Square q -> q.side() * q.side();
                    };
                }

                public static void main(String[] args) {
                    var p = new Point(3, 4);
                    System.out.println(p + " " + p.length());
                    System.out.println(area(new Circle(1)) + " " + area(new Square(2)));
                }
            }
            """,
            [
                "record はデータを運ぶためのクラス。コンストラクター・アクセサー（x()）・equals・hashCode・toString を自動で作る。",
                "sealed と permits で、継承してよいクラスを限定できる。switch はすべての場合を書けば default が要らない。",
                "入れ子の型は、別の .class ファイル（Main$Point.class など）になる。",
            ],
            [
                N("record Point", "Main$Point.class になる。toString・equals・hashCode は invokedynamic（ObjectMethods）で実装される。"),
                N("sealed interface Shape", "PermittedSubclasses 属性に Circle と Square が記録される。"),
                N("return switch (s)", "型のパターンの switch は invokedynamic（SwitchBootstraps.typeSwitch）で、どの case かを決める。"),
                N("case Circle c", "c.r() はコンパイラーが作ったアクセサーの呼び出し。"),
                N("new Point(3, 4)", "new・dup・invokespecial <init> の 3 命令でオブジェクトを作る。"),
            ],
            "［バイトコード］の Main$Point などの別クラスと、area の invokedynamic typeSwitch を確かめる。［実行結果］で record の toString の形（Point[x=3, y=4]）を見る。",
            Jls + "jls-8.html#jls-8.10");

        yield return L("java", LessonTopic.Special, "コンパクトなソースファイル（Java 25）",
            """
            // Java 25 の「コンパクトなソースファイル」（JEP 512）: class を書かずに main を書ける
            String greet(String name) {
                return "こんにちは、" + name;
            }

            void main() {
                IO.println(greet("Java 25"));
                IO.println(List.of(1, 2, 3).stream().mapToInt(i -> i * i).sum());
            }
            """,
            [
                "Java 25 から、クラス宣言を書かずにメソッドを並べたファイル（コンパクトなソースファイル）を書ける（JEP 512）。",
                "コンパイラーがファイル名と同じ名前のクラスを暗黙に宣言し、メソッドはそのクラスのメンバーになる。",
                "main はインスタンスメソッドで、引数も省略できる。java.base モジュールの公開クラス（List など）は import しなくても使える。",
            ],
            [
                N("// Java 25", "コメント。JEP 512 は JDK 25 で正式機能になった。"),
                N("String greet", "暗黙に宣言されたクラス Main のインスタンスメソッドになる。"),
                N("void main()", "引数なし・static なしの main。起動時に JVM がインスタンスを作ってから呼ぶ。"),
                N("IO.println", "java.lang.IO クラス（Java 25）。System.out.println より短く書ける。"),
                N("List.of(1, 2, 3)", "import が無くても List が使える（java.base の自動 import）。"),
            ],
            "［バイトコード］で、書いていないクラス Main ができ、greet と main がインスタンスメソッド（static でない）になっていることを確かめる。［構文木］のクラスの部分も見る。",
            "https://openjdk.org/jeps/512");
    }

    // ───────────────────────── PL/SQL ─────────────────────────
    private static IEnumerable<Lesson> PlSql()
    {
        yield return L("plsql", LessonTopic.Hello, "無名ブロック",
            """
            -- 無名ブロック: DECLARE（宣言部）・BEGIN（実行部）・END
            DECLARE
                v_message VARCHAR2(100) := 'こんにちは、PL/SQL';
            BEGIN
                DBMS_OUTPUT.PUT_LINE(v_message);
                DBMS_OUTPUT.PUT_LINE('1 + 2 = ' || (1 + 2));
            END;
            /
            """,
            [
                "PL/SQL はブロック構造。DECLARE（宣言部・省略可）、BEGIN（実行部）、EXCEPTION（例外処理部・省略可）、END で 1 つのブロック。",
                ":= が代入、|| が文字列の連結（SQL と同じ）。",
                "SQL*Plus や SQLcl では、最後の / でブロックをデータベースに送って実行する。",
            ],
            [
                N("-- 無名ブロック", "-- から行末はコメント。"),
                N("DECLARE", "宣言部の始まり。変数・定数・カーソル・型を宣言する。"),
                N("v_message VARCHAR2", "VARCHAR2(100) は最大 100 バイト（設定により文字）の可変長文字列。"),
                N("BEGIN", "実行部の始まり。"),
                N("DBMS_OUTPUT.PUT_LINE(v_message)", "DBMS_OUTPUT パッケージのプロシージャ呼び出し。表示はバッファーに溜まり、クライアントが受け取る。"),
                N("END;", "ブロックの終わり。"),
            ],
            "このブロックは、データベースに送られると、その場でコンパイルされて実行される（名前の無いブロックは保存されない）。",
            PlsqlRef + "plsql-language-fundamentals.html",
            """
            【図解（公式資料に沿った説明）。［⑧ 実行環境］で Oracle AI Database Free を作成すると、本物のコンパイル結果（PL/Scope など）も見られます】

            ① 字句解析: DECLARE・BEGIN・END などの予約語、識別子 v_message、文字列 'こんにちは、PL/SQL'、記号 := || ( ) ; に分かれる。大文字小文字は区別しない。
            ② 構文解析: 「無名ブロック」の木になる。宣言部（変数宣言 1 つ）と実行部（プロシージャ呼び出し 2 つ）を持つ。
            ③ 意味解析: DBMS_OUTPUT.PUT_LINE がパッケージ DBMS_OUTPUT のプロシージャであることを名前解決し、引数の型（VARCHAR2）を確かめる。
               '1 + 2 = ' || (1 + 2) では、数値 3 が文字列に暗黙変換される。
            ④ コード生成: 無名ブロックは、その場でコンパイルされて実行され、データディクショナリには保存されない。
            ⑤ 実行: PL/SQL エンジンが実行し、DBMS_OUTPUT のバッファーに 2 行が溜まる。SQL*Plus の SET SERVEROUTPUT ON でクライアントに表示される。
            """);

        yield return L("plsql", LessonTopic.Variables, "型・%TYPE・定数",
            """
            DECLARE
                c_tax      CONSTANT PLS_INTEGER := 10;        -- 定数
                v_count    PLS_INTEGER := 3;                   -- 機械の整数で計算される型
                v_price    NUMBER(7, 1) := 120.5;              -- 10 進の数（全体の桁と小数点以下の桁）
                v_name     employees.last_name%TYPE;           -- 表の列と同じ型にそろえる
                v_total    NUMBER;
            BEGIN
                v_name  := 'りんご';
                v_total := v_price * v_count * (100 + c_tax) / 100;
                DBMS_OUTPUT.PUT_LINE(v_name || ' を ' || v_count || ' 個: ' || v_total || ' 円');
            END;
            /
            """,
            [
                "NUMBER は 10 進の数（ソフトウェアで計算）。PLS_INTEGER は機械の整数の演算で計算されるので速い。",
                "%TYPE は「その列（または変数）と同じ型」。表の定義が変わっても、コンパイルし直せば追従する。",
                "CONSTANT を付けると、宣言のときの値から変えられない。",
                "この例は HR サンプルスキーマの employees 表があることを前提にしている。",
            ],
            [
                N("c_tax", "CONSTANT の宣言。代入しようとするとコンパイルエラー（PLS-00363）。"),
                N("v_count", "PLS_INTEGER は符号付き 32 ビットの範囲の整数。"),
                N("NUMBER(7, 1)", "全体 7 桁・小数点以下 1 桁。"),
                N("%TYPE", "employees 表の last_name 列と同じ型になる。表への依存関係が記録される。"),
                N("v_total :=", "PLS_INTEGER と NUMBER をまぜた計算は NUMBER で行われる。"),
            ],
            "%TYPE を使うと、このブロック（や保存したプログラム）は employees 表に依存する。表の列の型を変えると、保存したプログラムは無効（INVALID）になり、次の実行で再コンパイルされる。",
            PlsqlRef + "plsql-data-types.html",
            """
            【図解（Oracle Database の中で起きること）】

            ① 意味解析で、employees.last_name%TYPE を表の定義から解決し、v_name の型を決める（例: VARCHAR2(25)）。
               保存したプログラム（プロシージャなど）なら、この依存関係が USER_DEPENDENCIES で見られる。
            ② c_tax は定数なので、(100 + c_tax) はコンパイル時に計算できる。
            ③ v_count（PLS_INTEGER）は機械の整数演算、v_price（NUMBER）は 10 進の演算で計算される。
            ④ PLSQL_CODE_TYPE が INTERPRETED（既定）なら PL/SQL のバイトコード、NATIVE なら機械語にコンパイルされる。
            """);

        yield return L("plsql", LessonTopic.Control, "FOR ループ・IF・CONTINUE",
            """
            DECLARE
                v_sum PLS_INTEGER := 0;
            BEGIN
                FOR i IN 1 .. 5 LOOP
                    CONTINUE WHEN MOD(i, 2) = 0;
                    v_sum := v_sum + i;
                END LOOP;
                IF v_sum > 5 THEN
                    DBMS_OUTPUT.PUT_LINE('5 より大きい: ' || v_sum);
                ELSE
                    DBMS_OUTPUT.PUT_LINE('5 以下');
                END IF;
            END;
            /
            """,
            [
                "FOR i IN 1 .. 5 LOOP ～ END LOOP。カウンター i は宣言しなくてよく、ループの中だけで使える。",
                "CONTINUE WHEN 条件 で、条件が成り立つときだけ次の回へ進む（Oracle Database 11g から）。",
                "IF ～ THEN ～ ELSIF ～ ELSE ～ END IF。ELSIF の綴りに注意（ELSEIF ではない）。",
            ],
            [
                N("FOR i IN 1 .. 5 LOOP", "数値 FOR ループ。i は暗黙に宣言される PLS_INTEGER。"),
                N("CONTINUE WHEN", "条件つきの CONTINUE 文。"),
                N("END LOOP", "ループの終わり。"),
                N("IF v_sum > 5 THEN", "IF 文の始まり。"),
                N("END IF", "IF 文の終わり。"),
            ],
            "ブロックの入れ子（BEGIN の中の FOR、その中の文）は［構造］の図で見られる。",
            PlsqlRef + "plsql-control-statements.html",
            """
            【図解】

            ① 構文解析で、LOOP ～ END LOOP と IF ～ END IF の入れ子の木ができる。
            ② 最適化（PLSQL_OPTIMIZE_LEVEL、既定 2）で、不要な計算の除去などが行われる。
            ③ 生成されたコードは、ループの先頭へ戻る分岐と、条件による分岐を持つ。
            ④ SQL を含まないので、PL/SQL エンジンだけで実行され、SQL エンジンとの切り替えは起きない。
            """);

        yield return L("plsql", LessonTopic.Functions, "ストアドファンクションとプロシージャ",
            """
            CREATE OR REPLACE FUNCTION square_of (p_x IN NUMBER) RETURN NUMBER
                DETERMINISTIC
            IS
            BEGIN
                RETURN p_x * p_x;
            END square_of;
            /

            CREATE OR REPLACE PROCEDURE show_square (p_x IN NUMBER, p_result OUT NUMBER) IS
            BEGIN
                p_result := square_of(p_x);
                DBMS_OUTPUT.PUT_LINE(p_x || ' の 2 乗は ' || p_result);
            END show_square;
            /
            """,
            [
                "CREATE FUNCTION / PROCEDURE で作ると、コンパイル結果がデータベースに保存され、何度でも呼べる（ストアドプログラム）。",
                "引数のモード: IN（入力・既定）、OUT（出力）、IN OUT（両方）。",
                "DETERMINISTIC は「同じ入力なら同じ結果」という宣言。関数索引などで使える。",
            ],
            [
                N("CREATE OR REPLACE FUNCTION", "関数の作成。同じ名前があれば置き換える。"),
                N("DETERMINISTIC", "結果が入力だけで決まることを宣言する。"),
                N("RETURN p_x * p_x", "関数は RETURN で値を返す。"),
                N("CREATE OR REPLACE PROCEDURE", "プロシージャは値を返さない。結果は OUT 引数で返す。"),
                N("p_result := square_of(p_x)", "ほかのストアドファンクションの呼び出し。show_square は square_of に依存する。"),
            ],
            "保存したプログラムは USER_OBJECTS（STATUS が VALID / INVALID）や USER_SOURCE（ソース）で確かめられる。コンパイルエラーは SHOW ERRORS か USER_ERRORS で見る。",
            PlsqlRef + "plsql-subprograms.html",
            """
            【図解】

            ① CREATE 文を実行すると、PL/SQL コンパイラーがその場でコンパイルする。
            ② ソースは USER_SOURCE に、構文木由来の中間表現（DIANA）とシステムコードはデータベースに保存される（公式資料「PL/SQL Program Limits」）。
            ③ show_square は square_of を呼ぶので、依存関係（show_square → square_of）が記録される。
               square_of を作り直すと、show_square は INVALID になり、次に呼ばれたときに自動で再コンパイルされる。
            ④ 呼び出すと、PL/SQL エンジンが保存済みのコードを読み込んで実行する（SQL からは SELECT square_of(3) FROM dual でも呼べる）。
            """);

        yield return L("plsql", LessonTopic.Types, "パッケージ・レコード型・連想配列",
            """
            CREATE OR REPLACE PACKAGE shop_pkg IS
                TYPE item_rec IS RECORD (name VARCHAR2(50), price NUMBER);
                TYPE item_tab IS TABLE OF item_rec INDEX BY PLS_INTEGER;
                FUNCTION total(p_items item_tab) RETURN NUMBER;
            END shop_pkg;
            /

            CREATE OR REPLACE PACKAGE BODY shop_pkg IS
                FUNCTION total(p_items item_tab) RETURN NUMBER IS
                    v_sum NUMBER := 0;
                BEGIN
                    FOR i IN 1 .. p_items.COUNT LOOP
                        v_sum := v_sum + p_items(i).price;
                    END LOOP;
                    RETURN v_sum;
                END total;
            END shop_pkg;
            /
            """,
            [
                "パッケージは「仕様部（外に見せる宣言）」と「本体（実装）」に分けて作る。",
                "RECORD は項目をまとめた型、TABLE OF … INDEX BY は連想配列（添字つきの集まり）。",
                "仕様部を変えずに本体だけ作り直せば、パッケージを使う側は無効にならない。",
            ],
            [
                N("CREATE OR REPLACE PACKAGE shop_pkg", "仕様部。外から使える型と関数の宣言だけを書く。"),
                N("IS RECORD", "レコード型の宣言。"),
                N("INDEX BY PLS_INTEGER", "連想配列の型。添字は PLS_INTEGER。"),
                N("PACKAGE BODY", "本体。仕様部で宣言した関数の実装を書く。"),
                N("p_items(i).price", "連想配列の i 番目のレコードの項目を読む。"),
            ],
            "仕様部と本体は別々にコンパイルされる。本体だけを直すときは CREATE OR REPLACE PACKAGE BODY だけを実行する。",
            PlsqlRef + "plsql-packages.html",
            """
            【図解】

            ① 仕様部をコンパイルすると、型と関数の「形」が保存される。ほかのプログラムはこの仕様部に依存する。
            ② 本体をコンパイルすると、関数の中身（ループ・加算）のコードが保存される。
            ③ 本体だけを作り直しても、仕様部が変わらなければ、使う側は INVALID にならない（依存は仕様部に対して記録されるため）。
            ④ パッケージの変数・状態は、セッション（接続）ごとに別々に持たれる。
            """);

        yield return L("plsql", LessonTopic.Special, "SQL との一体化（BULK COLLECT・FORALL）",
            """
            DECLARE
                TYPE id_tab IS TABLE OF employees.employee_id%TYPE;
                v_ids id_tab;
            BEGIN
                -- 1 行ずつではなく、まとめて取り出す（SQL エンジンとの往復を減らす）
                SELECT employee_id BULK COLLECT INTO v_ids
                  FROM employees
                 WHERE department_id = 50;

                -- FORALL は、配列ぶんの UPDATE をまとめて SQL エンジンに渡す
                FORALL i IN 1 .. v_ids.COUNT
                    UPDATE employees SET salary = salary * 1.02 WHERE employee_id = v_ids(i);

                DBMS_OUTPUT.PUT_LINE(SQL%ROWCOUNT || ' 行を更新');
                ROLLBACK;  -- 学習用なので取り消す
            END;
            /
            """,
            [
                "PL/SQL の中に SQL 文をそのまま書ける。コンパイル時に、表・列の存在と型も検査される（静的 SQL）。",
                "SQL 文は SQL エンジンが実行する。PL/SQL エンジンとの切り替え（コンテキストスイッチ）が行ごとに起きると遅いので、BULK COLLECT と FORALL でまとめる。",
                "SQL%ROWCOUNT は直前の SQL 文が処理した行数（暗黙カーソルの属性）。",
            ],
            [
                N("TABLE OF employees.employee_id%TYPE", "列と同じ型の値を並べたコレクション（ネストした表）の型。"),
                N("BULK COLLECT INTO", "結果の全行を 1 回でコレクションに入れる。"),
                N("FORALL i IN", "FORALL はループではなく、1 つの SQL 文を配列ぶんまとめて実行する命令。"),
                N("SQL%ROWCOUNT", "FORALL で更新した合計の行数。"),
                N("ROLLBACK", "学習用なので変更を取り消す。"),
            ],
            "静的 SQL はコンパイル時に検査されるので、列名を間違えると実行前にエラー（PL/SQL: ORA-00904 など）になる。",
            PlsqlRef + "plsql-optimization-and-tuning.html",
            """
            【図解】

            ① コンパイル時に、SELECT・UPDATE 文の表と列を名前解決し、employees 表への依存関係を記録する。
            ② 埋め込みの SQL 文は、変数（v_ids(i) など）を結合変数に置き換えた形で SQL エンジンに渡される。
            ③ BULK COLLECT は、結果の全行を 1 回の受け渡しでコレクションに入れる。
            ④ FORALL は、UPDATE 文を 1 回の受け渡しで配列の要素ぶん実行する（行ごとの往復が無くなる）。
            ⑤ 参考: PLSQL_OPTIMIZE_LEVEL が 2 以上（既定）だと、カーソル FOR ループはコンパイラーが自動で 100 行ずつまとめて取り出す形に最適化する。
            """);
    }
}
