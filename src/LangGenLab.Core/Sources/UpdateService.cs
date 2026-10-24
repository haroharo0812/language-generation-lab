using System.Diagnostics;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using LangGenLab.Core.Data;
using LangGenLab.Core.Models;

namespace LangGenLab.Core.Sources;

/// <summary>取得の進み具合（画面の進捗表示とログに使う）。</summary>
public sealed record UpdateProgress(int Done, int Total, string SourceCode, string Message);

/// <summary>取得 1 回分のまとめ。</summary>
public sealed record UpdateOutcome(long RunId, int Ok, int Fail, int DiffCount, int BlockedCount, IReadOnlyList<FetchResult> Results);

/// <summary>
/// 定義の更新の 2 段階。
/// STEP 1（<see cref="FetchAsync"/>）: 公式ページを取って読み、いまの定義との差分を記録する。定義はまだ変えない。
/// STEP 2（<see cref="Apply"/>）: 人が選んだ差分だけを定義に反映し、更新履歴に残す。
/// </summary>
public sealed class UpdateService
{
    private readonly DefinitionRepository _repository;
    private readonly IPageFetcher _fetcher;

    public UpdateService(DefinitionRepository repository, IPageFetcher fetcher)
    {
        _repository = repository;
        _fetcher = fetcher;
    }

    public async Task<UpdateOutcome> FetchAsync(
        IReadOnlyList<SourceDefinition> sources,
        string triggeredBy,
        IProgress<UpdateProgress>? progress,
        CancellationToken cancellationToken)
    {
        var runId = _repository.CreateRun(triggeredBy, sources.Count);
        var results = new List<FetchResult>();
        var ok = 0;
        var fail = 0;
        var diffCount = 0;
        var blocked = 0;

        // 低スペックの PC と相手のサーバーに配慮して、1 つずつ順に取る
        for (var i = 0; i < sources.Count; i++)
        {
            var source = sources[i];
            progress?.Report(new UpdateProgress(i, sources.Count, source.Code, $"取得中: {source.Title}"));
            var watch = Stopwatch.StartNew();
            FetchResult result;
            try
            {
                var urls = await source.GetUrlsAsync(_fetcher, cancellationToken).ConfigureAwait(false);
                var documents = new List<FetchedDocument>();
                foreach (var url in urls)
                {
                    documents.Add(await _fetcher.GetAsync(url, cancellationToken).ConfigureAwait(false));
                }

                var records = source.Parse(new FetchedDocuments(documents));
                var sha = Sha256(string.Join("\n\u0000\n", documents.Select(d => d.Body)));
                var lastSha = _repository.GetLastSha(source.Code);
                var current = _repository.GetSourceSnapshot(source.Code);
                var diffs = DiffEngine.Compute(source.Code, source.LangCode, current, records, source.MinimumExpected);
                _repository.SaveDiffs(runId, diffs);
                diffCount += diffs.Count;
                blocked += diffs.Count(d => d.BlockedReason.Length > 0);

                var tooFew = records.Count < source.MinimumExpected;
                result = new FetchResult
                {
                    RunId = runId,
                    SourceCode = source.Code,
                    Success = !tooFew,
                    HttpStatus = documents.LastOrDefault()?.HttpStatus ?? 0,
                    Bytes = documents.Sum(d => (long)Encoding.UTF8.GetByteCount(d.Body)),
                    Sha256 = sha,
                    ItemCount = records.Count,
                    ElapsedMs = watch.ElapsedMilliseconds,
                    ContentChanged = lastSha.Length > 0 && lastSha != sha,
                    FetchedAt = DateTime.Now,
                    Message = tooFew
                        ? $"読めたのは {records.Count} 件（最低 {source.MinimumExpected} 件）。ページの形が変わった可能性があります"
                        : diffs.Count == 0 ? "差分なし" : $"差分 {diffs.Count} 件",
                };
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                _repository.FinishRun(runId, ok, fail, diffCount, "中止しました");
                throw;
            }
            catch (Exception ex)
            {
                // 1 つの取得元の失敗（通信・ページの形の変化による読み取り誤り）で、ほかの取得元まで止めない
                result = new FetchResult
                {
                    RunId = runId,
                    SourceCode = source.Code,
                    Success = false,
                    HttpStatus = ex is HttpRequestException { StatusCode: { } code } ? (int)code : 0,
                    ElapsedMs = watch.ElapsedMilliseconds,
                    FetchedAt = DateTime.Now,
                    Message = ex is TaskCanceledException ? "時間切れ（応答がありません）" : ex.Message,
                };
            }

            if (result.Success)
            {
                ok++;
            }
            else
            {
                fail++;
            }

            _repository.SaveResult(result);
            results.Add(result);
            progress?.Report(new UpdateProgress(i + 1, sources.Count, source.Code, $"{(result.Success ? "完了" : "失敗")}: {source.Title} … {result.Message}"));
        }

        _repository.FinishRun(runId, ok, fail, diffCount, $"成功 {ok}・失敗 {fail}・差分 {diffCount}");
        return new UpdateOutcome(runId, ok, fail, diffCount, blocked, results);
    }

    public int Apply(IEnumerable<long> diffIds, string changedBy) => _repository.Apply(diffIds, changedBy);

    public static string Sha256(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}
