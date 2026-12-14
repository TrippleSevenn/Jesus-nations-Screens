using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using JesusNations.Screens.Core;
using Xunit;

namespace JesusNations.Screens.Core.Tests;

/// Sends to other gear from slides and macros, and MIDI coming in, as the Mac stores and runs them.
public class OutboundTests
{
    static readonly Guid Hymn = Guid.Parse("BBBBBBBB-0000-4000-8000-000000000001");

    sealed class FakeMidi : IMidiOut
    {
        public List<(string, byte, byte, byte)> Sent { get; } = new();
        public IReadOnlyList<string> Destinations { get; init; } = new[] { "Lights", "Keys" };
        public void Send(string d, byte s, byte a, byte b) => Sent.Add((d, s, a, b));
    }

    static LiveAction Step(string macJson) => LiveAction.From(JsonNode.Parse(macJson))!;

    [Fact]
    public void MidiGoesToTheNamedPortOrEveryPortButNeverAGuess()
    {
        var midi = new FakeMidi();
        var logs = new List<string>();
        var o = new Outbound { Midi = midi, Log = logs.Add };
        o.Send(Step("""{"sendMIDI":{"channel":3,"kind":"noteOn","number":60,"port":"lights","value":127}}"""));
        Assert.Equal(("Lights", (byte)0x92, (byte)60, (byte)127), Assert.Single(midi.Sent));
        o.Send(Step("""{"sendMIDI":{"channel":1,"kind":"programChange","number":5,"port":"","value":99}}"""));
        Assert.Equal(new[] { ("Lights", (byte)0xC0, (byte)5, (byte)0), ("Keys", (byte)0xC0, (byte)5, (byte)0) }, midi.Sent.Skip(1));
        o.Send(Step("""{"sendMIDI":{"channel":1,"kind":"controlChange","number":7,"port":"Drums","value":64}}"""));
        Assert.Equal(3, midi.Sent.Count);
        Assert.Contains("no destination named \"Drums\"", logs.Single());
        Assert.Equal(((byte)0x8F, (byte)127, (byte)0), Outbound.MidiBytes("noteOff", 99, 300, -4));   // kept in range
    }

    [Fact]
    public async Task TcpRossTalkUdpAndOscArriveAsTheMacSendsThem()
    {
        var o = new Outbound();
        var tcp = new TcpListener(IPAddress.Loopback, 0);
        tcp.Start();
        var port = ((IPEndPoint)tcp.LocalEndpoint).Port;
        async Task<string> Receive(Task send)
        {
            using var c = await tcp.AcceptTcpClientAsync();
            await send;
            return await new StreamReader(c.GetStream()).ReadToEndAsync();
        }
        Assert.Equal("go\r\n", await Receive(o.Send(Step($$$"""{"sendTCP":{"host":"127.0.0.1","port":{{{port}}},"text":"go"}}"""))));
        Assert.Equal("GPI 1\r\n", await Receive(o.Send(Step($$$"""{"sendRossTalk":{"command":"GPI 1","host":"127.0.0.1","port":{{{port}}}}}"""))));
        tcp.Stop();

        using var udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var uport = ((IPEndPoint)udp.Client.LocalEndPoint!).Port;
        await o.Send(Step($$$"""{"sendUDP":{"host":"127.0.0.1","port":{{{uport}}},"text":"cue 4"}}"""));
        Assert.Equal("cue 4", Encoding.UTF8.GetString((await udp.ReceiveAsync()).Buffer));
        await o.Send(Step($$$"""{"sendOSC":{"address":"/cue/go","args":["3","0.5","Walk in"],"host":"127.0.0.1","port":{{{uport}}}}}"""));
        var m = Assert.Single(OscMessage.Decode((await udp.ReceiveAsync()).Buffer));
        Assert.Equal("/cue/go", m.Address);
        Assert.Equal(new object[] { 3.0, 0.5, "Walk in" }, m.Args);
    }

    [Fact]
    public async Task HttpSendsItsBodyAndBadAddressesAreLogged()
    {
        var logs = new List<string>();
        var o = new Outbound { Log = logs.Add };
        var tcp = new TcpListener(IPAddress.Loopback, 0);
        tcp.Start();
        var port = ((IPEndPoint)tcp.LocalEndpoint).Port;
        var send = o.Send(Step($$$"""{"http":{"body":"{\"a\":1}","method":"post","url":"http:\/\/127.0.0.1:{{{port}}}\/hook"}}"""));
        using (var c = await tcp.AcceptTcpClientAsync())
        {
            var s = c.GetStream();
            var buf = new byte[4096];
            var text = "";
            while (!text.Contains("{\"a\":1}")) text += Encoding.UTF8.GetString(buf, 0, await s.ReadAsync(buf));
            Assert.StartsWith("POST /hook HTTP/1.1", text);
            Assert.Contains("application/json", text);
            await s.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 500 Oops\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"));
            await send;
        }
        tcp.Stop();
        Assert.Contains("status 500", Assert.Single(logs));

        await o.Send(Step("""{"http":{"body":"","method":"GET","url":"ftp:\/\/nope"}}"""));
        await o.Send(Step("""{"sendTCP":{"host":" ","port":9000,"text":"x"}}"""));
        await o.Send(Step("""{"sendUDP":{"host":"192.0.2.1","port":0,"text":"x"}}"""));
        Assert.Equal(4, logs.Count);
        Assert.All(logs.Skip(1), l => Assert.Contains("not a valid address", l));
    }

