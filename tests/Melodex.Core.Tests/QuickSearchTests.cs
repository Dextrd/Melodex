using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using Melodex.Contracts.Plugins.Index;
using Melodex.Core.Catalogue;
using Melodex.Core.Plugins;

namespace Melodex.Core.Tests;

/// <summary>Searches answered sooner (#378): a burst under the rate limit, and answers shared and kept.</summary>
public sealed class QuickSearchTests
{
    private sealed class Clock : HttpMessageHandler
    {
        private readonly Stopwatch _watch = Stopwatch.StartNew();
        public ConcurrentQueue<double> Sent { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Sent.Enqueue(_watch.Elapsed.TotalMilliseconds);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }

    private static async Task<double[]> SendAsync(HttpClient http, Clock clock, int count, bool interactive)
    {
        await Task.WhenAll(Enumerable.Range(0, count).Select(i => Task.Run(async () =>
        {
            PluginHttp.Interactive.Value = interactive;
            (await http.GetAsync($"http://source.test/{i}")).Dispose();
        })));
        return [.. clock.Sent.Order()];
    }

    [Fact]
    public async Task Someone_searching_sends_a_few_at_once_then_keeps_to_the_limit()
    {
        var clock = new Clock();
        using var http = PluginHttp.CreateClient(new PluginHttpOptions { PrimaryHandler = () => clock }, 5);
        var sent = await SendAsync(http, clock, 5, interactive: true);
        // Three at once, then one each 200 ms.
        Assert.True(sent[2] - sent[0] < 100, string.Join(", ", sent));
        Assert.InRange(sent[3] - sent[0], 150, 400);
        Assert.InRange(sent[4] - sent[3], 150, 300);
    }

    [Fact]
    public async Task Background_work_never_bursts()
    {
        var clock = new Clock();
        using var http = PluginHttp.CreateClient(new PluginHttpOptions { PrimaryHandler = () => clock }, 5);
        var sent = await SendAsync(http, clock, 3, interactive: false);
        // A little under the limit: 250 ms apart.
        Assert.True(sent[1] - sent[0] >= 200 && sent[2] - sent[1] >= 200, string.Join(", ", sent));
    }

    [Fact]
    public async Task A_search_is_shared_and_kept_and_one_left_by_everyone_stops()
    {
        var text = $"search {Guid.NewGuid():N}";
        var started = 0;
        var answer = new TaskCompletionSource<IndexSearchResults>();
        Task<IndexSearchResults> Search(CancellationToken ct)
        {
            Interlocked.Increment(ref started);
            return answer.Task;
        }

        // One leaves before it's done; the other still gets the answer, from the same search.
        using var leaving = new CancellationTokenSource();
        var first = SearchCache.GetOrAddAsync(text, null, Search, leaving.Token);
        var second = SearchCache.GetOrAddAsync(text, null, Search, CancellationToken.None);
        await leaving.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        answer.SetResult(IndexSearchResults.Empty);
        Assert.Same(IndexSearchResults.Empty, await second);
        Assert.Same(IndexSearchResults.Empty, await SearchCache.GetOrAddAsync(text, null, Search, CancellationToken.None));
        Assert.Equal(1, started);

        // Left by everyone: stopped, and asked again afresh.
        var other = $"search {Guid.NewGuid():N}";
        var stopped = new TaskCompletionSource();
        async Task<IndexSearchResults> Slow(CancellationToken ct)
        {
            Interlocked.Increment(ref started);
            using var _ = ct.Register(() => stopped.TrySetResult());
            await Task.Delay(Timeout.Infinite, ct);
            return IndexSearchResults.Empty;
        }
        using var gone = new CancellationTokenSource();
        var only = SearchCache.GetOrAddAsync(other, null, Slow, gone.Token);
        await gone.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => only);
        await stopped.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Same(IndexSearchResults.Empty, await SearchCache.GetOrAddAsync(other, null, _ => Task.FromResult(IndexSearchResults.Empty), CancellationToken.None));
    }
}
