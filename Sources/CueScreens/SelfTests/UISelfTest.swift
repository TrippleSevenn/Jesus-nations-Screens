// Development self-tests: compiled into debug builds only, never into a release.
#if DEBUG
import AppKit

/// The click-through: CUESCREENS_UITEST=<report.json> on a throwaway library (CUESCREENS_LIBRARY). Runs every
/// command of the menu bar, and in each window and sheet that opens (the main window included, toolbar and all)
/// presses every button, switch, check box and segment it can reach through the app's own accessibility
/// elements, as VoiceOver would, and types into empty fields. Alerts get Cancel (else No, else OK), file pickers
/// are cancelled and menus closed, so nothing is deleted, moved or overwritten. Each step is written to
/// <report>.progress before it runs, so a crash names its control. Writes what it pressed and any fault, then
/// quits. A timer in the common run loop modes drives it, so it keeps going inside modal loops and menus.
@MainActor
final class UISelfTest {
    static var shared: UISelfTest?

    static func runIfAsked() {
        guard let out = ProcessInfo.processInfo.environment["CUESCREENS_UITEST"] else { return }
        let t = UISelfTest(out: out)
        shared = t
        // Something pressed that quits the app still leaves a report, naming what was pressed last.
        NotificationCenter.default.addObserver(forName: NSApplication.willTerminateNotification, object: nil, queue: .main) { _ in
            MainActor.assumeIsolated {
                guard !t.finished else { return }
                t.faults.append("the app quit after: \(t.current)")
                t.finish(quit: false)
            }
        }
        DispatchQueue.main.asyncAfter(deadline: .now() + 4) { MainActor.assumeIsolated { t.start() } }
    }

    private let out: String
    private var timer: Timer?
    private var started = Date()
    private var menuItems: [(NSMenu, NSMenuItem, String)] = []
    private var menuIndex = 0
    private var done: [ObjectIdentifier: Set<String>] = [:]
    private var actions: [ObjectIdentifier: Int] = [:]
    private var seenWindows: [ObjectIdentifier: String] = [:]
    private var log: [String] = [], faults: [String] = []
    private var pressed = 0, idle = 0
    private var trackingMenu: NSMenu?
    private var current = "start"

    private init(out: String) { self.out = out }

    // Never pressed: they quit or relaunch the app, move its library, or open a web page to sign up.
    private static let skip = ["Quit", "Relaunch", "Move Library", "Open Another Library", "Get a key", "Close Window",
                               "Hide", "Minimize", "Zoom", "Enter Full Screen", "Services", "Print", "Bring All to Front"]
    private static let titleBar: Set<String> = ["AXCloseButton", "AXMinimizeButton", "AXZoomButton", "AXFullScreenButton"]
    // Words on buttons that close their window or sheet: pressed after everything else in it.
    private static let closers = ["Done", "Create", "Add", "Save", "OK", "Close", "Cancel"]

    private func start() {
        started = Date()
        func collect(_ menu: NSMenu, _ path: String) {
            for item in menu.items where !item.isSeparatorItem {
                let p = path.isEmpty ? item.title : path + " > " + item.title
                if let sub = item.submenu { collect(sub, p); continue }
                if item.action == nil || Self.skip.contains(where: { item.title.hasPrefix($0) }) { continue }
                menuItems.append((menu, item, p))
            }
        }
        if let main = NSApp.mainMenu { collect(main, "") }
        log.append("menu bar: \(menuItems.count) commands")
        NotificationCenter.default.addObserver(forName: NSMenu.didBeginTrackingNotification, object: nil, queue: nil) { n in
            let menu = n.object as? NSMenu
            MainActor.assumeIsolated { UISelfTest.shared?.trackingMenu = menu }
        }
        let t = Timer(timeInterval: 0.15, repeats: true) { _ in MainActor.assumeIsolated { UISelfTest.shared?.tick() } }
        RunLoop.main.add(t, forMode: .common)
        timer = t
    }

    private func step(_ what: String) {
        current = what
        try? what.write(toFile: out + ".progress", atomically: true, encoding: .utf8)
    }

