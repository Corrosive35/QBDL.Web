# Changelog

**English** | [Français](CHANGELOG.fr.md)

All notable changes to QBDL.Web (formerly QobuzDLX.Web) are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added
- **Appearance** (Settings → Appearance), per account: applied at once, present from the first
  page load, and kept off the sign-in screen, which stays as before.
  - Background: Plain (no cover wall, no cover loaded), Black and white (the existing wall, still
    the default), Soft color (opacity .22, blur 12 px) or Vivid color (.32, 5 px). On a colored
    wall, glass sits on a dark underlay (.10 in soft, .25 in vivid), queue status pills get their
    own dark backing and field placeholders are fully opaque, so that all text keeps 4.5:1 in the
    worst case (white cover). Vivid color stops at .32, the highest opacity that holds without a
    veil over the whole content; in this mode finished queue rows are dimmed to .9 instead of .7.
  - Text size: Normal, Large or Extra large (×1, ×1.12, ×1.25), without zoom: every font size
    follows, and so do the heights of badges and pills; tab bar labels keep their size so that
    "Downloads" still fits.
  - List display: Comfortable (as before) or Compact, with smaller margins and thumbnails in search
    results, album track lists and the queue; on touch screens, targets stay at 44 px.
  - Downloads page: "Show the log", checked by default. When hidden, the log section is left out of
    the page entirely, and the log keeps recording: showing it again brings its lines back. Another
    device of the account with the page open follows at the page's next update.
  - While the section is open, the wall shows the covers of the account's queue, and two example
    queue rows preview the result.
- **Library**, groundwork: each account keeps the albums and playlists it has obtained tracks of,
  in `/config/library/<account>.json`, separate from the queue: "Clear finished", removing a
  queue item and the 5,000 finished items limit leave it untouched. It is fed track by track on
  every download path: album, single track (filed under its album), discography, label and
  favorites; playlist tracks count for the playlist, whose folder they join. On first start it is
  taken from the existing queue, once: a whole album finished before the queue kept its tracks
  counts as complete, an album whose total is unknown shows its number of tracks without being
  called complete until it is opened or downloaded again, and the queue's single tracks and
  playlists are not taken. An emptied library keeps its file, so this does not happen again.
  Deleting an account deletes its library file; downloaded files are never touched.
