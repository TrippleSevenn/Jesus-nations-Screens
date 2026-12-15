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

The Mac list is being added next.

## Windows app

### First start
- [ ] The app opens and shows the **JESUS NATIONS SCREENS** title bar, with the **Service**, **Library** and **Controls** tabs.
- [ ] The **LIVE**, **NEXT** and **NOTES** panels on the right are empty, and the timers area says "No timers yet."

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
- [ ] Clicking a slide puts it on **LIVE** and on the screen window. **NEXT** shows the next slide. **NOTES** shows that slide's notes.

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
