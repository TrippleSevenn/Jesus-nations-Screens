# Changelog

All notable changes to Jesus Nations Screens are recorded here. Entries before the fork are from Churchfront Screens. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

## Unreleased

### Changed
- The Windows app takes the Mac app's look: the same dark colours, accent blue and red and teal tallies; a toolbar
  with the Look picker, Previous and Next, the clear buttons and a clock; Program and Next monitors over the slide
  grid; slide tiles with a group colour bar, number and name; dark title bars, lists, drop-downs, tabs, switches and
  scroll bars. Every button and shortcut does what it did before. The Windows click-through test now saves a picture
  of each window it opens.

### Added
- Windows app (`windows/`, C# WPF on .NET 8) for Windows 10 1809 or later on x64 and Arm64: opens the same libraries
  as the Mac app and keeps everything it doesn't use; services, library search, new songs from pasted words and word
  edits that keep slide media and design; audience outputs with dissolves and video backgrounds, a stage view, and
  an outputs off switch (F12). CI tests it, builds self-contained single-file apps for both, and checks it starts.
- Claude connector for Windows (`JesusNationsScreensConnector.exe`, next to the app): the Mac app's tools where the
  Windows app can do the same (services, songs, slide media, live control), through a loopback bridge with a
  per-launch secret. *Set up Claude…* adds it to the Claude desktop app's settings. CI runs it against the app.
- Windows draws the Mac's text effects: outlines, custom shadows, glows, colour fades and a box behind each line.
- Windows stage screens show the stage layout designed on the Mac, chosen as the Mac chooses it (the look's pick,
  then the screen's, then the first): current and next slide pictures and words, notes, clock (in the layout's
  format), group, next group and item name, in each item's box, font, colour, fill and border.
- Windows runs the Mac's timers (countdowns, countdowns to a time of day, elapsed timers and countdowns to the next
  service) and sends stage messages: start, stop and reset in the operator window, quick stage messages as on the
  Mac, both drawn on stage screens, and the connector's `timer` and `stage` live commands.
- Windows runs what the Mac sets up to happen: a slide's actions when it goes live, timer cues as a timer passes
  them, and macros (with their waits), from a Controls tab or the connector. Steps the PC can't do (music, MIDI and
  network sends, canvases) are skipped and kept.
- Windows shows overlays (with their auto clear) and audience messages (fill in the fields, show, hide), switches
  looks (each screen's layers and theme, and the stage layout), and fills live words in slides and overlays
  ({time}, {date}, {day}, {timer:Name}) each second. The connector takes `macro`, `overlay`, `message`, `look`,
  `pause media` and `resume media`, and `get_now` and `get_show` report them, as on the Mac.
- Windows changes slides and media with the Mac's transitions (dissolve, dip to black, push, slide over, wipe and
  zoom, each with its direction and time), picked as the Mac picks them: a screen's own, else the slide's, the
  presentation's, then the show's; media fades out when cleared. Slides with a time on them move on by themselves,
  so announcement loops run. Text with letter spacing is drawn with it, and stage screens show a song's chord chart
  above the words, in the key the band plays in or as Nashville numbers, with the key beside the section name.
- Windows plays the Mac's text builds: words, letters or lines that fade, rise, drop, slide, zoom, pop, come into
  focus, type on or wipe on, in order, in reverse, from the middle or at random, with their continued motion (float,
  wave, pulse, shimmer, grow, shrink, up, down) and build out, and the box behind each line arriving with its words.
  Builds come from the theme, a presentation or a text box, as on the Mac; On Each Next builds take a Next for each
  step before the slide moves on.
- Windows plays music: the Mac's music playlists (walk-in music) with their crossfades, shuffle and loop, a slide's
  own audio (a track shared by a run of slides keeps playing), audio from the media bin, and the music steps in
  macros and slide actions (play a playlist, next track, stop the music; pause and resume take the music too). The
  Controls tab has the playlists, what's playing and its progress, Pause, Next track and Stop; Clear all fades the
  music out. The connector takes `music <playlist>|next|stop`, `stop music` and `next track`.
