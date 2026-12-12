# Jesus Nations Screens for Windows

The Windows app: Windows 10 (version 1809) or later, on x64 and Arm64 PCs. It opens the same libraries as the Mac
app, so a church can run the screens from either, or share one library between a Mac and a PC (a synced folder).

## What it does today

- **Library:** songs, sermons and announcements from the library, searchable by name and words. New songs from pasted
  words (`[Chorus]` or `Verse 2` on its own line starts a section, a blank line starts a slide), and new words for an
  existing song without losing anything the Mac app set on its slides (media, notes, actions, design, arrangements).
- **Services:** the library's playlists. Add songs and media, reorder, remove; double-click an item to put it up.
  Next runs from the last slide into the next item, and announcement loops go round. A playlist item's arrangement
  is used.
- **Screens:** each of the library's screens goes to a display on this PC, or a window to try things. Audience
  screens show the media layer and the slide layer with the show's dissolves; stage screens show the words now, the
  words next, the slide's notes and the time. **F12** (or *Screens on*) takes every output down at once.
- **Drawing:** slides are laid out as on the Mac (a 1920 × 1080 canvas, scaled): themes, text boxes with their own
  styles, shrink to fit, shadows, shapes, pictures, video backgrounds and colours.
- **Keys:** Right, Space or Page Down for the next slide; Left or Page Up for the previous; F1 clears everything, F2
  the words, F3 the media, F4 to the logo.

## Not yet on Windows

These are in the Mac app and still to come here: the Claude connector, stage layouts as designed on the Mac (a fixed
stage view is used), text outlines, gradients and builds, transitions other than dissolve, looks, overlays,
messages, timers, macros, audio playlists, MIDI, network control and the web remote, NDI and DeckLink outputs,
cameras, playback sync, and importing from other apps. Slides that use them still show; the parts the Windows app
doesn't draw are left out, and saving never removes them from the library.

## Sharing a library with a Mac

- The library is a folder: `show.json`, `Presentations\` (one file per presentation) and `Media\`. On Windows it is
  `Documents\Jesus Nations Screens` unless you choose another folder.
- Everything the Windows app doesn't understand is kept exactly as it was, and files are written the way the Mac app
  writes them (sorted keys, the same spacing), so a synced folder only shows real changes.
- Media paths are absolute. A path into another computer's `Media` folder is found in this library's `Media` folder,
  so copy media into the library (the app does this for media you add).
- When the library is open on another computer, you are asked whether to open it without saving. The Mac app does the
  same, through the `.cuescreens-open` file in the library.
- Which display each screen goes to is kept on this PC (`%APPDATA%\Jesus Nations Screens\settings.json`), not in the
  library: a Mac's displays mean nothing here.

## Building

You need the .NET 8 SDK. The app runs only on Windows, but builds and tests on any OS.

```sh
dotnet test windows/JesusNations.Screens.sln
dotnet publish windows/src/JesusNations.Screens.Windows -c Release -r win-x64 --self-contained \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true
```

Use `-r win-arm64` for Arm64 PCs. To try it against a throwaway library, set `CUESCREENS_LIBRARY` to an empty
folder first, and choose *None* or *Window* for every screen.

Every CI run on GitHub publishes both as `Jesus-Nations-Screens-Windows-x64` and `Jesus-Nations-Screens-Windows-arm64`.
They aren't code signed yet, so Windows SmartScreen asks before the first run: choose *More info*, then *Run anyway*.

## Layout

| Folder | What |
|---|---|
| `src/JesusNations.Screens.Core` | The library format, play order, live state and lyrics parsing. No Windows APIs. |
| `src/JesusNations.Screens.Windows` | The WPF app: operator window, slide drawing, outputs, dialogs. |
| `tests/JesusNations.Screens.Core.Tests` | Tests against a library written the way the Mac app writes one (`Fixtures/MacLibrary`). |
