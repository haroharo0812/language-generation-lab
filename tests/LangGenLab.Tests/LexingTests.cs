using LangGenLab.Core.Catalog;
using LangGenLab.Core.Generation;
using LangGenLab.Core.Lexing;
using LangGenLab.Core.Models;

namespace LangGenLab.Tests;

/// <summary>定義に基づく字句解析・簡易構造解析・ソースマップ・版の並び順。</summary>
public class LexingTests
{
    /// <summary>保存済みの公式ページから読んだ定義で、字句解析器を作る（DB を使わない）。</summary>
    private static async Task<GenericLexer> LexerFor(string lang)
    {
        var items = new List<SpecItem>();
        foreach (var source in LangGenLab.Core.Sources.SourceCatalog.All.Where(s => s.LangCode == lang && s.KindLabel.Contains("キーワード", StringComparison.Ordinal) || s.LangCode == lang && s.KindLabel == "演算子"))
        {
            foreach (var r in await SourceRunner.RunAsync(source.Code))
            {
                if (r.Kind == RecordKind.Item)
                {
                    items.Add(new SpecItem(0, r.LangCode, r.Category, r.Key, r.Value, r.DocUrl, source.Code, default, default));
                }
            }
        }

        var language = LanguageCatalog.Get(lang);
        return new GenericLexer(language.Lex, new LexDefinitions(items, language.Lex.CaseInsensitiveKeywords));
    }

    private static List<Token> Significant(List<Token> tokens) => tokens.Where(t => !t.IsTrivia).ToList();

    [Fact]
    public async Task CSharpKeywordsContextualAndOperators()
    {
        var tokens = Significant((await LexerFor("csharp")).Tokenize("var x = a ?? b; // note\nrecord R(int X);\nx >>>= 2;"));
        Assert.Equal(TokenKind.Contextual, tokens.Single(t => t.Text == "var").Kind);
        Assert.Equal(TokenKind.Contextual, tokens.Single(t => t.Text == "record").Kind);
        Assert.Equal(TokenKind.Reserved, tokens.Single(t => t.Text == "int").Kind);
        Assert.Contains(tokens, t => t.Text == "??" && t.Kind == TokenKind.Operator);
        Assert.Contains(tokens, t => t.Text == ">>>=" && t.Kind == TokenKind.Operator);
        Assert.Equal(3, tokens.Single(t => t.Text == ">>>=").Line);
    }

    [Fact]
    public async Task TokensCoverEveryCharacter()
    {
        foreach (var lesson in LessonCatalog.All)
        {
            var lexer = await LexerFor(lesson.LangCode);
            var tokens = lexer.Tokenize(lesson.Code);
            Assert.Equal(lesson.Code, string.Concat(tokens.Select(t => t.Text)));
            Assert.DoesNotContain(tokens, t => t.Kind == TokenKind.Unknown);
        }
    }

    [Fact]
    public async Task PythonSoftKeywordsAndStrings()
    {
        var tokens = Significant((await LexerFor("python")).Tokenize("match x:\n    case _: s = f\"{x}\" + '''a\nb'''"));
        Assert.Equal(TokenKind.Contextual, tokens[0].Kind);
        Assert.Equal(TokenKind.Contextual, tokens.Single(t => t.Text == "case").Kind);
        Assert.Contains(tokens, t => t.Kind == TokenKind.String && t.Text == "f\"{x}\"");
        Assert.Contains(tokens, t => t.Kind == TokenKind.String && t.Text == "'''a\nb'''");
    }

    [Fact]
    public async Task CaseInsensitiveLanguages()
    {
        var vb = Significant((await LexerFor("vb")).Tokenize("dim x as INTEGER = 1 ' comment"));
        Assert.Equal(TokenKind.Reserved, vb[0].Kind);
        Assert.Equal(TokenKind.Reserved, vb.Single(t => t.Text == "INTEGER").Kind);
        var plsql = Significant((await LexerFor("plsql")).Tokenize("begin null; end;"));
        Assert.Equal(TokenKind.Reserved, plsql[0].Kind);
    }

