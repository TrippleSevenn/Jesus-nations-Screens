# Click-through test checklist

This list covers every button and feature in both apps, so a person can check them one by one. A Claude session running on the computer can also follow it, using computer use.

How to use it:
- Tick each box only after you have seen the result with your own eyes.
- Write down anything that does something different from the "should" text, with what you clicked and what happened.
- Items marked **(hardware)** need that gear connected. Items marked **(account)** need that sign-in. Skip them if you don't have it, and say that you skipped them.

## Before you start (both apps)

- [ ] Use a throwaway library, never the church's real one. On the Mac, start the app with `CUESCREENS_LIBRARY=<empty folder>`. On Windows, choose an empty folder when the app asks for a library, or point it at a copy.
- [ ] Set every screen's output to **None** (or **Window (to try things)** on Windows) so no projector or TV gets taken over by surprise.
- [ ] Have a few test files ready:
  - one picture (PNG or JPG)
  - one short video
  - one audio file
  - a PDF of 2–3 pages
  - a plain text song made up for testing (no real song lyrics)
  - optionally a Keynote file, a PowerPoint file and a ProPresenter file you made yourself

## Mac: automatic self-tests (run these first)

These run hundreds of checks by themselves and only need a debug build.

```bash
Tools/dev/run_selftests.sh
```

- [ ] Every suite ends with no failures. Copy the summary lines into your notes.
- [ ] With two cameras plugged in and camera access allowed, the camera-switch check (`camera.switchAttachesEach`) passes. This checks the Camo → FaceTime fix.

## Mac app

Command is ⌘, Shift is ⇧, Option is ⌥ and Control is ⌃.

### Menus
- [ ] **App menu**
  - [ ] **Relaunch Jesus Nations Screens** (⌥⌘Q) restarts the app and the screens stay up.
  - [ ] **Quit** (⌘Q) asks first, with Cancel as the default, and warns which layers will go dark.
- [ ] **File menu**
  - [ ] **New Playlist** (⌥⌘N), **New Message**, **New Announcement** and **New Presentation** each make one.
  - [ ] **New Song from Lyrics…** (⇧⌘N): paste made-up words, fill in Song title, CCLI number, Author and Lines per slide, then press **Create**. The song appears.
  - [ ] **Import…** (⌘I) opens the import sheet (see Import).
  - [ ] **Adjust Timing…** (⌥⌘T) is greyed out until a presentation is open.
  - [ ] **Bible…** (⇧⌘B) opens the Bible sheet.
  - [ ] **Close Window** (⌘W) closes any window except the main one, where it only beeps.
  - [ ] **Save** (⌘S) saves the library.
- [ ] **Edit menu**
  - [ ] **Undo** (⌘Z) and **Redo** (⇧⌘Z).
  - [ ] **Cut**, **Copy**, **Paste**, **Duplicate** (⌘D), **Delete** and **Select All** each work on the selected slide when you're not typing.
  - [ ] **Paste and Match Style** (⌥⇧⌘V).
  - [ ] **Find in Library** (⌘F) jumps to the library search.
- [ ] **View menu**
  - [ ] **Show**, **Edit**, **Stream** and **Setup** (⌃⌘1–4) switch modes. Stream shows only when streaming is turned on.
  - [ ] **Switch to Edit / Show** (⌘M).
  - [ ] **Customize Show Mode…**.
  - [ ] **Looks, Themes and Stage…** (⇧⌘L).
  - [ ] **Hide/Show Program and Next** (⌥⌘P).
  - [ ] **Playlists** (⌥⌘0) and **Service** (⌥⌘1).
  - [ ] **Media Browser** (⌥⌘2) and **Audio Browser** (⌥⌘3).
- [ ] **Screens menu**
  - [ ] **Show or Hide Screens** (⌘1).
  - [ ] **Reopen Output Windows**.
  - [ ] **Identify Displays** shows each display's number.
- [ ] **Live menu**
  - [ ] **Next Slide** and **Previous Slide**.
  - [ ] **Next Item** (⌘↓) and **Previous Item** (⌘↑).
  - [ ] **Clear All** (⇧⌘⌫).
  - [ ] **Clear to Logo**.
- [ ] **Help menu**: **Jesus Nations Screens Help** (⌘?) lists the keys and has a working GitHub link.

### Keys in the main window (not while typing)
- [ ] **→**, **↓**, **Space** and **Page Down** go to the next slide. If another presentation is live, they start the open one at its first slide.
- [ ] **←**, **↑** and **Page Up** go to the previous slide.
- [ ] Clear keys, which work from any window:
  - [ ] **F1** clears all.
  - [ ] **F2** clears the slide.
  - [ ] **F3** clears media.
  - [ ] **F4** clears overlays.
  - [ ] **F5** clears messages.
  - [ ] **F6** clears to the logo.
