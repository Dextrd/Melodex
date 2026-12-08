using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;

namespace Melodex.Web;

/// <summary>The parts of the app that remember where you were in them.</summary>
public enum NavSection { Library, Search, Tools }

/// <summary>
/// Where you were in the Library, in Search and in Tools, this session. The artist, album and song pages you open from one belong
/// to it; opened from anywhere else, they're the Library's. Its link in the top bar goes back to the page you were last on there; from there, back to its own page as you
/// left it; and from that, to its own page afresh. The Library, Activity and Review remember where you were for 10 minutes after you leave them; after
/// that each opens on its first tab again (#286).
/// </summary>
public sealed class NavSections : IDisposable
{
    private readonly NavigationManager _nav;
    private readonly SearchMemory _search;
    private readonly Dictionary<NavSection, string> _last = [];
    private readonly Dictionary<NavSection, string> _home = [];

    // How long after you leave a page it still opens where you were.
    private static readonly TimeSpan Remembered = TimeSpan.FromMinutes(10);

    // Activity's and Review's tabs as you left them, and when you left each place: a section, or Activity or Review.
    private readonly Dictionary<string, string> _tabs = [];
    private readonly Dictionary<string, DateTime> _left = [];
    private string? _place;

    public NavSections(NavigationManager nav, SearchMemory search)
    {
        _nav = nav;
        _search = search;
        _nav.LocationChanged += Moved;
        Follow(_nav.Uri);
    }

    /// <summary>The section you're in, if any.</summary>
    public NavSection? Current { get; private set; }

    public event Action? Changed;

    /// <summary>Where the section's link goes now.</summary>
    public string Href(NavSection section)
    {
        if (Current != section)
            return section == NavSection.Library && !Fresh(section.ToString()) ? Root(section) : _last.GetValueOrDefault(section) ?? Root(section);
        // On its own page already, a fresh search; the Library stays as you set it.
        return IsDeep(Here) || section == NavSection.Library ? _home.GetValueOrDefault(section) ?? Root(section) : Root(section);
    }

    /// <summary>Follows the section's link: on its own page already, that's the page afresh.</summary>
    public void Go(NavSection section)
    {
        var href = Href(section);
        if (Current == section && !IsDeep(Here) && section == NavSection.Search)
            _search.Forget();
        // Back in the section, even on an artist or album page.
        Current = section;
        _nav.NavigateTo(href);
    }

    /// <summary>The tab of Activity or Review you were last on, if you left it within the last 10 minutes.</summary>
    public string? Tab(string page) => Fresh(page) ? _tabs.GetValueOrDefault(page) : null;

    /// <summary>Remembers the tab of Activity or Review you're on.</summary>
    public void KeepTab(string page, string tab) => _tabs[page] = tab;

    /// <summary>Whether you're on Review, on any of its tabs.</summary>
    public bool InReview => PageOf(Here) == "review";

    /// <summary>Where Review's link in the top bar goes: the tab you were last on, if you left it within the last 10 minutes.</summary>
    public string ReviewHref => Tab("review") is { } tab and not "matching" ? $"review/{tab}" : "review";

    /// <summary>The Library's Browse tab, as you left it: which view, and so on.</summary>
    public string BrowseHref => _browse ?? "browse";

    private string? _browse;

    private string Here => _nav.ToBaseRelativePath(_nav.Uri);

    private static string Root(NavSection section) => section switch { NavSection.Search => "search", NavSection.Tools => "tools", _ => "" };

    private static string Bare(string path) => path.Split('?', '#')[0].TrimEnd('/');

    // The pages that belong to whichever section they were opened from.
    private static bool IsDeep(string path) =>
        Bare(path) is var bare && (bare.StartsWith("artists/") || bare.StartsWith("albums/") || bare.StartsWith("tracks/") || bare.StartsWith("local/")
                                   || bare.StartsWith("playlists/") || bare.StartsWith("mixes/"));

    // Whether you've been away from a place for less time than it's remembered, or never left it.
    private bool Fresh(string place) => !_left.TryGetValue(place, out var left) || DateTime.UtcNow - left < Remembered;

    // Activity or Review, which remember their tab but aren't sections.
    private static string? PageOf(string path) => Bare(path) switch
    {
        var bare when bare == "activity" || bare.StartsWith("activity/") => "activity",
        var bare when bare == "review" || bare.StartsWith("review/") => "review",
        _ => null,
    };

    private static NavSection? SectionOf(string path) => Bare(path) switch
    {
        "" or "browse" or "playlists" or "listen-now" or "wishlist" or "history" => NavSection.Library,
        "search" => NavSection.Search,
        var bare when bare == "tools" || bare.StartsWith("tools/") => NavSection.Tools,
        _ => null,
    };

    private void Moved(object? sender, LocationChangedEventArgs e)
    {
        Follow(e.Location);
        Changed?.Invoke();
    }

    private void Follow(string uri)
    {
        var path = _nav.ToBaseRelativePath(uri);
        if (SectionOf(path) is { } section)
        {
            Current = section;
            _home[section] = _last[section] = path;
            if (Bare(path) == "browse")
                _browse = path;
        }
        // A playlist or mix is the Library's, however it was opened: its page shows the Library's tabs.
        else if (Bare(path).StartsWith("playlists/") || Bare(path).StartsWith("mixes/"))
        {
            Current = NavSection.Library;
            _last[NavSection.Library] = path;
        }
        else if (IsDeep(path))
        {
            // Opened from somewhere that isn't a section, such as Review or Activity, or straight from a link: the Library's (#240).
            Current ??= NavSection.Library;
            _last[Current.Value] = path;
        }
        else
            Current = null;
        // Review's tab is in its address; Activity keeps its own, as it shows one when the address doesn't say.
        if (PageOf(path) == "review")
            KeepTab("review", Bare(path) is var bare && bare.StartsWith("review/") ? bare["review/".Length..] : "matching");
        var place = Current?.ToString() ?? PageOf(path);
        if (_place is not null && _place != place)
            _left[_place] = DateTime.UtcNow;
        _place = place;
    }

    public void Dispose() => _nav.LocationChanged -= Moved;
}