- Windows stage screens show the video countdown: the time left in the video on the media layer.
- Windows takes network control as the Mac does, each port off until turned on under *Network…*: text commands over
  TCP (with OK or ERR replies) and UDP, OSC, RossTalk GPI and CC, the library's mappings, and the web remote and its
  JSON API. Only the PC itself can use them unless other computers are let in (all, or a list), and the remote asks
  other computers for its password, refuses requests from other websites, and locks out repeated wrong guesses.
- Windows takes MIDI in and sends what slides and macros send: notes, controllers and program changes from the PC's
  MIDI inputs (all, or the ones ticked) run the library's mappings and the MIDI note map; MIDI, TCP, UDP, OSC,
  RossTalk and HTTP steps go out as the Mac sends them, a MIDI step only to the port it names (or every port when it
  names none). The Network window lists the inputs and outputs, shows the MIDI received and turns the note map on.
- Windows makes and changes timers, macros, messages, overlays and looks (*Set up show…*): timers of each kind with
  their length or time of day, macros whose steps are typed as they're said ("look Stream", "wait 5") or added as
  sends to other gear, message wording with fields, an overlay's words and auto clear, and which layers each screen
  shows in a look. They're written with every field the Mac needs, so either computer runs what the other made.
- Windows imports songs and pictures (*Import…*, *Pictures folder…*): ProPresenter 7 and 6 files (groups and their
  colours, arrangements, notes, placed text boxes with their style, chords and media found beside the library),
  plain lyrics and SongSelect text, ChordPro (chords kept for the stage), OpenLyrics with its verse order, Keynote
  files (words and presenter notes, without Keynote), PDFs as one picture a page, and a folder of pictures as one
  slide each in name order. A file it can't read says why.
- Windows has the Mac's built-in Bible (*Bible…*, Ctrl+B): the King James Version, with references typed as people
  type them ("jn 3:16-18", "Psalm 23", "1 Cor 13:4-7; Matthew 11:28-30"), a preview of how the verses fall on
  slides, verse numbers and words a slide, then make the slides, add them to the service or show them now. The
  connector has the Mac's `bible` tool too.
- Windows makes a service from a Planning Center plan (*Planning Center…*), as the Mac does: headers, songs matched
  to the library or built from Planning Center's lyrics and chord chart, each song's key and arrangement; pulling
  the same plan again replaces its service. The token is kept for the Windows account on that PC only.
- Windows shows cameras and NDI sources on the media layer, as the Mac does (*Add camera…*, *Add NDI…*), stored the
  Mac's way so a service made on either computer shows the same feed; a camera from a Mac library opens this PC's
  camera when its id isn't here. A screen's output can be NDI, with or without transparency, sent as "Jesus Nations
  Screens <screen>" at 30 frames a second (a still picture once a second). NDI needs the free NDI Runtime, loaded
  as NDI documents for other apps; without it the app says so.

- Releases: a Release workflow (a version tag, or Run workflow) builds the Mac app and Windows installers and zips
  for x64 and Arm64, signs and notarizes the Mac app and signs the Windows files when the signing secrets are set,
  and drafts a GitHub release. `windows/installer/` holds the Inno Setup installer and the build and signing
  scripts; `docs/RELEASING.md` says what to buy and set up. CI builds the installers and checks one installs and
  uninstalls, and `Tools/check_versions.sh` keeps the Mac and Windows versions the same.

### Changed
- Forked from Churchfront Screens 0.2.0 as Jesus Nations Screens: new name, bundle identifier
  (`org.jesusnations.screens`), app icon and toolbar mark (a screen showing a cross), and connector name
  (`jesus-nations-screens`). The Churchfront logo is removed. A new library goes in Documents/Jesus Nations Screens.
- Releases are universal: one app for Intel and Apple silicon Macs (macOS 14 or later). CI builds and checks both.
- `Tools/make_icons.py` replaces the Swift icon tool and also writes the Windows icon. `Tools/build_release.sh` takes
  the signing identity and notary profile from `IDENTITY` and `PROFILE`.