- [ ] **C**, **V**, **B**, **P**, **T**, **E** and **I** jump to the Chorus, Verse, Bridge, Pre-Chorus, Tag, Ending and Intro.
- [ ] In Show mode, **1–9** and **0** run the first ten macros.
- [ ] **Delete** removes the selected slide without asking, and **⌘Z** brings it back.

### Toolbar
- [ ] The **SHOW / EDIT / STREAM / SETUP** switch changes mode.
- [ ] **Customize Show mode** (sliders icon, Show mode) opens the panel that sets what stays open, locked or hidden.
  - [ ] Each item changes when clicked.
  - [ ] **Reset to standard** undoes them all.
- [ ] The **Look** menu sets a look on every screen. **Edit looks, themes and stage…** opens that window.
- [ ] Previous slide, **Next** and next playlist item.
- [ ] Clear buttons:
  - [ ] **Clear all** glows red while anything is up.
  - [ ] **Slide**, **Media**, **Audio**, **Overlays**, **Messages**, **Announcements** and **To logo** each clear their own layer.
  - [ ] **To logo** with no logo set clears to black and says so.
  - [ ] Dragging a clear button onto a slide makes it a slide action.
- [ ] Pane buttons each show and hide their pane:
  - [ ] Service.
  - [ ] Macros drawer and By the clock drawer (Edit mode).
  - [ ] Media browser and Audio browser.
  - [ ] Program/Next monitors.
- [ ] **Screens** opens Screen Setup. A warning dot appears when no presentation screen is set or a display is missing.
- [ ] The **Outputs** switch turns every output on and off.
- [ ] The **sliders icon** opens Settings.
- [ ] Double-clicking the top bar zooms the window. Double-clicking a resize handle resets it.

### Sidebar: Service and Library
- [ ] The **Service / Library** tabs work. Edit mode adds **Looks** and **Canvases**.
- [ ] **Service before / Service after** step through dated playlists.
- [ ] Playlist bin:
  - [ ] The **+** menu offers **New playlist**, **New folder**, **Add header…** and **Add placeholder…**.
  - [ ] Right-clicking a folder offers **Rename**, **New playlist in this folder** and **Delete folder**, which keeps its playlists.
  - [ ] Right-clicking a playlist offers **Open**, **Rename**, **Duplicate**, **Move to folder** and **Delete playlist…**, which asks first.
- [ ] Playlist items:
  - [ ] Dragging reorders them.
  - [ ] Dropping a song from the Library adds it.
  - [ ] Right-clicking offers **Type** and **Remove from playlist**.
  - [ ] **Header color** works.
  - [ ] Double-clicking a header renames it.
- [ ] Library:
  - [ ] Search ("Search playlists, songs and text") finds words inside slides. **Esc** clears it.
  - [ ] The Playlists, Songs, Messages, Announcements, Scriptures and Others sections fold.
  - [ ] Each section's theme menu (**Theme for …**, **Edit themes…**) and **+** work.
  - [ ] Clicking opens a presentation. Double-clicking a name renames it.
  - [ ] Double-click or **Return** on a playlist runs it in Service.
  - [ ] **⌘-click** and **⇧-click** select several.
  - [ ] Dragging files in imports them.
  - [ ] Right-click menus:
    - [ ] A presentation offers **Rename**, **Add to playlist**, **Type**, **Duplicate**, **Export…** and **Delete…**.
    - [ ] Several selected offer **Combine into one playlist**, **Export**, **Delete** and the rest.
  - [ ] The bottom bar's **+**, Import and Export icons work.
- [ ] Collections bar: **All**, numbered collections, **New collection…**, **Rename** and **Delete**.

### Slides
- [ ] Clicking a slide shows it. In Show mode it shows on press.
- [ ] Dragging a slide reorders it. In a song, the whole section moves.
- [ ] Header:
  - [ ] Double-clicking the title renames it.
  - [ ] The settings toggle works.
  - [ ] **+** adds a slide at the end.
  - [ ] **Edit** opens the editor.
- [ ] Settings row:
  - [ ] Intro: **Automatic**, **Words from the top**, **Blank until sung**.
  - [ ] Timing opens the timing sheet. Arrangements opens the arrangement sheet.
  - [ ] Arrangement picker and Theme picker.
  - [ ] **Chords** menu: **Add/Replace chord chart…**, **Remove chords**, **Key** and **Nashville numbers on stage**.
- [ ] The **Words checked** review banner clears when pressed.
- [ ] Right-clicking a slide:
  - [ ] **Copy**, **Paste after**, **Duplicate**, **New slide after…**.
  - [ ] **Disable slide / Enable slide**.
  - [ ] **Edit**.
  - [ ] **Delete slide**, which asks first.
  - [ ] **Remove** the media, **Remove** the audio, **Remove all actions**.
