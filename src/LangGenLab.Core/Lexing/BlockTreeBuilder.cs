using LangGenLab.Core.Models;

namespace LangGenLab.Core.Lexing;

/// <summary>
/// 字句の列から「かたまり（ブロック）」の入れ子を組み立てる、本アプリの簡易構造解析。
/// コンパイラーの本物の構文木が取れない言語でも、ソースがどんな入れ子の構造をしているかを見せるために使う。
/// { } の言語・字下げの言語・End で閉じる言語の 3 通りに対応する。
/// </summary>
public static class BlockTreeBuilder
{
    private sealed record SourceLine(int Number, string Text, int Indent, List<Token> Tokens)
    {
        public string FirstWord => Tokens.FirstOrDefault(t => !t.IsTrivia)?.Text ?? "";

        public Token? LastToken => Tokens.LastOrDefault(t => !t.IsTrivia);
    }

    public static TreeNode Build(IReadOnlyList<Token> tokens, LanguageInfo language)
    {
        var lines = SplitLines(tokens);
        var root = new TreeNode("ソース全体", language.Name, 1, Math.Max(1, lines.Count == 0 ? 1 : lines[^1].Number));
        switch (language.BlockStyle)
        {
            case BlockStyle.Braces:
                BuildBraces(root, lines);
                break;
            case BlockStyle.Indent:
                BuildIndent(root, lines);
                break;
            default:
                BuildEndKeyword(root, lines, language);
                break;
        }

        return root;
    }

    private static List<SourceLine> SplitLines(IReadOnlyList<Token> tokens)
    {
        var result = new List<SourceLine>();
        var current = new List<Token>();
        var number = 1;
        foreach (var token in tokens)
        {
            if (token.Kind == TokenKind.NewLine)
            {
                Flush();
                number = token.Line + 1;
                continue;
            }

            if (current.Count == 0)
            {
                number = token.Line;
            }

            current.Add(token);
        }

        Flush();
        return result;

        void Flush()
        {
            if (current.Any(t => !t.IsTrivia))
            {
                var indent = current.TakeWhile(t => t.Kind == TokenKind.Whitespace).Sum(t => t.Text.Replace("\t", "    ", StringComparison.Ordinal).Length);
                var text = string.Concat(current.Where(t => t.Kind != TokenKind.Comment).Select(t => t.Text)).Trim();
                result.Add(new SourceLine(number, text, indent, [.. current]));
            }

            current.Clear();
        }
    }

    private static string Label(SourceLine line)
    {
        var text = line.Text.TrimEnd('{').Trim();
        return text.Length > 70 ? text[..70] + "…" : text;
    }

    private static string KindOf(SourceLine line)
    {
        var first = line.Tokens.FirstOrDefault(t => !t.IsTrivia);
        return first is { Kind: TokenKind.Reserved or TokenKind.Contextual } ? first.Text : "文";
    }

    private static void BuildBraces(TreeNode root, List<SourceLine> lines)
    {
        var stack = new Stack<TreeNode>();
        stack.Push(root);
        foreach (var line in lines)
        {
            var opens = line.Tokens.Count(t => t.Kind == TokenKind.Operator && t.Text.Contains('{', StringComparison.Ordinal));
            var closes = line.Tokens.Count(t => t.Kind == TokenKind.Operator && t.Text.Contains('}', StringComparison.Ordinal));
            var startsWithClose = line.Tokens.FirstOrDefault(t => !t.IsTrivia) is { Kind: TokenKind.Operator } f && f.Text.StartsWith('}');

            // 「} else {」のように閉じてから開く行は、先に閉じる
            if (startsWithClose && stack.Count > 1)
            {
                stack.Pop().EndLine = line.Number;
                closes--;
            }

            var isOnlyClose = line.Text.Trim().Trim(';', ')', ',').Length <= 1 && line.Text.Contains('}', StringComparison.Ordinal);
            if (isOnlyClose && opens == 0)
            {
                for (var i = 0; i < closes && stack.Count > 1; i++)
                {
                    stack.Pop().EndLine = line.Number;
                }

                continue;
            }

            var node = new TreeNode(opens > closes ? Block(KindOf(line)) : KindOf(line), Label(line), line.Number, line.Number);
            stack.Peek().Children.Add(node);
            if (opens > closes)
            {
                stack.Push(node);
            }
            else
            {
                for (var i = 0; i < closes - opens && stack.Count > 1; i++)
                {
                    stack.Pop().EndLine = line.Number;
                }
            }
        }
    }

