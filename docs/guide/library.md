# Your library

## Finding your way around

**Library** and **Search**, in the top bar, remember where you were in them until you close the tab. Open an artist from
your search, go to Activity, and **Search** takes you back to that artist; click it again for your search as you left
it, and once more for a fresh one. **Library** works the same way, for 10 minutes after you leave it; after that it
opens on its first tab again. **Activity** and **Review** come back to the tab you were on for those 10 minutes too,
and otherwise open on their first: **Tasks** and **Matching**. A link straight to a tab still opens that tab. Going back and forward shows pages you've already
seen at once, scrolled to where you were, while Melodex checks them for anything new.

An album, artist or song opened from a list shows what that list already knew while the rest arrives: an album's tracks
in order, with the ones you have filled in and the others shimmering, or an artist's albums that you have. Buttons that
need the whole page stay greyed until it's there, and while MusicBrainz is still being asked about it.

## Searching

**Search** finds artists, albums and songs, whether you have them or not; each result says if you do. Finding what
you're missing is for **Library → Browse**. As you type, what Melodex already holds shows at once. Press Enter, or the
arrow at the end of the box, to search the catalogue: the page says it's searching until the answers are in, then
shows them all at once, best first. If the catalogue takes more than a few seconds, what Melodex holds shows
meanwhile, and the catalogue's answers are added below it as they come.
If the catalogue is too busy to answer, or can't be reached, Search asks it again by itself after 3, 5 and 10
seconds, counting down, with **Try now** and **Stop** beside the note; what's shown stays, and what it finds is added.
After that it stops and says so, with **Try again**. A new search, clearing the box or leaving the page stops it.

On **All**, artists and albums are each a row that scrolls sideways; **Show all** in the corner, when there's more than
fits, opens the row out into all of them, and **Show less** folds it back. Click a section's title to shut it, or open it again; the page remembers.
**Artists**, **Albums** and **Tracks** show all of their kind, artists and albums as tiles. With nothing typed, the page shows the artists you
opened lately, in a row of their own, and up to two lines of your recent searches, newest first.

## Stars and ratings

Star a song, album or artist you have from its page, or from **⋯** wherever it's listed, and rate songs, albums and
artists 1 to 5 on their pages; choose the rating they have to take it away. The star beside the Library page's filter shows only
what you've starred, in each view, and **Your rating** sorts albums and tracks by your ratings. Everyone has their
own, and they're the same in [Subsonic players](subsonic-players.md).

## For you

The Library opens on **For you**, made from what you play, and different for everyone:

