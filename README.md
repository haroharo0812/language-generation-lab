# コード生成ラボ ― 言語の構造から、プログラムが生成されるまで

開発言語の「構造（字句・構文・意味）」から、コンパイラーが何を生成し、どう実行されるかまでを、
**詳細なコードの書き方**と**本当に生成されたプログラム（IL・バイトコード・JavaScript・構文木）**を対応させて学ぶ Windows アプリです。
まず図でイメージを掴み、次にコードの 1 行と生成物の命令の対応を確かめる、という順で使います。

- C# .NET 10 WinForms ＋ SQL Server 2022 Express（DB `LangGenLabDb`）
- 対象 12 言語（Microsoft 5・Oracle 2・OSS 5）、レッスン 72 本（各言語 6 題目）
- 言語仕様の定義（キーワード・演算子・版・機能）を **各言語の公式 26 か所から取得して SQL Server に格納**し、差分と更新履歴を記録
- 低スペックの PC（Intel N95・4 コア）で動作確認済み：2 回目以降の起動 約 3 秒、待機中の使用メモリ 約 90 MB

![全体図](docs/screenshots/01_全体図.png)

## 対象言語と、このPCでの生成

| 提供 | 言語 | 生成されるもの | このPCでの生成（2026-10-24 実測） |
|---|---|---|---|
| Microsoft | C# | IL＋メタデータ＋PDB | **本物**（Roslyn 5.9.0 をアプリに同梱。構文木・字句・意味解析・IL・実行） |
| Microsoft | Visual Basic | IL＋メタデータ＋PDB | **本物**（Roslyn VisualBasic 5.9.0 を同梱） |
| Microsoft | F# | IL＋メタデータ＋PDB | **本物**（.NET SDK 10.0.402 に入っている fsc.dll） |
| Microsoft | TypeScript | JavaScript＋.d.ts＋ソースマップ | **本物**（tsc 7.0.2。画面の［TypeScript を導入］でアプリ専用フォルダーに npm で導入） |
| Microsoft | PowerShell | AST（→ LINQ 式ツリー） | **本物**（pwsh 7.6.8 の公開パーサーで字句と AST） |
| Oracle | Java | .class（バイトコード・定数プール） | **本物**（JDK 25 の javac・javap、javac の構文木 API） |
| Oracle | PL/SQL | DIANA → システムコード／機械語 | 図解（Oracle Database が必要。字句・構造は本アプリの解析） |
| OSS | Python | コードオブジェクト（バイトコード） | **本物**（Python 3.14.6 の tokenize・ast・symtable・dis） |
| OSS | Rust | HIR → MIR → LLVM IR → 機械語 | 図解（rustc があれば生成物をそのまま表示） |
| OSS | Go | SSA → 機械語（ランタイム同梱） | 図解（go があれば同上） |
| OSS | Ruby | YARV 命令列 | 図解（ruby があれば同上） |
| OSS | PHP | opcode（Zend VM） | 図解（php があれば同上） |

「図解」の言語も、字句（トークン）とブロックの入れ子は、DB の定義を使う本アプリの解析で実際に表示します。
Go・Rust・Ruby・PHP の公式ツールを使う生成は、このPCに無いため**動作は未確認**です（公式のコマンドで出力をそのまま表示するだけの作り）。

## 画面

| タブ | 内容 |
|---|---|
| ① 全体図 | 提供元ごとの言語と、最後に何の上で動くか（CLR・JVM・CPython VM・機械語など）を線で結んだ図 |
| ② 言語の構造 | 字句 → 構文 → 意味 → 生成 → 実行 の 5 層の図と、DB に入っている字句の定義（公式の説明・URL つき） |
| ③ 生成の過程 | 中心の画面。レッスンのコード（行ごとの解説・書き方のポイント）と、生成の各段（字句・構文木・意味解析・生成物・**対応図**・実行結果）を並べる。段の図を押すとその段の生成物へ、コードの行を選ぶと全部の図でその行から作られたものが光る。コードを書き換えて［生成する］で作り直せる |
| ④ 言語の比較 | 同じ題目（例: 分岐と繰り返し）を 2 言語で並べ、書き方と生成物を比べる。12 言語の早見表 |
| ⑤ 版の歴史 | 公式から取り込んだ版の年表と、その版で入った機能（C# の版の履歴・JEP・Rust の RELEASES など） |
| ⑥ 定義の更新 | 手動の更新。STEP 1 で公式 26 か所から取得して差分を見る（定義は変えない）→ STEP 2 で選んだ差分だけ反映 |
| ⑦ 更新履歴 | 取得の記録と、反映した変化（追加・削除・変更・区分変更・初期登録）の一覧 |

