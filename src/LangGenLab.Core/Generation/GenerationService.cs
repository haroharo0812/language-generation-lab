using System.Text.Json;
using System.Text.Json.Serialization;
using LangGenLab.Core.Data;
using LangGenLab.Core.Models;
using LangGenLab.Core.Sources;

namespace LangGenLab.Core.Generation;

/// <summary>
/// 「生成する」の窓口。言語に合った生成器を選び、結果を DB にキャッシュする。
/// 同じコード・同じツールの版・同じ設定なら、2 回目からはコンパイラーを起動せずに DB から返す（低スペックの PC 向け）。
/// </summary>
public sealed class GenerationService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        MaxDepth = 512,
        PreferredObjectCreationHandling = JsonObjectCreationHandling.Populate,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly CatalogRepository? _cache;
    private readonly Dictionary<string, ILanguageGenerator> _generators;

    public GenerationService(ToolLocator tools, CatalogRepository? cache)
    {
        Tools = tools;
        _cache = cache;
        _generators = new Dictionary<string, ILanguageGenerator>(StringComparer.Ordinal)
        {
            ["csharp"] = new RoslynGenerator(visualBasic: false, tools),
            ["vb"] = new RoslynGenerator(visualBasic: true, tools),
            ["fsharp"] = new FSharpGenerator(tools),
            ["typescript"] = new TypeScriptGenerator(tools),
            ["powershell"] = new PowerShellGenerator(tools),
            ["java"] = new JavaGenerator(tools),
            ["plsql"] = new ExternalToolGenerator("plsql", tools),
            ["python"] = new PythonGenerator(tools),
            ["rust"] = new ExternalToolGenerator("rust", tools),
            ["go"] = new ExternalToolGenerator("go", tools),
            ["ruby"] = new ExternalToolGenerator("ruby", tools),
            ["php"] = new ExternalToolGenerator("php", tools),
        };
    }

    public ToolLocator Tools { get; }

    public TypeScriptGenerator TypeScript => (TypeScriptGenerator)_generators["typescript"];

    /// <summary>このPCで本物を生成できるか（ツールの名前と版）。できなければ null。</summary>
    public Task<(string Tool, string Version)?> GetToolAsync(string langCode, CancellationToken cancellationToken = default) =>
        _generators.TryGetValue(langCode, out var g) ? g.GetToolAsync(cancellationToken) : Task.FromResult<(string, string)?>(null);

    /// <summary>キャッシュにあるときだけ結果を返す（コンパイラーは起動しない）。レッスンを開いたときの表示に使う。</summary>
    public async Task<GenerationResult?> GetCachedAsync(string langCode, string code, GenerationOptions options, CancellationToken cancellationToken = default)
    {
        var tool = await _generators[langCode].GetToolAsync(cancellationToken).ConfigureAwait(false);
        if (tool is null || _cache is null)
        {
            return null;
        }

        var cached = _cache.GetCachedGeneration(CacheKey(langCode, tool, options, code));
        var restored = cached is null ? null : Deserialize(cached);
        if (restored is not null)
        {
            restored.FromCache = true;
        }

        return restored;
    }

    private static string CacheKey(string langCode, (string Tool, string Version)? tool, GenerationOptions options, string code) =>
        UpdateService.Sha256($"{langCode}\n{tool?.Tool}\n{tool?.Version}\n{options.Key}\n{code.Replace("\r\n", "\n", StringComparison.Ordinal)}");

    public async Task<GenerationResult> GenerateAsync(string langCode, string code, GenerationOptions options, bool useCache, CancellationToken cancellationToken)
    {
        var generator = _generators[langCode];
        var tool = await generator.GetToolAsync(cancellationToken).ConfigureAwait(false);
        var key = CacheKey(langCode, tool, options, code);

        if (useCache && tool is not null && _cache is not null)
        {
            var cached = _cache.GetCachedGeneration(key);
            if (cached is not null)
            {
                var restored = Deserialize(cached);
                if (restored is not null)
                {
                    restored.FromCache = true;
                    return restored;
                }
            }
        }

        var result = await generator.GenerateAsync(code, options, cancellationToken).ConfigureAwait(false);
        if (result.IsReal && tool is not null && _cache is not null)
        {
            _cache.PutCachedGeneration(key, langCode, tool.Value.Tool, tool.Value.Version, result.ElapsedMs, Serialize(result));
        }

        return result;
    }

    public static string Serialize(GenerationResult result) => JsonSerializer.Serialize(result, JsonOptions);

    public static GenerationResult? Deserialize(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<GenerationResult>(json, JsonOptions);
        }
        catch (JsonException)
        {
            // 古い版のアプリが保存した形式などは読めなくてよい（作り直す）
            return null;
        }
    }
}
