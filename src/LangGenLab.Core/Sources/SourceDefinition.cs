using LangGenLab.Core.Models;

namespace LangGenLab.Core.Sources;

/// <summary>取得した公式ページ 1 つ。</summary>
public sealed record FetchedDocument(string Url, string Body, int HttpStatus);

/// <summary>1 つの取得元で読んだページの集まり（2 ページを組み合わせて読む取得元がある）。</summary>
public sealed class FetchedDocuments
{
    public FetchedDocuments(IReadOnlyList<FetchedDocument> documents)
    {
        Documents = documents;
    }

    public IReadOnlyList<FetchedDocument> Documents { get; }

    public string Body(int index) => Documents[index].Body;

    public string Url(int index) => Documents[index].Url;
}

/// <summary>HTTP で 1 ページ取る口。テストでは保存済みの実物（Fixtures）を返す実装に差し替える。</summary>
public interface IPageFetcher
{
    Task<FetchedDocument> GetAsync(string url, CancellationToken cancellationToken);
}

/// <summary>
/// 定義の取得元 1 つ。どこから取り、どう読むか。
/// ここで読んだ定義は「この取得元のもの」として DB に記録し、次回の取得で消えていれば「削除」の差分になる。
/// </summary>
public sealed class SourceDefinition
{
    public required string Code { get; init; }
    public required string LangCode { get; init; }
    public required string Title { get; init; }

    /// <summary>画面に出す種類（「キーワード」「版と機能」など）。</summary>
    public required string KindLabel { get; init; }

    /// <summary>固定の URL。最新版の場所が変わるものは <see cref="ResolveUrlsAsync"/> で求める。</summary>
    public IReadOnlyList<string> Urls { get; init; } = [];

    /// <summary>「最新版の仕様書はどこか」を先に調べてから URL を決める取得元で使う。</summary>
    public Func<IPageFetcher, CancellationToken, Task<IReadOnlyList<string>>>? ResolveUrlsAsync { get; init; }

    public required Func<FetchedDocuments, IReadOnlyList<SpecRecord>> Parse { get; init; }

    /// <summary>
    /// これより少ない件数しか読めなかったら「ページの形が変わった」とみなし、削除の差分を反映させない。
    /// 公式ページの模様替えで、定義がまとめて消えるのを防ぐための安全装置。
    /// </summary>
    public int MinimumExpected { get; init; } = 1;

    /// <summary>画面で「どのページか」を開くための代表 URL。</summary>
    public required string HomeUrl { get; init; }

    public async Task<IReadOnlyList<string>> GetUrlsAsync(IPageFetcher fetcher, CancellationToken cancellationToken) =>
        ResolveUrlsAsync is null ? Urls : await ResolveUrlsAsync(fetcher, cancellationToken).ConfigureAwait(false);
}
