using System.Net;

namespace SpecViewer.Core.Updates;

/// <summary>MS Learn のページを取得する。</summary>
public sealed class LearnFetcher : IDisposable
{
    // User-Agent を付けないと弾く配信元があるため、必ず名乗る。
    // HTTP ヘッダーに非 ASCII を入れると送信前に例外になるので、英数字だけで書く。
    public const string UserAgent =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) SpecViewer/1.0 (spec source tracker)";

    private readonly HttpClient _client;
    private readonly bool _ownsClient;

    public LearnFetcher(HttpMessageHandler? handler = null, TimeSpan? timeout = null)
    {
        _client = handler is null
            ? new HttpClient(new SocketsHttpHandler
            {
                AutomaticDecompression = DecompressionMethods.All,
                ConnectTimeout = TimeSpan.FromSeconds(20),
            })
            : new HttpClient(handler, disposeHandler: false);
        _ownsClient = true;
        _client.Timeout = timeout ?? TimeSpan.FromSeconds(60);
        _client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        _client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en-US,en;q=0.9,ja;q=0.8");
    }

    /// <summary>1 ページ取得する。失敗しても例外にせず Error を埋めて返す。</summary>
    public async Task<LearnDocument> FetchAsync(string url, CancellationToken ct = default, int attempts = 3)
    {
        var now = DateTimeOffset.Now;
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return Failure(url, now, "URL が不正です。");
        }

        Exception? last = null;
        for (var i = 0; i < Math.Max(1, attempts); i++)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                using var res = await _client.GetAsync(uri, ct).ConfigureAwait(false);
                var status = (int)res.StatusCode;
                if (!res.IsSuccessStatusCode)
                {
                    // 4xx はやり直しても同じなので即座に返す
                    if (status is >= 400 and < 500)
                    {
                        return Failure(url, DateTimeOffset.Now, $"HTTP {status} {res.ReasonPhrase}", status);
                    }
                    last = new HttpRequestException($"HTTP {status} {res.ReasonPhrase}");
                }
                else
                {
                    var html = await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                    return LearnHtml.Parse(url, html, DateTimeOffset.Now, status);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                last = ex;
            }

            if (i < attempts - 1) await Task.Delay(TimeSpan.FromSeconds(2 * (i + 1)), ct).ConfigureAwait(false);
        }

        return Failure(url, DateTimeOffset.Now, last?.Message ?? "取得できませんでした。");
    }

    private static LearnDocument Failure(string url, DateTimeOffset at, string error, int status = 0) => new()
    {
        Url = url,
        FetchedAt = at,
        HttpStatus = status,
        Error = error,
    };

    public void Dispose()
    {
        if (_ownsClient) _client.Dispose();
    }
}