上端の帯には、どの画面からも「いまの定義の件数・公式から最終取得した日時・最終反映・未反映の差分」が見えます。

| ③ 生成の過程（C#: 1 行から IL の命令ができる対応図） | ③ 生成の過程（Python: クロージャのバイトコード） |
|---|---|
| ![](docs/screenshots/07_生成の過程_CSharp_対応図.png) | ![](docs/screenshots/18_Python_クロージャ_バイトコード.png) |
| ③ Java: record・パターンの switch のバイトコード | ③ TypeScript: enum は JavaScript に実体が残る |
| ![](docs/screenshots/14_Java_record_バイトコード.png) | ![](docs/screenshots/12_TypeScript_enum_対応図.png) |
| ③ C#: Roslyn 本物の構文木 | ③ PL/SQL: 図解と公式のコマンド |
| ![](docs/screenshots/04_生成の過程_CSharp_構文木.png) | ![](docs/screenshots/16_PLSQL_図解.png) |
| ② 言語の構造 | ⑤ 版の歴史 |
| ![](docs/screenshots/02_言語の構造_CSharp.png) | ![](docs/screenshots/27_版の歴史_Python.png) |
| ⑥ 定義の更新（画面から STEP 1 を実行） | ⑦ 更新履歴 |
| ![](docs/screenshots/29_定義の更新_STEP1を実行.png) | ![](docs/screenshots/30_更新履歴.png) |

全 30 枚は [docs/screenshots](docs/screenshots) にあります（アプリの `--shots` で、本当に生成・取得した状態を撮影）。

## 定義の取得元（すべて各言語の公式）

| 言語 | 字句（キーワード・演算子） | 版・機能 |
|---|---|---|
| C# | dotnet/docs の keywords/index.md・operators/index.md（優先順位つき） | dotnet/csharplang の Language-Version-History.md |
| Visual Basic | dotnet/docs の keywords/index.md | whats-new/index.md |
| F# | keyword-reference.md（予約・OCaml 由来・将来の予約・予約解除） | docs/fsharp/toc.yml の What's new |
| TypeScript | 公式コンパイラー（Go 製）の scanner.go と kind_generated.go（区分は Kind の範囲で判定） | GitHub Releases |
| PowerShell | PowerShell-Docs の about_Language_Keywords.md（最新の安定版のフォルダーを metadata.json から決定） | GitHub Releases ＋ LTS の系列 |
| Java | Java 言語仕様（JLS）最新版 §3.9（docs.oracle.com/javase/specs/ から最新の SE を判定。2026-10-24 時点 SE 27） | 仕様の一覧（SE の版）・OpenJDK の JEP 0（版ごとの JEP） |
| PL/SQL | PL/SQL Language Reference 付録 D（表 D-1・D-2） | Changes in This Release（26ai） |
| Python | CPython の Lib/keyword.py（kwlist・softkwlist） | peps.python.org/api/release-cycle.json |
| Rust | The Rust Reference の keywords.md（strict・reserved・weak） | rust-lang/rust の RELEASES.md（Language 節） |
| Go | The Go Programming Language Specification（Keywords・Operators） | go.dev/doc/devel/release |
| Ruby | ruby/ruby の doc/syntax/keywords.rdoc | ruby-lang.org の _data/releases.yml |
| PHP | php/doc-en の appendices/reserved.xml | php.net の releases API |

2026-10-24 の実測: 26 か所すべて取得成功（約 37 秒）、字句 1,399・版 1,143・機能 831 件。続けてもう一度取得すると 26 か所とも「差分なし」。
この結果をアプリに同梱しているので（`seed.json`）、初めて起動した PC でもネットにつながずに学習を始められます。

### 更新のしくみ

1. **STEP 1（取得して差分を見る）**: 1 か所ずつ順に取得し、読み取った定義と DB の定義（その取得元のもの）を比べて、差分を `t_diff` に記録する。定義はまだ変えない
2. **STEP 2（反映する）**: 人が選んだ差分だけを `m_spec_item`・`m_version`・`m_feature` に反映し、`t_change_history` に「いつ・何が・どう変わったか」を記録する
- 同じ語が別の区分へ移ったもの（例: 文脈キーワード → 予約語）は、削除＋追加ではなく **区分変更** として 1 件にまとめる
- 読めた件数が想定の最低件数を下回る・いまの定義の半分を下回るときは、公式ページの模様替えとみなして **削除の反映を止める**（理由を表示）
- 取得元ごとに本文の SHA-256 を記録し、前回から本文が変わったかも分かる
- 反映すると、字句の色分け・構造図・年表がすぐに新しい定義に変わる（本アプリの字句解析は DB の定義で予約語を判定するため）