    [Fact]
    public async Task PowerShellOperatorsVariablesAndCommands()
    {
        var tokens = Significant((await LexerFor("powershell")).Tokenize("if ($i -eq 0) { Write-Output \"`$x\" }"));
        Assert.Contains(tokens, t => t.Text == "-eq" && t.Kind == TokenKind.Operator);
        Assert.Contains(tokens, t => t.Text == "$i" && t.Kind == TokenKind.Identifier);
        Assert.Contains(tokens, t => t.Text == "Write-Output" && t.Kind == TokenKind.Identifier);
        Assert.Contains(tokens, t => t.Text == "\"`$x\"" && t.Kind == TokenKind.String);
    }

    [Fact]
    public async Task RubyAndPhpSpecifics()
    {
        var ruby = Significant((await LexerFor("ruby")).Tokenize("return 1 if x.empty? && y != z\n@a = defined?(b)"));
        Assert.Contains(ruby, t => t.Text == "empty?");
        Assert.Contains(ruby, t => t.Text == "!=" && t.Kind == TokenKind.Operator);
        Assert.Contains(ruby, t => t.Text == "@a");
        Assert.Contains(ruby, t => t.Text == "defined?" && t.Kind == TokenKind.Reserved);
        var php = Significant((await LexerFor("php")).Tokenize("<?php\n$x = fn($n) => $n ?? NULL;"));
        Assert.Equal("<?php", php[0].Text);
        Assert.Contains(php, t => t.Text == "$x");
        Assert.Contains(php, t => t.Text == "fn" && t.Kind == TokenKind.Reserved);
    }

    [Fact]
    public void OperatorSymbolsComeFromOfficialForms()
    {
        Assert.Equal(["+"], LexDefinitions.OperatorSymbols("x + y"));
        Assert.Equal(["?."], LexDefinitions.OperatorSymbols("x?.y"));
        Assert.Equal(["??="], LexDefinitions.OperatorSymbols("x ??= y"));
        Assert.Empty(LexDefinitions.OperatorSymbols("f(x)"));
        Assert.Empty(LexDefinitions.OperatorSymbols("a[i]"));
        Assert.Equal([":="], LexDefinitions.OperatorSymbols(":="));
    }

    [Theory]
    [InlineData("csharp-03-control", 3)]
    [InlineData("java-05-types", 4)]
    [InlineData("python-04-func", 3)]
    [InlineData("vb-05-types", 3)]
    [InlineData("ruby-05-types", 3)]
    [InlineData("plsql-05-types", 3)]
    [InlineData("fsharp-05-types", 2)]
    [InlineData("go-05-types", 2)]
    public async Task BlockTreeNestsLikeTheSource(string lessonId, int minDepth)
    {
        var lesson = LessonCatalog.All.Single(l => l.Id == lessonId);
        var language = LanguageCatalog.Get(lesson.LangCode);
        var tree = BlockTreeBuilder.Build((await LexerFor(lesson.LangCode)).Tokenize(lesson.Code), language);
        Assert.True(tree.Depth() >= minDepth + 1, $"{lessonId}: 深さ {tree.Depth()}");
        Assert.True(tree.Children.Count >= 1);
    }

    [Fact]
    public async Task VbBlocksCloseWithEnd()
    {
        var code = "Module M\n    Sub Main()\n        If x Then\n            y()\n        End If\n    End Sub\nEnd Module\n";
        var tree = BlockTreeBuilder.Build((await LexerFor("vb")).Tokenize(code), LanguageCatalog.Get("vb"));
        var module = Assert.Single(tree.Children);
        var sub = Assert.Single(module.Children);
        var @if = Assert.Single(sub.Children);
        Assert.Single(@if.Children);
        Assert.Equal(7, module.EndLine);
    }

    [Fact]
    public void SourceMapDecodesVlq()
    {
        Assert.Equal([0, 0, 0, 0], SourceMap.DecodeVlq("AAAA"));
        Assert.Equal([1, -1, 16], SourceMap.DecodeVlq("CDgB"));
        var segments = SourceMap.Decode(";AAAA,IAAK;AACA");
        var map = SourceMap.LineMap(segments);
        Assert.Equal(1, map[1]);
        Assert.Equal(2, map[2]);
        Assert.False(map.ContainsKey(0));
    }