- **Library page** (`/bibliotheque`), in the menu between Download and Settings, on desktop and
  on phone: albums and playlists as a grid or a list, filtered by artist or album (accents and
  case ignored), with All, Complete and Incomplete capsules and their counts. An album reads
  "Downloaded", "3 of 12" when only some tracks were obtained, or "3 tracks" while its total is
  unknown. Sorted by recently added (grouped by month, in the account's language), artist or
  album; sort and view are kept for the visit, without a new saved setting. Shown in slices of 60
  with "Show more" and covers loaded lazily, so that thousands of albums stay fluid. The page
  feeds the background wall with its covers and follows the account's appearance, text size and
  compact lists included. An empty library says what will show there, and that the page does not
  read the disk. On a phone, each tab is as wide as its label: the four fit at 360 px.
- **Open album in the Library**: a panel on the right on desktop, full screen on phone, at its
  own address (`/bibliotheque/<id>`), so the browser's back button, and Android's in the app,
  closes it. It also closes with the cross, Escape or a click beside it; focus goes into the panel,
  then back to the album's card. The track list is the one from "Tracks" in Search: tracks
  already obtained are marked and unchecked, missing ones checked. "Complete (9 tracks)" queues the
  missing tracks, or "Download 9 tracks" when the selection holds others; the button is inactive
  with nothing checked. "Remove from library" asks for a second click and says that the files stay
  on the disk. If Qobuz does not answer, or the album is no longer offered, the panel opens with
  what the library knows and a message, and removal stays possible. A playlist opens a simple
  panel with "Relaunch playlist" and removal.
- **Search opening screen**: with nothing searched, the page shows the account's recent searches
  (8 at most, latest first, kept after a restart; saved when a search is run, not while typing; the
  same search written with other case or accents is kept once) and the albums obtained most
  recently, from the library, in one row on desktop and a scrolling row on phone, each opening its
  album; the row is absent while the library is empty. The cross in the field clears it and brings
  this screen back. A Qobuz link pasted in the field opens its album or its artist page; other
  links go to the queue and are not kept as searches. `users.json` gains an optional field for
  recent searches.
- **Artist page** (`/recherche/artiste/<id>`), opened from search results or a link: photo, name,
  number of releases with how many are downloaded or incomplete, and the whole discography, newest
  first, with "Hide downloaded", the sort, and "Albums" / "EPs and singles" capsules when Qobuz
  gives every release a type. "Download the 21 missing releases" queues one item per album for
  every release neither complete nor already queued, whatever the filters, and only the missing
  tracks of an incomplete one. With the streaming check on, a release not available for streaming
  is left out of the count, and a line says so. If the tracks of an incomplete release cannot be
  loaded, the others go anyway and the message says so. The button then reads "21 releases in the
  queue" or "Everything is downloaded"; a discography already queued as a single item reads
  "Discography in the queue". On phone, the discography shows as rows.

### Changed
- **Settings in sections**: the Settings page becomes a list of sections (Qobuz account, Quality and
  folder, File names, Tags, Artwork, Advanced options, My account, and Users for administrators),
  each at its own address (`/settings/<section>`): the browser's back button, and Android's, return
  to the list. Wider than 1024 px, the list stays on the left and `/settings` opens the first
  section; at 1024 px and below, `/settings` shows the list alone, with the current value on the
  right where it helps, and each section takes the full width with a "Settings" back link; between
  769 and 1024 px, the sidebar stays on the left. Every setting stays, with the same stored property
  and the same immediate saving; an unknown section leads back to `/settings`.
  - On phones, the session block (language, sign out, version) stays under the list.
  - **Users** becomes the last section, for administrators only, on desktop as on phone
    (`/settings/utilisateurs`), with the same forms and checks: rights are verified when it opens
    and on each action, and an account that is not an administrator is taken back to `/settings`
    without seeing any of it. Its fields take the style of the other sections. The "Users" link
    leaves the sidebar, where "Settings" stays lit on this section too; `/users` still works and
    leads there without staying in the history. In the list shown alone, its line gives the number
    of accounts; on phones, it replaces a tab: with one more tab, "Downloads" would be cut.
  - The password change returns to My account, the subscription alerts lead to Qobuz account, and
    "change in settings" on Downloads to Quality and folder.
- **File names**: at rest, each template reads as labels (Artist, Album, Year…) around its free
  text; a click or focus turns it back into the `%…%` text field. Under the field come the usual
  variables for that template, then "All variables" (the former list, folded): touching one inserts
  it at the cursor, where it used to be copied. Parental-advisory variants keep their technical
  name, and an unknown `%Word%` stays plain text. Fields are named after what they produce (Artist
  folder, Track file…).
  - An example at the bottom of the section follows typing, without saving at each key; at 1024 px
    and below, while a template is being edited, it moves right below that field, above the keyboard
    of a phone or of a tablet in portrait. It uses the account's latest finished album, read once
    when the section opens (4 seconds at most), or a made-up album, said as such, when there is none
    or Qobuz cannot be reached; while the compilation, playlist or disc template is being edited, a
    made-up case shows it. The example goes through the same code as downloads and writes nothing to
    disk.
- **"Already downloaded" marks** in Search come from the library, so that both pages agree and
  "Clear finished" no longer removes them; an album removed from the library loses its marks. An
  album only partly obtained shows "3 of 12" (or "3 tracks" while its total is unknown) instead of
  "Already downloaded". Single tracks finished before the library was created keep their mark from
  the queue.
- **Real progress**: the percentage follows the duration of the tracks already processed and, for
  the current track, the bytes received, over the duration of the whole album, playlist or list of
  favorite tracks; it reaches 100% only at the end. A track without a duration counts as much as
  the others; when its size is not announced, it counts once finished. In a discography, a label
  or favorite albums, the percentage is that of the current album.
- **Failed tracks are kept** with their queue item, with a reason in the account's language (track
  not offered by Qobuz at the moment, not available for streaming, connection lost, file could not
  be saved, no tracks returned, unexpected error); technical details stay in the log. A connection
  cut or a request left unanswered counts as a lost connection; a full disk or a folder without
  write access, as a file that could not be saved. An album or a playlist with failed tracks
  finishes and lists them; with no track obtained, it fails with that reason. A playlist track that
  Qobuz no longer offers, an album not available for streaming and a single track that cannot be
  found now count as failures, where the item used to finish without a file. An album skipped before
  its end ends as cancelled. An incomplete item does not get the "Already downloaded" mark in
  Search. The queue file gains two optional fields (failed tracks, number of tracks of the whole
  album): an earlier version reads it without losing an item and sees such an item as finished.
- **Download page**: the current item becomes a card with the disc (168 px on desktop, 118 px on
  phone, 104 px below 380 px), its title, one segment per track, as wide as its duration, the
  current one filling as bytes arrive (a single bar beyond 40 tracks), and the percentage with
  "Skip" and the cancel cross, on desktop as on phone. Below the segments, the speed on the left
  ("12.4 MB/s") and the estimated time remaining on the right ("About 35 s left"), from the pace of
  the last 30 seconds; nothing shows until they can be measured, the card keeps its height, and
  neither value is announced continuously to screen readers. A discography, a label or favorite
  albums read "Album 3 of 24 · Track 3 of 5 · title". Below 1280 px, the percentage and the actions
  move under the segments; below 960 px, the title and the segments move under the disc.
  - The queue takes the full width, with the log folded below, and All, Pending, To retry and
    Finished filters with their counts; the current item stays in its card. "Retry all" restarts
    failed items whole and only the missing tracks of incomplete ones; "Clear finished" clears only
    what Finished counts, "Clear queue" stays under Pending, and "Clear these items" comes under To
    retry.
  - An album or a playlist with failed tracks reads "Incomplete" and unfolds its tracks to recover,
    each with its reason and "Retry"; "Retry the 2 tracks" restarts only those, and "Show the 12
    tracks" opens the album in the Library when it is there. A discography, a label or favorites
    show their number of failures, and "Retry" restarts them whole. "Skip" no longer shows for a
    playlist, a single track or favorite tracks, where it had no effect.
  - On phone, touching an item opens a menu at the bottom of the screen with its valid actions
    only: move to the top, up, down, retry, show tracks, remove.
  - The link field opens with "+ Qobuz link", "Batch" included; below 385 px (420 px with a larger
    text size), the button keeps only its "+".
