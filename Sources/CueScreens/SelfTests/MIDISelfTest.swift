// Development self-tests: compiled into debug builds only, never into a release.
#if DEBUG
import Foundation
import CoreMIDI

/// MIDI in and out through CoreMIDI itself, on a Mac with no MIDI gear: the test makes its own virtual source
/// and destination (gone when the app quits, seen by nothing else that isn't listening to every source), so the
/// app's listener connects to the source as it would to a keyboard or a show controller. A note mapped to Next
/// moves the live slide, a controller mapped to Clear all clears it, the note map's Clear all note clears it,
/// Learn catches a program change, and a slide's MIDI send arrives at the destination. Part of the main suite.
@MainActor
enum MIDISelfTest {
    final class Heard: @unchecked Sendable {
        private let lock = NSLock()
        private var words: [UInt32] = []
        func add(_ w: UInt32) { lock.lock(); words.append(w); lock.unlock() }
        var all: [UInt32] { lock.lock(); defer { lock.unlock() }; return words }
    }

    static func run(_ check: (String, Bool) -> Void) async {
        let store = Store.shared, live = Live.shared, midi = MIDIService.shared
        let name = "JNS Test \(ProcessInfo.processInfo.processIdentifier)"
        var client = MIDIClientRef()
        guard MIDIClientCreateWithBlock("JNS MIDI test" as CFString, &client, nil) == noErr else {
            check("midi.coreMIDI", false); return
        }
        defer { MIDIClientDispose(client) }
        var source = MIDIEndpointRef()
        check("midi.virtualSource", MIDISourceCreateWithProtocol(client, (name + " Out") as CFString, ._1_0, &source) == noErr)
        let heard = Heard()
        var dest = MIDIEndpointRef()
        let read: MIDIReceiveBlock = { list, _ in
            for p in list.unsafeSequence() { for w in MIDIEventPacket.WordCollection(p) { heard.add(w) } }
        }
        check("midi.virtualDestination", MIDIDestinationCreateWithProtocol(client, (name + " In") as CFString, ._1_0, &dest, read) == noErr)

        func send(_ status: UInt8, _ d1: UInt8, _ d2: UInt8) async {
            var list = MIDIEventList()
            var packet = MIDIEventListInit(&list, ._1_0)
            let word = UInt32(0x2) << 28 | UInt32(status) << 16 | UInt32(d1) << 8 | UInt32(d2)
            withUnsafePointer(to: word) { w in packet = MIDIEventListAdd(&list, MemoryLayout<MIDIEventList>.size, packet, 0, 1, w) }
            MIDIReceivedEventList(source, &list)
            try? await Task.sleep(nanoseconds: 400_000_000)
        }

        // Listening to every source, as a new library does, picks up the new one.
        let before = store.show.control
        store.editShow { $0.control.midiEnabled = true; $0.control.midiSources = []; $0.control.midiMap.enabled = false }
        midi.start()
        for _ in 0..<20 where !midi.connectedNames.contains(where: { $0.contains(name) }) {
            try? await Task.sleep(nanoseconds: 250_000_000)
        }
        check("midi.listensToNewSource", midi.connectedNames.contains { $0.contains(name) })
        check("midi.seesNewDestination", midi.destinationNames.contains { $0.contains(name) })

        // A song up, and two mappings: note 60 on channel 1 is Next, CC 20 on any channel is Clear all.
        let song = Presentation(name: "MIDI Test Song", kind: .song, groups: [SlideGroup(name: "V", color: .white, slides: [.text("one"), .text("two"), .text("three")])])
        store.update(song)
        let mappings = [ControlMapping(trigger: .midiNote(channel: 1, note: 60), action: .next),
                        ControlMapping(trigger: .midiCC(channel: nil, cc: 20, value: nil), action: .clearAll)]
        store.editShow { $0.mappings += mappings }
        live.perform(.triggerSlide(presentation: song.id, index: 0), source: "test")
        await send(0x90, 60, 100)
        check("midi.noteRunsNext", live.slide?.presentationID == song.id && live.slide?.index == 1)
        check("midi.recentShowsNote", midi.recent.last?.contains("Note on  ch 1  note 60") == true)
        await send(0x90, 60, 0)                       // a note on with no velocity is a note off: nothing happens
        check("midi.noteOffIgnored", live.slide?.index == 1)
        await send(0x91, 60, 100)                     // channel 2: not the mapping's channel
        check("midi.otherChannelIgnored", live.slide?.index == 1)
        await send(0xB5, 20, 127)
        check("midi.ccRunsClearAll", live.slide == nil)

        // The note map: off, its Clear all note does nothing; on, on its channel, it clears.
        live.perform(.triggerSlide(presentation: song.id, index: 2), source: "test")
        let clearAll = store.show.control.midiMap.note(.clearAll) ?? 100
        await send(0x91, UInt8(clearAll), 100)
        check("midi.mapOffDoesNothing", live.slide?.index == 2)
        store.editShow { $0.control.midiMap.enabled = true; $0.control.midiMap.channel = 2 }
        await send(0x91, UInt8(clearAll), 100)
        check("midi.mapClearAll", live.slide == nil)

        // Learn takes the next message instead of acting on it.
        var learned: ControlTrigger?
        midi.learn = { learned = $0 }
        await send(0xC3, 7, 0)
        check("midi.learnProgram", learned == .midiProgram(channel: 4, program: 7))
        check("midi.learnClears", midi.learn == nil)

        // MIDI out: a send from a slide or macro reaches the named destination.
        live.perform(.sendMIDI(port: name + " In", kind: .noteOn, channel: 3, number: 64, value: 90), source: "test")
        try? await Task.sleep(nanoseconds: 600_000_000)
        check("midi.sendReachesDestination", heard.all.contains { ($0 >> 16) & 0xFF == 0x92 && ($0 >> 8) & 0x7F == 64 && $0 & 0x7F == 90 })

        // Put things back for the checks that follow.
        store.editShow { s in
            s.mappings.removeAll { m in mappings.contains { $0.id == m.id } }
            s.control = before
        }
        MIDIEndpointDispose(source)
        MIDIEndpointDispose(dest)
    }
}
#endif