- [ ] **Smaller slides**, the size slider and **Bigger slides**.
- [ ] Transitions bar:
  - [ ] The **Transitions** table per screen.
  - [ ] **All screens** or one screen.
  - [ ] The **Words** and **Media** fade popovers (Own, kind, duration) change what you see.
- [ ] The **New slide** sheet: **Add** (⌘Return) and **Cancel**.
- [ ] Media items in a playlist have a **Play** pill.
- [ ] Slide actions popover: each **x** removes its action, and the timer picker works.

### Editor
- [ ] Header:
  - [ ] Name field. The summary menu sets Type, Theme and Arrangement.
  - [ ] The **Add** menu adds a Text box, a Shape (including Pill) and a Picture or video (**Choose a file…** or **From the media bin**).
  - [ ] Undo and Redo.
  - [ ] **More / Simple** switches between the two editors.
  - [ ] **Edit as text** with **Lines per slide** and **Apply**.
  - [ ] **Done** closes the editor.
- [ ] Simple editor:
  - [ ] **Font**, size, **Smaller / Bigger**, Bold, Italic and colour.
  - [ ] Alignment: left, center and right, top, middle and bottom, **Line spacing** and **All caps**.
  - [ ] Effects:
    - [ ] **Outline** and **Outline options…**.
    - [ ] Bar (**Off**, **Behind each line**, **Whole box**) and **Bar options…**.
    - [ ] **Shadow**.
    - [ ] **Use on every slide of …**.
    - [ ] **Save to the theme**.
  - [ ] Shape tools: fill, border, width, corners and opacity.
  - [ ] The trash deletes what is picked.
  - [ ] The strip arrows go to the previous and next slide.
  - [ ] The thumbnail rail: **Duplicate slide**, **Delete slide** and **+**.
  - [ ] The layers panel's eye, lock, **Duplicate** and **Delete**.
  - [ ] The Notes box shows on the stage display. The chords box works.
- [ ] Full editor:
  - [ ] Type, Theme and Arrangement pickers.
  - [ ] **Loop**.
  - [ ] Build, with **Make every slide follow this**.
  - [ ] **Transitions**.
  - [ ] **Advance**: **Off**, or every 5–30 seconds.
  - [ ] The Text, Shape, Media and Live add menus. Live offers a screen output, **Current slide** and **Next slide**.
  - [ ] **Align**: edges, centers and middles. Distribute needs 3 or more selected.
  - [ ] **Arrange**: front, forward, backward, back, **Duplicate**, **Select all**.
  - [ ] **Play build**, **Guides**, **Snap**.
  - [ ] Groups:
    - [ ] Colour, name, **Move up**, **Move down**, **Delete group**, **+ Slide**.
    - [ ] The **Add group** menu.
  - [ ] Slide card:
    - [ ] **Label**, **Background color**, **Enabled** and **Advance after**.
    - [ ] Media **Choose…** and **Edit…**.
    - [ ] Audio **Choose…** and **Loop**.
    - [ ] **Notes for the stage**.
- [ ] Canvas:
  - [ ] Click and ⇧-click select. Dragging moves. Handles resize.
  - [ ] Arrows nudge. **Delete** removes. **Esc** deselects. **Return** edits text.
  - [ ] ⌘C, ⌘X, ⌘D, ⌘V and ⌘A.
  - [ ] Right-click: **Lock / Unlock**, ordering and **Delete**.
- [ ] Object inspector:
  - [ ] **Copy style / Paste style**, **Locked**.
  - [ ] **Insert** adds the time, time with seconds, date, day and timers. These update live on screen.
  - [ ] Style picker and **Edit the … theme…**.
  - [ ] Shape picker, **Edit media…**, **Fill the slide**, **Loop**.
  - [ ] The fill source menu offers nothing, a picture or video, bin items, cameras **(hardware)**, NDI **(hardware)**, a window, a screen output, current slide and next slide.
  - [ ] **Inside the letters**, Fill, Outline, corners.
  - [ ] **Place it myself** and **Back to the theme's text box**.
  - [ ] Rotation and **0**, **Flip** both ways, feather, **Shadow**, opacity.
  - [ ] Build card: each option, and **Preview**.
- [ ] Rich text bar: colour, highlight, size, font, **Clear**, B, I, U and S.
- [ ] Text effects:
  - [ ] **Capitals**, **List**, tracking.
  - [ ] Shadow presets: **Soft**, **Hard drop**, **Long and faint**.
  - [ ] **Glow**, **Gradient**.
  - [ ] **Scrolling**: direction, speed, gap.
  - [ ] **Box behind each line**.
- [ ] Build inspector:
  - [ ] Presets and **No build**.
  - [ ] Start, unit, effect, order and motion pickers.
  - [ ] Strength and speed.
  - [ ] **Builds out as the slide leaves**, **Preview**.
- [ ] Chords:
  - [ ] **Edit as text**, **Remove**, **Add chords**.
  - [ ] The chord popover's **Add / Save** and **Delete**.
