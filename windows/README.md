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
  screens show the media layer and the slide layer with the Mac's transitions; stage screens show the stage layout
  made on the Mac (or its built-in one). **F12** (or *Screens on*) takes every output down at once.
- **Timers and stage messages:** start, stop and reset the library's timers, and send a message to the stage screens.
- **Controls tab:** change the look, run macros, put overlays up and down, and show a message to the room. Slides'
  actions and timer cues run as on the Mac, and live words ({time}, {timer:Countdown}) count on screen.
- **Drawing:** slides are laid out as on the Mac (a 1920 × 1080 canvas, scaled): themes, text boxes with their own
  styles, shrink to fit, shadows, outlines, glows, colour fades, a box behind each line, text builds, shapes, pictures, video backgrounds and colours.
- **Claude:** the Claude desktop app can make songs, sermons, announcements and services, change them, and run the
  screens when asked (see below).
- **Keys:** Right, Space or Page Down for the next slide; Left or Page Up for the previous; F1 clears everything, F2
  the words, F3 the media, F4 to the logo.

## Cameras and NDI

*Add camera…* puts one of this PC's cameras into the service; Windows asks once whether the app may use it (Settings,
Privacy, Camera). *Add NDI…* lists NDI sources on the network, and in *Set up screens* a screen's output can be NDI.
NDI needs the free NDI Runtime from ndi.video (it also comes with NDI Tools).

## Not yet on Windows

These are in the Mac app and still to come here: on stage screens, playback sync and other
screens' output (the rest of a Mac stage layout shows); designing overlays, messages and stage layouts (made on the
Mac, they show here; their words change here); macro and slide steps for canvases; Blackmagic (DeckLink) outputs,
which need Blackmagic's SDK built in; app windows as media; and importing Keynote, PowerPoint, PDF and Planning Center. Slides that use them still show; the parts the Windows app doesn't
draw are left out, and saving never removes them from the library.

## Claude

`JesusNationsScreensConnector.exe` sits next to the app. It is a connector (an MCP server) for the Claude desktop app:
click **Set up Claude…** in the toolbar, then quit and reopen Claude. That adds it to Claude's settings file
(`%APPDATA%\Claude\claude_desktop_config.json`, keeping everything else in it). To add it by hand, put this under
`"mcpServers"` in that file, with the path where you keep the app:

```json
"jesus-nations-screens": { "command": "C:\\Apps\\Jesus Nations Screens\\JesusNationsScreensConnector.exe" }
```

The tools are the Mac app's, where the Windows app can do the same thing: `get_show`, `get_now`, `get_presentation`,
`search_library`, `create_presentation`, `update_presentation`, `delete_presentation`, `create_playlist`,
`edit_playlist`, `update_playlist`, `set_slide_media`, `live` and `open`. So a chat that set up Sunday on a Mac works
on a PC too.

- The connector reaches the running app over this PC's loopback only, with a secret that changes each time the app
  starts (`%APPDATA%\Jesus Nations Screens\bridge.json`, readable only by your Windows account). When the app isn't
  running, the connector opens it.
- Each tool runs in the app like a button press, so the operator window shows the change straight away. Deleting a
  presentation asks you first.
- During a service Claude changes a playlist one item at a time (`edit_playlist`), and the item on screen stays put.
- When the library was opened without saving (it is open on another computer), Claude can read it and run the
  screens, but not change it.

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
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o out/win-x64
dotnet publish windows/src/JesusNations.Screens.Connector -c Release -r win-x64 --self-contained \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o out/win-x64
```

Use `-r win-arm64` for Arm64 PCs. To try it against a throwaway library, set `CUESCREENS_LIBRARY` to an empty
folder first, and choose *None* or *Window* for every screen.

`pwsh windows/installer/build.ps1` does all of it for both kinds of PC and adds an installer and a zip for each (it
needs Inno Setup 6.3 or later). Every CI run on GitHub publishes them as `Jesus-Nations-Screens-Windows-x64`,
`-arm64` and `-installers`, unsigned: Windows SmartScreen asks before the first run (choose *More info*, then *Run
anyway*). Signed releases come from the Release workflow once signing is set up: see
[`docs/RELEASING.md`](../docs/RELEASING.md).

## Layout

| Folder | What |
|---|---|
| `src/JesusNations.Screens.Core` | The library format, play order, live state, lyrics parsing, and Claude's tools and bridge. No Windows APIs. |
| `src/JesusNations.Screens.Windows` | The WPF app: operator window, slide drawing, outputs, dialogs. |
| `src/JesusNations.Screens.Connector` | The Claude connector (MCP over stdio), forwarding tools to the running app. |
| `tests/JesusNations.Screens.Core.Tests` | Tests against a library written the way the Mac app writes one (`Fixtures/MacLibrary`). |