    private func tick() {
        if Date().timeIntervalSince(started) > 25 * 60 { faults.append("ran out of time at \(current)"); finish(); return }
        // A menu that a press opened: closed again (its commands are the menu bar's, run on their own).
        if let m = trackingMenu {
            trackingMenu = nil
            log.append("\(current): a menu opened (\(m.items.prefix(6).map(\.title).joined(separator: ", "))), closed")
            m.cancelTracking()
            return
        }
        let windows = NSApp.orderedWindows.filter { $0.isVisible && ($0.styleMask.contains(.titled) || $0 is NSPanel) }
        let sheets = NSApp.windows.compactMap(\.attachedSheet).filter(\.isVisible)
        for w in sheets + windows where seenWindows[ObjectIdentifier(w)] == nil {
            seenWindows[ObjectIdentifier(w)] = name(w)
            log.append("opened \(name(w))")
        }
        // Sheets and panels first, then the frontmost window.
        guard let top = sheets.last ?? windows.first(where: { $0 is NSPanel }) ?? windows.first else { nextMenuCommand(); return }

        if let panel = top as? NSSavePanel {
            log.append("\(current): file picker \"\(panel.title)\" cancelled")
            step("cancel file picker"); panel.cancel(nil); return
        }
        if NSStringFromClass(type(of: top)).contains("Alert") {
            let buttons = allViews(top.contentView).compactMap { $0 as? NSButton }.filter { !$0.title.isEmpty }
            let words = allViews(top.contentView).compactMap { ($0 as? NSTextField)?.stringValue }.filter { !$0.isEmpty }
            let pick = ["Cancel", "No", "Don't", "OK"].lazy.compactMap { p in buttons.first { $0.title.hasPrefix(p) } }.first ?? buttons.last
            log.append("\(current): alert \(words.joined(separator: " ").prefix(200)) [\(buttons.map(\.title).joined(separator: " / "))] -> \(pick?.title ?? "none")")
            step("answer alert"); pick?.performClick(nil)
            if pick == nil { top.close() }
            return
        }

        let id = ObjectIdentifier(top)
        actions[id, default: 0] += 1
        if actions[id]! > 900 { faults.append("\(name(top)): more than 900 presses, stopped (a list that keeps growing?)"); leave(top); return }
        if let (key, el) = nextControl(top) {
            idle = 0
            done[id, default: []].insert(key)
            let what = "\(name(top)) > \(key)"
            step(what)
            press(el, key: key)
            pressed += 1
            return
        }
        if idle < 4 { idle += 1; return }   // let the last press settle, in case it added controls
        idle = 0
        leave(top)
    }

    /// A window with nothing left to press: a sheet is ended, another window closed, and the main window moves
    /// on to the next menu bar command.
    private func leave(_ w: NSWindow) {
        log.append("leaving \(name(w)) after \(done[ObjectIdentifier(w)]?.count ?? 0) controls")
        if let parent = w.sheetParent { step("end sheet \(name(w))"); parent.endSheet(w); return }
        if w == mainWindow { nextMenuCommand(); return }
        step("close \(name(w))"); w.close()
    }

    private var mainWindow: NSWindow? { NSApp.windows.first { $0.title == "Jesus Nations Screens" } }

    private func nextMenuCommand() {
        guard menuIndex < menuItems.count else { finish(); return }
        let (menu, item, path) = menuItems[menuIndex]
        menuIndex += 1
        menu.update()
        guard item.isEnabled, let i = menu.items.firstIndex(of: item) else { log.append("menu \(path): disabled"); return }
        step("menu \(path)")
        menu.performActionForItem(at: i)
        pressed += 1
    }

    // MARK: The window's controls, through accessibility