- [ ] Arrangement sheet:
  - [ ] **Rename**, **Duplicate**, **Delete**.
  - [ ] **New arrangement**: **Every section once**, **Empty**, **Copy of …**.
  - [ ] Chips: click adds, the right-click menu works, **x** removes.
  - [ ] **Done**.
- [ ] Timing sheet:
  - [ ] Zoom and **Whole song**.
  - [ ] **Follow the playhead**.
  - [ ] Dragging markers, and the nudge buttons.
  - [ ] **Select all / none**, **Untime**, the per-slide time.
  - [ ] **Revert**, **Done**.
- [ ] Media editor:
  - [ ] Play, scrub, **Set in here / Set out here**, **Clear trim**.
  - [ ] Zoom, position, **Flip**, **Centre**.
  - [ ] Brightness, Contrast, Saturation, Blur.
  - [ ] Speed, **Muted**, Volume, **At the end**.
  - [ ] **Reset all**, **Cancel**, **Done**.

### Right panel (Edit and Show)
- [ ] The **Slide / Macro / Tools** segments.
- [ ] **Moves on by itself after** a number of seconds advances the slide.
- [ ] Macro:
  - [ ] Name and **Run now**.
  - [ ] Steps: drag to reorder, the popover changes one, **x** removes.
  - [ ] **Add a step**:
    - [ ] Look.
    - [ ] Lights **(hardware)**.
    - [ ] Screens and media.
    - [ ] Stage.
    - [ ] Music: play, fade out, next song.
    - [ ] Timer: start, reset, stop.
    - [ ] Overlay or message, and **Hide the message**.
    - [ ] Clear.
    - [ ] **Wait 1 second**.
    - [ ] **Run a macro**.
  - [ ] **Color**, **Icon**, **A moment of the service**.
  - [ ] **Delete this macro…**, which asks first.
- [ ] Outputs: the screen menu and the all-screens toggle. Previews can be reordered from the right-click menu.
- [ ] Tools tabs:
  - [ ] **Timers**: **Start / Stop**, **Reset**.
  - [ ] **Messages**: fill in each field, then **Show / Update** and **Hide**.
  - [ ] **Overlays**: a click puts one up and takes it down.
  - [ ] **Macros**:
    - [ ] Look buttons.
    - [ ] Tiles: a click runs, the pencil edits, the right-click menu offers Run, Edit…, Duplicate and Delete.
    - [ ] **New macro**.
    - [ ] The clear buttons.
  - [ ] **Stage**: **Message to the stage**, **Send**, **Hide**. Quick sends: **Wrap it up**, **Two minutes**, **Go to chorus**, **Stretch**, **Watch me**. These show on stage screens only.
  - [ ] **Sync** **(hardware or account)**: see Sync and following below.
  - [ ] **Record**: pick the Screen and Sound. Record, then **Show the last recording** opens the file.
- [ ] Show-mode operator panel: **Find macro**, **Big buttons / List**, fold headers, numbered macros.
- [ ] Show-mode multiview:
  - [ ] **Hide from / Show in the multiview** and **Show every screen**.
  - [ ] With every screen hidden, it says "Every screen is hidden."
- [ ] Macro drawer (Edit mode): **Find a macro**, **New macro**, and the tile right-click menu.
- [ ] By the clock drawer: lists what runs by itself, with the next one. **Open** works.
- [ ] Changes panel: per-change **Undo**, and **Take it back** with an alert.

### Looks and Canvases pages (Edit mode)
- [ ] **Add a look**.
- [ ] Clicking a grid cell picks one screen in one look.
- [ ] **Take live**.
- [ ] The cell inspector:
  - [ ] Layer toggles.
  - [ ] Stage layout, theme and lower-third pickers.
  - [ ] **Words only, no media**.
  - [ ] **Open in Design**.
- [ ] Canvases:
  - [ ] **Add a canvas** and **Add a screen**.
  - [ ] Drag and resize screen boxes.
  - [ ] The **Plays on this canvas** tiles.
- [ ] Screen inspector:
  - [ ] Name, Audience/Stage, width and height, canvas, **Enabled**.
  - [ ] **Patch in Setup** goes to Setup > Video out.

### Looks, Themes and Stage window (⇧⌘L)
- [ ] The sidebar's Looks, Themes, Stage layouts and Lower thirds, each with **+**.
- [ ] Right-click menus:
  - [ ] A look: **Make live**, **Duplicate**, **Delete…**.
  - [ ] A theme: **Use for**, **Duplicate**, **Delete…**.
  - [ ] A stage layout: **Show on stage now**, **Duplicate**, **Delete…**.