- **Search results in tabs**: All, Albums, Tracks and Artists, from three requests run together
  (50 results each); switching tabs does not search again, and Enter keeps the tab shown. A request
  that fails says so in its own section without clearing the others; an answer that arrives after
  a new search is ignored. All shows artists, a row of albums and five tracks, each with "See all
  N"; an empty section is left out, and a search that finds nothing says so.
  - Album cards show the year and number of tracks, the quality ("24bit/96kHz") followed by
    "Hi-Res" (when space runs short, the badge gives way, never the value; on a narrow card, the
    state moves under the quality), then a single state: the download button, "In queue",
    "3 of 12" or "Downloaded". "Select" turns buttons into check boxes, on every tab and across
    searches; the selection is queued in the order shown. The Albums tab gains a Hi-Res filter
    and, when every album has a type, a type filter.
  - An album opens in the Library's panel, at its own address (`/recherche/album/<id>`, or under
    its artist's), even when it is not in the library: tracks already obtained are unchecked, and
    the footer reads "3 tracks already downloaded" next to "Download 9 tracks". The back button,
    Android's in the app included, closes the panel, then the artist page; the results come back
    with their tab, sort and scroll position, and focus returns to the card or the artist.
  - The "Tracks" list unfolded under an album card and the artist unfolded inline are gone.
  - Add messages stay 5 seconds and offer "View queue". The Search link stays lit on the new
    addresses.

### Fixed
- In Firefox, scrollbars take the theme's colors on every page and in every scrolling area
  (sidebar, log, panels, lists, long text fields) instead of the default white bar; bars hidden on
  purpose stay hidden. Chrome, Safari and the Android app are unchanged.
- A request to Qobuz left unanswered (time-out) no longer ends an item as "Cancelled" when nobody
  cancelled it: it is a failure, "Connection lost during the download", after the usual retries for
  a track.
- "Skip" pressed during the last track of an album in a discography, a label or favorite albums no
  longer skips the next album as well.

## [1.11.0] - 2026-12-22

