using System.Net;
using System.Net.Http.Headers;

namespace LangGenLab.Core.Sources;

/// <summary>公式ページを HTTP で取る。GitHub の API には API 用のヘッダーを付ける。</summary>
public sealed class HttpPageFetcher : IPageFetcher, IDisposable
{
    private readonly HttpClient _client;

    public HttpPageFetcher(TimeSpan? timeout = null)
    {
        var handler = new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All };
        _client = new HttpClient(handler) { Timeout = timeout ?? TimeSpan.FromSeconds(90) };
        _client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("LangGenLab", "1.0"));
        _client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("(+language-structure-learning-tool)"));
    }

    public async Task<FetchedDocument> GetAsync(string url, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (url.StartsWith("https://api.github.com/", StringComparison.Ordinal))
        {
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        }

        using var response = await _client.SendAsync(request, cancellationToken).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"HTTP {(int)response.StatusCode} {response.ReasonPhrase}（{url}）", null, response.StatusCode);
        }

        return new FetchedDocument(url, body, (int)response.StatusCode);
    }

    public void Dispose() => _client.Dispose();
}