- [ ] Look editor: name, **Make live**, layer chips per screen, and the Theme, Lower third and Stage layout pickers.
- [ ] Theme editor:
  - [ ] The preview by type, and dragging the text box.
  - [ ] **Default theme for**.
  - [ ] Box presets: **Full**, **Lower third**, **Top**, and X, Y, W and H.
  - [ ] Background colour, **Transparent**, **Choose…**, **Remove**.
  - [ ] Font, weight, italic, size, colour, all caps, alignment, spacing, **Shrink to fit**, outline.
- [ ] Stage designer:
  - [ ] Drag the **Stage …** chip onto a slide.
  - [ ] **Show on stage**.
  - [ ] **Each stage screen's own layout**.
  - [ ] **Add item**, **Background**.
  - [ ] Item settings: **Chords above the words**, **Nashville numbers**, **Centre**, **Full width**, **To front / back**, **Duplicate**, **Delete**.
- [ ] Lower third editor:
  - [ ] **Sample**, **Play in**, **Play out**.
  - [ ] **Backdrop…** and **No backdrop**.
  - [ ] Position, and **Fit the bar to the words**.
  - [ ] Bar colours, gradient and accent.
  - [ ] **Logo…** and **Remove**.
  - [ ] Lines, and **Bar comes in**.

### Media browser (bottom)
- [ ] The **Macros**, **By the clock**, **Media** and **Audio** tabs.
- [ ] Sidebar:
  - [ ] **Media bin**.
  - [ ] **Cameras and inputs** **(hardware)**.
  - [ ] Collections: **+**, **Rename…**, **Delete collection**.
  - [ ] Folders: **Show a folder here**, **Show in Finder**, **Reload**, **Remove from the sidebar**.
- [ ] Top bar:
  - [ ] **Search**.
  - [ ] Kind, **Thumbnails / List**, size.
  - [ ] The **+** menu: **Add files…**, **App window…** (needs Screen Recording permission), **New collection**, **Show a folder here…**.
- [ ] Media items:
  - [ ] A click plays the item. Dragging it onto a slide attaches it.
  - [ ] Right-click:
    - [ ] **Edit…**.
    - [ ] **Loop / Play once**.
    - [ ] **Soft Loop (2 s Fade)**.
    - [ ] **Mute**.
    - [ ] **Add to collection**.
    - [ ] **Use as logo**.
    - [ ] **Play on a screen**, **Play on a canvas**.
    - [ ] **Show in Finder**.
    - [ ] **Remove from the media bin**.
- [ ] Cameras **(hardware)**:
  - [ ] Pick one camera (for example Camo), then switch to another (for example the FaceTime camera). The new camera's picture shows.
  - [ ] A camera that another app is using shows a "Couldn't start …" message, not a blank picture.

### Audio browser
- [ ] **Add music…**.
- [ ] **Show a music folder from this Mac here**.
- [ ] **Search**.
- [ ] Each track's right-click menu:
  - [ ] **Play now**.
  - [ ] **Add to playlist**.
  - [ ] **New playlist…**.
  - [ ] **Add to sounds**.
  - [ ] **Show in Finder**.
  - [ ] **Move up / down**.
  - [ ] **Remove from playlist**.
  - [ ] **Remove from the bin**.
- [ ] Playlists:
  - [ ] **Play**, **Rename…**, **Delete playlist**.
  - [ ] **Shuffle**, **Loop**, **Crossfade**.
  - [ ] The level meter moves while music plays.
- [ ] Mixer:
  - [ ] Choose the output device and channel (**All, mixed**, or one channel).
  - [ ] **Hide mixer**.

### Screen Setup (toolbar **Screens**, or Settings > Video Outputs)
- [ ] **Identify displays**.
- [ ] **Test patterns** for each screen and for all of them:
  - [ ] **Alignment grid**.
  - [ ] **Color bars**.
  - [ ] **Gray ramp**.
  - [ ] **White**.
  - [ ] **Black**.
  - [ ] **Screen name**.
  - [ ] **Off**.
- [ ] Notices: **Choose your presentation screen**, **Outputs are off**.
- [ ] Canvases:
  - [ ] **Add a canvas**.
  - [ ] Name, width and height.
  - [ ] **Follows the main media**, **Span** and **Split across its screens**.
  - [ ] Delete.
- [ ] Displays:
  - [ ] **Show … here**, then **Use this display / Cancel**.
  - [ ] **Don't use this display**.
  - [ ] With two identical displays: **Identify**, **Swap A and B**.
- [ ] **Add presentation screen**, **Add stage screen**.
- [ ] Each screen:
  - [ ] Name, **On**, trash.
  - [ ] OUTPUT:
    - [ ] **None**.
    - [ ] A display.
    - [ ] **NDI** and **NDI with alpha** **(NDI Tools)**: the name shows up in an NDI viewer.
    - [ ] **Window on this Mac**.
    - [ ] Blackmagic options **(DeckLink hardware)**.
  - [ ] Output group: **Add output**, **Split … evenly**.
  - [ ] Shape:
    - [ ] **The whole picture**.
    - [ ] **Left / Right of two projectors**.
    - [ ] **A custom part**.
    - [ ] Overlap, Edge blend, Corners.
    - [ ] Mask **Choose image** and **Remove**.
  - [ ] CANVAS and LAYOUT pickers.