### Added
- **Choosing an album's tracks from Search**: a "Tracks" button on each album card opens its track
  list (number, disc when the album has several, title, duration, quality when known), loaded only
  when opened. Tracks not downloaded yet are checked; "Check all" / "Uncheck all" and "Download
  selection" queue the album with the checked tracks only. With every track checked, it is a
  regular full album.
  - The selection keeps the album's behavior: same folders, templates, cover, tags and goodies
    (booklets), and each file keeps its real track number (tracks 3 and 7 give 03 and 07).
  - The queue shows "3 tracks of 12" under the title of a partial album.
  - Same album already in the queue: the new request adds its tracks to the selection, without a
    duplicate, and the queue shows the combined selection. While pending, the album keeps its place
    and takes the added tracks too; while running, the request is refused ("Already in the
    queue"); once finished (done, failed or cancelled), it goes back to pending and downloads only
    the newly requested tracks, into the same folder. "Retry" takes the whole combined selection.
  - Tracks already downloaded show "Already downloaded" under their title and start unchecked; when
    every track already is, nothing is checked and "Check all" stays available. The mark comes from
    the account's queue, not from the disk: the tracks actually obtained by an album item or a
    single-track item (file written, or already there with "Skip the download" for duplicate
    files). They stay marked after "Retry" or a new request; a failed track is not marked. While the
    list is open, the mark follows the queue as each track finishes, but the checkboxes do not
    change.
- **Download log kept across restarts**: each account finds its log again after a container
  restart or an image update, with the same lines in the same order. It is saved in
  `/config/logs/<account id>.jsonl`, one file per account, named after the account's internal
  identifier, so renaming the account changes nothing. The limit is unchanged: past 1,200 lines,
  the 400 oldest go, on disk as in memory. "Clear log" also empties the file, and deleting an
  account deletes it.
- **Download queue kept across restarts**: each account finds its whole queue again after a
  container restart or an image update: pending, done, failed and cancelled items, in the same
  order, with their status, error, dates, title, subtitle, cover, track selection and tracks
  already obtained. Live progress (percentage, speed) is not kept.
  - An item that was running when the container stopped goes back to pending and starts over. The
    queue resumes on its own at startup as soon as pending items remain, unless downloads are
    blocked for lack of a subscription.
  - To make that possible, the saved Qobuz sign-in is restored when the server starts, along with
    the account check that used to run on the first page opened (subscription, plan).
  - Saved in `/config/queue/<account id>.json`, one file per account, named like the log. Changes
    are written in batches, a couple of seconds apart and when the server stops, through a
    temporary file that then replaces the old one. A missing or unreadable file gives an empty
    queue; an account deleted in the meantime downloads nothing.
  - No limit on pending items. Up to 5,000 done, failed or cancelled items are kept per account;
    past that, the oldest (by end time) go.
  - "Clear queue", "Clear finished", removing an item and deleting an account apply to the file
    as well.
- **"Show more" in the queue**: the Download page shows every running and pending item, then the
  100 most recent done, failed or cancelled ones; "Show more" adds 100 at a time and shows how many
  remain. Hidden items still count for the "Already downloaded" marks and disabled buttons in
  Search.

### Changed
- **Colored status badges in the queue**: running in orange, pending in light blue, done in green,
  failed in red, cancelled in gray and struck through. The shapes do not change (solid, dotted
  dot, glass, outline, struck through), so the status still reads without colors. The tints keep
  AA contrast on the cover-wall background; done and cancelled rows stay dimmed, but no longer
  their badge.
- **Collapsible download log**: on the Download page, the log is now a panel folded by default
  each time the page opens. Its header (title, line count, arrow) unfolds or folds it with a click
  or a tap; "Clear log" stays available while folded. Once unfolded, it scrolls to the last line as
  before. While folded, its lines are neither drawn nor scrolled.

### Fixed
- Interface not refreshed after an update: the browser, and the Android app's WebView, could keep
  the previous stylesheet, whose address never changed from one version to the next, and show new
  elements with the browser's default look until a reload without cache. The stylesheet address
  now carries a fingerprint of its content (`css/app.css?v=…`), so it changes with every update
  that touches the file. Same for the icon, the home-screen icon and the web app manifest.
- Album received with no tracks: Qobuz sometimes returns an album with an empty track list, then
  the full one a few minutes later. The download used to create the folder, save the cover and
  end as "Done" without a single line in the log. It now stops before writing anything, logs "No
  tracks received for this album; try again later." and the queue item ends as "Failed", ready to
  be retried. In a discography, the album is reported as failed and the next ones continue.

## [1.10.2] - 2026-12-15

### Fixed
- Download log: when falling back to a lower quality, the fallback line declared the quality about
  to be tried "unavailable", before it had even been requested. It now announces the attempt
  ("Trying a lower quality: FLAC 24bit/96kHz..."); the outcome of the previous quality is still
  reported on the line before. The fallback itself is unchanged.
- Sign-in screen: the username and password filled in automatically when the page loaded were
  often wiped, and the placeholders reappeared. Blazor's startup replaced the already-filled
  fields with new ones. With no account signed in, the page is now rendered without Blazor:
  unlocking and creating the first account are plain forms, and their fields stay filled.

## [1.10.1] - 2026-11-28

### Added
- **Back to the Android app after the Qobuz sign-in**: once the account is signed in on
  qobuz.com, the phone's browser reopens the app right away, and offers a "Back to the app"
  button if that automatic reopening is blocked. This requires app 1.3.0 or later; with an
  earlier version, the page asks you to go back to the app.

### Fixed
- Qobuz sign-in started from the Android app: the return page offered "Open QBDL", which led to
  the QBDL sign-in screen in the phone's browser instead of the app.
- Back in the Android app after the Qobuz sign-in, the sign-in screen did not reload, and the
  button had to be tapped a second time. It now reloads on return, like the waiting screen of
  non-administrator accounts.

## [1.10.0] - 2026-11-24

### Added
- **"Sign in with Qobuz"**: the administrator signs in on the Qobuz page, as in the web player,
  then comes back to QBDL with the account connected. QBDL never sees the password. In the
  Android app, this page opens in the phone's browser; the sign-in page left open in the app
  reloads once the sign-in succeeds. The return lands on a new address, `/auth/qobuz/callback`,
  valid once and for ten minutes. There is no address to configure: it is the one QBDL was opened
  with. On desktop, you land straight back in the app, whose sidebar names the account; in the
  phone's browser, a page names the connected account. qobuz.com hands back the account already
  signed in in the browser without asking: the sign-in page reminds you to sign out of it before
  switching accounts. Token sign-in remains available as a fallback, in a second panel: the two
  sit side by side on desktop and are stacked on mobile.

### Changed
- **End of email and password sign-in**: Qobuz has been refusing it to third-party apps since
  around April 2026, even with correct credentials, and the page showed "Invalid credentials".
  "Sign in with Qobuz" replaces it. The email saved by a previous version is erased at the next
  sign-in. A refusal from Qobuz is logged with its code and message, never with the authorization
  code or the token.

### Fixed
- Field placeholders: the username field of the QBDL sign-in screen had none, nor did any field
  of the first-administrator creation screen (username, password, confirmation).
- Search: the arrow of the sort lists no longer overlaps the text ("Relevance" in the Artists
  tab). All four lists had lost the space reserved for the arrow.

## [1.9.0] - 2026-11-23

### Added
- **PUID and PGID**: the app can run as a user other than 1000:1000, for example `PUID=99` and
  `PGID=100` (nobody:users) on Unraid. Startup hands `/config` and the `/downloads` folder over
  to that user, as it did for 1000. Without these variables, nothing changes. An invalid value or
  0 (root) prevents startup, with a clear message. When an existing installation changes user
  (from 1000 to 99:100, for example), what the previous user owned in `/downloads` passes to the
  new one, once and without touching permissions, so that new albums can be written into existing
  artist folders.
- **Unraid template** for Community Applications: `ca_profile.xml` and `templates/qbdl-web.xml`.

### Changed
- The image's system account is now called `qbdl` (previously `qbdlx`), with the same UID and GID
  1000. File ownership, which follows the UID, does not change: only a container started with
  `--user qbdlx` (by name) needs to switch to `--user qbdl` or `--user 1000`.

## [1.8.1] - 2026-11-22

### Fixed
- **Mobile**: no more blue box on tap, no link menu on long press, and the interface can no
  longer be selected by mistake; fields, the log and errors still can. A light glass feedback now
  marks presses on buttons, tabs and links.
- On a screen 380 px wide or less, the Download button of tracks had lost its icon.

## [1.8.0] - 2026-11-22

### Added
- **`:dev` development image.** Every push to the `dev` branch builds, tests and then publishes
  `thimble9057/qobuzdlx.web:dev` (amd64 and arm64). It never publishes `latest` or a version tag.
  A dev image reports itself as `1.8.0-dev+<commit>` in the sidebar and in `/healthz`; a release
  still shows the version alone.
- **Tab bar on mobile**: Search, Downloads (with the number of remaining items), Settings, and
  Users for an administrator. It replaces the collapsible side menu and steps aside while typing
  on the keyboard. Language, sign-out and version move to the bottom of Settings.
- **"Now downloading" mini card** in the desktop sidebar: cover, title and progress of the current
  download.
- **Space Grotesk font**, the only font of the interface (headings and text), self-hosted in
  `wwwroot/fonts` with its SIL OFL 1.1 license: no request to a third-party service. Tighter
  scale: page titles from 27 to 34 px, body text at 14 px, weights from 400 to 600. Tabular
  figures for values that change live (percentages, counters, throughput).

### Changed
- **New interface, first step: the foundations.** A night background engraved with record
  grooves, frosted glass, actions in white; the pink-red is gone. Pages keep their layout until
  they are redesigned, one by one.
- **Redesigned desktop sidebar**: navigation with icons, then a Session block at the bottom
  (account, Qobuz account and subscription, language, sign-out, version).
- **Discreet reconnection**: a banner at the top of the page replaces the full screen. Same
  messages, and the "Reload" button is available from the first attempt.
- **Search as a grid.** Albums are shown as large covers (two columns on a phone), each with
  title, artist, date, tracks, format, and a "choose | Download" pill underneath. "In queue" and
  "Already downloaded" remain visible. Tracks and artists in dense lists; an expanded artist shows
  their discography as a grid, with "Download all". The selection bar no longer hides the last
  row.
- **Downloads.** A "Now downloading" card with the cover and the record sliding out of it (it
  spins during the download, unless the device asks for reduced motion), a large percentage and
  one segment per track for albums and playlists. Queue with status badges and round buttons;
  Cancel and Skip move into the "Now downloading" card. Log next to the queue on large screens.
- **Settings** in columns (three on desktop), **Users** and **sign-in** screens restyled in the
  new look; the sign-in forms do not change.
- **Background driven by the pages**: the covers on display (results, queue) line the background,
  greyed and blurred.
- **New app icon**, in the interface colors: an arrow resting on the grooves, for the browser tab
  as for the home screen, with rounded corners where the system does not crop the icon.

### Fixed
- **Crash loop at startup when the configuration folder did not exist on the host.** Docker
  created it as root, and the app, which runs as `qbdlx` (UID 1000), could not write to it. The
  image now starts as root just long enough to take over `/config` and the `/downloads` folder
  alone (never its contents), then starts the app as `qbdlx`. Nothing changes when permissions
  are already right, nor when the container is started with `--user`. If the fix is impossible (a
  network share, for example), a message gives the `chown` command to run on the host.
- In Settings, clicking a checkbox's label now ticks it (it was not linked to it).
- Template variables (Settings → Templates) can also be copied with the keyboard.
- Visible keyboard focus on every button; the FR | EN toggle announces the language and its
  state.
- **Image tested before publishing.** Before publishing, the build starts the image, checks that
  `/healthz` reports `QBDL.Web` with the expected version and that the home page responds. On
  failure, it prints the container logs and publishes nothing.

## [1.7.0] - 2026-11-16

### Added
- **User accounts.** The instance no longer has a single password but accounts, managed by one or
  more administrators from the new **Users** page: creation, renaming, role, password reset,
  download folder, deletion. Deleting an account deletes no files.
  - **A single, shared Qobuz account.** The administrator connects it; all users download with
    it. Until it is connected, the others see a waiting message.
  - **One folder per user**, set by the administrator (`/downloads/<username>` by default) and
    read-only for the user. The server refuses `/` and any path under `/config`: a naming
    template cannot overwrite `users.json`.
  - **Per-user settings**: quality, templates, tagging, artwork, advanced options.
  - **One language per user**, saved on the account — download log included. Before signing in,
    the language follows the choice made on the screen, otherwise the browser's.
  - **One queue per user**, which only they see and control, with its own progress and log.
- **Parallel downloads.** Each user downloads at the same time as the others, without waiting
  their turn. Within a single queue, items are still processed one at a time, in order.
- **Changing your own password**, in Settings → *My account*. The account's other devices are
  signed out; the one making the change stays signed in.
- **"Create the administrator account" screen** on the first visit to an instance with no
  account.

### Changed
- **The project becomes QBDL.Web.** The displayed name changes to "QBDL" (title, logo, phone home
  screen), the project and its namespaces to `QBDL.Web`, and `/healthz` answers
  `"app": "QBDL.Web"` — QobuzDL.Remote accepts both names. Nothing changes on the Docker side:
  same image, same container, same `/config` volume. Persistent identifiers stay unchanged too
  (`qbdlx_access` cookie, `window.qbdlxResume()`, `qbdlx` user, `qbdlx-temp` folder, files in
  `/config`). The Data Protection application name changes with the project: with no further
  effect, since this version already requires signing in again on each device.
- **Explicit Qobuz sign-in failures.** A failure to retrieve the app credentials automatically is
  no longer swallowed before a silent fallback: it is displayed, and logged as a *warning*,
  visible in `docker logs` — without token, secret or password. A token refused by Qobuz has its
  own message: invalid, expired or issued for another app, since the response does not tell them
  apart, with the three ways out (email, token copied from play.qobuz.com, matching custom
  credentials).
- **Automatic migration from 1.6.** With an access password, it becomes the password of an
  administrator account named **`admin`**, which takes over the instance's settings, folder and
  language. Without a password, these settings wait for the first administrator created, who
  inherits them. A copy of the old configuration is kept: `settings.json.pre-1.7.0.bak`.
- **Sign in again on each device** after the update: 1.6 cookies point to no account and are
  refused.
- **"Log out" signs out of the app, and of the app only.** Until now it cleared the Qobuz account
  — which would now cut everyone off. Signing out of the Qobuz account has moved to Settings →
  *Qobuz account*, restricted to administrators and confirmed by a second click.
- **The FR | EN toggle reloads the page.** The language is set on each request; this reload does
  not ask for the password again, since the session has lived in a cookie since 1.6.0.
- **Search is no longer shared**: everyone finds their own from one page to the next.

### Removed
- The **"Access password"** card in Settings, and with it the password-less mode: access always
  goes through an account.
- **App credentials built into the code.** The fallback `app_id` / `app_secret` pairs are gone:
  sign-in relies on automatic retrieval from the Qobuz web player, or on custom credentials. As a
  result, a token issued for an app missing from the web player — the case of the fourth pair
  added in 1.5.1 — now signs in only with that app's custom credentials. An existing session is
  not affected: it reuses the credentials saved in `settings.json`, which also prefill the custom
  fields.
- **Reading the secret directly from the web player**, a last resort adopted without validation:
  the secret it returned is refused by Qobuz, and it is already among the candidates tested.

### Fixed
- **A failed Qobuz sign-in no longer leaves the app half signed in.** A refused token, or a token
  obtained without the app secret being found, stayed in memory: on the next reload, the app
  looked signed in for every user, but searches and downloads failed. After a failure, the last
  valid saved credentials are restored — none on a fresh installation.
- **A wrong Qobuz password no longer shows up as a network failure.** With custom credentials,
  any HTTP refusal from Qobuz gave "Cannot reach the Qobuz servers".

### Security
- **App Secret field masked** in the custom credentials. It is prefilled from `settings.json`:
  only the display is masked, the value remains in the administrator's page.
- **Secret fragments are no longer logged.** A debug trace wrote the three pieces that, put end to
  end, give back the app secret.
- **The language is no longer written to the shared configuration without being signed in.** The
  lock-screen selector modified `settings.json`; it now only sets a cookie on the visitor's
  browser.
- **A non-existent username responds as slowly as a wrong password**: the response time cannot
  be used to list the accounts.
- **`users.json` is written atomically**, and an unreadable file blocks startup rather than
  reopening the administrator creation screen to whoever comes along.

## [1.6.0] - 2026-10-11

### Added
- **"Account" section in Settings.** The Qobuz subscription is shown there as the server sees it:
  plan, expiry date, streaming rights (Hi-Res, lossless, lossy) and account country. The
  information is read at sign-in, including **with a token** — the `user/get` call answers the
  same way in both cases.
  - A **"Refresh"** button rereads the account details without going through a sign-out. This is
    what to click after a renewal: it also restarts the queue.
- **Badge in the sidebar** when the subscription is missing ("No subscription") or has expired
  ("Expired"). One click leads to the "Account" section. Until now, an account without a
  subscription showed *nothing* there: with the plan label empty, the sidebar looked normal.
- **Account status reread at startup.** The saved token was reused without any check: an expired
  subscription stayed invisible until the first download. The call is capped at 10 seconds and
  **does not gate access** — if Qobuz is unreachable, the app starts with the last known state.

### Fixed
- **An account without a subscription filled the log with `FLAC stream not found at starting
  position`**, one line per track, without ever naming the cause. Qobuz returns no error in that
  case: the call succeeds with a **30-second MP3 preview**, which the app downloaded into a
  `.flac` file before handing it to the tagger, which of course found no FLAC stream in it. The
  preview is now recognized — explicitly (`sample`) or by a MIME type that does not match the
  requested quality — and the item fails with **"Subscription required or expired"**.
  - The **queue then stops at the first item** instead of running through the whole list for the
    same result. The following items stay *pending*, ready to restart: refreshing the account
    from Settings, or clicking "retry", is enough to resume processing.
  - A preview is no longer retried: the next two attempts would return the same preview. A track
    cost up to **twelve calls** to the API for nothing; it now costs at most four.
  - A preview at a single quality blocks nothing. An account without Hi-Res gets one for 24-bit
    and is then served 16-bit FLAC without a hitch: only a preview across the **whole** chain,
    MP3 320 included, signals missing rights.
- **An MP3 could be written to a `.flac` file.** When every FLAC quality fails for a track, the
  download falls back to MP3 320 — but the extension was chosen before the first attempt, based
  on the requested quality. The resulting file was therefore misnamed, and the tagger, which
  picks its parser from the extension, wrote Vorbis comments into it instead of ID3 tags. The MD5
  checksum repair, for its part, ran `flac` on an MP3. The extension now follows the quality
  actually served. A rare case — all three FLAC tiers have to fail — but the file stayed silently
  unusable.

### Security

- **Open redirect from the lock screen.** The hidden field that remembers the original page only
  accepted a local path, but the check let `/\example.com` through: browsers normalize the
  backslash into a forward slash, and the redirect left the site. A valid password was not even
  needed — a failure redirects too. The path is now filtered the way `Url.IsLocalUrl` does it.
- **The legacy access password is finally re-migrated.** Earlier installations stored an
  unsalted, single-round SHA256 hash, within reach of a precomputed table if `settings.json` ever
  leaked. It is now replaced by PBKDF2 at the first successful unlock, the only moment the app
  holds the password in clear text. The legacy comparison is also done in constant time. Other
  devices already unlocked ask for the password once more after this migration.

## [1.5.1] - 2026-09-28

### Changed
- **The Android app leaves this repository.** The `android/` folder becomes the standalone
  `QobuzDL.Remote` project, next to this one, and its application ID changes from
  `com.qobuzdlx.app` to `com.qobuzdl.remote`. Nothing changes on the server side: the WebView
  shell only displays the web interface and never shared anything with the .NET project. The
  `android/…` links in earlier entries of this file are therefore no longer valid — they are kept
  as they are, since the history describes the tree of the time.
  - Consequence on the phone: since the ID has changed, Android sees a new app. It installs next
    to the old one, the server address has to be entered again, and the old APK has to be
    uninstalled by hand.

### Fixed
- **A fourth fallback `app_id` / `app_secret` pair** tried automatically during token sign-in,
  for accounts the previous three do not authenticate. Still nothing to enter by hand.
- **Decimal separator in file names.** Since 1.3.0, the process culture follows the interface
  language: in French, `%SampleRate%` and `%FormatWithQuality%` wrote `44,1kHz` instead of
  `44.1kHz`. Templates are now formatted with the invariant culture, regardless of the chosen
  language.

## [1.5.0] - 2026-09-07

### Added
- **Android app** (`android/`). A WebView shell that displays your instance's web interface: no
  interface is duplicated, so the app follows every change to the site.
  - **Setup screen**: enter `192.168.1.42`, `qobuz.mydomain.com` or a full URL. The address is
    tried over HTTPS and HTTP, with and without port 8080 — all four in parallel — and is saved
    only once `/healthz` is confirmed. On failure, the message lists the addresses tried: a
    published port other than 8080 cannot be guessed and has to be entered.
  - **Change server** with a long press on the launcher icon, without having to clear the app's
    data.
  - **Clear-text warning**: an `http://` address to a host that is neither on a private network
    nor in a tunnel (Tailscale, WireGuard) triggers an explicit confirmation, since the access
    password then travels in clear text.
  - Rotation and light/dark switching **no longer reload the page**; back navigation, insets and
    keyboard handled natively; error screen with "Retry" and "Change server".
  - Built from Android Studio, see [android/README.md](android/README.md).
- **Persistent unlock.** The access password is no longer asked for on every reload: it is
  exchanged for a 30-day cookie with sliding expiration, which survives closing the browser **and
  restarting the container**.
  - Changing or removing the password in Settings **revokes the unlock on every device**.
- **Automatic reconnection.** When the circuit drops (sleep, Wi-Fi outage, server restart), a
  banner in the app's colors replaces Blazor's unreadable grey overlay, and the page reloads by
  itself if the attempts fail. No state is lost: search, sorting and the download queue are
  restored as they were.
- **Icon and web manifest**: the app can be added to the home screen and then opens without an
  address bar.
- **`/healthz`** probe exposing the app's name and version.

### Fixed
- The lock screen **responds immediately**. The form waited for the SignalR circuit to be
  established: on a slow network, the button stayed inert for several seconds while the page was
  visible. It is now a plain HTML form, which works from prerendering — and which the phone's
  password manager can fill in.
- The unlock **attempt limit** was decorative: its counter lived in the circuit, so opening a new
  tab reset it. It is now global to the app, with a delay that doubles with each series of
  failures (30 s, 1 min, 5 min, 15 min).
- A language change is no longer interrupted halfway when a closed tab is among the subscribers.

## [1.4.0] - 2026-08-25

### Added
- **Download queue.** Clicking "Download" no longer waits for the current download to finish: the
  request is **queued** and processed as soon as possible. You can start an artist's complete
  discography, keep searching, and add three albums along the way without ever blocking the
  interface.
  - The **Downloads** page shows the queue: thumbnail, title, artist, status (*Pending*,
    *Running*, *Done*, *Failed*, *Cancelled*) and actions.
  - Actions on **pending** items: move up, move down, remove.
  - Actions on **finished** items: retry, remove. They stay visible until "Clear finished".
  - **Badge** on "Downloads" in the menu: number of remaining items.
  - On the **Search** side, a **toast** confirms the addition, the button of an item already
    queued is **greyed out**, and a discreet **✓** marks what has already been downloaded. The
    button stays clickable once the item is done, to download again if needed.
  - The queue lives **in memory**: it is lost when the container restarts, like search results.
- **Three distinct ways to interrupt**, where there was only a "CANCEL" button:
  - **SKIP** skips the current album and continues the same item (useful on an artist with twenty
    albums);
  - **CANCEL** abandons the whole item and moves on to the next one;
  - **CLEAR QUEUE** removes the pending items, without touching the one running.
- **"Clear log"** button.
- **Mobile layout.** The interface is usable on a phone: top bar with a drawer menu below 768 px,
  denser result lists, larger touch targets, support for notches and system bars (`safe-area`),
  and no more unwanted zoom on focus on iOS.

### Changed
- The **log is no longer cleared automatically** when a download starts: with a queue that chains
  items, any automatic clearing would be arbitrary. It is capped at 1200 lines, separated by a
  header for each item, and can be cleared on demand.
- The log **scrolls automatically** to new lines (it did not scroll at all).
- The album card and speed are **reset** at the end of the queue, instead of staying on screen
  indefinitely.
- The **CANCEL** and **SKIP** buttons leave the URL bar for the row of the current item, where it
  is unambiguous what they act on.
- **Batch downloads** from Search and the multi-URL box feed the queue instead of blocking the
  interface until the last item.

### Fixed
- URLs carrying a **query string** (`.../album/abc?utm_source=share`) failed: the
  `?utm_source=share` ended up in the ID sent to the API. They are now normalized when added,
  which also makes them recognizable as duplicates.
- **Event storm** during downloads: progress was reported for every 80 KB block received —
  dozens of times per second, on every open tab. It is now throttled to 200 ms. The speed
  calculation, for its part, remains an average since the start of the file.
- Stopping the container (`docker stop`) immediately interrupts the current download instead of
  waiting for the grace period to expire.
- A failure on one item no longer stops the rest: processing continues with the next item, the
  faulty item being marked *Failed* with its error message.

## [1.3.0] - 2026-08-23

### Added
- **French / English multilingual interface.** A `FR | EN` toggle is available in the sidebar, on
  the sign-in screen and on the password screen. The change is immediate, without a page reload:
  search results, a download in progress and the password unlock are kept.
  - The language is a **global** setting, saved in `settings.json` like the rest.
  - On the very first launch, the browser language is detected via the `Accept-Language` header:
    English if the browser is English-speaking, **French in every other case**. An explicit
    choice then takes precedence.
  - Existing installations start in French.
- **Sorting of search results**: relevance, title, artist, release date, quality, number of
  tracks (albums) or of albums (artists), in ascending or descending order.

### Changed
- The home page (`/`) now opens on **Search** rather than on the downloader.
- "Downloader" is renamed **"Downloads"** and is available at `/telechargement`; the old
  `/downloader` address remains valid.
- The **quality selector** leaves the Downloads page to join **Settings**, alongside the other
  settings. The Downloads page now only shows a reminder of it, with a direct link to the
  settings.
- The **download log**, until now always in English even when the interface was in French, now
  follows the chosen language. Lines already displayed keep their original language after a
  switch; the log is not rewritten retroactively.
- **Docker image**: ICU is installed (`icu-libs`, `icu-data-full`) and the
  *globalization-invariant mode* disabled. Numbers are formatted according to the language
  (`1,23 Mo/s` in French) and alphabetical sorting takes accents into account. The image grows by
  about 30 MB.

### Removed
- The `Language` setting, an unused leftover from the port of the desktop app, replaced by
  `UiLanguage`. The old key is ignored on load and disappears at the first save.

## [1.2.52] - 2026-07-17

### Fixed
- **Cleanup of forbidden characters in file/folder names.**
  Characters not allowed on Windows/NAS (`* : ? | " < > \ /`) in album or track titles were
  previously replaced with obscure Unicode homoglyphs (`:` → `∶`, `?` → `ʔ`, `|` → `ǀ`,
  `"` → `″`, `<`/`>` → `˂`/`˃`, `\` → `⧹`, `*` → `∗`), producing unreadable names. They are now
  replaced with readable ASCII substitutes:
  - `:` → ` -` (e.g. `Song: Intro` → `Song - Intro`)
  - `/` and `\` → `-` (e.g. `AC/DC` → `AC-DC`)
  - `* ? | " < >` → removed (e.g. `Who? What!` → `Who What!`)
- A `/` coming from a **title** (e.g. `AC/DC`, `24/7`) created an unintended subfolder. It is now
  converted to `-`. A `/` typed in the naming **templates** is still a folder separator.
- Collapsing of multiple spaces and removal of stray separators at the start/end of names,
  including for bonus files (goodies).

### Changed
- The app version is now shown in the sidebar.