    [Fact]
    public void VersionsSortNumerically()
    {
        Assert.True(VersionOrder.CompareNumbers("3.14", "3.9") > 0);
        Assert.True(VersionOrder.CompareNumbers("7.1-beta", "7.0.2") > 0);
        Assert.True(VersionOrder.CompareNumbers("7.1-beta", "7.1") < 0);
        Assert.True(VersionOrder.IsMajor("1.27.0"));
        Assert.False(VersionOrder.IsMajor("1.27.1"));
        Assert.False(VersionOrder.IsMajor("4.1.0-preview1"));
        Assert.True(VersionOrder.IsMajor("27"));
    }

    [Fact]
    public void JavaMainTypeNameFollowsPublicClass()
    {
        Assert.Equal("Main", JavaGenerator.MainTypeName("public class Main { record P(int x) {} }"));
        Assert.Equal("Shop", JavaGenerator.MainTypeName("final class Helper {}\npublic final class Shop {}"));
        Assert.Equal("Main", JavaGenerator.MainTypeName("void main() { }"));
    }

    [Fact]
    public void MsBuildStyleDiagnosticsCanBeFilteredByFile()
    {
        var output = "lesson.ts(3,5): error TS2322: Type 'x'.\nC:/lib/lib.dom.d.ts(100,1): error TS2451: Cannot redeclare.\n";
        var all = typeof(GenerationService).Assembly.GetType("LangGenLab.Core.Generation.GeneratorUtil")!
            .GetMethod("ParseMsBuildStyle")!;
        var filtered = (List<Diagnostic>)all.Invoke(null, [output, "lesson.ts"])!;
        Assert.Single(filtered);
        Assert.Equal("TS2322", filtered[0].Code);
        Assert.Equal(3, filtered[0].Line);
    }
}

/// <summary>レッスンの一覧そのもの。</summary>
public class LessonCatalogTests
{
    [Fact]
    public void EveryLanguageHasSixLessonsInTopicOrder()
    {
        foreach (var lang in LanguageCatalog.All)
        {
            var lessons = LessonCatalog.All.Where(l => l.LangCode == lang.Code).OrderBy(l => l.Seq).ToList();
            Assert.Equal(LessonTopic.All, lessons.Select(l => l.Topic));
        }

        Assert.Equal(72, LessonCatalog.All.Count);
        Assert.Equal(72, LessonCatalog.All.Select(l => l.Id).Distinct().Count());
    }

    [Fact]
    public void NotesPointAtRealLinesAndSpecUrlsAreHttps()
    {
        foreach (var lesson in LessonCatalog.All)
        {
            var lines = lesson.Code.TrimEnd('\n').Split('\n');
            Assert.NotEmpty(lesson.LineNotes);
            Assert.All(lesson.LineNotes, n => Assert.InRange(n.Line, 1, lines.Length));
            Assert.All(lesson.LineNotes, n => Assert.False(string.IsNullOrWhiteSpace(lines[n.Line - 1]), $"{lesson.Id} の {n.Line} 行は空行"));
            Assert.StartsWith("https://", lesson.SpecUrl, StringComparison.Ordinal);
            Assert.NotEmpty(lesson.Points);
            Assert.False(string.IsNullOrWhiteSpace(lesson.WatchPoint));
        }
    }

    [Fact]
    public void ExternalToolLanguagesExplainTheGeneratedFormWithoutTools()
    {
        // 実行環境がまだ無い PC でも、図解（公式資料に沿った説明）と公式のコマンドで学べること
        foreach (var lang in LanguageCatalog.All.Where(l => l.RealKind == RealGenerationKind.ExternalTool && l.ManualCommand.Length > 0))
        {
            Assert.All(LessonCatalog.All.Where(l => l.LangCode == lang.Code), l => Assert.False(string.IsNullOrWhiteSpace(l.ConceptualOutput), l.Id));
            Assert.False(string.IsNullOrWhiteSpace(lang.ManualCommand));
        }
    }

    [Fact]
    public void PipelinesStartWithSourceAndEndWithRun()
    {
        foreach (var lang in LanguageCatalog.All)
        {
            Assert.Equal(StageView.Source, lang.Pipeline[0].View);
            Assert.Equal(StageView.Run, lang.Pipeline[^1].View);
            Assert.Contains(lang.Pipeline, s => s.View == StageView.Tokens);
            Assert.Contains(lang.Pipeline, s => s.View == StageView.Tree);
            Assert.Contains(lang.Pipeline, s => s.View == StageView.Generated);
        }
    }
}