- **Your mixes**: up to four daily mixes, each around one of the artists you play most, lately counting most, with up
  to two others you play that are like them. They're mostly songs you have, by those artists and like them, with the
  [radio's](requests-and-listening.md#radio) share of songs you don't, and they're made again each day. Each is named
  for its artists' [genres](#genres), from the catalogue, or the [discovery plugins](plugins.md#discovery) for an
  artist it has none for: "Trip hop & dub", say, or "Trip hop mix" when one genre fits best, and after its first
  artist when nothing knows their genres. **Weekly
  discoveries**, made each Monday, is only songs you don't have, like what you've played lately, with ListenBrainz's
  recommendations for you among them once your ListenBrainz account is linked. Mixes are picked as a radio picks its
  songs, so a song you skipped quickly stays out.
- **Artists for you** and **Albums for you**: like those you play most, and not in your library.
- **Back to your albums**: albums you have and played before, but not in the last two months, and a few you've never
  played.
- **Recommended by ListenBrainz**, once your ListenBrainz account is linked.

Play a mix from its tile, or open it to see its songs. Songs you don't have are fetched to listen to as they come up.
**Keep as playlist**, in its **⋯**, copies a mix into a playlist of yours, named after it and the day it was made, with
the same picture, and synced to Navidrome like any other; songs you don't have hold their place in it until they're in
your library. The page then says which playlist it's kept as, and the menu can delete that playlist, with a warning if
you've changed it since. Once the
mix is made again, the playlist is yours alone, and stays. With the Request permission, it
then asks whether to get those songs now. Tick **Don't ask again** and that browser won't ask again; you can still get
them from the playlist with its **Get** button. The mix itself changes the next day, or week. **Radio** carries on from a mix without end.

A new person, or one who hasn't played much yet, sees little here until they have. Without the Listen permission the
Library opens on its other views, as it always did.

## History

The Library's **History** tab lists the songs you've played, the latest first, with where you played them from: an
album, a playlist, or a [Subsonic player](subsonic-players.md). A song counts once it's played for half its length or
four minutes, whichever comes first, however much you skip about in it. **Songs**, **Albums** and **Artists** list what
you've played most this week, this month, this year or all time. Take a play out with its **×**. Everyone has their
own history.

To send your plays to [ListenBrainz](https://listenbrainz.org) or [Last.fm](https://www.last.fm) too, link them under
**Scrobbling** on your account page: it lists the services the admin set up as [scrobbling plugins](plugins.md#scrobbling).
ListenBrainz takes the user token from your ListenBrainz settings. Last.fm asks you to allow Melodex and sends you
back. Plays
that can't be sent, because the service is down or the link no longer works, wait and are sent once it's back or
linked again. Only plays from after linking are sent.

## Similar music

An artist's page ends with **Similar artists**, an album's with **Similar albums**, and a song's page with **Similar
songs**, from the [discovery plugins](plugins.md#discovery): ListenBrainz to start with. Similar artists and albums are
one row of tiles you scroll sideways, with arrows either side on a computer. Open an artist to go to their page, or, for
one the catalogue doesn't have, to search for them. Similar songs are only those the catalogue has, listed as search
lists songs: play one you have, or listen to, get or wish for one you don't. Hover over any of them to see how alike it
is and which plugins found it.

No plugin suggests albums, so similar albums are found through what they do suggest: the albums that songs like a few
of the album's songs come from, and, counting a little less, albums by artists like its artist, those you have first.
Only albums proper are listed, not live recordings or compilations, and no more than two by any one artist.
The album's artist's other albums are left out; they're on the artist's page.

Each section of a song's page opens and closes from its title. The albums it's on, its lyrics and its files start open;
**Similar songs** and **Replaced by an upgrade** start shut. Similar artists and similar albums start shut too. Whether
open or shut, the plugins are asked as the page loads, so a section opens straight onto what they found, and says it's
asking until then. What you open or shut is remembered in that browser.

## Quality

Melodex knows each file's quality, written as it usually is: **FLAC 16/44.1** (lossless, 16 bits at 44.1 kHz, as a CD
is), **FLAC 24/96** (hi-res), **MP3 320** or **Opus 160** (lossy, at that many kbps). It's coloured by how good it is:
red below good, amber for good lossy files (about MP3 V0 and up), green for lossless, and shiny gold for hi-res.
Lossy codecs are counted by what their bitrates sound like, so Opus at 160 kbps is about as good as MP3 at 256.

A song's and an album's pages show it as a chip in their heading, and a song's page lists it under its file's
**Format**. Lists show a small coloured dot beside each album or song, which says the quality when pointed at. An album
is as good as its worst song, with "and up" when they differ.

In the Library's **Albums** and **Tracks** views, the quality button beside the sort filters to hi-res, lossless, lossy or
below good, and both can be sorted by quality. Files in the library before quality was kept are read for it at the next
scan.

## Scanning

**Scan**, at the top right, reads new and changed files and matches them. Its menu has more:

- **Scan for changes**: the same as the button.
- **Match unmatched files again**: files under review and deferred ones, as well as changes.
- **Match everything again**: every file from scratch, except those you matched, excluded or hid yourself. Over a big
  library this takes a while.
- **Update catalogue**: look up every artist's discography, and the editions of their albums, so the missing view
  knows what's out there.

A scan doesn't update the catalogue itself: **Update the catalogue** is a scheduled task of its own, right after the
scan in the daily window to start with, and the Scan menu's **Update catalogue** starts one whenever you like. It shows
on Activity as a separate task.

Scans and other long jobs show on **Activity**, where they can be paused, cancelled or moved in the queue, one by one
or all at once.

## Review

**Review** has four tabs: **Matching**, files and imported songs to match; **Seems lossy**, lossless files that seem lossy, to replace or
trust (see [Lossless that seems lossy](requests-and-listening.md#lossless-that-seems-lossy)); **Couldn't fetch**,
requests that ended without a copy to keep (see [Requests and listening](requests-and-listening.md)); and
**Upgraded**, upgrades to approve or roll back (see
[Upgrades](requests-and-listening.md#upgrades)). Each has a filter, a sort and buttons for everything shown. Files Melodex couldn't match confidently wait under **Matching**. They don't count as owned until they're matched. Each file
has a button for each of these; hover over one to see what it does. The buttons at the top, with their names, do the
same for every file the filter shows. On a narrow screen the filter becomes a button that opens it, and the buttons
keep only their icons.

Each file shows its own picture, from its tags or its folder, beside the song suggested for it. Sort the list by how
sure the match is, the files' names, their paths or when they last changed; the sort is remembered in that browser.

- **Approve** the suggested match, or **Search** for the right one.
- **Exclude** it: it's never matched, and the library shows it as its own tags say. Use this for music no catalogue
  knows, such as your own recordings.
- **Defer** it: it leaves the list, and each scan tries it again, matching it only when it's confident. Meanwhile, if
  its tags name an artist and an album, it's in the library as they say, as an excluded file is.
- **Hide** it: it leaves the library altogether.

Songs from an import that couldn't be matched wait under **Matching** too, if you sent them there. Each shows the
import it came from and when, beside the closest song the catalogues had. **Approve** it or **Search** for the right
one, and it goes into the import's playlist; **Dismiss** takes it off the list (see
[Tools](tools.md#checking-and-applying-the-lists)).

Every file stays in your music folder whichever you choose. The lists at the bottom of Review (Excluded, Incomplete
metadata, Deferred and Hidden) move a file from one to another, or put it back on the review list, where the next scan
tries to match it again.

## Your own music

Excluded files with a title and an artist are listed as their tags say: under the artist the library already has by
that name, or one of their own, with the picture embedded in the file or beside it (such as `folder.jpg`). Excluded
files without them are listed under *Incomplete metadata* on Review.

To put an excluded file's tags right, choose **Edit its tags** on it in Review's *Excluded* or *Incomplete metadata*
list: its title, artist, album artist, album, track and disc number, year and up to three genres, written into the file.
It needs the **Format** permission. The library then shows it as they say, and [formatting](#formatting) moves it by them.

**Settings → Library → File metadata** shows matched music that way too, wherever its files have them: **Use your
files' tags** for titles, artists and albums, and **Use your files' cover art** for covers. Each is on its own.

### Genres

Most files have no genre tags, so after a scan Melodex looks up the genres of each album and artist you have in the
catalogue: on MusicBrainz, the three its users voted for most. An artist MusicBrainz has none for takes ListenBrainz's.
They're looked up again every 90 days, as people go on voting. A song has its file's own genres where it has some
(what it came with, or what formatting wrote); otherwise its album's from the catalogue, or its artist's when the album
has none. Album, artist and track pages show them beside the year or country.

[Subsonic players](subsonic-players.md) list songs and albums by these genres, and [daily mixes](#for-you) are
named for their artists' genres from the catalogue before the discovery plugins'. [Formatting](#formatting) writes
them into the files.

## What counts as missing

**Settings → Library → Missing view** has a choice for each kind of release, in one list: the main types (albums,
EPs, singles, broadcasts) first, then the kinds a release can also be (live, compilations, remixes, demos, soundtracks,
DJ mixes, mixtapes, spoken word, interviews, audiobooks, audio dramas, field recordings), and bootlegs. The **i**
beside some says what they take in. Each can be:

- **Show**: listed as missing, with every song on it.
- **New songs only**: listed just for the songs that aren't on a release shown in full or one you have (the same
  recording, or a song of the same title by the same artist, leaving aside notes such as "(Live)" or "- 2011
  Remaster"), and only those count as missing. A live album shows for
  the songs never released in the studio; a compilation for its unreleased tracks. On the album page, the other songs
  are marked *Elsewhere*, and fetching the album leaves them out. A kind's songs are looked up at the next scan, so its
  releases show from then.
- **Hide**: not listed.

A release can be more than one kind, such as a live compilation, and then follows the strictest. By default albums,
EPs and singles are shown in full and nothing else is.

These choices are for every artist. To have one artist's live albums listed, say, without anyone else's, use
**Releases shown** on the artist's page (it needs the permission to change settings): the same choices, just for them.
Once they have their own, the button says so, and changes in Settings no longer reach them. **Back to the defaults from
Settings** there has them follow Settings again.

**Songs on more than one release** decides whether a song that's on several (an album and its singles, a standard and
a deluxe edition, a compilation) is fetched once or for each, and whether owning it on one counts for the rest.

## Formatting

**Format** rewrites files' tags and covers from the catalogue, and moves them to where your naming scheme says. It's on
each artist, album and track page, and for the whole library under **Tools → Formatting**. It shows what will change first, and
nothing is written until you confirm. Set the folder layout under **Settings → Library → Library format**. **Genres** writes the
catalogue's [genres](#genres) into files that have none of their own, or into every file the catalogue has some for,
over its own, when you choose the catalogue's **over the file's own**.

Moving files also leaves no folders behind with no music in them. A folder they leave with nothing but artwork, notes,
rip logs and the like (or nothing at all, or only empty folders and the clutter computers leave, such as
`.DS_Store` and `Thumbs.db`) goes, its artwork and the like moving along with the songs, and so does each folder above
it left the same. Formatting the whole library also clears away such folders that were already there, and lists them
before you confirm; a folder of an album's artwork beside its music, such as `Scans`, is the album's and stays. A folder with anything else in it, such as a video or a PDF, stays. Activity says how many went.

**Excluded files move too**, when formatting the whole library, or an artist whose name their tags give: into the same
layout, by their own tags, which stay as they are, as no catalogue has any to write. One whose tags don't name a title,
an artist and an album stays where it is, and the format says how many those are before you confirm. Deferred files
stay where they are until they're matched, and hidden ones are left alone.

**While a format runs, songs may not play reliably**, in Melodex or in your media server's apps. Each file is written
to a copy that then takes its place, so a song already playing carries on, but a song whose file has just been moved
can't be found until the media server catches up. Melodex tells it what's changed every 20 seconds or so, and again
at the end. Over a whole library, it's best to format when nobody's listening.

## Even volume

**Even volume** works out how loud each song is, and each album as a whole, and writes it into the files as
ReplayGain, which Melodex's [player](requests-and-listening.md#even-volume), most Subsonic players and media servers
use to play everything at about the same volume. It's under **Tools → Maintenance** for the whole library, on each artist and
album page, and in a song's **File** section. A song done alone gets only its own gain: its album's needs the whole
album, so it stays as it is. Like formatting, it only writes files matched to the catalogue, and asks before it starts; Activity shows
each file and how loud it was. It takes a second or two a song, so a whole library takes a while.

Loudness is measured as ReplayGain 2 does (EBU R128's way of hearing it), and each song is brought to -18 LUFS, which
**Settings → Playback → Even volume** can change. Opus files get the R128 tags Opus players read instead. Files that
have ReplayGain already, as many rips do, are left as they are, unless you tick **Work it out again for files that
have it already**; an album that's gained a song is done again whole, as its album gain changes. While even volume is on,
for each song or each album, new music is done as it's added.

## Choosing a cover

**Cover**, on an album or track page, picks the picture for it. The choices are the usual cover and each edition's
cover for every release it's on (for a song, that includes its singles, EPs and compilations), the picture your files
already have, or one you upload (JPEG, PNG, WebP or GIF, up to 10 MB).

The cover you choose is written into the files straight away, replacing what they had. An album's folder gets it as its
cover image too: it replaces a `cover`, `folder` or `front` image already there, or goes in as `cover.jpg`. Melodex then
shows it in place of what the artwork plugins found, and keeps it when artwork is fetched afresh. A song's own cover goes
only into that song's files, so the rest of the album keeps the album's cover. Choosing needs the **Format** permission.

## Lyrics

After each scan, and when a fetch brings songs in, Melodex looks for lyrics for every song you have that has none, through the lyrics plugins (LRCLIB
out of the box). Each song's page says whether it has synced lyrics (each line with when it's sung, so the player can
follow along), plain lyrics, or none, and where they're read from: an `.lrc` file beside the song, or its lyrics tag.
Below that the lyrics are shown line by line, with when each is sung, in a box that scrolls past nine or so. With the
**Format** permission, the page can also:

- **Edit** them: change any line or its time, add and remove lines, or edit them as text, for example to
  paste lyrics in. Tick **Timed** for synced lyrics; times are minutes and seconds, such as `1:02.50`. A song without
  lyrics has **Write** instead.
- **Search** the lyrics plugins, for the song's own title and artist or words you type, and choose the lyrics yourself.
  Those the length of your file come first, and each can be previewed before you use it.
- **Find again**: look now, taking the best match, as scans do.
- **Delete** them: the `.lrc` file and the lyrics tag go.
- **Exclude** the song from lyrics matching, so scans never look for its lyrics. **Include it again** undoes it.

Whatever you save is written where the settings below say, replacing what was there.

Set it up under **Settings → Library → Lyrics**: whether new songs get their lyrics looked for (**Find lyrics for new songs**), and where they go.

- **Beside each song** (the default): an `.lrc` file with the song's name. Navidrome and most players read these, and
  the music files aren't changed.
- **In each song's file**: its lyrics tag.
- **Both**.

A song that already has lyrics, in an `.lrc` file or its tags, keeps them. One no source has lyrics for is asked about
again after a month. Lyrics move with their song when formatting moves it, and go when it's removed.

## Removing music

The Library page can remove an artist, album or track, and a song's page each of its files (**Remove**, beside the
file). Either the files are deleted (with any folder left holding only artwork) and Navidrome is told, or they stay and
are hidden, so Melodex stops counting them until they're put back on Review.

## Replacing a song

A song fetched as the wrong recording, but in a quality good enough that an upgrade won't touch it, can be replaced:
**Replace**, beside its file on the song's page. Melodex fetches a new file, passing over the one you have (the copy it
was fetched from, and any byte-for-byte the same), matches it by the catalogue's length rather than the file's, and
keeps it whatever its quality, as long as the profile allows it. It goes in the old file's place, tagged as it was, so
the song keeps its place in the library and in every playlist. The old file is held or deleted as upgrades' are, so it
can be put back from **Review → Upgraded**. It shows on Activity marked **Replace**. A song on no album in the
catalogue can't be replaced: a better copy would have nowhere to go, and **Replace** says so.

Next: [Users and permissions](users-and-permissions.md).
