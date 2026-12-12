# Jesus Nations Screens

## Clean-room rule (read before any work)

Jesus Nations Screens is a fork of Churchfront Screens (Apache 2.0). Keep LICENSE and NOTICE, and never use the Churchfront name or logo as this app's brand (references to Churchfront's companion apps it works with are fine). Build new work only from our own ideas and public information, so nothing in this app can be claimed as copied.

Never:
- Open, unpack, decompile, disassemble, class-dump or read files inside another company's app bundle (strings and localization files, nibs, assets, frameworks, plists), even when the app is installed on this Mac.
- Download, install, update or run a competitor's app to study it, or drive its window with UI scripting.
- Copy code, interface text, icons, images, layouts, sample content or documentation from a competitor, or from leaked or private sources.
- Get around a license check, encryption or DRM, or use content from a service (tracks, lyrics, charts, media) in a way its terms do not allow.
- Use a competitor's private or undocumented APIs.

Allowed:
- Public documentation, published API specs, help articles, product pages and public videos, to learn what a feature does. Describe the behavior in your own words, then design our own version.
- Official, documented integrations and APIs, used as their terms allow.
- Reading files the user created and owns (an exported presentation, a stem folder) to import them. Ask the maintainers before starting new work that figures out an undocumented file format.
- Public-domain or properly licensed starter and test content. Never real song lyrics in tests.

If a task seems to need anything on the Never list, stop and ask the maintainers. Note where outside knowledge came from (a doc URL, a user file) in a code comment or the commit message.

## Platforms

- macOS 14 or later on Intel and Apple silicon: release builds are universal (`swift build --arch arm64 --arch x86_64`). Never add code that only builds on one architecture without an `#if arch` fallback.
- Windows 10 (1809) or later, x64 and Arm64: the separate app in `windows/` (C#, WPF, .NET 8). The Swift app uses Apple-only frameworks and does not build there.
- Both apps open the same library. The Windows app keeps every JSON field it doesn't model (views over `JsonNode`, never typed round-trips) and writes files as Swift's encoder does (`Json.ToSwiftJson`). A change to the library format on the Mac needs a matching read on Windows and a test in `windows/tests` with a fixture written the way the Mac writes it.
- `dotnet test windows/JesusNations.Screens.sln` runs on any OS; the WPF app builds anywhere (`EnableWindowsTargeting`) but runs only on Windows.
- The Windows Claude connector (`windows/src/JesusNations.Screens.Core/AssistantTools.cs`) uses the Mac connector's tool names and inputs. When a Mac tool the Windows app also offers changes, change it there too; a test checks every Windows tool name exists on the Mac.

## Build and test

- `swift build` (SwiftPM, Swift 5 mode, macOS 14+). `Tools/make_app.sh [debug|release]` makes `Release/Jesus Nations Screens.app`, ad hoc signed.
- Always test against a throwaway library: `CUESCREENS_LIBRARY=<folder>`. Set every screen's output to none in a test library, so no display gets taken over.
- `CUESCREENS_TOOLTEST=<calls.json>` runs `[[tool, input], ...]` through the assistant's tools without the API, writes `<calls.json>.out`, and quits.
- Self-tests live in `Sources/CueScreens/SelfTests` and compile into debug builds only. `Tools/dev/run_selftests.sh` runs the main suite on a throwaway library; add a check for every fix or feature.
- Comments say what the code does and why. No names, dates or ticket numbers. Record decisions in commit messages and `CHANGELOG.md`.

## Scope

Another company's app is supported only through what it publishes for that purpose:
- Importing a church's own files (`Sources/CueScreens/Import`).
- ProPresenter's published network API (renewedvision.com/propresenter/api, openapi.propresenter.com): following its live slide with GETs (`Sync/ProPresenterFollow.swift`, `Sync/ProPresenterMirror.swift`), and answering the same documented requests on a port of our own so apps built for that API can drive this app (`Control/PresentationAPI.swift`). Build only from the published documentation.
- The MIDI note map's default numbers follow the layout ProPresenter documents in its MIDI settings (`Control/MIDIMapRunner.swift`).

Never read another app's private data or databases (inside its app bundle or sandbox container), and never use undocumented protocols. Any new integration of this kind is off in a new library, reachable from another computer only through NetAccess, and never switched on by Claude (`ObjectTools.operatorOnlyControlKeys`). Ask the maintainers before adding one.
