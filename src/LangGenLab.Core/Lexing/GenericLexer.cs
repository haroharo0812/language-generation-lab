using System.Text;
using LangGenLab.Core.Models;

namespace LangGenLab.Core.Lexing;

/// <summary>
/// 字句解析に使う「語の定義」。DB の定義（公式ページから取り込んだもの）から作るので、
/// 定義を更新して新しいキーワードが増えれば、字句の色分けにもそのまま反映される。
/// </summary>
public sealed class LexDefinitions
{
    public LexDefinitions(IEnumerable<SpecItem> items, bool caseInsensitive)
    {
        var comparer = caseInsensitive ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        Reserved = new HashSet<string>(comparer);
        Contextual = new HashSet<string>(comparer);
        Future = new HashSet<string>(comparer);
        var operators = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in items)
        {
            switch (item.Category)
            {
                case SpecCategory.Reserved:
                    Reserved.Add(item.Term);
                    break;
                case SpecCategory.Contextual:
                    Contextual.Add(item.Term);
                    break;
                case SpecCategory.Future:
                    Future.Add(item.Term);
                    break;
                case SpecCategory.Operator:
                    foreach (var symbol in OperatorSymbols(item.Term))
                    {
                        operators.Add(symbol);
                    }

                    break;
            }

            Items[item.Category + "|" + (caseInsensitive ? item.Term.ToUpperInvariant() : item.Term)] = item;
        }

        Operators = operators;
    }

    public HashSet<string> Reserved { get; }
    public HashSet<string> Contextual { get; }
    public HashSet<string> Future { get; }
    public IReadOnlySet<string> Operators { get; }

    /// <summary>区分と語から、DB の定義（説明・公式 URL）を引く。</summary>
    public Dictionary<string, SpecItem> Items { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// 公式の演算子の書き方（「x + y」「x?.y」「f(x)」）から、字句としての記号（「+」「?.」）を取り出す。
    /// 被演算子を表す 1 文字の変数（x・y・a など）と空白を取り除き、記号だけが残ったものを使う。
    /// </summary>
    public static IEnumerable<string> OperatorSymbols(string form)
    {
        if (form.All(c => !char.IsLetterOrDigit(c) && !char.IsWhiteSpace(c)))
        {
            yield return form;
            yield break;
        }

        var parts = form.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        foreach (var part in parts)
        {
            var symbol = new StringBuilder();
            foreach (var c in part)
            {
                if (!char.IsLetterOrDigit(c) && c != '_')
                {
                    symbol.Append(c);
                }
            }

            var text = symbol.ToString();

            // 「f(x)」の「()」や「a[i]」の「[]」は、ソースの中では離れて現れるので字句にはしない
            if (text.Length > 0 && text != "()" && text != "[]" && !(text.Length > 1 && text.EndsWith(']')) && !(text.Length > 1 && text.EndsWith(')')))
            {
                yield return text;
            }
        }
    }

    /// <summary>字句の種類と文字から、その語の DB の定義を探す（無ければ null）。</summary>
    public SpecItem? Find(TokenKind kind, string text, bool caseInsensitive)
    {
        var category = kind switch
        {
            TokenKind.Reserved => SpecCategory.Reserved,
            TokenKind.Contextual => SpecCategory.Contextual,
            TokenKind.Future => SpecCategory.Future,
            _ => null,
        };
        if (category is null)
        {
            return null;
        }

        return Items.TryGetValue(category + "|" + (caseInsensitive ? text.ToUpperInvariant() : text), out var item) ? item : null;
    }
}

/// <summary>
/// どの言語でも使える、定義に基づく字句解析器。コメント・文字列・数値・識別子・記号を読み分け、
/// 識別子は DB の定義で「予約語・文脈キーワード・将来の予約」に分類する。
/// コンパイラーそのものではないが、「字句解析で何が起きるか」を全言語で同じ形で見せるために使う。
/// </summary>
public sealed class GenericLexer
{
    private readonly LexProfile _profile;
    private readonly LexDefinitions _definitions;
    private readonly string[] _operators;