## DB（LangGenLabDb）

| 表 | 内容 |
|---|---|
| m_language・m_pipeline_stage | 言語の説明と、生成の段（アプリの版が変わったときだけ書き直す） |
| m_lesson | レッスン 72 本（コード・解説・書き方のポイント・見どころ・図解） |
| m_source | 取得元 26 か所 |
| m_spec_item | 字句の定義（区分・語・説明・公式 URL・取得元・最初に記録した日時）。語は大文字小文字を区別（Rust の self と Self） |
| m_version・m_feature | 版（公開日・種類）と、版ごとの機能 |
| t_fetch_run・t_fetch_result | 取得の記録（取得元ごとの成否・件数・本文の SHA-256） |
| t_diff | 見つけた差分と、反映を止めた理由 |
| t_change_history | 更新履歴 |
| t_generation_cache | 生成結果のキャッシュ（同じコード・同じツールの版なら、2 回目からコンパイラーを起動しない） |

## 使い方

- デスクトップの「コード生成ラボ」から起動（インストール先 `%LOCALAPPDATA%\Programs\LangGenLab`）
- 必要なもの: SQL Server Express（インスタンス `.\SQLEXPRESS`、Windows 認証）、.NET 10 ランタイム。接続先は `appsettings.json` で変えられる
- 本物の生成に使うツール（あれば使う）: .NET SDK（F#）、JDK（Java）、Python、PowerShell 7、Node.js（TypeScript）。［このPCのツール］で一覧を確認できる

コマンドとしても使えます。

```bash
LangGenLab.exe --update --apply-all
```

| 引数 | 動作 |
|---|---|
| `--update` | 公式から取得して差分を記録（`--apply-all` を付けると全部反映） |
| `--export-seed <file>` | いまの DB の定義を、同梱用の seed.json として書き出す |
| `--selftest` | DB とツールの状態を表示 |
| `--shots <folder>` | 画面を順に開いて撮影（説明用） |

## 低スペックの PC への配慮

- 2 回目以降の起動 約 3 秒（SQL Server Express は新しい DB を AUTO_CLOSE ON で作るため、毎回 DB を開き直して 7〜8 秒かかっていた → 作成時に OFF にする）
- 初回は同梱の定義 3,373 件を SqlBulkCopy でまとめて投入（1 件ずつだと 40 秒以上かかった）
- 生成結果を DB にキャッシュし、レッスンを開いたときはキャッシュだけを表示（コンパイラーは［生成する］を押したときだけ起動）
- 取得は 1 か所ずつ順に行う（同時に何本も通信しない）。図は表示が変わったときだけ描き直し、大きな構文木は見えている範囲だけ描く
- WebView などの重い部品を使わない（画面は WinForms、図は GDI+ で自前描画）

## テスト

```bash
dotnet test tests/LangGenLab.Tests
```

117 件（2026-10-24 全件合格、約 3 分）。

- パーサー 42 件: 2026-10-24 に取得した公式ページの実物（tests/LangGenLab.Tests/Fixtures）で、26 取得元すべての読み取りを確認
- DB 6 件: 本物の SQL Server で、取得 → 差分 → 反映 → 2 回目は差分なし、語の追加・削除・区分変更・版の種類の変化の検出、壊れたページで定義が消えないこと、取得失敗の記録、同梱 seed の投入
- 生成 45 件: 本物のコンパイラーで 42 レッスン（C#・VB・F#・TypeScript・PowerShell・Java・Python）を生成・実行し、エラーなし・ソースの行との対応あり・実行の終了コード 0 を確認。構文エラーでもエラー回復した構文木ができること、最適化の有無で IL が変わること
- 字句解析・構造解析・ソースマップ・レッスンの整合性など 24 件

## 構成

```
src/LangGenLab.Core   言語カタログ・レッスン・取得元とパーサー・差分と反映・DB・字句解析・生成（Roslyn・fsc・javac/javap・Python・pwsh・tsc）
src/LangGenLab.App    画面（7 タブ）・図（全体図・生成の段・字句の札・構文木・対応図・年表・構造図）
tests/LangGenLab.Tests
docs/screenshots      撮影した画面 30 枚
```

## 分かっていること・未確認のこと

- 画面の［STEP 2 反映する］は確認のダイアログが出るため、自動の撮影では押していない（反映の処理そのものは DB のテストと `--update --apply-all` で確認済み）
- Java の版は公式の仕様の一覧に公開日が無いため、年表は版の順に並べる
- Go・Rust・Ruby・PHP の公式ツールでの生成は、このPCにツールが無いため未確認
- PowerShell は AST の先（LINQ 式ツリー → IL）が内部の仕組みなので、AST とトークンを生成物として見せる
