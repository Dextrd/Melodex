using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.JSInterop;

namespace Melodex.Web;

/// <summary>
/// What a page asks the server for ends when the page is left (#371): leaving a page stops what it was loading, so the
/// next page doesn't wait behind it, and the server stops working on it too. A page is left when the address's path
/// changes; a change to its query alone, such as a tab or a search, is the same page.
/// </summary>
/// <remarks>
/// Pages (<see cref="MelodexPage"/>) mark the work they start, in their lifecycle and event handlers, with
/// <see cref="Flow"/>, and <see cref="PageRequests"/> cancels the requests it marks. Only reads are cancelled, never a
/// change. Services that outlive a page, such as the player, ask through the <see cref="LastingKey"/> client, so a page
/// that started them never cancels what they ask for.
/// </remarks>
public sealed class PageScope : IDisposable
{
    /// <summary>The key of the API client whose requests are never cancelled with a page.</summary>
    public const string LastingKey = "lasting";

    /// <summary>The page the work under way was started by, if any.</summary>
    public static readonly AsyncLocal<CancellationToken?> Flow = new();

    private readonly NavigationManager _navigation;
    private CancellationTokenSource _page = new();
    private string _path;

    public PageScope(NavigationManager navigation)
    {
        _navigation = navigation;
        _path = PathOf(navigation.Uri);
        navigation.LocationChanged += OnLocationChanged;
    }

    /// <summary>
    /// Ends when the page now shown is left. Read from the address itself, not only when it's said to have changed: the
    /// router hears of a change first and shows the next page at once, and that page's token has to be its own, not
    /// the last page's about to be cancelled.
    /// </summary>
    public CancellationToken Token
    {
        get
        {
            Follow(_navigation.Uri);
            return _page.Token;
        }
    }

    private static string PathOf(string uri) => new Uri(uri).AbsolutePath.TrimEnd('/');

    private void OnLocationChanged(object? sender, LocationChangedEventArgs e) => Follow(e.Location);

    // Once the path changes, the last page's work is cancelled, and the next page has a token of its own.
    private void Follow(string uri)
    {
        var path = PathOf(uri);
        if (path == _path)
            return;
        _path = path;
        var left = _page;
        _page = new CancellationTokenSource();
        left.Cancel();
        left.Dispose();
    }

    public void Dispose()
    {
        _navigation.LocationChanged -= OnLocationChanged;
        _page.Cancel();
        _page.Dispose();
    }
}

/// <summary>
/// Cancels a page's reads once it's left (<see cref="PageScope"/>), and holds covers back while they're under way, so
/// the page's own data comes first (#372).
/// </summary>
public sealed class PageRequests(IJSRuntime js, HttpMessageHandler inner) : DelegatingHandler(inner)
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        if (request.Method != HttpMethod.Get || PageScope.Flow.Value is not { CanBeCanceled: true } page)
            return await base.SendAsync(request, ct);
        page.ThrowIfCancellationRequested();
        using var both = CancellationTokenSource.CreateLinkedTokenSource(ct, page);
        Covers(true);
        try
        {
            return await base.SendAsync(request, both.Token);
        }
        finally
        {
            Covers(false);
        }
    }

    private void Covers(bool hold)
    {
        if (js is IJSInProcessRuntime local)
        {
            try
            {
                local.InvokeVoid("melodexCovers.hold", hold);
            }
            catch (JSException)
            {
                // Not loaded yet: there are no covers to hold.
            }
        }
    }
}

/// <summary>
/// Every page's base (Pages/_Imports.razor): what it starts as it's shown, as its parameters change, and from its
/// event handlers belongs to it, so it's cancelled once it's left (<see cref="PageScope"/>).
/// </summary>
public abstract class MelodexPage : ComponentBase, IHandleEvent
{
    [Inject] private PageScope Scope { get; set; } = null!;

    public override async Task SetParametersAsync(ParameterView parameters)
    {
        // Set within this method, so it goes with what it starts and is gone again once it returns.
        PageScope.Flow.Value = Scope.Token;
        await base.SetParametersAsync(parameters);
    }

    // As ComponentBase handles events, with the page's work marked as its own.
    async Task IHandleEvent.HandleEventAsync(EventCallbackWorkItem callback, object? arg)
    {
        PageScope.Flow.Value = Scope.Token;
        var task = callback.InvokeAsync(arg);
        var wait = task.Status is not (TaskStatus.RanToCompletion or TaskStatus.Canceled);
        StateHasChanged();
        if (!wait)
            return;
        try
        {
            await task;
        }
        catch
        {
            // A page left part way through: its work stops quietly.
            if (task.IsCanceled)
                return;
            throw;
        }
        StateHasChanged();
    }
}