    private static void BuildIndent(TreeNode root, List<SourceLine> lines)
    {
        var stack = new Stack<(TreeNode Node, int Indent)>();
        stack.Push((root, -1));
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            while (stack.Count > 1 && stack.Peek().Indent >= line.Indent)
            {
                stack.Pop();
            }

            var opensBlock = i + 1 < lines.Count && lines[i + 1].Indent > line.Indent;
            var node = new TreeNode(opensBlock ? Block(KindOf(line)) : KindOf(line), Label(line), line.Number, line.Number);
            stack.Peek().Node.Children.Add(node);
            foreach (var (open, _) in stack)
            {
                open.EndLine = Math.Max(open.EndLine, line.Number);
            }

            if (opensBlock)
            {
                stack.Push((node, line.Indent));
            }
        }
    }

    private static void BuildEndKeyword(TreeNode root, List<SourceLine> lines, LanguageInfo language)
    {
        var rules = EndRules.For(language.Code);
        var stack = new Stack<TreeNode>();
        stack.Push(root);
        foreach (var line in lines)
        {
            var first = line.FirstWord;
            var last = line.LastToken?.Text ?? "";
            var text = line.Text;

            if (rules.IsClose(first))
            {
                if (stack.Count > 1)
                {
                    var closed = stack.Pop();
                    closed.EndLine = line.Number;
                }

                continue;
            }

            if (rules.IsMiddle(first, stack.Peek()))
            {
                if (stack.Count > 1)
                {
                    stack.Pop().EndLine = line.Number - 1;
                }

                var sibling = new TreeNode(Block(first), Label(line), line.Number, line.Number);
                stack.Peek().Children.Add(sibling);
                stack.Push(sibling);
                continue;
            }

            var next = lines.IndexOf(line) + 1 < lines.Count ? lines[lines.IndexOf(line) + 1].FirstWord : "";
            var opens = rules.IsOpen(first, last, text, next);
            var node = new TreeNode(opens ? Block(KindOf(line)) : KindOf(line), Label(line), line.Number, line.Number);
            stack.Peek().Children.Add(node);
            if (opens)
            {
                stack.Push(node);
            }
        }
    }

    private static string Block(string kind) => kind == "文" ? "ブロック" : kind;

    /// <summary>End で閉じる言語のブロックの規則。</summary>
    private sealed class EndRules
    {
        private readonly StringComparer _cmp;
        private readonly HashSet<string> _openFirst;
        private readonly HashSet<string> _openLast;
        private readonly HashSet<string> _middle;
        private readonly HashSet<string> _close;
        private readonly string _lang;

        private EndRules(string lang, bool ignoreCase, string[] openFirst, string[] openLast, string[] middle, string[] close)
        {
            _lang = lang;
            _cmp = ignoreCase ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
            _openFirst = new HashSet<string>(openFirst, _cmp);
            _openLast = new HashSet<string>(openLast, _cmp);
            _middle = new HashSet<string>(middle, _cmp);
            _close = new HashSet<string>(close, _cmp);
        }

        public static EndRules For(string lang) => lang switch
        {
            "vb" => new EndRules(lang, true,
                ["Sub", "Function", "For", "While", "Do", "Select", "Class", "Module", "Structure", "Namespace", "Try", "Using", "With", "Property", "Enum", "Interface", "Get", "Set", "SyncLock",
                    "Public", "Private", "Friend", "Protected", "Shared", "Overrides", "Overridable", "Async", "Iterator", "Partial", "ReadOnly"],
                ["Then"],
                ["Else", "ElseIf", "Case", "Catch", "Finally"],
                ["End", "Next", "Loop", "Wend"]),
            "ruby" => new EndRules(lang, false,
                ["def", "class", "module", "if", "unless", "while", "until", "case", "begin", "for"],
                ["do", "|"],
                ["else", "elsif", "when", "in", "rescue", "ensure"],
                ["end"]),
            _ => new EndRules(lang, true,
                ["DECLARE", "BEGIN", "IF", "CASE", "LOOP", "FOR", "WHILE"],
                ["IS", "AS", "LOOP", "THEN"],
                ["ELSE", "ELSIF", "EXCEPTION", "BEGIN"],
                ["END"]),
        };

        public bool IsClose(string first) => _close.Contains(first);

        public bool IsMiddle(string first, TreeNode current)
        {
            if (!_middle.Contains(first))
            {
                return false;
            }

            // PL/SQL の BEGIN は、IS / AS / DECLARE の宣言部の続き（同じ段）。それ以外の BEGIN は新しいブロック
            if (_lang == "plsql" && first.Equals("BEGIN", StringComparison.OrdinalIgnoreCase))
            {
                return current.Label.EndsWith(" IS", StringComparison.OrdinalIgnoreCase) || current.Label.EndsWith(" AS", StringComparison.OrdinalIgnoreCase)
                    || current.Kind.Equals("DECLARE", StringComparison.OrdinalIgnoreCase);
            }

            // Ruby の in は case ～ in のときだけ
            return !(_lang == "ruby" && first == "in" && !current.Label.StartsWith("case", StringComparison.Ordinal) && !current.Label.StartsWith("in ", StringComparison.Ordinal));
        }

        public bool IsOpen(string first, string last, string text, string nextFirst)
        {
            if (_lang == "vb")
            {
                var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);

                // 1 行の If（If x Then y）はブロックにならない
                if (first.Equals("If", StringComparison.OrdinalIgnoreCase))
                {
                    return last.Equals("Then", StringComparison.OrdinalIgnoreCase);
                }

                // 本体を持たない宣言（Delegate・Declare・MustOverride）はブロックにならない
                if (words.Any(w => w is "Delegate" or "Declare" or "MustOverride"))
                {
                    return false;
                }

                // 自動実装のプロパティ（1 行）と、Get / Set を持つプロパティは、次の行で見分ける
                if (words.Contains("Property", StringComparer.OrdinalIgnoreCase))
                {
                    return nextFirst.Equals("Get", StringComparison.OrdinalIgnoreCase) || nextFirst.Equals("Set", StringComparison.OrdinalIgnoreCase);
                }

                if (_openFirst.Contains(first) && first is not ("Public" or "Private" or "Friend" or "Protected" or "Shared" or "Overrides" or "Overridable" or "Async" or "Iterator" or "Partial" or "ReadOnly"))
                {
                    return true;
                }

                return words.Any(w => w is "Sub" or "Function" or "Class" or "Module" or "Structure" or "Enum" or "Interface");
            }

            if (_lang == "ruby")
            {
                // 「x = 1 if y」のような後置 if はブロックにならない（行頭の if だけ）
                return _openFirst.Contains(first) || _openLast.Contains(last) || text.EndsWith(" do", StringComparison.Ordinal) || DoWithParams(text);
            }

            return _openFirst.Contains(first) || _openLast.Contains(last.TrimEnd(';'));
        }

        private static bool DoWithParams(string text)
        {
            var at = text.LastIndexOf(" do |", StringComparison.Ordinal);
            return at >= 0 && text.EndsWith('|');
        }
    }
}