### Fixed
- Windows: a screen set to NDI now starts. Its picture was put into a second parent while the window still held it,
  so choosing NDI in Set up screens, closing that window or pressing F12 failed every time.
- Windows: a MIDI port that won't open says "another app is using it" only when that is the reason.
- Switching the live camera on the Mac (Camo to the built-in FaceTime camera, say) showed nothing: the 1080p
  setting was kept from the old camera, the new one couldn't take it and was left out, and the session ran empty
  without a word. The new camera is attached first and gets the best quality it can send; one that can't be
  started now says so in the log.
- Windows: a number set by the app itself (not read from a file) was read back as zero.
- Windows: the item on screen keeps its place when its playlist is reordered or edited, so Next carries on from it.

## 0.2.0 - 2026-12-01

### Added
- MIDI note map: notes select playlists and items, fire slides, clear layers and run macros.
- Presentation API: answers the requests documented for ProPresenter's network API on a port of its own, so
  playback and show apps built for that API can drive the app.
- Follow ProPresenter: shows the slide ProPresenter has live, read through its published API.
- `Tools/dev/run_selftests.sh`, contributor docs and a CI build.

### Changed
- Self-tests are compiled into debug builds only.
- The app's folders and NDI outputs use its name: a new library goes in Documents/Churchfront Screens, recordings in
  Movies/Churchfront Screens, and NDI outputs appear as "Churchfront Screens <name>". A Mac with an existing
  CueScreens folder keeps using it, so no library or recording moves. NDI receivers set up for "CueScreens <name>"
  need to pick the new source name once.
- NDI loads only the shared NDI runtime (installed from ndi.video; it comes with the free NDI SDK for Apple), not
  copies inside NDI's own apps. A Mac with only NDI Tools needs the runtime installed once. Screen Setup links to
  ndi.video next to the NDI output.
- The Chord Charts folder is the folder last picked a chart from, or Documents/Chord Charts, instead of a fixed
  company folder.
- The packaged app and the Claude connector include LICENSE and NOTICE; Settings, About opens them. NOTICE gives the
  KJV text's source and says it isn't public domain in the United Kingdom.
- CI runs the main self-test suite on every pull request.
- Release builds no longer carry the path of the folder they were built in.

### Security
- The new integrations are off in a new library, reach other computers only through Setup > Network, and can't be
  switched on by the Claude connector.
- The web remote keeps its password for the open tab only, not in the browser for good, and an address that gets the
  password wrong five times in a minute is refused for a minute.
- Churchfront Sync over UDP carries only playback position (song, section, transport). Cue and command messages,
  which act on the screens, need a TCP connection, since a UDP sender's address can be faked.
- Apps found on the network by Bonjour (Churchfront Sync playback apps, Churchfront Tracks show feeds) are judged by
  the address they reach, against Setup > Network, before anything they send is acted on or they get slide text.
  Apps on this Mac always pass, whether Bonjour finds them on loopback or the Mac's own network address.
- Changing Setup > Network closes open connections the new setting no longer allows (control ports, Sync and
  Churchfront Tracks).
- Network commands are refused when what they do would put another app's window or a camera on screen, however
  they're worded ("go to camera", a media bin item, a canvas command). Macros and text mappings set up here still can.
- Every connector tool that reads a file back to Claude (import, chord charts, audio timing, documents) asks first
  for a path outside the usual document folders.
- A macro or slide action Claude adds that sends RossTalk asks first, like HTTP, TCP, UDP and OSC. Every action type
  now says whether it sends off this Mac, so a new one can't be missed.
- The Churchfront Tracks address set by hand is the operator's setting; Claude can set it only with a yes.
- Sync, Churchfront Tracks and connector messages have a size limit, and Sync takes at most 32 connections.
- The web remote's password is kept in the keychain (moved from the app's preferences on first launch).
- Release builds ignore the Planning Center test settings (`CUESCREENS_PCO_BASE`, `CUESCREENS_PCO_TOKEN`), so
  Planning Center credentials only ever go to Planning Center.

## 0.1.0

- First public release.