    public GenericLexer(LexProfile profile, LexDefinitions definitions)
    {
        _profile = profile;
        _definitions = definitions;

        // 長い記号から先に照合する（「>>=」を「>」「>」「=」に分けないため＝最長一致）
        _operators = definitions.Operators.Concat(profile.FallbackOperators)
            .Where(o => o.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .OrderByDescending(o => o.Length)
            .ToArray();
    }

    public List<Token> Tokenize(string source)
    {
        var tokens = new List<Token>();
        var i = 0;
        var line = 1;
        var column = 1;

        while (i < source.Length)
        {
            var start = i;
            var startLine = line;
            var startColumn = column;
            var kind = Scan(source, ref i);
            if (i == start)
            {
                i++;
                kind = TokenKind.Unknown;
            }

            var text = source[start..i];
            if (kind == TokenKind.Identifier)
            {
                kind = Classify(text);
            }

            tokens.Add(new Token(kind, text, startLine, startColumn, start));
            foreach (var c in text)
            {
                if (c == '\n')
                {
                    line++;
                    column = 1;
                }
                else if (c != '\r')
                {
                    column++;
                }
            }
        }

        return tokens;
    }

    private TokenKind Classify(string word)
    {
        if (_definitions.Reserved.Contains(word))
        {
            return TokenKind.Reserved;
        }

        if (_definitions.Contextual.Contains(word))
        {
            return TokenKind.Contextual;
        }

        return _definitions.Future.Contains(word) ? TokenKind.Future : TokenKind.Identifier;
    }

    private TokenKind Scan(string s, ref int i)
    {
        var c = s[i];
        if (c == '\n')
        {
            i++;
            return TokenKind.NewLine;
        }

        if (c == '\r')
        {
            i++;
            if (i < s.Length && s[i] == '\n')
            {
                i++;
            }

            return TokenKind.NewLine;
        }

        if (char.IsWhiteSpace(c))
        {
            while (i < s.Length && s[i] != '\n' && s[i] != '\r' && char.IsWhiteSpace(s[i]))
            {
                i++;
            }

            return TokenKind.Whitespace;
        }

        foreach (var (open, close) in _profile.BlockComments)
        {
            if (Matches(s, i, open) && (open != "=begin" || IsLineStart(s, i)))
            {
                var end = s.IndexOf(close, i + open.Length, StringComparison.Ordinal);
                i = end < 0 ? s.Length : end + close.Length;
                return TokenKind.Comment;
            }
        }

        foreach (var marker in _profile.LineComments)
        {
            if (Matches(s, i, marker, ignoreCase: marker.Trim().All(char.IsLetter)))
            {
                while (i < s.Length && s[i] != '\n' && s[i] != '\r')
                {
                    i++;
                }

                return TokenKind.Comment;
            }
        }

        foreach (var triple in _profile.TripleQuotes)
        {
            if (Matches(s, i, triple))
            {
                var end = s.IndexOf(triple, i + triple.Length, StringComparison.Ordinal);
                i = end < 0 ? s.Length : end + triple.Length;
                return TokenKind.String;
            }
        }

        // C# の $"..."・@"..."、Python の f"..."・r"..." のような接頭辞つき文字列
        if (i + 1 < s.Length && "$@fFrRbBuU".Contains(c) && _profile.StringQuotes.Contains(s[i + 1]) && (i == 0 || !IsIdentPart(s[i - 1])))
        {
            i++;
            ScanQuoted(s, ref i, s[i], verbatim: c == '@');
            return TokenKind.String;
        }

        if (_profile.StringQuotes.Contains(c))
        {
            ScanQuoted(s, ref i, c, verbatim: false);
            return TokenKind.String;
        }

        if (char.IsDigit(c) || (c == '.' && i + 1 < s.Length && char.IsDigit(s[i + 1])))
        {
            i++;
            while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '_' || s[i] == '\''
                || (s[i] == '.' && i + 1 < s.Length && char.IsDigit(s[i + 1]))))
            {
                i++;
            }

            return TokenKind.Number;
        }

        // 記号で始まる変数（PHP・PowerShell の $name、Ruby の @name・:symbol）は記号ごと 1 語
        if (_profile.SigilPrefixes.Contains(c) && i + 1 < s.Length && IsIdentStart(s[i + 1]))
        {
            i++;
            while (i < s.Length && s[i] == c)
            {
                i++;
            }

            ScanIdentifierBody(s, ref i);
            return TokenKind.Identifier;
        }

        // PowerShell の比較演算子（-eq など）は記号として先に読む
        foreach (var op in _operators)
        {
            if (op.Length > 1 && op[0] == '-' && char.IsLetter(op[1]) && Matches(s, i, op, ignoreCase: true)
                && (i + op.Length >= s.Length || !IsIdentPart(s[i + op.Length])))
            {
                i += op.Length;
                return TokenKind.Operator;
            }
        }

        if (IsIdentStart(c))
        {
            i++;
            ScanIdentifierBody(s, ref i);
            return TokenKind.Identifier;
        }

        foreach (var op in _operators)
        {
            if (!(op.Length > 1 && op[0] == '-' && char.IsLetter(op[1])) && Matches(s, i, op))
            {
                i += op.Length;
                return TokenKind.Operator;
            }
        }

        i++;
        return TokenKind.Operator;
    }

    private void ScanIdentifierBody(string s, ref int i)
    {
        while (i < s.Length && IsIdentPart(s[i]))
        {
            // 「Write-Host」のような語の中の - は、次が文字のときだけ語の一部
            if (s[i] == '-' && !(i + 1 < s.Length && char.IsLetter(s[i + 1])))
            {
                break;
            }

            // Ruby の「empty?」「save!」。直後が = なら「!=」の一部なので含めない
            if ((s[i] == '?' || s[i] == '!') && i + 1 < s.Length && s[i + 1] == '=')
            {
                break;
            }

            i++;
            if (i > 0 && (s[i - 1] == '?' || s[i - 1] == '!'))
            {
                break;
            }
        }
    }

    private void ScanQuoted(string s, ref int i, char quote, bool verbatim)
    {
        i++;
        while (i < s.Length)
        {
            var c = s[i];
            if (c == '\\' && _profile.BackslashEscapes && !verbatim)
            {
                i += 2;
                continue;
            }

            if (c == '`' && quote == '"' && !_profile.BackslashEscapes && _profile.SigilPrefixes.Contains('$'))
            {
                // PowerShell の " の中のエスケープはバッククォート
                i += 2;
                continue;
            }

            if (c == quote)
            {
                if ((_profile.DoubledQuoteEscapes || verbatim) && i + 1 < s.Length && s[i + 1] == quote)
                {
                    i += 2;
                    continue;
                }

                i++;
                return;
            }

            if ((c == '\n' || c == '\r') && quote != '`' && !verbatim)
            {
                return;
            }

            i++;
        }
    }

    private bool IsIdentStart(char c) => char.IsLetter(c) || _profile.IdentifierExtraStart.Contains(c);

    private bool IsIdentPart(char c) => char.IsLetterOrDigit(c) || _profile.IdentifierExtraPart.Contains(c) || c == '_';

    private static bool IsLineStart(string s, int i) => i == 0 || s[i - 1] == '\n';

    private static bool Matches(string s, int i, string text, bool ignoreCase = false) =>
        i + text.Length <= s.Length && string.Compare(s, i, text, 0, text.Length, ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) == 0;
}
