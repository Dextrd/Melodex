using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Melodex.Contracts.Plugins.Discovery;
using Melodex.Core.Data;
using Melodex.Core.Plugins;

namespace Melodex.Core.Listening;

/// <summary>
/// The discovery plugins' answers about artists and songs, kept in the database (#250): similar artists, similar songs
/// and artists' genres. A page shows the one kept at once, after a restart too; one older than <see cref="FreshFor"/> is
/// still shown, and asked for afresh in the background. Each plugin's are its own, and go when it's removed or its
/// settings change. Recommendations for someone change daily, so they're only kept in memory.
/// </summary>
public sealed class DiscoveryStore(IServiceScopeFactory scopes, ILogger<DiscoveryStore> logger)
{
    /// <summary>How long an answer is fresh; after that it's still shown, and refreshed.</summary>
    public static readonly TimeSpan FreshFor = TimeSpan.FromDays(30);

    /// <summary>How long a refresh in the background waits on a plugin.</summary>
    public static readonly TimeSpan RefreshWait = TimeSpan.FromMinutes(2);

    /// <summary>What's kept.</summary>
    public static readonly IReadOnlySet<string> Kept = new HashSet<string>
    {
        DiscoveryCapabilities.SimilarArtists, DiscoveryCapabilities.SimilarRecordings, DiscoveryCapabilities.ArtistGenres,
    };

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // The answers being refreshed in the background, so each is asked for once at a time.
    private static readonly ConcurrentDictionary<string, byte> Refreshing = new();

    /// <summary>
    /// A hash of a plugin's settings, the same from run to run, so an answer given with other settings, such as another
    /// API key, isn't used.
    /// </summary>
    public static string HashOf(string settingsJson) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(settingsJson)))[..16];

    public sealed record Answer<T>(IReadOnlyList<T> Items, DateTime AnsweredAt)
    {
        public bool Fresh => DateTime.UtcNow - AnsweredAt < FreshFor;
    }

    /// <summary>
    /// The plugin's answer kept, if there is one for its settings now that has as many as are asked for, or all it had.
    /// </summary>
    public async Task<Answer<T>?> GetAsync<T>(PluginInstance instance, string capability, string subject, int count, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MelodexDbContext>();
        var hash = HashOf(instance.SettingsJson);
        var row = await db.DiscoveryAnswers.AsNoTracking()
            .FirstOrDefaultAsync(a => a.PluginInstanceId == instance.Id && a.Capability == capability && a.Subject == subject && a.SettingsHash == hash, ct);
        if (row is null)
            return null;
        try
        {
            var items = JsonSerializer.Deserialize<List<T>>(row.Json, Json) ?? [];
            // Asked for fewer than now, and given all of them: it may have more.
            if (row.AskedFor < count && items.Count >= row.AskedFor)
                return null;
            return new Answer<T>(items, row.AnsweredAt);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public async Task SaveAsync<T>(PluginInstance instance, string capability, string subject, int count, IReadOnlyList<T> items, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MelodexDbContext>();
        var row = await db.DiscoveryAnswers.FirstOrDefaultAsync(a => a.PluginInstanceId == instance.Id && a.Capability == capability && a.Subject == subject, ct);
        if (row is null)
        {
            row = new DiscoveryAnswer { PluginInstanceId = instance.Id, Capability = capability, Subject = subject, SettingsHash = "", Json = "" };
            db.DiscoveryAnswers.Add(row);
        }
        row.SettingsHash = HashOf(instance.SettingsJson);
        row.AskedFor = count;
        row.Json = JsonSerializer.Serialize(items, Json);
        row.AnsweredAt = DateTime.UtcNow;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Saved by another asking at the same time: theirs is as good.
        }
    }

    /// <summary>
    /// Asks the plugin afresh in the background, behind what people are waiting on, and keeps what it says; a failure
    /// keeps the answer there was.
    /// </summary>
    public void RefreshInBackground<T>(PluginInstance instance, string capability, string subject, int count,
        Func<CancellationToken, Task<IReadOnlyList<T>>> ask)
    {
        var key = $"{instance.Id}|{capability}|{subject}";
        if (!Refreshing.TryAdd(key, 0))
            return;
        _ = Task.Run(async () =>
        {
            // Not for someone waiting, unlike the page that found it stale.
            PluginHttp.Interactive.Value = false;
            using var wait = new CancellationTokenSource(RefreshWait);
            try
            {
                var items = await ask(wait.Token);
                await SaveAsync(instance, capability, subject, count, items, CancellationToken.None);
            }
            catch (Exception e)
            {
                logger.LogDebug("{Plugin} couldn't refresh music like {Subject}: {Error}", instance.Name, subject, e.Message);
            }
            finally
            {
                Refreshing.TryRemove(key, out _);
            }
        });
    }

    /// <summary>Forgets what a plugin answered, as when its settings change.</summary>
    public static Task ForgetAsync(MelodexDbContext db, Guid instanceId, CancellationToken ct) =>
        db.DiscoveryAnswers.Where(a => a.PluginInstanceId == instanceId).ExecuteDeleteAsync(ct);
}