- [ ] Blackmagic outputs **(DeckLink hardware)**:
  - [ ] **Send … here**, fill and key.
  - [ ] **Switch the card to its keying profile…**.
  - [ ] **Don't use this output**.
  - [ ] The engineer view: **Unpatch**, **Test this port**, **Patch a screen to DeckLink …**.

### Setup mode pages (⌃⌘4)
- [ ] Video out and video in: **Look again** finds newly plugged-in gear.
- [ ] Audio: the output device, **Reconnects by itself**, and **In this mix**.
- [ ] MIDI **(hardware)**: **Listen to MIDI**, **Add or edit triggers**.
- [ ] Network:
  - [ ] **Accept control from other computers**.
  - [ ] The ports table (SERVICE, PORT, USED BY, LAST COMMAND, STATUS).
  - [ ] **Try a command**, then **Send**: it runs on the screens straight away.
  - [ ] **Recent commands**.
  - [ ] **Remote password**.
- [ ] Sync and timecode: **Tempo from MIDI clock** **(hardware)**.

### Stream mode (⌃⌘3, after **Turn on Stream**)
- [ ] With no setup yet, it says "Pick the stream screen and its input first." **Open setup** works.
- [ ] **Make a Stream screen**.
- [ ] **Slide words follow the slides**.
- [ ] Graphics on the stream.
- [ ] **Stream sound** shows a meter while live or recording.
- [ ] Destinations **(account)**:
  - [ ] Enter an `rtmp://` address and key, then **Save**. The key is kept in the keychain.
  - [ ] Going live works and **End broadcast** stops it.
  - [ ] This needs ffmpeg (`brew install ffmpeg`). Without it, the app says so.

### Import (⌘I)
- [ ] **Choose files**: bring in a text song, PDF, pictures, a Keynote file, a PowerPoint file and a ProPresenter file you made yourself.
- [ ] **Import a ProPresenter library**: pick a library folder you exported. Its presentations come in.
- [ ] **Bring over ProPresenter's playlists, timers and messages** **(ProPresenter with its network API on)**: reads them through the network API, and nothing changes in ProPresenter.
- [ ] **PraiseCharts** **(account)**: search a song title and artist.
- [ ] **Done**.

### Bible (⇧⌘B)
- [ ] Each of "John 3:16", "Psalm 23", "1 Cor 13:4-7" and "Matthew 11:28-30" previews correctly, with the verse count.
- [ ] **Verse numbers** and **Words a slide** change the preview.
- [ ] **Make slides**, **Add to service** and **Show now** each work.
- [ ] **Close**.

### Sync and following **(hardware or account)**
- [ ] Churchfront Tracks on the network:
  - [ ] **Slides follow the tracks**: the key and BPM show.
  - [ ] **Services follow Churchfront Tracks' setlists**.
  - [ ] Unused synced services can be removed.
