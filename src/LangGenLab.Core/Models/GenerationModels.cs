namespace LangGenLab.Core.Models;

/// <summary>字句の種類。色分けと凡例に使う。</summary>
public enum TokenKind
{
    Reserved,
    Contextual,
    Future,
    Operator,
    Identifier,
    Number,
    String,
    Comment,
    Whitespace,
    NewLine,
    Unknown,
}

/// <summary>字句 1 つ。Line・Column は 1 始まり。</summary>
public sealed record Token(TokenKind Kind, string Text, int Line, int Column, int Offset)
{
    public bool IsTrivia => Kind is TokenKind.Whitespace or TokenKind.NewLine or TokenKind.Comment;
}

/// <summary>構文木のノード。コンパイラー本物の木も、本アプリの簡易構造もこの形にそろえて描く。</summary>
public sealed class TreeNode
{
    public TreeNode(string kind, string label, int startLine, int endLine)
    {
        Kind = kind;
        Label = label;
        StartLine = startLine;
        EndLine = endLine;
    }

    public string Kind { get; }
    public string Label { get; }
    public int StartLine { get; set; }
    public int EndLine { get; set; }
    public List<TreeNode> Children { get; init; } = [];

    public int Count()
    {
        var count = 1;
        foreach (var child in Children)
        {
            count += child.Count();
        }

        return count;
    }

    public int Depth()
    {
        var max = 0;
        foreach (var child in Children)
        {
            max = Math.Max(max, child.Depth());
        }

        return max + 1;
    }

    public override string ToString() => string.IsNullOrEmpty(Label) ? Kind : $"{Kind}  {Label}";
}

/// <summary>生成物の 1 行。SourceLine があれば、ソースのその行から作られたことを表す（対応図の線になる）。</summary>
public sealed record GenLine(string Text, int? SourceLine = null, string Group = "");

/// <summary>生成物 1 つ（IL・バイトコード・JavaScript など）。</summary>
public sealed class GeneratedArtifact
{
    public required string Title { get; init; }
    public required string Kind { get; init; }
    public string Description { get; init; } = "";
    public List<GenLine> Lines { get; init; } = [];

    public bool HasMapping => Lines.Any(l => l.SourceLine is not null);

    public override string ToString() => Title;
}

/// <summary>コンパイラーが出したメッセージ（エラー・警告）。</summary>
public sealed record Diagnostic(string Severity, string Code, string Message, int Line, int Column);

/// <summary>「生成する」を押したときの結果のすべて。</summary>
public sealed class GenerationResult
{
    public required string LangCode { get; init; }
    public bool IsReal { get; set; }
    public bool Success { get; set; }
    public string ToolName { get; set; } = "";
    public string ToolVersion { get; set; } = "";
    public string CommandLine { get; set; } = "";
    public long ElapsedMs { get; set; }
    public bool FromCache { get; set; }

    /// <summary>本物が出せなかった理由、または補足。</summary>
    public string Note { get; set; } = "";

    public TreeNode? Tree { get; set; }
    public string TreeSource { get; set; } = "";
    public List<Token>? CompilerTokens { get; set; }
    public string CompilerTokenSource { get; set; } = "";
    public List<GeneratedArtifact> Artifacts { get; init; } = [];
    public List<Diagnostic> Diagnostics { get; init; } = [];

    /// <summary>意味解析で分かったこと（型・シンボルなど）。言語によっては空。</summary>
    public List<string> SemanticFacts { get; init; } = [];

    public string RunOutput { get; set; } = "";
    public int? RunExitCode { get; set; }
    public long RunElapsedMs { get; set; }

    public bool HasErrors => Diagnostics.Any(d => d.Severity == "error");
}
