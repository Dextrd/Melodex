# Changelog

What changed in each release of Melodex. Versions follow [semantic versioning](https://semver.org).

## [Unreleased]

## [2.1.3] - 2027-01-02

### Added

- On a phone, swipe up on the mini-player to open the full-screen player, and swipe the full-screen player down to close
  it (#439). It follows your finger, fading in as it rises and out as it lowers, and carries on at your finger's speed
  once you've swiped far enough or flicked it; otherwise it eases back. Tapping the mini-player raises it the same way.
  The progress bar, volume, queue and lyrics still work as they did, and while the full-screen player is open the page
  behind it stays still.
- Right-clicking anywhere opens Melodex's own menu, not the browser's (#448). A song's, album's or artist's name offers
  to play it, queue it, start a radio or go there, and a row's own name its row's menu; any other link, such as the
  navigation bar's, offers to open it, open it in a new tab or copy it. The player, bar or full-screen, opens the playing
  song's menu, and the queue and lyrics pop-ups their own. A field, or selected text, opens a text menu to cut, copy,
  paste, select all or search for it. In an open menu or a dialog, right-clicking does nothing. Shift with a right-click
  still gives the browser's own menu, anywhere.

### Changed

- A song's **Cover…** is in its page's header menu, as an album's is, not its File section (#459): the cover is the
  song's, not one file's.
- **Partly covered** looks different from **Partly owned** (#465): it's covered's blue with a soft yellow outline, from
  partly owned, the two it falls between.
- Menus open with a little movement (#446): on a phone they grow from your finger or their button and shrink away as
  they close, and with a mouse they fade. A menu opened by pressing and holding no longer chooses whatever ends up under
  your finger, nor selects its words: slide to what you want and let go, or let go without moving and tap. Those who'd
  rather nothing moved see menus appear and go at once.

### Fixed

- On a phone or tablet, a tapped button or tile no longer keeps its pointed-at look, and one tap opens a tile, row or
  button (#457): pointed-at looks are only for a mouse or trackpad.

## [2.1.2] - 2026-12-31

### Added

- **Move to another release…** in a song's menu, on its page and in lists (#449): it lists the albums the song is on,
  its artist's own first, each opening to show its releases, and files the song under the one you choose, taking its
  cover too if you like. Its plays, stars and playlists stay with it, and it offers to format the file so its tags and
  folder match.
- A song's **Listen now** button turns red when fetching it to listen to failed (#450). Pointing at it says why, and
  clicking it shows the failure on Review's **Couldn't fetch** tab. Its menu leads with the same, then **Try Listen now
  again**. It goes back to normal once the song is fetched or the failure is dismissed.

### Fixed

- A song found by Search is placed on its album whenever it's saved, not only when it's fetched or listened to now
  (#436): put on the wishlist or a playlist, opened, or a radio started from it, it shows its album and cover, and its
  links and Listen now work. The album Search found it on is remembered and its releases loaded first, which helps
  where a catalogue can't say which albums a recording is on. Songs saved before are placed the first time the
  wishlist shows them.
- A song is placed on its artist's own album before a compilation you happen to own other songs of (#449), so getting
  a song that's also on a compilation you have part of no longer files it there.

## [2.1.1] - 2026-12-30

### Added

- History's **Artists** tab shows each artist's picture, as the Songs and Albums tabs show covers (#429). An artist of
  your own files has the cover of their song played last.

### Changed

- The full-screen player's visualiser moves at once when the server keeps every song's bars (**When matching**): the
  player fetches them as each song starts (#430). While a song's bars take more than a moment to come, faded bars
  sweep slowly from side to side in their place (or stay still, for those who'd rather nothing moved), and blend into the
  music's when they arrive.
- The queue's header stays at the top of its pop-up, and in the full-screen player, while its songs scroll under it,
  and the songs fade out at an edge with more beyond it, as the lyrics pop-up's do (#431).
- The full-screen player has no **Full screen** button on a phone or tablet, or once the app is opened from a home
  screen, where it did nothing more (#440).
- The full-screen player closes as it opens, fading out as it lowers, rather than vanishing (#438). For those who'd
  rather nothing moved, it goes at once.
- Every dropdown is the app's own, opening a menu like the sort menu's, rather than the browser's list (#444): album
  editions, History's period, quality cutoffs, stream qualities, the log's sources, imports' choices, formatting's
  sources and plugin settings. Radio buttons are drawn as tick circles are, their dot the colour of a tick.

### Fixed

- Search: switching what's shown (to **Tracks**, say) while a search is still on its way no longer shows every kind,
  each opened in full; it's searched again for the kind chosen, as it is once results are shown (#445).
- For you: a mix's ⋯ button is in its picture's left-hand corner, no longer over its play button (#447).
- Added to a phone's home screen, Melodex keeps the player, the top bar and the full-screen player clear of the screen's
  rounded corners, notch and home bar (#437). In a browser tab it's as it was.
- The spinner beside a song's title in the player, while it's being added to the library, is level with the Listen now
  and star icons, no longer a little below them (#444).

## [2.1.0] - 2026-12-27

### Added

- Formatting moves excluded files too, when it moves files (#15): over the whole library, or an artist their tags
  name, into the same layout by their own tags, which aren't rewritten. Those whose tags don't name a title, an
  artist and an album stay where they are, and the format says how many before it starts. Deferred and hidden files
  are left alone. In Review's Excluded and Incomplete metadata lists, **Edit its tags** writes a file's title,
  artists, album, numbers, year and genres into it.
- Review → Matching's Excluded and Deferred lists show each file's own art, and the album and artist its tags name
  link to where the library shows it (#329). The Incomplete and Hidden lists show the art too.
- Keep a copy anyway when it was turned away for its length, not only for its quality (#288). In Review → Couldn't
  fetch, **Keep it anyway** shows for any attempt a check turned away whose copy is still in staging, and files it as it
  is. In Activity's Details, **Keep this one** does the same beside each such attempt, and **Fetch and keep** beside
  **Fetch this** fetches a candidate and keeps it without checking its length or quality. A request kept by hand says
  so, with the check passed over, in its Details and on the song's page under its file.
- Choose what an import does when you have a playlist with the name it would make (#298), on an import's page and on
  an export's: **Leave it** and don't apply that list (the default), **Replace its songs** with the import's, keeping
  its name, folder and media-server link, **Add the songs it doesn't have** to its end, or **Make another** with the same
  name, as before. Importing a list again still adds what's new to the playlist it made. Through the API, a clash
  now leaves the import unapplied unless `sameName` says otherwise.
- Search asks a busy catalogue again by itself (#414): after 3, 5 and 10 seconds, counting down, with **Try now**
  and **Stop**, then **Try again** if it's still busy. What's shown stays, and only the kinds that didn't answer are
  asked again. Its note is amber while it tries and red once it stops; the note that the catalogue's
  taking a while is in the same kind of box.
- The player bar's lyrics button opens the lyrics in a pop-up above the bar, as the queue's button does, instead of the
  full-screen player (#305). They follow along there too, and the button in its corner opens them full screen. While
  a Listen now song is still on its way, the button waits and the pop-up closes, and the full-screen player says it's
  waiting. Lyrics now show as soon as a song has them, in either player: a Listen now song's found after it's ready,
  or kept into the library meanwhile, appear without stopping the player.
- On a touch screen, swipe a notification sideways to dismiss it (#271). It follows your finger and fades as it goes,
  and springs back if you don't swipe far enough. Swiping the grouped line dismisses all of those.
- Adding to a playlist lists the playlists the song is in already first, under **In these playlists**, each with the
  folders it's in, to take it out of one without finding its folder (#304). The box to find one by name
  moves below the lists.
- A neutral Search page (#302). Its Owned/All/Missing toggle goes, as finding what's missing is Browse's job; results
  still say what you have. Typing shows what Melodex holds; Enter or the new button at the end of the box searches the
  catalogue, and the page waits for its answers and shows them once, instead of redrawing under you; while it waits, the
  button spins and each section shimmers where its results will be. On All, artists and albums are rows that scroll
  sideways, with **Show all** to open them out into tiles when there's more than fits, and each section's title shuts
  it. Tiles in a row that scrolls sideways, on For you and the similar artists and albums too, open their menu when
  right-clicked or pressed and held, as other tiles do. On a phone, the box and the sort buttons share a line, with the
  kinds below. Recent artists are a row too, and recent searches take two lines at most.
- Search results in the order you most likely mean them (#300): best match first, and among matches about as good, the
  most popular, from MusicBrainz's scores and how many releases a song is on, and Deezer's fans and play ranks. Of a
  song's several recordings, the one on the artist's own album is shown rather than a compilation's. Index plugins
  can now give each hit a `Score` and `Popularity` (contract 1.2).
- Adding a source offers only those running beside Melodex (#252): each known source's container is asked at its
  usual address, and the rest aren't mentioned. Plugins that come with Melodex carry a
  **Built-in** badge, on their cards and when adding one.
- Sources are asked one after another, in two orders of your own under **Settings → Fetching → Sources** (#268): one
  for Listen now, which asks the next only when those before found nothing, and one for library additions, which also
  asks the next while what's found is below the quality cutoff. A source can be switched off for either list, and each
  list has a time limit for a source to answer: 15 and 60 seconds to begin with.
- Keep or star the song playing, from either player (#266, #323). A Listen now song has a small green glyph beside its
  title in the bar, which turns into Keep (add it to your library) as you point at the bar; the full-screen player
  has Keep opposite the title. A song you have gets a star there instead. The "Not in library · Add to library" text
  goes.
- Add a Listen now song to a playlist, from either player (#348). It holds its place there like any song you don't
  have, and the dialog's **Get this song into your library too**, ticked to begin with, keeps it as well.
- Getting a song you've fetched with Listen now files that copy, lyrics and all, instead of looking for it and
  downloading it again (#325).
- Menus everywhere (#336). Right-click, or press and hold on a touch screen: fetches and tasks on Activity (play it once
  it's in, pause, move, cancel or try again, go to its song, album or artist or what it's working on, show it in the
  log, copy what was asked for), files in Review (play, match, hide, exclude or defer, go to the suggestion, copy its
  path), mixes on For you, and plugins, users, API keys and webhooks in Settings. Songs in the queue gain Play next, a
  star and radio, and every song's menu goes to its song, album and artist. Anywhere else, a menu of Scan, Search,
  Settings, Help and About; links, fields and selected text keep the browser's, as does a right-click with Shift. A
  task that failed or was cancelled can be run again (`POST /api/tasks/{id}/retry`), and tasks say what they're
  working on (`link`).

### Changed

- A library scan says how many files it has read at least every second, not only every 50, and when it's saving them,
  so a slow one shows where it is (#280).

- Browse switches between Artists, Albums and Tracks at once (#405): the toggle slides as you click, and the view
  shows as shimmering tiles or song rows straight away, then fills in, showing what was loaded last while a fresh copy
  loads. The search box, filters and count stay usable meanwhile. A view that comes quickly fades in without
  flashing the shimmer first, and the toggle starts on the view you were last on rather than sliding there. Its search box fills the
  row, and the sort buttons have their usual space between them again.
- Top bars fit a phone (#337). Rows of tabs too wide for the screen fade at the edge with more beyond it, and the open
  tab scrolls into view: Library, Review, Activity and a user's. On Browse, Artists / Albums / Tracks take a line of
  their own, and the search box is always a box, filling the line beside one button for starred only, sort, audio and
  what you have. How many there are is in the search box ("Search 3,523 tracks"), and a search or filter that narrows
  the list says how many it shows above it; the button's panel, and filter boxes opened from a button, grow open and shrink shut. Where Owned / All / Missing
  won't fit on the panel's line, it's a button that opens the three.
  Tabs glide to the one opened rather than jumping. On a phone, Listen now has **Play** and Wishlist **Get all**, then
  the filter box filling the line, then sorting; Activity and Playlists keep their filter box behind a button, and
  Activity's and History's toggles fill their line. Review's busiest bar no longer runs off the screen.
- Every page's buttons are laid out the same way (#335): one labelled button to play it, then three small ones, then a
  ⋮ menu with the rest. They're chosen in one order: shuffle, add to the queue, star, get, add to a playlist, start
  radio, then the page's own. Albums, artists, local albums, local artists and mixes can be shuffled now, local
  artists played and queued, and artists, local artists and mixes added to a playlist. Shuffling turns the player's
  shuffle on, so the queue can be put back in order. A mix's Keep is now **Keep as playlist**, in its menu, and the
  page says which playlist it's kept as, in its top corner. Pinning a playlist just says **Pin**. A playlist's Edit
  and Export are in its menu, getting the songs it waits on is a small button, and Edit is no longer there twice.

### Fixed

- Long lists of songs scroll smoothly (#420): on Browse, playlists, the queue and import lists, a row is drawn once
  and again only when what it shows changes, and its menu, icons, cover and quality dot are lighter to draw, and new rows come a few at a
  time, so scrolling no longer stops every few rows to redraw what's already on screen.
- With shuffle on, picking the first song of a list plays it, rather than a random one, with the rest shuffled after
  it, as any other song picked does. Play and Shuffle for a whole list still start with a random song (#399).
- On the settings pages, a note after a tick box no longer sits right against it, and the schedule note has a space
  before its Scheduled tasks link (#396).
- Songs fetched into the library come with their lyrics, when **Find lyrics for new songs** is on (it was called
  Find lyrics after each scan), rather than waiting for the next scan or the lyrics schedule (#391).
- A song still being fetched can be added to a playlist, as its menu offers: it holds its place until it's in your
  library, as an imported playlist's songs do. It used to be left out, with a notice saying "Nothing to change"; the
  notice now says when songs were already there or couldn't be found (#390).
- Songs already played no longer shimmer on the Queue page, as if they hadn't loaded (#392).

## [2.0.9] - 2026-12-18

### Added

- The log notes how the server is doing every ten minutes: memory, busy threads, time paused for garbage collection
  and the database's size. If the server falls behind, it says so at once, so a stall leaves its cause in the log
  (#367).

### Changed

- Covers come at about the size they're shown, rather than whole. Covers are often 2000 pixels across and over a
  megabyte, shown 40 or 150 pixels wide, so away from home a page of them took seconds each and held up everything
  else. Smaller copies, often 20–40 KB, are made the first time they're asked for and kept (up to 1 GB, the least
  lately used forgotten first). A cover that hasn't changed is confirmed without the server reading the song file
  again. Every picture address takes `size` in the API, and so does `getCoverArt` for Subsonic players, which used to
  ignore it (#369).
- Skipping a song is quick however long the queue. The web player used to send the whole queue back each time it
  moved on, which for a queue made from every song (thousands of them) was half a megabyte, and held up the next song
  for seconds away from home. Now it sends only what changed: where it's playing, or the songs added, taken away or
  moved. When the queue changes on another device, only a short summary is fetched, and the songs too only if they've
  changed. In the API, `PATCH /player/queue` makes such a change, and `brief=true` gets or saves the queue without its
  songs (#370).
- Searches answer sooner. A search asks MusicBrainz for artists, albums and songs, and Melodex used to space those a
  second apart under its rate limit, so results waited seconds for nothing. Someone searching may now send a few at
  once, from time the limit left unused, while the average stays within it. Catalogue answers are kept for an hour
  rather than 15 minutes. A search started while typing is shared with the same search asked again with Enter, and one
  left behind, by searching something else or leaving the page, is stopped, so it doesn't hold up the next (#378).
- Coming back to a library list that's still being brought up to date is instant. The web app already has the last
  list, so the server says so at once, rather than waiting up to half a second to see whether a fresher one is ready,
  and tells the app when it is (#375).
- The web app asks the server much less often. It heard about changes from the server's event feed already, but
  still checked the library's status every 3 seconds on every page, Listen now songs every 5 seconds, and the fetch
  list every 30. On a slow connection there was nearly always one of those under way. Now they follow the feed, with a
  check once a minute in case something was missed, and every few seconds as before only if the feed isn't connected.
  While a scan or a run of fetches is going, the feed's frequent events lead to at most one reload a second (#373).
- Leaving a page stops what it was loading, so the next page doesn't wait behind it, and the server stops working on
  it too. Changes you made are never stopped, and the player, stars and fetch list carry on whatever page you're on
  (#371).
- Covers load through one loader that lets what matters go first: four at a time, those on screen before those just
  off it, and none while a song is starting or a page is loading its own data (for a few seconds at most). A cover
  scrolled far out of view, or on a page you've left, stops downloading, and starts again if you come back to it
  (#372).
- Songs start sooner. Most FLAC files keep their cover, often a megabyte or two, ahead of the first note, and the
  browser had to download all of it before it could play anything: seconds on a slow connection. Songs are now sent
  without the pictures (and empty padding) ahead of their sound; the player shows the cover from the library as it
  always has. Your files aren't touched, and seeking works as before (#377).
- Songs can come smaller, so they start sooner and use less data. Settings → Playback → Song quality has a quality over
  Wi-Fi (the original file, to start with) and over mobile data (Opus at 160 kbps), and "Use a lower quality away from
  home", on to start with, for when you're out on someone else's Wi-Fi. Your home network always counts as home, and
  you can add others, such as Tailscale's; the page shows whether the device you're on is at home. Songs are made
  smaller as they first play and kept a while; your files aren't touched. The server chooses for every app that plays
  through the API; apps can say they're on mobile data, or ask for a quality of their own (#376).
- The web app never asks for the same thing twice at once: while something's on its way from the server, anything else
  asking for it shares the answer. And the two places that did ask twice no longer do: your queue as the app opens,
  and the next song's details as a song starts (#374).
- Melodex stays quick while an import matches, a scan runs or fetched music is filed. Each change to the library had the
  artist, album and song lists worked out again, every 10 seconds or so for as long as the work went on, crowding out
  everything else. Now, once changes have kept coming for half a minute, the lists catch up at most once a minute
  while they go on, and straight away once they stop (#287).
- Similar music still shows up when ListenBrainz is slow. A plugin that takes longer than 15 seconds is no longer
  stopped: its answer is kept when it comes, and until then, for up to 5 minutes, the same thing isn't waited on again.
  Making mixes ahead and the genres task wait up to 2 minutes for it, since no one's waiting on them. And when a plugin
  doesn't answer in time, its last answer is used rather than nothing (#292).

### Fixed

- Melodex stays responsive while the nightly catalogue update works through an artist with hundreds of albums, such as
  a classical composer. Each album it checked made the library's lists be worked out again, every few seconds, and
  after each the server stopped everything for a moment to hand memory back. While the update runs, the lists now
  catch up once a minute and once more when it's done, and memory is handed back once they've been left alone for a
  while (#367).

## [2.0.8] - 2026-12-17

### Changed

- **The Library's artist and album lists are quicker to work out** on a big library, which matters most while the
  catalogue is being refreshed or an import writes to the database. An album you have is worked out from the edition
  you have files on, so the songs of its other editions are no longer read: on a test library of 16,000 songs, the
  artist list takes about a quarter less time and the album list close to half. Album summaries, as on song pages and
  in search, skip those songs too, and leave out each song's number, credit and length, which they don't show (#287).

### Fixed

- Errors on Settings → Log show in full again, across the whole width, rather than cut off after a few words (#296).
- The notice after adding something to your wishlist opens the Wishlist again, rather than a page that isn't found
  (#299).
- The list of sections down the left of Settings scrolls without a plain grey scrollbar when it doesn't fit, and stays
  where it is at the bottom of a long page rather than being pushed up (#297).
- Playlists over a day long show their whole length again, rather than leaving out the days. Playlist and queue
  lengths now read in words, larger part first: "42 mins, 7 seconds", "37 hours, 49 mins" or "5 days, 4 hours" (#334).
- In the full-screen player, the visualiser has more room between it and the cover, rather than its bars reaching up
  close to the art (#306).
- Listen now's "Fetching to listen…" and "Ready to listen" notifications show the album art once it's in, and the
  usual placeholder for a song with none, rather than a missing image (#322).
- The Play or Listen now button at the top of a song, album or artist page keeps its icon and label while its song
  plays, lit by a ring inside its edge rather than going blank (#344).
- A song's page catches up once the song reaches the library, even if the app was in the background meanwhile: it
  shows Play instead of Listen now, and Listen now on a song you turn out to have plays your file rather than saying
  the fetch failed (#346).
- A song you fetch or listen to is filed under its artist's own release rather than a Various Artists compilation
  it's also on, so it shows on the artist's page. When only a compilation with the song is known, the artist's own
  albums are looked up first, and searching for a song shows the artist's own release before a compilation (#345).
- A song on a compilation Melodex hasn't loaded yet is no longer called albumless. Before saying a song can't be
  replaced, Melodex looks up the albums it's on, so it can be replaced from Review → Seems lossy and from its song
  page, and new files that seem lossy have theirs looked up when they're checked (#327).
- Adding a Listen now song whose copy is below its quality cutoff looks for a better copy first, as an upgrade would,
  and files that if it finds one; otherwise it keeps the Listen now copy as before. The song plays meanwhile, and a copy
  that already reaches the cutoff is still kept straight away (#270).
- A song's page shows its file's own cover art when **Use your files' cover art** is on, as the song list and
  playlists do; a cover chosen for the song itself still comes first. With it off, a song on no album, or whose album
  has no cover, shows its file's art rather than nothing (#328).
- Imported songs match when the list names their artist another way from the catalogue, such as in romaji for an
  artist the catalogue has in Japanese ("Yoh Kamiyama" for 神山羊, "Fujifabric" for フジファブリック): the artist's
  other names count too. A song by a different artist that only shares the title is now suggested at no more than 40%,
  rather than 60% (#326).

## [2.0.7] - 2026-12-10

### Security

- The ASP.NET Core packages are up to 10.0.16, which fixes a denial-of-service flaw in validation
  ([CVE-2026-136568](https://github.com/advisories/GHSA-rqwp-67g9-2w53)). Melodex's server doesn't turn that validation
  on, so it wasn't exposed in practice, but builds now refuse the older packages.

## [2.0.6] - 2026-12-09

### Added

- **Similar music is kept, and looked up ahead of time.** Similar artists and songs, and artists' genres, from the
  discovery plugins are kept in the database rather than for a day in memory, so album, artist and song pages that
  have been looked up show at once, after a restart too. Once an answer is older than **Settings → Scheduled tasks →
  Look up similar music again after** says, 30 days to start with, it's still shown, and asked for afresh behind it.
  A new **Look up similar music** scheduled task, daily on new installs, asks ahead for the whole library, oldest
  first, until it's done or its window closes. Changing a discovery plugin's settings, or removing it, forgets what it
  said (#250).

### Changed

- **Long grids and song lists stay smooth while their slots shimmer.** The shapes of the tiles and rows not drawn yet
  stay still, and the shine sweeps under them on a layer of its own, only as tall as the screen, rather than the whole
  grid or list being redrawn on every frame (#254).
- **Big playlists open quicker.** Their first 100 songs show as soon as they arrive, with the rest shimmering in
  place until they come, and a playlist opened before shows at once while it's checked behind. The web app reads
  playlists a third quicker, and the API's answers are sent compressed, so a 3,500-song playlist is about a third of
  the size to download. Opening the web app no longer loads the list of fetches twice. The API's playlist call takes
  `take` for only the first songs. The server works out a big playlist about five times as fast, and the list of
  playlists, with its cover mosaics, about four times as fast: a mosaic looks at only a playlist's first songs, and
  songs set aside are looked up only for the playlist that has them (#303).
- **Imports, scans and runs of fetches no longer slow the whole app down.** The Library's artist, album and song
  lists used to be worked out again after every pause in writing. After one is slow to work out, they now all rest for
  twice as long before the next time, up to two minutes, and pages get the last lists at once meanwhile. The log says
  how long they wait. The album list, and album and song pages, are also quicker to work out (#287).
- **The Library's artist list and Missing are quicker to work out** on a big library: on a test library of 2,000
  artists, the artist list takes about a quarter of the time it did and Missing about half. Unless a kind of release
  is shown for new songs only, the albums you don't have are counted in the database rather than every song of every
  one read, the artist list skips the editions of albums it can tell are missing without them, and albums and
  editions are read straight from the database (#332).
- Removed the "Send plays to ListenBrainz or Last.fm" link from the History page.

## [2.0.5] - 2026-12-08

### Fixed

- Playlists load again. Since 2.0.4, a playlist with a song you don't have, sharing its ISRC only with other recordings
  you don't have either, failed with an error, and so did the list of playlists, Subsonic players' playlists and
  playlist exports (#321).

## [2.0.4] - 2026-12-08

### Added

- **Listen now notifications**: one when a song starts being fetched to listen to, and one when it's ready or couldn't
  be fetched. Click either to open the fetch in Activity. Songs further on in the queue are fetched quietly, but one
  that can't be fetched says so, rather than being skipped without a word (#309).

### Changed

- **The players show when a song is still loading**, rather than looking paused: while Listen now fetches it, while
  its audio loads, and while it stops to buffer, the play button is a spinner, both times show `-:--` and the seek bar
  is empty and can't be used. On a phone, a piece of the line along the player's top slides back and forth, stretching
  out as it goes. A queue picked up from another browser keeps checking on a song still being fetched there (#309).
- While something that takes time is being done to a song (getting it, upgrading or replacing it, or adding a song you
  listened to to your library), its play or **Listen now** button becomes a spinner in place of a badge: point at it
  to see how it's going, or click it to open it in Activity. Its **⋯** menu stays, offering what fits meanwhile, such
  as adding it to a playlist or going to its album or artist. Albums and artists being fetched get the same spinner on
  their play button, and so do an album's songs while the album is fetched (#278).
- The song playing's play or **Listen now** button follows the player: lit, it's a pause button while the song plays,
  and carries on from where it was while it's paused. A **Listen now** song's glyph turns green once it's fetched and
  ready to play (#278).
- **Replace** on Review → Seems lossy says what it started in a notification that links to it in Activity, and
  **Replace all** says how many it started. While a better copy is being looked for, the file's **Replace** button
  spins and opens that fetch in Activity. If it can't start, a notification says why, instead of nothing (#285).
- **Activity** opens on **Tasks**, its first tab. Going back to Activity or Review within 10 minutes of leaving it
  returns to the tab you were on, and the Library now forgets where you were after the same 10 minutes; after that,
  each opens on its first tab (#286).
- The shimmer on text still loading on album, artist and song pages is smoother (#253).

### Fixed

- **Fetch** and **Listen now** work on songs found on the Search page whose album nobody had opened: rather than failing
  with "This track isn't on any edition in the catalogue", Melodex first loads the releases of the albums the song is
  on, the artist's own albums before compilations, and fetches it as one of those (#301).
- On an iPhone, and in Safari, a song fetched with **Listen now** starts playing once it's ready, instead of waiting
  paused at its start (#309).
- A song on a playlist that you have on another album, as a different recording with the same ISRC, no longer shows
  as missing: it plays from that file, as its album's page shows it as **Covered**, and is sent to the media server,
  to Subsonic players and in exports as that file. Such a song can be added to a playlist, and one brought in by an
  import no longer waits for a file (#295).
- Upgrades leave out songs that are on no album in the catalogue, such as a compilation track whose compilation the
  catalogue doesn't have, instead of failing with "isn't on any edition" every week. **Review → Seems lossy** and the
  song's **Replace** say why it can't be replaced: a better copy would have nowhere to go (#289).
- The **Last.fm** discovery plugin says that similar music from Last.fm now needs an API key whose owner has Last.fm
  Pro. Without it, **Plugins** shows it as unhealthy with that reason, and it stops asking Last.fm for an hour at a time
  instead of logging a warning on every lookup. The same failure from any discovery plugin is logged once an hour.
  Sending plays to Last.fm still works without Pro, and the scrobbling plugin's settings say so (#290).
- Synced lyrics on a song's page, and in the lyrics search, keep their times in a column of their own: a long line
  that wraps stays beside its time, lined up with its first line, instead of pushing the words out of line (#308).

## [2.0.3] - 2026-12-03

### Added

- **Import from Spotify** on the Tools page, from the copy of your account data Spotify sends you (no Spotify account
  linked): your liked songs, saved albums and playlists, local files among them, matched and applied as the other
  imports are (#22).

### Changed

- Tidier tops on album, artist and song pages: one big **Play** (or **Listen now**), three small buttons (getting it
  while some is missing, its star, adding it to the queue) and **⋯** for the rest, with its rating on the right. As the
  page narrows, the small buttons move into **⋯** one by one, and a song's **Lyrics** and **File** sections put their
  buttons into a **⋯** of their own when they don't fit with their names.
  An artist's page has **Play**, for the releases it shows in order, and a rating. Album and artist pages show how much
  of them you have in the corner, with what it counts, as their Library tiles do; on a phone the bar is level with the
  foot of the artwork and says what it counts when tapped, an album's quality is a dot in the corner, and where its
  facts come from is under **⋯ → Sources**. Owned / All / Missing spans a phone's width, and the lyrics badge is
  shorter. A song's **On N albums** shows each album's cover, and its **File** section has **Even volume** for that song
  alone, which leaves its album's gain as it is (#251).

### Fixed

- Song, album and artist pages show three genres and one ID of each kind, with the rest behind **+N more**, so a song
  tagged with a dozen genres or released under many ISRCs no longer pushes the top bar out of shape (#277).
- The settings pages' list of tabs scrolls by itself when the window is too short for it, or the player covers its end, so its
  last tabs can be reached (#279).

## [2.0.2] - 2026-12-01

### Added

- The full-screen player's song title goes to the song's page, and the queue's ⋯ menu has Go to song (#267).

### Fixed

- On a phone, the current lyric is no longer cut off on the right as it grows (#260).
- On WebKit browsers (iOS), pages no longer zoom into text boxes when typing (#269).
- On a phone, a Listen now song's row no longer breaks while it's added to the library: its badge says "Adding…" and
  the title gives way to it (#265).
- Without a media server, Melodex no longer warns that upgrades may lose stars, plays and playlists, and a filed song's
  status no longer says there's no media server to tell. A media server whose plugin was removed counts as none (#264).
- A song you have on another album, as a different recording with the same ISRC, no longer shows as missing on its
  own page or in mixes and radio, and plays from that file (#261).

## [2.0.1] - 2026-11-27

### Security

- Someone who may manage users could set a new password for anyone who wasn't the admin, including people who may do
  more than they can, and then sign in as them. They could also set anyone's media server login, the admin's
  included. Now they can only change or remove someone who may do nothing they can't, and only the admin changes the
  admin's account.

### Fixed

- On an iPhone or iPad, a song that wasn't queued or played lately took several seconds to start in the web app, as
  the server made the whole of the copy it sends there before sending any of it. It's sent as it's made now (#257).

## [2.0.0] - 2026-11-25

Melodex becomes a full music server: Subsonic players with stars, ratings and a shared play queue; listening history,
scrobbling and discovery plugins; radio, and For you's daily mixes and weekly discoveries; even volume; gapless playback
on iPhones; genres from MusicBrainz; import from Apple Music; Maintenance on Tools; and Settings in sections. Retrieval
plugins have repositories of their own, so the compose file is just the core and the beets worker: see
[upgrading](docs/guide/upgrading.md). The core and beets worker images change; the database migrates on start.

### Added

- **Play upgrades from Review**: each upgrade on the **Upgraded** tab can be played, and so can the file it replaced,
  while it's held, to hear the difference. Each plays the rest of the upgrades (or their originals) after it, so you
  can skip through them. Originals aren't kept in listening history. The API has `GET /upgrades/held/{id}/play` (#239).
- **Subsonic players**: Melodex speaks the Subsonic API with OpenSubsonic's extensions, at `/rest`, so Symfonium,
  Amperfy, Substreamer, Tempo, Feishin and other Subsonic apps can browse your library, search it, play it (turned
  into MP3, Opus or AAC at a lower bitrate when a player asks), show covers and lyrics, and keep your playlists, the
  same ones as in Melodex. Players sign in with an API key: tick **Let a Subsonic player sign in with it** when you
  make one under **Settings → API keys**, and it's the password with your username. See the new guide page, Subsonic
  players (#7).
- Songs' genres are read from their tags. Files scanned before have theirs read on the next scan (#7).
- **Stars and ratings**: star songs, albums and artists you have, and rate songs and albums 1 to 5, from their pages
  or their **⋯** menus. The Library page's star shows only what's starred, and albums and tracks sort by your rating.
  Each person has their own, the same in Subsonic players (`star`, `setRating`, `getStarred2`, and the starred and
  highest-rated album lists) and in the API (`GET /marks`, `PUT /marks/{kind}/{id}`) (#7).
- **The play queue is kept on the server**, so it follows you to another browser, and Subsonic players share it
  (`getPlayQueue` and `savePlayQueue`, and by index): carry on in a player that keeps its queue on the server, such as
  Feishin, from where the browser left off, and back. A browser that isn't playing picks up a queue changed elsewhere at once. The API has `GET` and
  `PUT /player/queue` (#7).
- **Listening history**: every song you play, in the web player or a Subsonic player, is kept once it's played for
  half its length or four minutes, with what it was played from. The Library's new **History** tab lists them, and what
  you've played most this week, month, year or all time; Subsonic players get play counts, the most and recently played
  album lists, `scrobble` and now playing. The API has `POST`, `GET` and `DELETE /plays`, `GET /plays/top/{kind}` and
  `PUT /plays/now`, and webhooks a `play.recorded` event (#2).
- **Scrobbling to ListenBrainz and Last.fm**: link your accounts under **Scrobbling** on your account page and your plays
  are sent there too, with what's playing now; plays that can't be sent wait until they can (#2). The services are
  **scrobbling plugins**, a seventh kind, under **Settings → Plugins → Scrobbling**: ListenBrainz is set up from the
  start, and Last.fm takes the admin's own API key and shared secret. Plugins at an address can be scrobbling plugins
  too; see the new scrobbling contract (#236).
- **Discovery plugins**, a sixth kind: similar artists, similar songs and recommendations, in the order you choose
  under **Settings → Plugins → Discovery**, with what they agree on first. An artist's page shows **Similar artists**
  and a song's page **Similar songs** at its foot: songs the catalogue has, listed as search lists them, to play,
  listen to or get. Every section of a song's page opens and closes; similar songs and replaced files start shut, and
  it remembers what you open. **ListenBrainz** is set up from the
  start and needs no account; it also recommends songs for you once your ListenBrainz account is linked. **Last.fm**
  needs an API key of your own. The API has `GET /artists/{id}/similar`, `GET /tracks/{id}/similar`,
  `GET /discovery/recommendations` and `GET /discovery`, and plugins at an address can be discovery plugins (#3).
  Similar songs and artists are asked for as their page loads, and a plugin that's slow to answer is left out after
  15 seconds. Similar artists are one row you scroll sideways, in a section that opens and shuts.
- **Similar albums** on an album's page, in a row you scroll sideways: the albums songs like its songs come from, and
  albums by artists like its artist. The API has `GET /albums/{id}/similar` (#226).
- **Radio**: start one from a song, album, artist or playlist (its page, or the **⋯** menu of any song or album) and
  it plays songs like it without end, kept a few songs ahead as it plays. It's a mix of what you have and, a quarter of
  it by default, songs you don't, fetched to listen to. The share is a target for every account, set from none to all
  under **Radio** on the Playback settings page, and a radio keeps to it over the songs it plays. Nothing comes twice, not even live or remixed, nothing you played in the last two days while there's
  enough else, and the same artist not within three songs while there's someone else. Star what you like and it plays more like it; skip a song in its first half minute
  and no radio plays it to you for 90 days, and its artist comes up less. With **Autoplay** on, as it is to start with,
  the player carries on with a radio from the last song when the queue runs out; it's turned off for everyone in the
  same **Radio** section. Subsonic players' instant mix
  (`getSimilarSongs`, `getSimilarSongs2`) is a radio of songs you have. The API has `POST /radio`,
  `POST /radio/skips` and `GET /radio/settings`, and `radioMissingPercent` and `radioAutoplay` in the fetch settings (#4).
- **For you**, the Library's first tab and where it now opens: up to four **daily mixes**, each around a few of the
  artists you play most and others like them, mostly songs you have with the radio's share of ones you don't; a
  **Weekly discoveries** mix, made each Monday, of songs you don't have like what you've played lately, with
  ListenBrainz's recommendations for you among them; and rows of **Artists for you** and **Albums for you** you don't
  have, **Back to your albums** you haven't played in a while, and ListenBrainz's recommendations. Daily mixes are made
  again each day, named for their artists' genres, such as "Trip hop & dub". **Keep** copies a mix into a playlist of
  yours, synced to Navidrome like any other, with songs you don't have holding their place until they arrive, and asks
  whether to get them (or not to ask again). Pressed again, **Kept** deletes that playlist, warning if it's been changed.
  A mix can start a radio too. The Library's other views are at
  `/browse`. The API has `GET /mixes`, `GET /mixes/{id}`, `POST /mixes/{id}/keep`, `GET /for-you/artists`,
  `GET /for-you/albums` and `GET /for-you/your-albums`, and `DELETE /mixes/{id}/keep` (#5).
- Songs in a playlist you don't have yet show their covers in its picture, and keep a **Listen** button and a menu that
  look as usable as they are; only what's said of them is greyed (#5).
- Tiles and songs still loading on For you and in similar artists, albums and songs shimmer where they'll be (#5).
- Discovery plugin contract 1.1: an artist's genres, with the `artist-genres` capability, `ArtistGenresAsync`, and
  `POST /v1/artist-genres` for plugins at an address. ListenBrainz gives the genres MusicBrainz's users tagged an artist
  with (#5).
- Melodex's own Subsonic extension, `melodex`: each song's ID in the API, and whether you have all of an album (#7).
- **Settings → Scheduled tasks**: daily, weekly and monthly windows, each with its own times (running past midnight
  if it ends earlier than it starts), the weekly one on a day you pick and the monthly one on a day of the month (in a
  shorter month, its last day), all in one time zone. Tick what each runs: a scan, a catalogue update, a look for
  missing lyrics, retrying failed fetches, getting what's on wishlists, and upgrades. A window runs them once, in that
  order; retries and wishlists keep a few fetches going (5 to start with, set under **Settings → Fetching**), as
  upgrades keep theirs, until all have been asked for or the window closes. Each schedule shows when it next runs and
  how its last run went. New installs scan and update the catalogue daily from 01:00 to 06:00, and do the rest weekly
  on Mondays (#112).
- Every scheduled task can still be run straight away where it lives, which says which schedule it's on: **Look for
  missing lyrics** and **Look for upgrades** on Tools, **Retry failed** on **Activity → Fetches** and **Get them all**
  on the wishlist are new (#112).
- How often playlists sync for changes made in the media server can be set, under **Settings → Scheduled tasks** (#112).
- Each song's spectrum, which the visualiser's bars are drawn from, is a documented part of the API for any app to
  use, at `/spectrum` beside a song's stream: each band's level unsmoothed, from 40 Hz to 16 kHz over a wider range of
  loudness, with each moment's loudness and peak, its waveform's outline and where the beats fall, and a choice of 8,
  16, 32 or 64 bands. The client guide describes the format (#102).
- The API has `GET` and `PUT /schedules`, `POST /library/lyrics`, `POST /library/bars`, `POST /requests/retry-failed`
  and `POST /wishlist/get` (#112).
- **Gapless playback on iPhones and iPads** (iOS 17.1 or later): the queue plays as one stream, each song added to the
  end as soon as it's next, so songs run into each other as elsewhere, and skipping to the next one, from the lock screen
  too, is a jump with nothing to load. Songs come in an MP4 file the server makes and keeps, like the WebM copies for
  Safari: their own sound where the phone takes it, otherwise AAC at 256 kbps. Stream URLs take `as=mp4` and `keep` for
  it (#109).
- **Even volume**: Melodex works out how loud each song and album is and writes it into the files as ReplayGain (R128
  tags for Opus), from **Tools**, an artist's or album's page, and for new music as it's added while it's on. The player turns songs
  up or down by it, for each song or each album as chosen under **Settings → Playback**, to -18 LUFS or a loudness you
  choose, and Subsonic players get it as OpenSubsonic's `replayGain`. Files that have ReplayGain already are left as
  they are unless you ask. The API has `POST /library/replaygain`, and songs' play info carries their gains (#23).
- **Import from Apple Music** on the Tools page, from the copy of your data Apple gives you (no Apple account linked):
  your favourite songs and library songs become playlists, and so does each playlist you made. Only Apple Music's
  library and favourites are read from the zip, and importing a later copy brings only what's new (#25).

### Changed

- **Checking lossless files and making the visualiser's bars are on Tools**, under **Maintenance**, and no longer
  scheduled tasks: new music gets them as it comes, so they're only needed for music that was there before. Schedules
  that had them ticked carry on without them, and their buttons in Settings → Quality and Playback have moved there,
  as has **Look for upgrades** (#237).
- **Tools** is in sections: **Import / Export**, **Maintenance** (with the new Even volume) and **Formatting**.
  Formatting the whole library has moved there, from the Library page's Scan menu (#23).
- **Settings in sections**: your account comes first, a large button with your initial and name, with your login and
  media server logins in sections and **Sign out** at the foot. The rest are under **Library** (with **Fetching** and
  **Scheduled tasks**), **Web app** (**Appearance**, and **Notifications**, out of Appearance), **Server** (with
  **API keys**) and **Melodex**. **General** is gone: its library settings are the **Library** page, with the folder
  layout as **Library format**; fetching, matching, listen now's settings and how many scheduled fetches go at once
  have a **Fetching** page; how long logs are kept is on the **Log** page; and resetting Melodex is on **About**. The
  old `/account` link still opens your account (#238).
- **A scan no longer updates the catalogue after it**, and its setting is gone: **Update the catalogue** runs on its
  own schedule, after the scan in the daily window to start with, or from the Scan menu (#238).
- **Look for missing lyrics** is a card on Tools, rather than a button under Settings → Library (#238).
- **Activity's Downloads tab is Fetches**, as Melodex calls them everywhere else; old links to it still work, and the
  scheduled task is **Retry failed fetches** (#238).
- **API keys** shows **Your keys**, and for the admin, **Other people's keys** in a section of its own, any of which
  they can revoke (#238).
- **Editing someone under Settings → Users changes what they may do**, and can set a new password for someone who's
  forgotten theirs: the rest of their login, and their media server logins, are theirs to change, on their own account.
  Your own card opens yours (#238).
- **Plugins with nothing to set have no settings button**, and buttons that delete or can't be undone are outlined in
  red (#238).
- **Retrieval plugins have repositories of their own**, `dextrd/melodex-retriever-<name>`, each with its own releases
  and image, which keeps its name. Each README has the lines to add to your compose file. Melodex's own compose file
  is just Melodex now: the core and the beets worker, with no plugins and no `COMPOSE_PROFILES`. The guide's Plugins
  page lists them, and upgrading says what to change (#219).
- The visualiser's bars reach 16 kHz, where they stopped at 10 kHz, and a song's spectrum is version 2 of its format.
  `.bars` files beside songs are made again in it as the visualiser's bars are next made when matching, and take
  about a third more room. `/bars` still gives version 1, for apps written for it (#102).
- Everyone can make API keys under **Settings → API keys**, as many as they like, each able to do only what they may. The
  permission that was **API keys and webhooks** is now **Webhooks**; on a key it still lets an app make and revoke its
  owner's keys (#7).
- The upgrade schedule has moved from **Settings → Quality** to **Settings → Scheduled tasks**, as it was set: on the
  daily schedule if it ran every day, or else the weekly one on the first of its days. Nothing else is scheduled on an
  existing install until you tick it. The upgrade settings' `scheduled`, `days`, `from`, `until` and `timeZone` are read
  only in the API now, saying what the schedules say (#112).
- **Genres from MusicBrainz**: after a scan, Melodex looks up the genres of each album and artist you have, the three
  MusicBrainz's users voted for most, or ListenBrainz's for an artist MusicBrainz has none for, and again every 90
  days. Songs whose files have no genre tags take their album's, or else its artist's, and album, artist and track
  pages show them. Subsonic players' genres go by them, daily mixes are named from them before the discovery
  plugins', and formatting has a **Genres** choice that writes them into files without their own, or over every
  file's own. Index plugins have an optional `genres` capability
  (contract 1.1), and plugins at an address answer `v1/album-genres` and `v1/artist-genres` (#229).

### Fixed

- **Previous** works once the queue has run out, playing its last song again; it was greyed out (#241).
- An artist, album or song page opened from Review, Activity or a link shows the Library as the page you're on in the top
  bar, where nothing was (#240).
- Starting a song you don't have, or skipping to one, no longer sometimes plays the song after it instead, or skips
  songs on its own while they're fetched: a song not yet asked for was remembered as having nothing to play. And a song
  chosen while another is still playing is no longer skipped past when that one ends first (#109).
- Copy buttons work when Melodex is opened over plain http, such as at the server's own address at home, rather than
  showing an error: browsers only offer the clipboard to https pages, so the text is copied the older way (#7).
- A tab left open while another device plays no longer replays everything it played, song by song and seek by seek,
  when you come back to it: it goes straight to where the other device is now (#232).

## [1.6.0] - 2026-11-19

Notifications at the bottom right, Replace and Remove on a song's page, ticking several playlists at once with empty
folders kept, rolling upgrades, Activity in Running, Queued and Completed sections, catalogue updates as their own task,
and import from Deezer. Only the core image changes; the database gains a column for replacements, added on start.

### Added

- **Import from Deezer** on the Tools page, from the spreadsheet of your personal data Deezer gives you (no Deezer
  account linked): your playlists and favourite tracks become playlists, and favourite albums can be asked for. Only
  those sheets are read; your account's details and listening are left unopened. Songs match by their ISRCs, on the
  album Deezer names, and importing a later copy brings only what's new (#25).
- A list's song matched by its ISRC is shown on the album the list names, not the first it came out on (#25).
- **Notifications** at the bottom right, over every page: when a task finishes (a scan says if there's something to
  review, and goes there), when a download or upgrade finishes or fails, with its album's cover, and for what a song's
  menu does. Each closes itself after a few seconds, or stays while you point at it, and has a **✕**; clicking one opens
  what it's about, lit up in Activity. **Settings → Appearance** chooses which kinds you see (#178).
- **Replace** and **Remove** on a song's page, beside its file. Replace fetches a new file in its place, better or not,
  passing over the one you have; it's tagged as the old one was and goes where it was, so the song keeps its place in
  playlists, and the old file is held as an upgrade's is. Remove takes it out of the library (#193).
- Adding to a playlist opens a list of your playlists with their covers and a round box each, ticked when it has the
  songs, half-ticked when it has some: tick several to add to them at once, or untick to take the songs out. Folders
  open one at a time, and **New playlist** and **New folder** below the list make one in the folder open (#201).
- Playlist folders can be made empty, and are kept until you remove them (#201).
- Updating the catalogue is a task of its own on Activity, with its own live view, **Update catalogue** in the Scan
  menu, and a library setting to run one after each scan (on to start with) (#191).
- A file deferred from Review whose tags name an artist and album shows in the library as they say, until it's matched
  (#190).

### Changed

- Upgrades keep a few going at a time, **Upgrades at a time** under **Settings → Quality** (5 to start with), asking for
  the next as each finishes, until every song below its cutoff has been tried or the window closes. The limit per run is
  gone. A look that's going shows on Settings → Quality and Activity, with **Stop looking** (#147).
- Activity's Recent view is in **Running**, **Queued** and **Completed** sections, each of which can be closed; rows
  slide between them as things change (#175).
- Settings → Appearance is one panel for an admin, with a **You** / **Everyone** switch between their own look and
  everyone's defaults (#197).
- A song's lyrics show on its page in a box that scrolls, with their badge beside the title and **Edit** to change them;
  the separate view of them is gone (#200).
- A song's page has its file's quality, **Format**, **Cover** and **Quality** on the File title, and **Add to queue** and
  **Add to playlist** say what they are (#193).
- A song on another of your albums is badged **Covered**, and an album with some of its songs on your other albums is
  **Partly covered**, in yellow, rather than **Missing** (#199).

### Fixed

- The **Something went wrong** banner no longer shows when leaving the library or Activity while they load, and when
  something does go wrong it says what, with the details, and puts it in the server's log (#192).
- Settings → Quality shows straight away, rather than waiting for the media server; the count of songs below the cutoff
  shimmers until it's known, and a media server that doesn't answer is given up on after 5 seconds (#196).
- Review's buttons for every item sit at the right, over each item's own, and the library's sort and quality buttons are
  evenly spaced (#198).

## [1.5.2] - 2026-11-18

Fixes and small additions from using 1.5: **Pause all** and **Cancel all** in Activity, Listen now fetching only the
songs near the one playing, upgrades that keep to the cutoff and the same recording, and a clearer plugin address.
The core and Soulseek plugin images change; the database is unchanged.

### Added

- **Pause all** and **Cancel all** on Activity's Downloads and Tasks, for everything still going; with a filter on,
  **Pause these** and **Cancel these** act on what's shown. Cancelling asks first, saying how many (#176).

### Changed

- An upgrade that found nothing better is badged **Unchanged** in yellow, not green, which is kept for **Upgraded**
  (#172).
- A song's **Replaced by an upgrade** card has the same icon buttons as Review's, spaced apart and clear of the card's
  edge (#170).
- Adding a plugin asks for its **Plugin address**, and says it's the plugin's own container, not the service it uses. Given
  a web page instead (such as slskd's), or a name nothing answers to, it says so in plain words. A plugin is added even
  if its settings mark some as required, as they're filled in once it's added (#168).
- An upgrade only fetches and keeps a copy that reaches the song's cutoff, not just one better than its file, so
  sources that can only get lossy copies, such as yt-dlp, are passed over when the cutoff is lossless. Activity says
  why (#146).

### Fixed

- In Activity, a download that's open as it finishes no longer keeps its last attempt showing **Running** (#171).
- An owned song's play button lines up with a missing song's listen button, in album pages, search, the library,
  Listen now and the queue (#179).
- Playing a song from an album you don't have all of no longer fetches every song of it to listen to at once: only the
  songs near the one playing are fetched, three ahead and two behind by default (**Settings → Playback**), and the rest
  as the queue comes to them (#174).
- An upgrade could replace a live song with the studio take of its title when the catalogue didn't know the live one's
  length. A copy is now checked against the length of the file it replaces, and the Soulseek plugin prefers files in the
  album's own folder and passes over studio takes when a live recording is asked for (#177).
- An album a gap-filling catalogue such as Deezer has showed twice when the artist had two of its title in MusicBrainz,
  such as Radiohead's The Bends, an album and a single. It's matched to the one of its type, or released within a year of
  it, and copies already made are merged when Melodex starts (#125).
- Adding a listen-now song to the library just as it became playable could leave it at **Importing** for good (#169).
- Cancelling an artist or album just as it was being split into albums or songs could miss some of them, which went on
  fetching (#169).
- A playlist import of a song the library has more than once, such as Glory Box on Dummy and on a live album, now
  always matches the copy that came out first (#169).

## [1.5.1] - 2026-11-16

The Soulseek plugin can be added. The Soulseek plugin's image changes.

### Fixed

- The Soulseek plugin couldn't be added: it said **Required.** before its settings could be filled in. It's added
  now, and its health says what's still needed (#166).

## [1.5.0] - 2026-11-16

A Tools page for bringing playlists in and out: import a list or your YouTube Music library, and export playlists or
the library. A wishlist for songs and albums you'd like, lyrics for songs fetched to listen to, and a new Soulseek
retriever through your own slskd. The core image changes; the database updates itself on start.

### Added

- A **Tools** page, with **Import from a list**: an M3U or M3U8 playlist, a CSV from a spreadsheet or another service,
  or lines of "Artist – Title" you paste. Each song is matched to your library and the catalogue, and you check the
  matches, choosing another song or leaving one out, before making a playlist of them, adding them to one, or neither.
  Missing songs can be asked for; in the playlist they hold their places, greyed out, until they arrive, and a **Get**
  button asks for them later. Songs that couldn't be matched wait in Review, under **Matching** with the files that
  couldn't be, each with the import it came from and the closest song found, to approve or search for; matching one
  puts it in the playlist where it was in the list (#21).
- **Import from YouTube Music** on the Tools page, from Google Takeout's copy of your YouTube data (no Google account
  linked): choose your library's songs and your playlists, whose videos Melodex looks up on YouTube by their IDs, check
  the matches, and apply them. Each becomes a playlist, in a folder of your choice. Each list can be opened to watch its
  songs matched as it goes: the one being matched opens and comes into view by itself. Tick the songs to import;
  **Apply Import** stays on the page and shows the missing ones being fetched. Songs to review or that couldn't be
  matched go to Review. Importing a later Takeout adds only what's new to the playlists made the first time (#25).
- **Export** on the Tools page: your playlists as M3U8 playlists, with paths in the music folder or under the folder
  another machine sees it as, or as a CSV of each song's artist, title, album, length, ISRC and MusicBrainz ID, which
  the list import reads back. Several come as a zip. Songs you don't have are left out, or kept by name only. The
  library exports as a CSV too, a row for each song you have or each album, with the columns you choose. A playlist's
  page has an export button (#24).
- Playlists and folders have a **⋯** menu, as songs do, in the list, on their squares and on their pages, also opened by
  right-clicking or pressing and holding. A playlist's pins it, edits it, changes its picture or deletes it; a folder's
  makes a playlist in it, renames it, changes its picture, or removes it with every playlist in it, saying how many
  first. A playlist square's pin is back in its top left, and folders' picture buttons are in their menus now (#139).
- Songs fetched to listen to get their lyrics too, a moment after they're ready to play so they're never held up; adding
  one to the library brings its lyrics with it (#41).
- A wishlist, under Library → Wishlist: songs and albums you'd like, each user their own. Add them from their menus, or
  with the star that takes Listen now's place while no retriever is on; they leave it once your library has them (#44).
- A Soulseek retriever, through your own slskd: whole folders matched to albums, lossless and ready peers first, and
  another peer's copy tried when one refuses, queues too long or stalls. Turn it on with the soulseek Compose profile
  (#96).

### Changed

- A song that couldn't be fetched no longer shows a big "Needs review" badge in track lists: a "couldn't fetch" note sits by
  its title, a small button outlined in yellow opens Review's Couldn't fetch tab, and its menu stays (#141).
- A link into Activity or Review that names something (a download's badge, a scan's progress, an import's "Watch it in
  Activity", a song's Review button) lands on it: it's scrolled into view and flashes briefly. Earlier downloads load
  until it's there (#136).
- The Tools pages remember where you were for the session, as the Library and Search do: Tools in the top bar goes back
  to the Tools page you were last on, and each comes back scrolled to where you left it, with what you'd chosen and not
  yet sent (a pasted list, an export read, its lists ticked, an export's choices, which of an import's lists were open)
  (#137).
- Checkboxes are round and in your theme's colours, with a tick that pops in, and **Choose file** buttons look like the
  app's other buttons, in light and dark and every accent colour (#140).
- The Prowlarr plugin's health check warns when its **Save folder** isn't under qBittorrent's own default save path, as
  qBittorrent may not have it (a different mount in its container), and suggests one that is; a fetch that fails with
  qBittorrent's "Permission denied" says what to change. Its settings and the guide show both sides with an example
  (#114).

### Fixed

- A song asked for straight after an import found it in the catalogue no longer fails with "isn't on any edition":
  matching fetches its album's editions. A request that can't be filed anywhere now shows as failed, not In library.
- A listen-now download says **Expired** or **Deleted** as soon as its song is gone, even in the moment before its
  request has caught up (#133).
- A greyed-out song's menu (a placeholder in a playlist, or a played song in the queue) showed greyed out with its row;
  it shows in full now (#138).
- In Activity, an attempt's state badge no longer crowds the line below it (#149).
- On Settings → Quality, **Use the default** sits under the qualities it puts back, not in the lossless check section
  (#150).
- Activity's **Downloads** showed only the newest 200 requests, so with more queued (an Upgrade now, say) the ones
  running could be missing. Every request still going is shown now, however many, and **Earlier** loads the ones before
  as you scroll to the end. Long lists draw as they're scrolled to, so they stay quick (#148).
- The Prowlarr plugin left a `melodex-<job>` tag in qBittorrent for every fetch. Each is deleted when its fetch is done
  now, and the first time the plugin reaches qBittorrent after starting it clears any left from before (#135).

## [1.4.0] - 2026-11-14

The web app, reworked where you use it most. Songs, albums and artists have one menu everywhere, by right-click or a
long press too. Activity and Downloads are one page, and Listen now is a Library tab. Every task shows what it's doing
and keeps its list afterwards. The queue keeps what's played, and settings save themselves. The core image changes;
the database updates itself on start.

### Added

- Songs, albums and artists have a menu, from the **⋯** at the end of a row or the corner of a tile, by right-clicking
  it, or by pressing and holding it on a phone. A song you have can be played, played next or played last, added to a
  playlist, or upgraded; one you don't have can be listened to, played next or played last. An album can be played,
  played next or played last, and its songs upgraded; an artist's can be upgraded, and everything missing asked for.
  Each goes to its album or artist too. **Remove from your library…** is in the Library's menus now, rather than a
  button on every tile and row, and getting or ignoring an album on artist and search pages is in its menu too, leaving
  play (or listen) and the menu beside each, as do a playlist's songs, whose menu moves them or takes them out. A menu
  opened by right-clicking, or by pressing and holding, opens right where you did; one with no room below it opens
  upward, and a tile's is as wide as it needs, and doing either elsewhere with one open opens that one instead. Songs in
  the queue, on its page and in the player's pop-up, have the same menu, to play from there, move them or take them out.
  A playlist's pin is in its square's right corner (#120).
- **Formatting, lyrics and catalogue updates show what they're doing** in Activity, the way a scan does: open one and
  its list fills in as it goes, each song with its cover. A format lists every file it means to write, then where each
  went and what was written, and the folders it removed; finding lyrics says, song by song, where the lyrics came from
  or why there are none; a catalogue update says which albums were added or are gone. Each task is labelled by what it
  is: Scan, Format, Lyrics, Bars, Quality or Catalogue. `GET /tasks/{id}/rows` gives the same rows (#16).
- **Every task keeps its list**, scans included, not just the newest of each kind: once a task finishes, its list is
  written under `data/tasks` and opens from Activity as before. **Settings → Log** says how long lists are kept, 30
  days to start with. An earlier scan's files come from `GET /library/scan/files?task=` (#16).

### Changed

- **Activity** and **Downloads** are one page with two tabs: **Tasks** (scans, formatting, lyrics, catalogue
  updates) and **Downloads** (everything fetched, for the library or to listen to now, no longer grouped by album). Each
  shows what's recent (still going, or changed in the last hour) or earlier, can be filtered and sorted, and links its
  songs, albums and artists to their pages. The page remembers the tab you were on. Requests from the API say what
  they're for, in `target` (#121).
- **Listen now** is a tab of the **Library**, beside Browse and Playlists: the songs fetched to listen to that are still
  here, each once however many times it was fetched, in a track list grouped by album. Filter and sort it, play it all,
  and add songs or albums to your library or delete them from their ⋯ menus (#121).
- **Downloads** show each one's album cover or artist picture, and a song fetched to listen to says **Expired** or
  **Deleted** once it's gone, rather than **Ready to play**. Those gone before this release say Expired. Requests from
  the API say so in `ended` (#121).
- A download tried more than once shows one attempt at a time, the latest first: the arrows either side, or scrolling
  sideways, go back through the earlier ones (#121).
- The queue counts what's left to play, on its button and page, rather than every song in it. Songs already played stay
  above the one playing, greyed out, to go back to, and the queue opens at the song playing, as a page or a pop-up (#113).
- **Settings save as you change them**, without Save buttons: General, Quality and Playback. A change is saved a moment
  after it's made, along with any others made meanwhile, and leaving the page saves what's still waiting. A note in the
  corner says it's saving, then saved, or why it couldn't, such as a value the server turned down, with a way to try
  again. Choosing to keep visualiser bars beside every song still asks first (#38).

### Fixed

- The **Settings** title stays at the top as a settings page scrolls, as the list of sections does (#126).
- **Review → Couldn't fetch** keeps to what still needs you. A request leaves it by itself once its song or album is in
  the library, however it got there, and an older request is replaced when the same thing is asked for again, so it's
  listed once. Each can be dismissed, or all of them at once (cancelling a request that needs review or failed through the
  API does the same). Its reasons are under **What went wrong**, one attempt to a line, without repeats (#122).

## [1.3.2] - 2026-11-13

A fix for the Prowlarr plugin: songs credited to more than one artist are found. Only the Prowlarr plugin's image
changes.

### Fixed

- The Prowlarr plugin finds songs credited to more than one artist, such as "Olivia Rodrigo & Robert Smith": it
  searches for and matches releases by the lead artist too, as torrents are named for them alone. Update the Prowlarr
  plugin's image for this (#118).

## [1.3.1] - 2026-11-13

A fix for the Prowlarr plugin, which in 1.3.0 could fail a fetch the moment it added a torrent. Only the Prowlarr
plugin's image changes.

### Fixed

- The Prowlarr plugin no longer fails a fetch as "removed from qBittorrent" the moment it adds a torrent: qBittorrent
  adds it in the background, so it's waited for, up to a minute. Update the Prowlarr plugin's image for this (#115).

## [1.3.0] - 2026-11-13

Playback: gapless albums, with a new **Settings → Playback**, and visualiser bars made by Melodex. Phones' lock screens
and Control Centre get previous and next song buttons, the song's real length, and let go when the music stops. Opus
songs play properly in Safari. Long names scroll like a ticker. Update the core, the beets worker (for `.bars` files)
and the Prowlarr plugin (for magnet links) together.

### Added

- **Settings → Playback**, with how long listen-now songs are kept (moved from General) and when the visualiser's bars
  are made: on demand (the default), for every song after each scan in a `.bars` file beside it, or not at all, which
  takes the visualiser away. Choosing to keep them beside songs says how much room they'd take first; leaving it asks
  whether to delete them (#89).
- Gapless playback: songs from the same album run into each other with no pause, as the record plays them. The next
  song is loaded while this one plays and started as it ends. Choose under **Settings → Playback** whether it's songs
  from the same album (the default), every song, or none (#1).

### Changed

- The visualiser's bars are made by Melodex rather than your browser, which no longer downloads each song a second
  time to draw them. The core image comes with a small ffmpeg, made only to decode audio, for this; update the beets
  worker too, to write and move `.bars` files (#89).
- Names too long for their space scroll round like a ticker instead of being cut off: the song playing in a track list,
  the song and artist in the player and the full-screen player, and the album it's playing from. They stay still for
  anyone whose device asks for reduced motion, and pause while pointed at (#86).

### Fixed

- The Prowlarr plugin's magnet links no longer sit stopped in qBittorrent: they run until they have their file list,
  then the songs' files are picked and they start. Songs fetched at once from one torrent no longer turn each other's
  files off or delete it from under each other; it's removed only by the last one using it. When qBittorrent stops a
  torrent, the error gives its reason from qBittorrent's log. Update the Prowlarr plugin's image for this (#110).
- After reopening the web app, a song other than the one left off at starts from its beginning, rather than from where
  the other was left, and seeking before pressing play is kept (#105).
- An iPhone's music controls show Melodex playing as soon as it starts, rather than paused until play is pressed on
  them, and let it go when it's stopped (#94).
- When the music stops, with stop or at the end of the queue, a phone's lock screen and Control Centre no longer keep a
  Melodex card with nothing to play (#98).
- A phone's lock screen and Control Centre have previous and next song buttons for Melodex, rather than ones that jump
  10 seconds (#99).
- A phone's controls show the song's real length, as the player does, from its start when a new song comes, and show
  a song skipped to as playing. They skip at once from the lock screen: the next song starts straight away when it's
  loaded already, and songs played lately needn't be asked for again (#103).
- Gapless playback is off on iPhones and iPads, in any browser, where it sometimes left the lock screen's music
  controls showing the song before, paused, while the next played; **Settings → Playback** says so there. Songs play
  one after another as before, with the next made ready on the server ahead of time, and the songs either side of the
  one playing are asked for as it starts, so a skip soon after doesn't wait for the server (#107).
- Opus songs in Safari, and on an iPhone, keep their length and play to the end with the timer, seek bar and visualiser
  going all the way. Safari gets the time of Opus in an Ogg file wrong, so Melodex sends it a WebM copy instead, with
  the same sound, made when the song first plays and kept a while in its data folder. Listen-now songs' lengths are
  now measured from the file too (#93).

## [1.2.1] - 2026-11-12

Fixes from using 1.2.0: Deezer's artists and albums no longer show twice beside MusicBrainz's, seeking lands where it's
asked, iPhones keep playing in the background, and phone layouts fit the screen. Downloads from one album show as one.
After updating, Melodex merges artists and albums added twice and finds Deezer's artist pictures again, in the
background. Update the beets worker along with the core, for FLAC seek tables.

### Added

- Downloads from the same album show as one, with how its songs stand; open it for its songs in the album's order.
  Open a song to see how it was fetched, as on the Activity page. An album's songs can be played, queued, added to
  your library or deleted at once (#64).

### Changed

- Deezer comes before Wikimedia Commons among the artwork plugins, as it has artists' own photos where Wikimedia often
  has only a snapshot. Wikimedia still fills in for artists Deezer has no picture of. This is the order for new installs;
  an existing one keeps its order, which you can change under **Settings → Plugins** (#57).

### Fixed

- The full-screen player's play button keeps the theme's colour after it's tapped on a phone, rather than turning grey
  until the player is opened again (#82).
- Spinners are centred in the buttons they show in alone: the play button while a song loads, and the small square
  buttons beside albums and songs while they work (#83).
- Artists with the same name no longer get the same Deezer picture. Deezer finds an artist by their Deezer ID, or
  through Wikidata by their MusicBrainz ID, and by name only when just one Deezer artist has it or one of them has an
  album of theirs; otherwise it offers none rather than someone else's. Artist pictures Deezer found are looked for
  again (#59).
- Searching no longer lists an artist twice, once from MusicBrainz and once from Deezer. An album or song Deezer finds
  is by the artist MusicBrainz has of that name, when it's clear which: the one with that album, else the only one,
  else the only one in your library. Artists already added twice are merged when Melodex starts (#58).
- Playing a track on an album page plays the album on from it with the tracks you don't have too, fetched to listen
  to, as **Listen now** does for the whole album, even on an album you have none of. The tracks from it on are fetched
  first. Before, only the tracks you have were queued, and a track you don't have played on its own (#63).
- Album pages no longer zoom out on iPhones: Safari counted the Edition list's longest option as overflow even with the
  list shrunk to fit (#42).
- On a phone, an album with several discs leaves room for numbers like "2-10", which ran into the songs' titles (#78).
- Any artist opened from a search is added to **Recent artists**, however you got there: from an album or song found,
  or from an album's, song's or another artist's page opened from the search, not only from the artists found (#62).
- Seeking no longer repeats a moment of the song or leaves synced lyrics out of step, which happened in Safari with
  FLAC files that have no seek table. The beets worker gives FLAC files one when it writes them, on import, when
  formatting and when upgrading; others get one the next time they're formatted. The player also no longer jumps back
  to the old time just after a seek, and the lyrics follow to where a seek lands. Update the beets worker's image with
  the core's (#61).
- The Review page's tabs fit a phone's screen, scrolling sideways with the open one in view, rather than widening the
  page so it zooms out (#80).
- On iPhones, the music no longer goes quiet when you leave Safari after opening the full-screen player, while the song
  carries on silently, and the phone's own controls stay with it. Nothing plays for the visualiser any more: its bars
  are worked out from the song, downloaded once more and kept in memory while the full-screen player is open (#65).
- Songs you have are no longer marked "On another album" on a copy of their own album that came from Deezer. An album
  Deezer has is the one MusicBrainz has by the same artist with the same title, and the copies already made are merged
  into it when Melodex starts, with the files on them (#60).
- An album Deezer added before MusicBrainz's arrived becomes MusicBrainz's, rather than search listing it twice, and
  search lists a song once on an album that has it twice, such as two recordings of the same name, preferring the one
  you have (#60).

### Removed

- The **Navidrome cover art** plugin. Melodex reads your files' own covers itself, which **Use your files' cover art**
  under **Settings** puts first, so it only did that again, and only with Navidrome. It's removed from installs that
  had it, and the pictures it found are found again (#66).

## [1.2.0] - 2026-11-12

Media servers: Plex and Jellyfin can take Navidrome's place, one at a time, and each user keeps a login for each.
Plugins of every kind can be your own. After updating, check **Settings → Plugins**: if more than one media server was
turned on, only the one in use stays on.

### Added

- Jellyfin can be the media server. Melodex tells it which folders new music went into, finds each song there by its
  MusicBrainz recording ID, its file or its tags, and can keep each user's playlists the same in both, with their own
  Jellyfin login (#48).
- Plex can be the media server instead of Navidrome. Melodex tells it to scan just the folders new music went into,
  and finds each song there by its file, its MusicBrainz ID or its tags. Setup's music step offers a choice of media
  server. Playlists don't sync with Plex (#47).
- Plugins of every kind can be your own, not just sources: a catalogue, artwork, lyrics or media-server plugin can run
  on its own, in any language, and be added by its address with **Add your own plugin…**, a button of its own in every
  section's Add dialog. They speak a small HTTP contract for their kind (#46).

### Changed

- Only one media server is used at a time. Another is added turned off, and turning it on asks first, then switches to
  it, turning the one in use off. An install with several turned on keeps the one in use. Each user's media server
  login is kept for each server, so switching back uses the login already linked, and a playlist that's on both
  finds its copy there by name instead of being made twice (#53).
- Editing a user is one dialog with three tabs, opened with the settings button on their card: **Login**,
  **Permissions** and **Media server accounts**, with their login on each media server that syncs playlists, in use
  or not. One Save keeps it all, and a tab with something to fix is marked. A card shows only the Admin and You
  chips, and what they may do as a list that opens to show the rest. **Your account** is the same three tabs, for
  yourself (#55).
- The playlist folder separator is now a setting of each media server that syncs playlists, rather than each
  person's: everyone's playlists are on the same server. An existing install keeps its admin's separator (#55).

### Fixed

- An album page no longer zooms out on iPhones when an edition's name is long: its Edition list shrinks to fit the
  screen (#42).
- Stopping Melodex no longer leaves the library's views being worked out and saved in the background: a save under
  way is finished, and nothing more is started (#45).
- Switching to another media server no longer leaves Melodex sending it the old server's song IDs, which made
  playlists fail to sync: each song is found again on the new server, even one only the old server had (#48).

## [1.1.0] - 2026-11-11

Everything about quality: what each file is, what you want, catching lossless that isn't, and upgrading what's
below your cutoff. Update the beets worker's image with the core's. Scheduled upgrades are on from the start and
replace files in your music folder: turn them off under **Settings → Quality → Upgrades** after updating if you'd
rather look first.

### Added

- **The library knows each file's quality** (#17): its codec, bitrate, and for lossless files its bit depth and sample
  rate, read as files are scanned (files already in the library are read for it once, at the next scan, without being
  matched again). Song and album pages show it as a chip ("FLAC 16/44.1", "MP3 320"), coloured red, amber or green
  (gold for hi-res) by how good it is, and lists as a dot of the same colour; an album shows its worst song's, marked
  "and up" when they differ. A song's file details are now plain rows of its list: format, length, size and when it
  was last formatted. The Library's Albums and Tracks views can be sorted by quality, and filtered to hi-res, lossless, lossy, or below good (under about MP3 V0, with Opus, AAC and Vorbis counted by what
  their bitrates sound like).
- **Quality profiles** (#18), under **Settings → Quality**: every codec at every level (FLAC hi-res, FLAC CD, Opus
  high, MP3 high and so on) in the order you'd rather have them, any turned off, and a cutoff that's good enough.
  Of the candidates that are the right song, the best the profile allows is fetched, a likelier match always first; a
  quality turned off is never kept, and a fetched file's quality is read from it, so one labelled better than it is is
  treated as what it is. Listen now has its own, smaller target. Artists, albums and songs can have their own cutoff
  or never be upgraded, from **Quality** on their pages; the narrowest wins.
- Qobuz and Tidal offer each quality they have up to their **Best quality** setting, and Prowlarr reads a release's
  name for its quality until its files are known. Retrieval candidates can say their bit depth and sample rate.
- **Lossless that seems lossy is caught** (#19): every lossless download is checked by its spectrum for highs cut off
  where a lossy encoder cuts them (about 16.5 kHz for an MP3 at 128 kbps, 20 kHz at 320), as an MP3 saved as FLAC has.
  One that is is suspect and counts as what it seems; by default it's refused and the next candidate tried (Activity
  says **Seems lossy**), or it can be kept as that. The library's lossless files are checked after each scan, suspect
  ones are marked on their quality, count as below the cutoff, and wait under **Review → Seems lossy** to be replaced
  (looked for as an upgrade) or trusted (lossless after all, and not checked again). A refused copy can be kept anyway
  under **Review → Couldn't fetch**. Lossless vouched for, straight from Qobuz, Tidal or Bandcamp, or a torrent with its rip's log and cue or from a tracker set
  as known for lossless (a new Prowlarr setting), is tried before others alike. The beets worker does the checking,
  with a new `POST /v1/spectrum`, so update its image with the core's.
- **Upgrades** (#20): a song below its cutoff is replaced by a better copy once one is found. Look for upgrades from
  **Quality** on a song's, album's or artist's page, or for the whole library under **Settings → Quality**, where a
  scheduled look through the library is on by default: on the days and between the times you pick, as many at once
  as fetches run, up to a limit (25 to start with) or none. Sources are asked only for copies that may be better, and a copy is kept only if it is, by its quality as read and its spectrum. It takes the old
  file's place and exactly its tags, so Navidrome 0.55 or later keeps the song's stars, ratings, plays and playlists;
  with another media server, an older Navidrome or none, Settings and a dialog when the web app starts say they may be
  lost. The old file is held outside the music folder for 14 days (a setting), and until then the upgrade waits under
  the new **Upgraded** tab of Review (and on the song's page) to be approved, rolled back, or rolled back and never
  upgraded, and is auto-approved once its time is up; or the old file can be deleted straight away. The beets worker
  does the replacing, with new `POST /v1/replace` and `POST /v1/restore`, so update its image with the core's. Media-server connectors can say
  which server and version they talk to (contract 1.3).

### Changed

- **Review is in tabs**: Matching, Seems lossy, Couldn't fetch and Upgraded, each with a filter, a sort and buttons
  for everything shown, and songs shown alike. Requests that ended without a copy are under Couldn't fetch.
- **Every source is searched at once**, rather than one after another in an order you set: the quality profile
  chooses between what they find, so sources have no order any more.
- **Melodex's home is now [dextrd/Melodex](https://github.com/dextrd/Melodex)**, and its images are published as
  `ghcr.io/dextrd/melodex…`. An install from 1.0.2 or earlier names the old images, which get no new releases: change
  `joeatethebeans` to `dextrd` in its compose file's `image:` lines, as [upgrading](docs/guide/upgrading.md) says.

### Fixed

- An album that fits two editions equally well (Discovery's 2005 digital and Australian CD releases, say) is put on the
  same one at every scan, rather than either.

## [1.0.2] - 2026-11-09

### Fixed

- **Songs on no album** ([#26](https://github.com/dextrd/Melodex/issues/26)): an album whose files name it
  otherwise than the catalogue does (アニップス, tagged Anipps) is found by its songs' recordings, so they're on it rather
  than on no album and missing from their artist's page. Songs matched like that before are matched again at the next
  scan, except those matched by hand. An artist's songs that really are on no album the catalogue lists show on their
  page, under **Other songs**, and an artist with no albums to count shows how many songs they have, with an empty bar
  rather than a full one.
- **Playlist folders' arrows** ([#27](https://github.com/dextrd/Melodex/issues/27)) no longer have a line down
  their side and along their bottom.
- **The Sign in button's spinner** ([#28](https://github.com/dextrd/Melodex/issues/28)) turns while signing in
  is checked, rather than showing as a thin bar.

## [1.0.1] - 2026-11-09

### Fixed

- **Long lists of songs** ([#9](https://github.com/dextrd/Melodex/issues/9)): a playlist's page, the Library's
  tracks, the queue page and the queue pop-up draw only the songs near the screen, so a playlist of thousands scrolls
  smoothly, to the bottom by its scrollbar included, rather than slowing down and then crashing. A song not drawn yet
  is a shimmering slot shaped like its row until it is. The # column fits four-digit numbers and more, and a song
  dragged near the top or bottom of the list scrolls it, so it can be moved further than one screen.
- **Long grids of artists and albums** ([#13](https://github.com/dextrd/Melodex/issues/13)): the Library's
  artists and albums draw only the rows near the screen, so dragging the scrollbar to the bottom of thousands no longer
  hangs. A row not drawn yet is a row of shimmering slots shaped like its tiles until it is, and rows regroup as the
  window is resized. The Appearance setting **Long lists**, how many to show at a time, is gone: there's no need for it.
- **Formatting leaves no empty folders** ([#11](https://github.com/dextrd/Melodex/issues/11)): moving files
  removes every folder they leave with no music in it, not only those holding loose artwork: one with empty folders,
  artwork in a folder of its own (`Scans/`), or the clutter computers leave (`.DS_Store`, `Thumbs.db`, a Synology's
  `@eaDir`) goes too, as does a two-disc album's own folder once both discs have moved. Artwork and the like move along
  with the songs. Formatting the whole library also clears away such folders that were already there, listing them
  before it starts, and Activity says how many went. Removing music from the library tidies its folders the same way.

## [1.0.0] - 2026-11-09

The first release. Melodex finds what's missing from your music library, fetches it through the plugins you choose,
files it beside the rest, and lets you listen before you keep it, alongside the Navidrome you already have. It installs
from one compose file, by hand or in a dashboard such as OpenMediaVault's: see
[installing](docs/guide/installing.md). Coming from a build of the source, see
[upgrading](docs/guide/upgrading.md#from-a-source-build).

### New

- **Installing**: one compose file pulls the released images, for amd64 and arm64. yt-dlp and the inbox always run;
  Internet Archive, Prowlarr, Qobuz, Tidal and Bandcamp run when named in `COMPOSE_PROFILES`.
- **First-run setup**: a full-screen wizard for people, music, plugins, apps, the look and the first scan. The look
  chosen there is everyone's, until each person chooses their own.
- **Catalogues in order**: MusicBrainz first, with Deezer filling in what it doesn't have. Any catalogue can be
  removed, MusicBrainz included, and Melodex is then a plain music library, listed as its files' tags say.
- **Sources**: Internet Archive (the Live Music Archive and netlabels), Prowlarr with qBittorrent (sharing disk space
  with what you seed, through reflinks), Qobuz and Tidal with your own subscription, and what you've bought on
  Bandcamp.
- **Factory reset**: the admin can put Melodex back as it was first installed, leaving the music alone.
- **The player**: shuffle, repeat, play next, a queue that's kept in the browser and opens as a page of its own, songs
  dragged into place by their handle, and keyboard shortcuts. On a phone the bar is one line that opens the
  full-screen player; in a narrow window the volume folds into a button.
- **Playlists** can take new songs at the top, and songs move to the top or bottom from their ⋮ menu.

- **Melodex**: Navidex has a new name, a logo and a pink theme. Installs from before upgrade in place; see
  [upgrading](docs/guide/upgrading.md#from-navidex).
- **Themes**: pink, green, blue, grey, purple and amber, each light or dark or following your device, a black mode
  for OLED screens, and high contrast with colour-blind-safe status colours. Each user chooses their own under
  Settings → Appearance.
- **The guide**, in `docs/guide` and in the web app under Settings → Help.
- **Users**: accounts for everyone, with permissions to browse, request, listen, review, format, remove, scan, change
  settings, make API keys and manage users. Everyone signs in; Remember me keeps a browser signed in for 30 days.
- **API keys** belong to the user who made them and can do no more than they may.
- **Review**: exclude, defer or hide files, and put them back from the lists at the bottom. Sort the list by how sure
  the match is, name, path or date changed; each file shows its own picture.
- **Your own music**: excluded files show as their tags say, with their own artist and album pages and covers.
- **Formatting**: rewrite files' tags, covers and folders from the catalogue, for a track, album, artist or the whole
  library.
- **Scan menu**: match unmatched files again, or everything, and format the library.
- **Tasks** can be paused, cancelled and reordered; tracks have pages of their own.
- **About**, under Settings: the version, what it was built from, and links to GitHub.
- **Missing view**: each kind of release (live, compilations, remixes, demos, soundtracks, bootlegs and the rest) has
  its own choice of Show, Hide or **New songs only**, which lists a release just for the songs found nowhere else.
  An artist can have their own choices instead, from **Releases shown** on their page, and go back to the ones in
  Settings from there (`/api/v1/settings/artists/{id}/showing`).
  The choices are one list, the main types first, with notes on some behind an **i** you hover or tap.
- **File metadata**: your files' tags and their cover art can each be preferred on their own.
- **Library and Search remember where you were**, until you close the tab. Their links in the top bar take you back
  to the artist, album or song you were last on there; click again for the Library or your search as you left it, and
  again for a fresh search. Back and forward show pages you've seen at once, scrolled to where you were, and bring them
  up to date behind.
- **Choosing a cover**: an album's or song's cover can be picked from every release it's on, its files' own, or a picture
  you upload. It's written into the files straight away (and an album's folder gets it as `cover.jpg`), and Melodex
  shows it from then on.
- **Lyrics**: a new kind of plugin, with LRCLIB set up out of the box. Scans find lyrics for songs without them and
  write them as `.lrc` files beside each song, into its tags, or both. Each song's page says what lyrics it has and
  where from, and can look for them again, search LRCLIB and choose, edit them line by line with their times or as
  text, delete them, or exclude the song from lyrics matching. The lyrics plugin contract is 1.1, adding search.
- **The full-screen player**: the cover large over a blur of itself, a visualiser that moves with the music, and the
  lyrics lit line by line as they're sung (click one to play from it), or the queue. The player bar is laid out as
  music apps have it, with a volume control.
- **Playlists**: each user's own, of songs in the library and files of your own, in folders made by a separator in their
  names (`/` by default, set on your account page). Add to them from a song's or album's page or the player. With
  **Sync playlists** ticked in the Navidrome plugin, and each user's Navidrome login linked on their account page (kept
  encrypted), they're kept the same in Navidrome both ways, and formatting that moves files doesn't break them there.
  They're a tab of the Library page, as a list in folders or as squares, with search, sorting, and your pinned ones in a
  row at the top. Each can have a picture of its own, which goes to Navidrome and comes from it. As squares, folders
  come first and open to what's in them; each can have a picture of its own too. Songs Navidrome has are recognised
  however their names are written, and ones that weren't are looked for again.
- **Getting your library ready**: just after starting, the top bar and the Library page say the library's lists are
  being worked out, which takes a while the first time on a big library.

### Fixed

- The Prowlarr plugin signs in to qBittorrent 5.2 and later, which answer differently, and says when qBittorrent has
  turned it away after too many failed sign-ins.

- The Library's colour key sits above the artists, with room beneath it, rather than under a "No artists match" box,
  and the Albums view has one too.
- An album's tracks arriving no longer move the page: rows on their way are as tall and as wide as those arrived.
- Songs matched on their own, rather than as part of an album, show the album their tags name (or their first) in
  playlists and the Library's Tracks view, rather than none. Formatting isn't needed for that.
- The To review chip in a scan's file list on Activity is the size of the others.
- On a phone, buttons meant to give way to the title (add to playlist, queue and ignore on an album's tracks) do.
- Browsers could keep an old copy of the web app's page, showing *Loading Navidex* and failing to change the theme.
- The ownership meters and legend use brighter colours in light themes.
- The Log page's Info, Warnings and Errors toggles have tick boxes in their own colours, not black.
- Status pills on Downloads, Activity and elsewhere have room to breathe.
- The Library page's controls wait while a view loads, so changes don't pile up behind it.
- Choosing a cover offers each album, EP or single once, not every edition of it, and no picture twice.
- In the full-screen player, where it's playing from is in the middle of the page, and the lyrics sit beside the cover
  with no box, fading at the top and bottom, as tall as the cover and controls.
- The Navidrome plugin asks plainly for an admin's username and password; the account page only mentions Navidrome
  when it can sync playlists.
- Album, song and playlist pages line the cover up with the buttons, and an album's Get button is the size of the rest.
  A song's page shows each album it's on with its status, as the artist's page does.
- *Fetch once, keep it with the smallest release* now does that: a song fetched on its own goes with a single before an
  album. It used to behave as *keep it with the main album*.

### Changed

- Formatting writes each file to a copy that then takes its place, so a song already playing carries on, and tells the
  media server what's changed as it goes. Songs may still not play reliably while a format runs, and it says so.

- Settings is a gear beside your account button, top right, instead of a link in the bar.
- On a phone, the top bar is two lines: Melodex, Settings and your account on the first, the pages and Scan on the
  second. Wherever the pages' names don't fit on their line, at any width, they're shown as icons instead of wrapping.
- The scan button says just **Scan**, and its menu is greyed out with it while a task is running.
- A scan's files on the Activity page open at the file being read or matched, and follow the scan along while you
  leave the list alone.
- The media-server connector contract is 1.2, adding `IPlaylistSync` for each user's playlists, and in 1.2 their
  pictures. Connectors built for 1.0 and 1.1 still load.

- Artist and album pages open at once with what Melodex knows, and fill in as MusicBrainz answers, rather than waiting
  for it. What they fetch goes ahead of catalogue updates running in the background. `GET /artists/{id}` and
  `GET /albums/{id}` take `quick=true` to answer this way, with `fetching` set while the rest is on its way.
- Album, artist and song pages opened from a list show what that list knew straight away: an album's cover, title and
  its tracks in order, the ones you have filled in and the rest shimmering until they arrive; an artist's name and the
  albums you have; a song's title and cover. Buttons that need the whole page, such as Get missing tracks and Get
  everything missing, are greyed until it's there, and while MusicBrainz is still being asked. Changing an album's
  edition shows its tracks shimmering until they arrive.
- The Library's Tracks view is laid out as a playlist's songs are, with the album in a column of its own, and marks the
  song playing. A playlist's page keeps the Library heading and tabs.
- A playlist's songs each show their album's cover, and a long playlist shows 60 songs and more as you scroll, as the
  Library does. How many is under Settings → Appearance, for both (`listPage` in `Appearance`). A song only on the media
  server that looks to be a file waiting in Review links to it there.
- Covers show from the browser's cache at once, and are checked for changes behind, rather than asked for again first;
  a playlist's four covers appear together.
- Album and song pages, and search results, work out what you own from just their own songs, not the whole library
  and every album the artist has, so they answer several times faster on a big library.
- The library's lists of artists, albums and tracks are kept on disk, so they show at once after a restart, and carry
  an ETag, so switching between them only downloads what changed. Views already loaded show at once.
- Settings → General reads more easily: songs on more than one release are described for every kind of release, and
  numbers have − and + buttons that keep every line the same height.
- `LibrarySettings` has `showing`, `preferFileTags` and `preferFileCovers` in place of `shownTypes`,
  `hideSecondaryTypes`, `hideUnofficial` and `preferFileMetadata`; saved settings carry over.
- API keys start `mdx_`; `ndx_` keys still work.
- Webhook headers are `Melodex-Signature`, `Melodex-Event` and `Melodex-Delivery`.
- The local network is no longer let in without signing in.
- The Appearance setting for how long a search is kept has gone, with `keepSearchMinutes` in `Appearance`: it's kept for
  the session now.
