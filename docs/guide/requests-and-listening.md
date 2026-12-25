# Requests and listening

## Asking for music

Press the download button beside a missing track or album, the one at the top of an album's page (**Get album**, or
**Get missing tracks**), or **Get everything missing** at the top of an artist's (its download arrow over two lines), to
request it. Each request asks your retrieval plugins one after another, in the order you give them under
[Sources](#sources):

1. A plugin searches its source and offers candidates, saying what quality each is.
2. Melodex tries the best first: the right song, in the quality your [profile](#quality) likes best. It checks each
   one: the right length, a real audio file, and a quality the profile allows, read from the file itself.
3. The beets worker tags it from the MusicBrainz release Melodex chose and files it in your music folder.
4. Navidrome is told to scan.

While a song is being fetched, upgraded or replaced, or a song you listened to is being added to your library, its
play or **Listen now** button is a spinner: point at it to see how it's going, or click it to open it in Activity. Its
**⋯** menu stays, so you can add it to a playlist straight away; it fills in once the song is filed. Albums and artists
being fetched get the same spinner on their play button, and an album's songs share it.

The **Activity** page shows every request and each attempt. A request that ended without a copy to keep waits under **Review → Couldn't fetch**:
**Look again** later or after adding another plugin, open its **Details** to pick one of the candidates found, or, when
a copy was turned away only for its quality, **Keep it anyway**, as it is.

Requests run one at a time, in order. Move them up and down the queue, pause them or cancel them from Activity, one by
one or with **Pause all** and **Cancel all** (with a filter, **Pause these** and **Cancel these** act on what's shown).

Activity's **Recent** view, on both **Fetches** and **Tasks**, is in three sections: **Running**, **Queued** (the next
to run at the top) and **Completed** (the most recently finished at the top). Click a section's heading to close or
open it; each tab remembers. As something starts or finishes it slides from one section into the next.

**Ignore** an album or song to stop counting it as missing.

### Sources

**Settings → Fetching → Sources** has two lists of your retrieval plugins: one for **Listen now**, one for **Library
additions**. Each puts them in an order of its own; move them up and down, and switch one off to leave it out of that
list alone. A plugin you add later goes to the bottom of both, on.

- **Listen now** asks the first plugin, and the next only when it found nothing that fits, or nothing it found fetched:
  the first that has the song plays it, soon.
- **Library additions** also ask the next while the best copy found so far is below the
  [cutoff](#upgrades) (the song's, album's or artist's own, or the profile's). Once one reaches it, that's fetched;
  with none reaching it, the best found is kept.

Each list gives a plugin a number of seconds to answer, 15 for Listen now and 60 for library additions to begin with.
One that doesn't answer in time counts as finding nothing, and the next is asked. Downloading the copy once it's chosen
has a limit of its own.

## Quality

**Settings → Quality** is the quality profile: every codec at every level, best first, such as FLAC hi-res, FLAC CD,
ALAC CD, Opus high, MP3 high, down to MP3 low. Move them up and down to say which you'd rather have, and turn off any
you never want. By default lossless comes first, then good lossy, and fair and low lossy are off.

- **Of the candidates that are the right song, the highest in the list is fetched.** A likelier match always comes
  first: a better quality never beats a better chance of the right recording.
- **A quality turned off is never kept.** A file's quality is read from it once it's fetched, so a "FLAC" that's
  really an MP3 is treated as an MP3. Activity says what it was said to be and what it is.
- **The cutoff** is the quality that's good enough (FLAC CD by default). Music below it can be upgraded.
- **Listen now has its own target**, small by default (Opus fair), so a song starts soon: the best quality at or
  under it, or the smallest above if there's none. A listened song you add is kept if the profile allows its quality,
  and fetched again if not.

An artist, album or song can have its own setting, from **Quality** on its page: its own cutoff, or never upgrade it.
The narrowest wins (a song's, then its album's, then its artist's, then the profile's), and the dialog says where what
applies comes from.

### Lossless that seems lossy

Lossy music is sometimes passed off as lossless: an MP3 saved as FLAC is labelled FLAC and is the size of one, but it
sounds no better than the MP3. Lossy encoders cut off the highest frequencies where they give themselves away, about
16.5 kHz for an MP3 at 128 kbps and 20 kHz at 320, so every lossless download is checked for that before it's kept.
One that's cut off is **suspect**, and counts as the quality it seems to be: a FLAC cut at 16.5 kHz is low-quality
lossy. A hi-res file that stops where a CD does was made from one, and counts as CD quality.

- **What happens to a suspect download** is a setting under **Settings → Quality**: refuse it and try the next
  candidate (the default; Activity says **Seems lossy**, and where its highs stop), or keep it as what it seems, if
  the profile allows that. A refused copy is left in staging: if nothing better is found, **Keep it anyway** under
  **Review → Couldn't fetch** files it, counted as what it seems.
- **Lossless with reason to think it's real is tried first**, of candidates otherwise alike: straight from a store
  such as Qobuz or Tidal, a torrent with its rip's log and cue, or one from a tracker you've set as known for lossless
  in the Prowlarr plugin's settings.
- **The library's lossless files are checked too**, after each scan, for any new or changed. Suspect ones show their
  quality with a ⚠ and a dashed edge, count as what they seem, below the cutoff, for upgrades, and wait under
  **Review → Seems lossy**: **Replace** looks for a better copy, as an upgrade, and **Trust it** says it's lossless,
  so it counts as that and isn't checked again (until an upgrade replaces it). A notification links to what
  **Replace** started in Activity, and while it's going the button spins; press it to follow it there. **Tools → Check lossless files** can
  check them all again. Files are only read.

It's a suspicion, not proof. A master can be cut off on purpose, an old recording may have little in the highs, and
an encode that keeps them (MP3 V0, AAC at 256) can't be told this way. FLAC, WAV and AIFF can be checked; ALAC, APE
and WavPack can't.

### Upgrades

A song below its cutoff is **upgraded** when a better copy is found. Like Sonarr, Melodex keeps looking until the
cutoff is met.

- **Only matched songs are upgraded**, never deferred, excluded or hidden files, nor a song set never to be upgraded.
  A suspect lossless file counts as what it seems, so it's below the cutoff too. A song on no album in the catalogue
  (such as a compilation track matched by its recording, when the compilation isn't in the catalogue) is left out, as
  a better copy would have nowhere to go; **Review → Seems lossy** says so instead of offering **Replace**.
- **Look for upgrades** from **Quality** on a song's, album's or artist's page, or for the whole library under
  **Settings → Quality**. Each song is its own request on the Activity page, marked **Upgrade**; an album is upgraded a
  song at a time, so it can be of mixed quality for a while.
- **On a schedule** the whole library is looked through, in the window of the schedule **Look for upgrades** is ticked
  on under [**Settings → Scheduled tasks**](configuration.md#scheduled-tasks) (weekly, Mondays from 01:00 to 06:00, to
  start with), after the window's other tasks. A look keeps a
  few upgrades going at a time, **Upgrades at a time** under **Settings → Quality** (5 to start with): as each finishes,
  the next is asked for in its place, so one slow upgrade doesn't hold up the rest. It carries on until every song below
  its cutoff has been tried or the window closes; any not started by then are cancelled and wait for the next. Those
  looked for longest ago go first, and the worst of those. It's on from the start, and can be unticked. Upgrades go
  after anything you ask for.
- **Tools → Look for upgrades** starts a look the same way, whatever the time: it stops when everything's been tried,
  or with the window if it starts in one. While a look is going, that card and **Activity → Fetches** say so, with
  **Stop looking**, which cancels the upgrades it asked for that haven't started.
- **Only a copy that reaches the cutoff is kept.** Sources are only asked for copies that may be better than what you
  have and reach the cutoff, so a source that can only get lossy copies, such as yt-dlp, is passed over when the cutoff
  is lossless (Activity says it found nothing that reaches the cutoff). A copy's quality is read and its spectrum checked
  once it's here: one no better, or short of the cutoff, is refused (Activity says **No better**). A song nothing better is found for is left as it is (**Unchanged**), and looked for again in a later window.
- **It's the same recording.** A copy is checked against the length of the file it replaces, not only the
  catalogue's, so another take of the same title (a studio one for a live song, say) is refused.
- **The better copy takes the old file's place**: the same path with its own extension (`10 Voyager.mp3` becomes
  `10 Voyager.flac`), and exactly the old file's tags, MusicBrainz IDs and embedded cover included. Its lyrics file
  stays with it. Only its loudness (ReplayGain) is its own.
- **The old file is held for 14 days** (a setting), outside the music folder in the staging volume; or it can be
  deleted straight away. While it's held the upgrade waits under **Review → Upgraded** (and on the song's page):
  **Approve** keeps it and deletes the old file now, and **Roll back** deletes the better copy and puts the old file
  back, where a later upgrade may replace it again; **Roll back, never upgrade** also sets the song never to be
  upgraded. An upgrade left alone is auto-approved once its time is up. To check one by ear, **Play the upgrade** or
  **Play the original** under it: either plays the rest of the upgrades, or their originals, after it, so you can skip
  through them. Originals aren't kept in your listening history.

#### What your player keeps

An upgrade is a new file, so whether the app you listen with keeps a song's stars, ratings, play counts, playlists and
shares depends on how it tells songs apart.

- **Navidrome 0.55 or later keeps them all.** It gives each song an ID from its tags, so a file with the same tags at
  the same path less the extension is the same song. Tested on 0.55.0 and 0.64.2: an MP3 replaced by a FLAC kept its
  star, rating, plays and playlists, with or without MusicBrainz tags, and even when the path changed. A file tagged
  differently became a new song, which is why the better copy takes the old file's tags rather than its own.
- **Navidrome before 0.55 loses them**: it gives the upgraded song a new ID. Tested on 0.54.5.
- **Other players** may treat an upgraded song as new, or match it by path or tags as Navidrome does. Melodex can't
  tell which.

When the media server isn't Navidrome 0.55 or later, or none is connected, **Settings → Quality** says so above the
upgrade settings, and while scheduled upgrades are on the web app says so once each time it starts, until you tick
**Don't show this again**. Upgrades still run: whether that matters is yours to decide.

## Listen now

Press **Listen** to hear something before deciding. It's fetched to a separate store, never your music folder, plays
in the player at the bottom of the page beside the music you have, and is deleted a while after you last play it (an
hour by default; change it under **Settings → Fetching → Listen now**). **Keep** files the same file without fetching it
again: in either player, the green Listen now glyph beside the song's title marks a song that isn't in your library,
and it turns into Keep as you point at the bar; the full-screen player has Keep opposite the title. A song you have
has a star there instead: filled once you've starred it, and in the bar, shown empty as you point at it. **Get** on a
song you've fetched to listen to, and that's still ready to play, files that copy too.

A Listen now song can go straight into a playlist, from either player or its menu: it holds its place there like any
song you don't have, and **Get this song into your library too**, ticked to begin with, keeps it as well (once it's
fetched, if it's still on its way and you keep it in the queue).

A notification says it's being fetched, and another when it's ready to play or couldn't be fetched; click either
to see the fetch in Activity.

Playing an album you don't have all of puts the whole album in the queue, but only the songs you don't have near the
one playing are fetched: by default the one playing, the three after it and the two before it. The rest show **To
fetch** in the queue, and are fetched as the queue comes near them. Change how many under **Settings → Fetching → Listen now**.

**Library → Listen now** has the songs fetched to listen to that are still here, each once, grouped by album: play
them, or add them to your library or delete them now from their ⋯ menus. Every fetch, and any that couldn't be found,
is under **Activity → Fetches**.

## Wishlist

**Library → Wishlist** keeps songs and albums you'd like but don't have, each user their own. Add one from its ⋯ menu,
**Add to your wishlist**. While no retriever is turned on, nothing can fetch, so the **Listen** buttons become a star
that adds it to your wishlist or takes it off.

The wishlist can be filtered and sorted, newest first by default. Once a retriever is on, each has **Listen** and
**Get** beside it, and **Get them all** asks for everything on it at once; [a schedule](configuration.md#scheduled-tasks)
can do that for everyone's. A song leaves the wishlist by itself once your library has it, and an album once you have all of it.
An album goes on as one entry, so getting it from there gets the whole album.

## The player

Play, queue and skip from any album, artist or track. While something's playing, the queue button asks where: **Play
next**, straight after the song playing, or at the end. Songs you don't have are fetched as the queue reaches them.
**Play** on an artist's page plays the releases it shows, in the page's order: with **Owned** chosen, only the songs you
have; otherwise the rest too, fetched to listen to.

The top of every page you can play from (an album, artist, song, mix or playlist, or your own files') has one big
button, **Play** (or **Listen now**, for one you don't have), then three small ones that say what they do when you point
at them. Everything else is in **⋯**, and its rating is on the right. The small ones are the first three of these the
page has, and the menu holds the rest in the same order: **Shuffle**, adding it to the queue, its star, getting it
while some is missing, adding it to a playlist, and its radio, then what's the page's own, such as formatting it. So an
album you have shows shuffle, the queue and its star; a song you don't, the queue, getting it and its radio. As the page
narrows, the small buttons move into **⋯** one by one, the last first. **Shuffle** plays it all in a random order and
turns the player's shuffle on, so turning it off puts the queue back in order. A song's
**Lyrics** and **File** sections put all their buttons into a **⋯** of their own when they don't fit beside the title
with their names.

How much of an album or artist you have is a bar in the top corner of its page, with what it counts, as its Library tile
shows it. On a phone, the bar runs level with the foot of the artwork and says what it counts when tapped, an album's
quality is a dot in the corner of its page's top, and where its facts come from is under **⋯ → Sources**.

Each song you play goes into your [history](library.md#history) once it's played for half its length or four
minutes, and on to ListenBrainz or Last.fm if you've linked them.

The queue is kept for each person on the server: after a reload, the next time, or in another browser, it's there
paused where you left it, and Play carries on. [Subsonic players](subsonic-players.md) that keep their queue on the
server share it too, so you can carry on in one from where the browser left off and back again. A browser that isn't playing picks up a queue
changed elsewhere straight away; one that's playing carries on with its own. Drag songs by the six dots on their left to reorder them. The button at the top of the queue opens it as
a page of its own, to play from, move songs about, take them out, or save the queue as a playlist.

**Shuffle**, beside the controls, plays what's to come in a random order; turning it off puts the queue back in its
order, carrying on from the same song. **Repeat** goes round the queue again at the end, and pressed again, plays the
same song again. Both are kept in this browser.

The bar along the bottom has what's playing on the left, the controls and seek bar in the middle, and lyrics, the
queue, the volume, the full-screen player and stop on the right. Stop ends playing and clears the queue. Lyrics and
the queue each pop up above the bar, one at a time; the lyrics there follow along as they do in the full-screen
player, and the button in their corner opens them there. In a narrow
window the volume becomes a button that opens its slider, and the playlist and lyrics buttons are left to the
full-screen player.

On a phone the bar is one line: previous, play, next and stop, with a line along its top showing how far the song has
got. Tap anywhere else on it to open the full-screen player, which has everything else.

While the song can't play yet (it's still being fetched to listen to, its audio is loading, or it's stopped to
buffer), the play button turns into a spinner, both times show `-:--` and the seek bar is empty until it's ready. On a
phone, the line along the bar's top slides back and forth instead.

**The full-screen player** opens from the cover in the bar, or its expand button. It shows the cover large, over a
blur of itself, with a visualiser that moves with the music, and beside it, either:

- **Lyrics**: synced lyrics light up line by line as they're sung, and stay in view. Click a line to play from it.
  Scroll them yourself and they wait a few seconds before following again. Plain lyrics are shown as they are. A song
  without lyrics can be looked up from here, if you may format; see [lyrics](library.md#lyrics).
  A song fetched to listen to has its lyrics looked for once it's ready to play, when lyrics are fetched for the
  library; they come a moment later, and go into the library with it if you add it.
- **The queue**.

The visualiser can be hidden, the browser's own full screen turned on, and playing stopped, from the buttons at the
top. Escape closes it. The volume and whether the visualiser shows are kept in this browser.

### Radio

**Radio** plays songs like a song, album, artist or playlist without end. Start one from **Start radio** in the **⋯** menu
at the top of its page, or in the **⋯** menu of any song or album, in a list or in the queue. It replaces the queue, starts
with the song it's started from, and keeps a few songs queued ahead as it plays.

The songs come from the [discovery plugins](plugins.md#discovery), as **Similar songs** do, and from your library:
songs by the same artists and those like them, when the plugins know too little. A radio is a mix of songs you have
and songs you don't, which are fetched to listen to as they come near, as [Listen now](#listen-now) does: a quarter of
it by default. The share is for everyone's radios: set it, from only songs you have to only songs you don't, under
**Radio** on the Playback settings page. It's a target over the songs a radio plays, not each handful it adds: when it
finds too few songs you don't have, as for an artist the plugins hardly know, or too few you do, it makes up for them
later.

It steers itself as it plays:

- Nothing comes twice, nor anything you played in the last two days while there's enough else.
- The same artist doesn't come again within three songs while there's someone else to play, and never twice running
  unless there's nothing else. Keeping to the share comes first, so in a small library an artist may come back sooner.
- The same song in another version, live or remixed, counts as the same song.
- Songs you star while it plays bring more like them, and it drifts with what you let play.
- A song you skip in its first half minute isn't played to you by any radio for 90 days, and its artist comes up less.

Liked something it played that you don't have? Its **⋯** menu in the queue can get it into your library, add it to
your wishlist, or add it to a playlist once it's yours.

**Autoplay**, on to start with, carries on with a radio from the last song when the queue runs out, unless it's
repeating. It's for everyone: turn it off under **Radio** on the Playback settings page.

### Gapless playback

Songs from the same album run into each other with no pause between them, as on the record: a live album, a DJ mix,
a symphony. The next song in the queue is loaded while this one plays, and started a few hundredths of a second
before it ends. **Settings → Playback** says which songs do: those from the same album (the default), every song in
the queue, or none, which loads nothing ahead. Repeating one song, and songs still being fetched to listen to, play
as before. An MP3 or AAC file may still have a sliver of silence its encoder added; FLAC and Opus join cleanly. A
phone that won't start a song without a tap plays the next one the usual way.

On iPhones and iPads (iOS 17.1 or later, in any browser), the queue plays as one stream instead: each song is added
to the end of it as soon as it's known to be next, so it runs on with no gap, and skipping to it, from the player or
the lock screen, is a jump along the stream with nothing to load. Songs come in an MP4 file made on the server, with
their own sound where the phone takes it that way (AAC, and FLAC and Opus on recent iOS) and otherwise made AAC at
256 kbps; like the WebM copies below, they're made the first time a song plays and kept up to about 1 GB. AirPlay
isn't offered while it plays this way. Before iOS 17.1, each song starts once the one before has ended, with the next
made ready on the server ahead of time so it starts quickly.

### Even volume

Songs are mastered at very different volumes, so one song can be much louder than the next. With **ReplayGain** in
your files, the player turns loud songs down and quiet ones up so they all play at about the same volume. Under
**Settings → Playback → Even volume** choose **Each song**, the default, which suits playlists, radios and shuffle;
**Each album**, which keeps an album's songs as loud as each other as they were made, so a quiet intro stays quiet; or
**Off**. A song is never turned up so far that it would clip. A browser can't play louder than its full volume, so
songs are turned up only as far as the player's volume leaves room for: keep it below full, around three quarters,
and turn your speakers up instead, and quiet songs come up as far as loud ones go down. Files that came with ReplayGain use theirs; for the rest,
see [Even volume](library.md#even-volume). On iPhones and iPads the volume is the phone's own, which a web page can't
set, so songs play as they are there.

### Song quality

Songs can be sent smaller, so they start sooner and use less data. Opus at 160 kbps sounds nearly the same as FLAC at
about a sixth of the size. Under **Settings → Playback → Song quality**:

- **Over Wi-Fi:** on Wi-Fi or a cable, and whenever the app doesn't say how it's connected. The original file, to
  start with.
- **Over mobile data:** when the app says it's on mobile data. In a browser, only Chrome on Android says; elsewhere,
  Over Wi-Fi is used. Opus at 160 kbps, to start with.
- **Use a lower quality away from home:** on to start with. For when you're out but on Wi-Fi, at a friend's or in a
  hotel, say: songs then don't have to squeeze through your home internet's upload, which is usually much slower than
  its download. While it's on:
  - **Away from home** is the quality used on any network that isn't yours (Opus at 160 kbps, to start with). Mobile
    data still uses its own setting.
  - **Also count these as home** takes addresses or networks, separated by commas. Your home network (addresses like
    192.168.x.x) always counts. Add Tailscale's `100.64.0.0/10` if you use it at home, or your home's internet address
    if devices at home reach Melodex through it.
  - The server goes by where a request comes from. Behind a reverse proxy on your network, that's the address the proxy
    passes on (`X-Forwarded-For`). The page says whether the device you're on is at home right now, and the address the
    server sees.

The choices are the original file or Opus at 256, 192, 160, 128 or 96 kbps. It's one setting for the whole server, and
the server chooses for every app that plays songs through Melodex's API, the web player included. An app says
`network=cellular` on a song's stream URL when it knows it's on mobile data, and can ask for a quality of its own with
`q` (`q=original` for the file as it is, or `q=opus128` and the like); see the API reference. Subsonic apps choose their
own, as they always have. Songs in lossless (FLAC, ALAC, WAV) are made smaller, and lossy
songs only if they're a good deal bigger than the quality set. A song is made smaller the first time it plays, in a
moment, and kept in Melodex's data folder up to about 1 GB, the least lately played forgotten first. It starts playing
as it's made, and the next song in the queue is made ahead. Your music folder isn't touched. The full-screen player says
when a song is sent smaller, such as "Opus 160 kbps, from FLAC". Upgrades' held originals always play as they are, so
you can compare them.

### Opus in Safari

Safari, and every browser on an iPhone, gets the time of an Opus song in an Ogg file wrong: the timer and seek bar stop
short of the end while the music plays on. Melodex sends them such songs in a WebM file instead, with the same sound,
only packed differently. The copy is made the first time a song plays, in a moment, and kept in Melodex's data folder,
up to about 1 GB, the least lately played forgotten first. Your music folder isn't touched.

### The visualiser

The visualiser's bars are drawn from each song's spectrum, worked out by Melodex, not your browser, so the song is
downloaded once: it comes as a small file of its own, about 450 KB for a four-minute song, which other apps
connected to Melodex can use for visualisers of their own (see the [client guide](../client-guide.md#spectrums)).
**Settings → Playback** says when they're made:

- **On demand** (the default): for the song playing while the visualiser shows, and the next in the queue ahead of it,
  in a second or so. They're kept in Melodex's data folder, up to about 500 MB, the least lately played forgotten
  first.
- **When matching**: for every song in the library after each scan, kept beside it in a `.bars` file with the song's
  name, as [lyrics](library.md#lyrics) can be. Choosing it says about how much room that takes before anything is
  made, about 1.9 KB for each second of music. They move and go with their songs, and media servers pass them by. A
  song without one yet has its spectrum made on demand. `.bars` files from before Melodex 1.7 are made again, in
  the fuller format, as the visualiser's bars are next made when matching.
- **Off**: there's no visualiser, and its button is gone from the full-screen player.

Leaving **When matching** asks whether to delete the `.bars` files; kept, they're still used rather than making bars
again. The bars aren't written into songs' tags.

In the full-screen player, the player bar and the playing song's row of a track list, a name too long to fit scrolls
round. It pauses while you point at it, and stays still if your device asks for reduced motion.

The playlist button in the bar, or at the top of the full-screen player, adds what's playing to a playlist.

**Keyboard shortcuts** work anywhere outside a text box:

| Key | Does |
| --- | --- |
| Space or K | Play or pause |
| → and ← | Forward or back ten seconds |
| Shift+→ and Shift+←, or N and P | Next or previous song |
| S | Shuffle on or off |
| R | Repeat: the queue, the song, or off |
| / | Search |

Next: [Playlists](playlists.md).
