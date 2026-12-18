using System.Net;
using System.Net.Http.Headers;

namespace Melodex.Web;

/// <summary>
/// The GETs on their way to the server (#374), shared by both the app's clients (pages' and the services' that last), so
/// two asks for the same address at once make one request: the second waits for the first's answer and gets a copy.
/// </summary>
public sealed class InFlight
{
    internal readonly Dictionary<string, Shared> Requests = new();

    internal sealed class Shared
    {
        public required Task<Answer> Answer { get; init; }
        public required CancellationTokenSource Stop { get; init; }
        public int Waiters;
    }

    internal sealed record Answer(HttpStatusCode Status, string? Reason, Version Version, (string Name, string[] Values)[] Headers,
        (string Name, string[] Values)[] ContentHeaders, byte[] Body);
}

/// <summary>
/// Sends a GET once while it's on its way, however many ask for it: each gets its own copy of the answer. The request goes
/// on while anyone still waits for it, and is given up once nobody does. Anything but a plain GET goes straight through.
/// </summary>
public sealed class SharedGets(InFlight inFlight, HttpMessageHandler? inner = null) : DelegatingHandler(inner ?? new HttpClientHandler())
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        if (request.Method != HttpMethod.Get || request.Content is not null || request.Headers.Range is not null || request.RequestUri is null)
            return await base.SendAsync(request, ct);
        // The same address asked for the same way: what's sent back can depend on these.
        var key = $"{request.RequestUri}\n{request.Headers.IfNoneMatch}\n{request.Headers.Accept}";
        InFlight.Shared shared;
        lock (inFlight.Requests)
        {
            // One given up on just now is let go: whoever asks again gets a fresh one.
            if (!inFlight.Requests.TryGetValue(key, out shared!) || shared.Stop.IsCancellationRequested)
            {
                var stop = new CancellationTokenSource();
                var started = new InFlight.Shared { Answer = FetchAsync(request, stop.Token), Stop = stop };
                shared = started;
                if (!started.Answer.IsCompleted)
                {
                    inFlight.Requests[key] = started;
                    // Once answered, it's forgotten: an ask from then on is a new request.
                    _ = started.Answer.ContinueWith(_ =>
                    {
                        lock (inFlight.Requests)
                        {
                            if (inFlight.Requests.TryGetValue(key, out var now) && ReferenceEquals(now, started))
                                inFlight.Requests.Remove(key);
                        }
                        started.Stop.Dispose();
                    }, TaskScheduler.Default);
                }
            }
            shared.Waiters++;
        }
        try
        {
            return Copy(await shared.Answer.WaitAsync(ct), request);
        }
        finally
        {
            lock (inFlight.Requests)
            {
                // Nobody's waiting any more: it's not wanted.
                if (--shared.Waiters == 0 && !shared.Answer.IsCompleted)
                    shared.Stop.Cancel();
            }
        }
    }

    private async Task<InFlight.Answer> FetchAsync(HttpRequestMessage request, CancellationToken ct)
    {
        using var response = await base.SendAsync(request, ct);
        var body = await response.Content.ReadAsByteArrayAsync(ct);
        return new InFlight.Answer(response.StatusCode, response.ReasonPhrase, response.Version,
            [.. response.Headers.Select(h => (h.Key, h.Value.ToArray()))],
            [.. response.Content.Headers.Select(h => (h.Key, h.Value.ToArray()))], body);
    }

    private static HttpResponseMessage Copy(InFlight.Answer answer, HttpRequestMessage request)
    {
        var content = new ByteArrayContent(answer.Body);
        foreach (var (name, values) in answer.ContentHeaders)
            content.Headers.TryAddWithoutValidation(name, values);
        var response = new HttpResponseMessage(answer.Status) { ReasonPhrase = answer.Reason, Version = answer.Version, Content = content, RequestMessage = request };
        foreach (var (name, values) in answer.Headers)
            response.Headers.TryAddWithoutValidation(name, values);
        return response;
    }
}