    [Fact]
    public void LiveRunsSendsInMacros()
    {
        using var t = new TempLibrary();
        var lib = Library.Open(t.Root);
        var live = new Live(lib);
        var midi = new FakeMidi();
        live.Outbound.Midi = midi;
        Assert.True(live.Perform(Step("""{"sendMIDI":{"channel":1,"kind":"noteOn","number":1,"port":"Keys","value":1}}""")));
        Assert.Equal("Keys", Assert.Single(midi.Sent).Item1);
    }

    [Fact]
    public void MidiMessagesReadAsTheMacReadsThem()
    {
        Assert.Equal(new MidiMessage("noteOn", 2, 100, 64), MidiMessage.From(0x91, 100, 64));
        Assert.Null(MidiMessage.From(0x91, 100, 0)!.Trigger);                     // velocity zero is a note off
        Assert.Equal("MIDI CC 7=0 ch 16", MidiMessage.From(0xBF, 7, 0)!.Trigger!.Title);
        Assert.Equal("Program  ch 1  program 5", MidiMessage.From(0xC0, 5, 0)!.Text);
        Assert.Null(MidiMessage.From(0xF8, 0, 0));                                // clock and other system messages
    }

    [Fact]
    public void TheNoteMapRunsItsFunctionsAndTheMappingsTheRest()
    {
        using var t = new TempLibrary();
        var lib = Library.Open(t.Root);
        var live = new Live(lib) { Delay = _ => Task.FromCanceled(new CancellationToken(true)) };
        var hub = new ControlHub(lib, live);
        var map = lib.Show.Control.MidiMap;
        Assert.False(map.Enabled);                                               // off until turned on
        Assert.Equal(119, map.Note("triggerSlide"));

        live.Fire(lib.Presentation(Hymn)!, 0);
        hub.HandleMidi(new MidiMessage("noteOn", 2, 100, 127), "Pad");
        Assert.NotNull(live.Slide);                                              // map off: nothing
        map.Enabled = true;
        hub.HandleMidi(new MidiMessage("noteOn", 1, 100, 127), "Pad");
        Assert.NotNull(live.Slide);                                              // another channel
        hub.HandleMidi(new MidiMessage("noteOn", 2, 100, 127), "Pad");
        Assert.Null(live.Slide);                                                 // Clear all

        // Select playlist 1 (the newest), item 2 (the hymn, after its header), then slide 1.
        hub.HandleMidi(new MidiMessage("noteOn", 2, 117, 1), "Pad");
        hub.HandleMidi(new MidiMessage("noteOn", 2, 118, 2), "Pad");
        hub.HandleMidi(new MidiMessage("noteOn", 2, 119, 1), "Pad");
        Assert.Equal(Hymn, live.Presentation?.Id);
        Assert.Equal(1, live.ItemIndex);
        Assert.Equal(0, live.Index);

        // Notes the map doesn't own go to the mappings.
        lib.Show.Json["mappings"]!.AsArray().Add(JsonNode.Parse("""
            {"action":{"clearAll":{}},"enabled":true,"id":"CCCCCCCC-0000-4000-8000-000000000009","trigger":{"midiNote":{"channel":1,"note":36}}}
            """));
        hub.HandleMidi(new MidiMessage("noteOn", 1, 36, 90), "Pad");
        Assert.Null(live.Slide);
        Assert.Equal(("MIDI Pad", true), (hub.Recent[^1].Source, hub.Recent[^1].Ok));
        Assert.Contains("Note on  ch 1  note 36  vel 90  (Pad)", hub.RecentMidi);

        // Learning a trigger takes the next message instead of acting on it; a controller's release is skipped.
        ControlTrigger? learned = null;
        hub.Learn = tr => learned = tr;
        hub.HandleMidi(new MidiMessage("controlChange", 1, 20, 0), "Pad");
        Assert.Null(learned);
        hub.HandleMidi(new MidiMessage("controlChange", 1, 20, 127), "Pad");
        Assert.True(ControlTrigger.MidiCc(1, 20, 127).Matches(learned!));
        Assert.Null(hub.Learn);
    }
}
