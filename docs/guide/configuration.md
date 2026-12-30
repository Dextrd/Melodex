# Configuration

Most settings are in the web app, under **Settings**. The rest are environment variables on the core container, written
`Melodex__Name`. The compose file sets the paths; you rarely need to change them.

| Variable | What | In the container |
| --- | --- | --- |
| `Melodex__DataPath` | The database, artwork cache, session keys and logs | `/config` |
| `Melodex__LibraryPath` | Your music, read-only | `/music` |
| `Melodex__StagingPath` | Downloads waiting to be filed, and files upgrades replaced while they're held | `/staging` |
| `Melodex__ListenNowPath` | Songs fetched to listen to | `/listen-now` |
| `Melodex__ExportsPath` | [Music exports](tools.md#exporting-music) made by a task, until they're removed. A whole library's is as big as the music folder, so it can go on a bigger disk | `/config/exports` |
| `Melodex__PluginsPath` | Extra in-process plugins (catalogue and media-server) | `/plugins` |
| `Melodex__ImportWorker__Url` | The beets worker | `http://beets-worker:8080` |
| `Melodex__ResetLogin` | `true` clears the admin's password at start: see [Users](users-and-permissions.md#a-lost-admin-password) | |

Variables named `Navidex__…`, from before the rename, still work; a `Melodex__` one wins where both are set.

## In the web app

Settings opens with **your account** at the top, a large button with your initial and name: your login, media-server
logins, [scrobbling](library.md#history), and signing out. The rest are in sections, each page shown to whoever may
use it:

| Section | Page | Holds |
| --- | --- | --- |
| Library | **Library** | Songs on more than one release, the missing view (each kind of release shown, hidden, or for new songs only), the library format (the folder layout, for new albums and formatting), file metadata, and lyrics |
| | **Quality** | The [quality profile](requests-and-listening.md#quality) and [upgrades](requests-and-listening.md#upgrades) |
| | **Playback** | The [song quality](requests-and-listening.md#song-quality) over Wi-Fi, over mobile data and away from home, which songs play [without a gap](requests-and-listening.md#gapless-playback), when [the visualiser](requests-and-listening.md#the-visualiser)'s bars are made, if at all, how much of a [radio](requests-and-listening.md#radio) is songs you don't have, and whether radios carry on when a queue runs out |
| | **Fetching** | How many fetches run at once, on the schedule or not, how close a file must be to the song's length, listen now's (how long its songs are kept, and how far ahead they're fetched), and matching |
| | **Scheduled tasks** | What runs on its own, and when: see [Scheduled tasks](#scheduled-tasks) |
| Web app | **Appearance** | Your look: see [Appearance](appearance.md) |
| | **Notifications** | Which [notifications](appearance.md#notifications) you see |
| Server | **Plugins** | See [Plugins](plugins.md) |
| | **Users** | See [Users and permissions](users-and-permissions.md) |
| | **API keys**, **Webhooks** | Your keys for apps and players, and calls out to other apps: see the [client guide](../client-guide.md) |
| | **Log** | Recent activity, and how long logs are kept |
| Melodex | **Help** | This guide |
| | **About** | The version, links to GitHub, who made Melodex, and for the admin, resetting it |

## Scheduled tasks

**Settings → Scheduled tasks** has three schedules, **Daily**, **Weekly** and **Monthly**, each a window between two
times, and below each the tasks it runs: tick a task to put it on that schedule. A task is on one schedule at most, so
ticking it on one takes it off another; one on none only runs when you start it.

- **Scan the library**: read new and changed files and match them, then whatever **Settings → Library** says follows a scan.
- **Update the catalogue**: look up every library artist's discography.
- **Look for missing lyrics**: look again for songs without lyrics.
- **Look up similar music**: ask the [discovery plugins](plugins.md#discovery) for artists like each library artist,
  their genres, and songs like a few songs of each album you have, so pages needn't wait on them. Those asked about
  longest ago go first, then those never asked about, one after another until all have been or the window closes;
  the rest wait for the next window. Until it has reached them, pages ask for themselves, as they do on a new install.
  Below the schedules, **Look up similar music again after** sets how many days what was found is used before it's
  looked up again, 30 to start with.
- **Retry failed fetches**: ask again for fetches that failed. Any not started when the window closes go back to
  failed, for the next window.
- **Get what's on wishlists**: ask for what's on everyone's wishlist, each in the name of whoever wished for it, when a
  retriever is on to fetch it. Any not started when the window closes are cancelled, and stay on the wishlist.
- **Look for upgrades**: look through the whole library for [upgrades](requests-and-listening.md#upgrades).

Checking lossless files and making the visualiser's bars aren't scheduled: new music gets them as it comes, so they're
needed once, for a library brought in, and are on [Tools](tools.md#bringing-in-a-library).

To start with, the daily window is 01:00 to 06:00 and scans, updates the catalogue and looks up similar music; the weekly one is Mondays at the same times, for lyrics, failed downloads, wishlists and upgrades; nothing is monthly.

- **Each window has its own times.** One that ends earlier than it starts runs past midnight: 22:00 to 04:00 ends the
  next morning. One that ends when it starts lasts a whole day.
- **The weekly one runs on a day you pick, the monthly one on a day of the month, 1 to 31.** In a month shorter than
  that, it runs on the month's last day: 31 is the last day of every month.
- **All three are in one time zone**, the server's UTC to start with: **Use this browser's** sets yours.
- **A window runs its tasks once, in order**: scan, catalogue, lyrics, similar music, then failed downloads, wishlists
  and upgrades. The first four are tasks on **Activity**, one after another; the rest wait
  for them, as nothing can be asked for while a scan reads the library.
- **Fetches go a few at a time.** Retries and wishlists keep a few fetches going, as many as **Settings → Fetching →
  Scheduled fetches** says (5 to start with), and
  upgrades their own **Upgrades at a time**: as each finishes, the next is asked for in its place, so the queue never
  fills with a window's worth at once. Each waits for its downloads to finish before the next starts, and upgrades go
  last, filling what's left of the window. When the window closes, nothing more is asked for; those not started wait
  for the next window, and those under way carry on.
- **The windows take turns.** When two open on the same day, daily goes first, then weekly, then monthly, as long as
  its window is still open.

Below each schedule are when it next runs, and how its last run went, a line for each task, with a link to its task on
Activity. Every task can still be run straight away from its own place, which says which schedule it's on and links
here: **Scan** and **Update catalogue** in the Library page's Scan menu, **Look for missing lyrics** and **Look for upgrades** on Tools, **Retry
failed** on **Activity → Fetches**, and **Get them all** on the wishlist. Those last two ask for everything at once.
**Look up similar music** only runs on its schedule.

**Sync playlists every** sets how often playlists sync with the media server for changes made there, from 1 minute to
a day (10 minutes to start with).

Next: [Upgrading](upgrading.md).