- [ ] **Follow the guide track** (audio interface): input, channel, and when slides come up.
- [ ] **Sections from MIDI**: input, channel, and the note or program number for each section.
- [ ] **Follow ProPresenter** (ProPresenter's network API turned on): the slides follow along.
- [ ] Churchfront Cues: **Follow Churchfront Cues**, **Start now**, **Stop**, **Set as next**, **GO**.

### Settings (⌘,)
- [ ] **Audio**:
  - [ ] The output device.
  - [ ] **Follow the guide track**.
  - [ ] **Record and stream** input.
  - [ ] **Follow the singer**: input, channel, and at which word.
- [ ] **Automation and Control**:
  - [ ] MIDI in and the **MIDI note map**: **Reset to the default numbers**, **Answer these notes**, Channel.
  - [ ] Network control: **RossTalk**, **TCP text**, **UDP text**, **OSC**, **HTTP and phone remote**, **Presentation API…** (each with a port).
  - [ ] **Remote password**.
  - [ ] The **Phone remote** link opens and controls slides from a phone.
  - [ ] **Triggers**:
    - [ ] **Add trigger** (MIDI note, CC, program change, RossTalk, text line, OSC).
    - [ ] **Learn** catches the next signal.
    - [ ] The trash removes a trigger.
- [ ] **Connections**:
  - [ ] **Add to Claude** (Claude app) and **Show the file**.
  - [ ] OpenAI key **(account)**: **Connect**, **Remove key**, **Image model**.
  - [ ] Claude API key **(account)**: **Connect**, **Remove key**, the model, **Save**.
- [ ] **Library and Backups**:
  - [ ] **Move Library…**.
  - [ ] **Open Another Library…**, then **Relaunch**.
  - [ ] **Back up now**, then **Show backups in Finder**. A new backup is there.
  - [ ] **Restore…**, which asks first. Do this only in the test library.
  - [ ] Missing media: **Check again**, **Locate…**, **Move to media folder…**.
- [ ] **General**:
  - [ ] Service times: **Add a service time**, and remove one.
  - [ ] Default transitions.
  - [ ] Logo **Choose / Remove**.
  - [ ] Planning Center **(account)**: **Save and test**, **Test**.
  - [ ] PraiseCharts **(account)**: **Save**, **Sign in**, **Test**, **Sign out**.
  - [ ] **License (Apache 2.0)** and **Notices** open.
- [ ] **Looks and Themes**: **Open Looks, Themes and Stage**.
- [ ] **Macros**:
  - [ ] Search, **+**, **−**, duplicate.
  - [ ] Name, Color, **Run it now**, Icon, **A moment of the service**.
  - [ ] Steps: up, down, remove.
  - [ ] Every **Add action** item:
    - [ ] Slides and items: next and previous slide, next and previous item, go to group, trigger an item.
    - [ ] Clears.
    - [ ] Look, stage layout, prop.
    - [ ] Messages and stage messages.
    - [ ] Timers.
    - [ ] Media: play, pause, resume.
    - [ ] Run macro, wait.
    - [ ] Sends **(hardware)**: MIDI, RossTalk, OSC, Lightkey, TCP, UDP, HTTP.
- [ ] **Timers / Messages / Overlays**:
  - [ ] Timer kinds:
    - [ ] Countdown.
    - [ ] To a time.
    - [ ] Elapsed.
    - [ ] To the next service.
  - [ ] **Keep counting past zero**.
  - [ ] Cues.
  - [ ] A message template and **Bar color**.
  - [ ] An overlay with **Clears itself after**.

### Sharing the library with Windows
- [ ] Open the same library on the Mac and on Windows. A presentation made on one shows on the other, and nothing the Mac made goes missing after Windows edits it.

## Windows app

### First start
- [ ] The app opens and shows the **JESUS NATIONS SCREENS** title bar, with the **Service**, **Library** and **Controls** tabs.
- [ ] The **PROGRAM** monitor above the slides says "Clear", the **NEXT** monitor beside it is empty, the **NEXT** and **NOTES** boxes on the right are empty, and the timers area says "No timers yet."

### Screens
- [ ] **Set up screens…** opens "Set up screens".
  - [ ] **Identify displays** puts a number on each monitor.
  - [ ] **Add audience screen** and **Add stage screen** each add a row. **Remove** takes it away again.
  - [ ] Each screen's **Type** list offers None, each monitor, **Window (to try things)**, **NDI** and **NDI with transparency (lower thirds)**.
  - [ ] **Done** keeps the changes. **Cancel** throws them away (open the window again to check).
- [ ] With one screen set to **Window (to try things)**, **Screens on** opens that window. Pressing it again, or **F12**, closes it.

### Library tab
- [ ] **New…** makes a presentation. It shows in the list and opens.
- [ ] **Edit words…** changes the slide words. The slide thumbnails update after you save.
- [ ] **Delete** asks first, then moves the presentation to the library's Trash folder and takes it out of every service.
- [ ] **Add to service** puts the selected presentation into the Service tab.
- [ ] **Import…**:
  - [ ] A text song becomes one slide per paragraph.
  - [ ] A PDF becomes one picture slide per page.
  - [ ] A Keynote file brings its slides in.
  - [ ] A PowerPoint file brings its slides in.
  - [ ] A ProPresenter (.pro or older) file brings its slides in.
  - [ ] Pictures each become a slide.
- [ ] **Pictures folder…** turns a whole folder of pictures into one presentation, in name order.
- [ ] **Bible…** opens the Bible window (see Bible below).
- [ ] **Planning Center…** opens the Planning Center window (see below).

### Service tab
- [ ] **+** adds an item. **↑** and **↓** move the selected item. **Remove** takes it out.
- [ ] **Add media…** adds a picture, video or audio file as an item.
- [ ] **Add camera…** **(hardware)** lists connected cameras. With none, it says "No camera is connected." A chosen camera shows a moving picture when it goes live.
- [ ] **Add NDI…** **(hardware)** lists NDI sources on the network. With none, it says "No NDI sources found on the network." A chosen source shows a moving picture when it goes live.
- [ ] **Bible…** works here too.
- [ ] Clicking a slide puts it on the **PROGRAM** monitor (its tally turns red and the tile shows "ON AIR") and on the screen window. The **NEXT** monitor and the **NEXT** box show the next slide. **NOTES** shows that slide's notes.

### Going through a service
- [ ] **Next ▶**, **Right arrow**, **Space** and **Page Down** each go to the next slide. At the end of an item, they go on to the next item.
- [ ] **◀ Previous**, **Left arrow** and **Page Up** each go back one slide.
- [ ] Under CLEAR:
  - [ ] **All** (or **F1**) clears everything.
  - [ ] **Slide** (or **F2**) clears the words but keeps the background.
  - [ ] **Media** (or **F3**) clears the background but keeps the words.
  - [ ] **Logo** (or **F4**) shows the logo.
- [ ] Each transition plays smoothly. A video background plays, and keeps playing when you change slides.

### Bible (Ctrl+B)
- [ ] **Ctrl+B** opens the Bible window.
- [ ] Typing "John 3:16" shows the verse in the preview. "Psalm 23" shows the whole psalm across several slides.
- [ ] Ticking **Verse numbers** on and off changes the preview.
- [ ] **Make slides** saves a presentation in the Library.
- [ ] **Add to service** puts it in the Service tab.
- [ ] **Show now** puts the first verse live straight away.
- [ ] A reference that doesn't exist (for example "Hezekiah 1:1") shows a clear message and doesn't crash the app.

### Set up show (timers, macros, messages, overlays, looks)
- [ ] **Set up show…** opens a window with tabs: Timers, Macros, Messages, Overlays and Looks.
- [ ] In each tab, check these buttons:
  - [ ] **New** adds an entry.
  - [ ] **Delete** removes it.
  - [ ] **Done** saves.
  - [ ] **Cancel** throws changes away.
- [ ] **Timers**:
  - [ ] A new countdown shows on the main window under TIMERS.
  - [ ] **Start** runs it.
  - [ ] **Reset** sets it back.
- [ ] **Macros**:
  - [ ] Type steps as you'd say them (for example "clear", "look Stream"), then press **Add**. **Remove step**, **↑** and **↓** edit the list.
  - [ ] **Run it now** does the steps.
  - [ ] **Add a send to other gear…** adds a network or MIDI send.
- [ ] **Messages**:
  - [ ] A message with `{time}` or `{timer:Name}` fills in live when shown.
- [ ] **Overlays**:
  - [ ] An overlay's button shows up on the Controls tab and puts the overlay up and down.
- [ ] **Looks**:
  - [ ] Each look sets what every screen shows. Picking it under LOOK on the Controls tab changes the screens.

### Controls tab
- [ ] **LOOK** list: picking a look changes the screens.
- [ ] **MACROS**: each macro button runs its macro.
- [ ] **OVERLAYS**: each toggle puts its overlay up, and takes it down when pressed again.
- [ ] **MESSAGE**:
  - [ ] Pick a message, type the words.
  - [ ] **Show** puts it on screen.
  - [ ] **Hide** takes it off.
- [ ] **MUSIC** (playlists made on the Mac):
  - [ ] A playlist button starts it, and the "Now playing" name updates.
  - [ ] **Pause** becomes **Resume** and back.
  - [ ] **Next track** skips.
  - [ ] **Stop** stops.
- [ ] **STAGE MESSAGE**: type a message and **Send**. It shows only on stage screens.

### Network…
- [ ] **Let other computers on this network use these** switches the web remote on. The **Web remote address** opens in a phone browser on the same Wi-Fi, and the phone can change slides.
- [ ] Setting a **Remote password** makes the phone ask for it.
- [ ] Filling in **Only these addresses or names** keeps out a computer that isn't listed.
- [ ] **Recent commands** lists what the phone sent.
- [ ] MIDI **(hardware)**:
  - [ ] **Look for MIDI devices again** finds a plugged-in device.
  - [ ] With **Listen to MIDI** on, notes show under **MIDI received**.
  - [ ] With **MIDI note map on channel** set, notes change slides.
- [ ] **Done** closes the window, and the settings are still there when you open it again.

### Planning Center **(account)**
- [ ] Enter **Application ID** and **Secret**, then press **Connect**. The **Service type** list fills.
- [ ] Pick a service type, then a **Plan**, then press **Make the service**. A service appears with the plan's songs and items.
- [ ] Close and reopen the app. Planning Center stays connected without typing the secret again.
- [ ] **Forget** removes the saved sign-in.
- [ ] A wrong secret shows a clear message.

### Claude **(account: the Claude desktop app)**
- [ ] **Set up Claude…** explains what it does, then adds this app to the Claude desktop app's settings. It then says to quit and reopen Claude.
- [ ] In the Claude desktop app, ask "make slides for John 3:16 and add them to the service". The slides appear in this app.
- [ ] Ask Claude to delete a test presentation. This app shows a "Claude asks" Yes/No box first, and **No** keeps the presentation.

### Library shared with the Mac
- [ ] Open the same library folder on the Mac and on Windows (for example on a shared drive). A presentation made on one shows on the other with the same words, order and colors.
- [ ] Editing on Windows doesn't lose anything the Mac made, such as stage layouts or canvases. Open it on the Mac afterwards to check.

### Closing
- [ ] Closing the main window closes every screen window and stops any NDI output.
- [ ] Opening the app again shows the same library, services and settings.