    private func nextControl(_ w: NSWindow) -> (String, NSObject)? {
        let seen = done[ObjectIdentifier(w)] ?? []
        var counts: [String: Int] = [:]
        var found: [(String, NSObject, Int)] = []
        for el in elements(w) {
            guard let role = string(el, "accessibilityRole") else { continue }
            // The title bar's own buttons: closing the operator window quits the app, and the others hide or resize it.
            if let sub = string(el, "accessibilitySubrole"), Self.titleBar.contains(sub) { continue }
            if let b = el as? NSButton, [.closeButton, .miniaturizeButton, .zoomButton].contains(where: { w.standardWindowButton($0) === b }) { continue }
            let label = [string(el, "accessibilityLabel"), string(el, "accessibilityTitle"), string(el, "accessibilityIdentifier")]
                .compactMap { $0 }.first { !$0.isEmpty } ?? ""
            let kind: String
            switch role {
            case "AXButton", "AXDisclosureTriangle": kind = "button"
            case "AXCheckBox", "AXSwitch", "AXToggle": kind = "switch"
            case "AXRadioButton": kind = "choice"
            case "AXTextField", "AXTextArea", "AXSearchField":
                guard (value(el) ?? "").isEmpty else { continue }
                kind = "field"
            default: continue
            }
            if Self.skip.contains(where: { label.hasPrefix($0) }) { continue }
            var key = "\(kind) \"\(label)\""
            counts[key, default: 0] += 1
            if counts[key]! > 1 { key += " #\(counts[key]!)" }
            let rank = Self.closers.firstIndex(of: label) ?? -1
            found.append((key, el, rank))
        }
        return found.filter { !seen.contains($0.0) }.min { $0.2 < $1.2 }.map { ($0.0, $0.1) }
    }

    private func press(_ el: NSObject, key: String) {
        if key.hasPrefix("field") {
            // A Bible reference where one is asked for, so the sheet's buttons have something to work on.
            let hint = (string(el, "accessibilityPlaceholderValue") ?? "") + key
            perform(el, "setAccessibilityFocused:", with: NSNumber(value: true))
            perform(el, "setAccessibilityValue:", with: (hint.contains("John 3:16") ? "John 3:16" : "1") as NSString)
        } else {
            perform(el, "accessibilityPerformPress")
        }
    }

    /// Every accessibility element in the window, its toolbar included, breadth first.
    private func elements(_ w: NSWindow) -> [NSObject] {
        var out: [NSObject] = [], queue: [NSObject] = [w]
        var i = 0
        while i < queue.count && out.count < 4000 {
            let el = queue[i]; i += 1
            out.append(el)
            if let kids = object(el, "accessibilityChildren") as? [Any] {
                queue += kids.compactMap { $0 as? NSObject }.filter { !($0 is NSWindow) }
            }
        }
        return out
    }

    private func object(_ o: NSObject, _ sel: String) -> Any? {
        let s = NSSelectorFromString(sel)
        guard o.responds(to: s) else { return nil }
        return o.perform(s)?.takeUnretainedValue()
    }
    private func string(_ o: NSObject, _ sel: String) -> String? { object(o, sel) as? String }
    private func value(_ o: NSObject) -> String? {
        let v = object(o, "accessibilityValue")
        return v as? String ?? (v as? NSAttributedString)?.string
    }
    private func perform(_ o: NSObject, _ sel: String, with arg: Any? = nil) {
        let s = NSSelectorFromString(sel)
        guard o.responds(to: s) else { return }
        if let arg { _ = o.perform(s, with: arg) } else { _ = o.perform(s) }
    }

    private func allViews(_ v: NSView?) -> [NSView] {
        guard let v else { return [] }
        return [v] + v.subviews.flatMap { allViews($0) }
    }

    private func name(_ w: NSWindow) -> String {
        w.title.isEmpty ? (w.sheetParent != nil ? "sheet on \(w.sheetParent!.title)" : NSStringFromClass(type(of: w))) : w.title
    }

    private var finished = false

    private func finish(quit: Bool = true) {
        guard !finished else { return }
        finished = true
        timer?.invalidate()
        log.append(String(format: "finished in %.0f s", Date().timeIntervalSince(started)))
        var controls: [String: [String]] = [:]
        for (id, keys) in done { controls[seenWindows[id] ?? "window"] = (controls[seenWindows[id] ?? "window"] ?? []) + keys.sorted() }
        let r: [String: Any] = ["pressed": pressed, "windows": seenWindows.count, "menuCommands": menuItems.count,
                                "faults": faults, "log": log, "controls": controls, "ok": faults.isEmpty]
        if let d = try? JSONSerialization.data(withJSONObject: r, options: [.prettyPrinted, .sortedKeys]) {
            try? d.write(to: URL(fileURLWithPath: out))
        }
        Store.shared.saveNow()
        if quit { NSApp.terminate(nil) }
    }
}
#endif
