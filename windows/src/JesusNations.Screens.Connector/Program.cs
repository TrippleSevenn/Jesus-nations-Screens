// The Claude connector for Jesus Nations Screens on Windows (named "jesus-nations-screens" in Claude).
//
// Claude starts this over stdio (MCP, newline-delimited JSON-RPC 2.0). It forwards every tool call to the running
// app through the local bridge described in %APPDATA%\Jesus Nations Screens\bridge.json, opening the app first when
// it isn't running. Standard output carries only MCP messages; anything else goes to standard error.
using System.Diagnostics;
using System.Text;
using JesusNations.Screens.Core;

var stdin = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
var stdout = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { NewLine = "\n" };

void Log(string s) => Console.Error.WriteLine("jesus-nations-screens connector: " + s);

BridgeClient? Connect()
{
    var client = new BridgeClient(BridgeInfo.DefaultFile);
    if (client.Read() && client.Ping()) return client;

    // The app sits next to this connector in the folder it was installed to.
    var app = Path.Combine(AppContext.BaseDirectory, "JesusNationsScreens.exe");
    if (!File.Exists(app))
    {
        Log("Jesus Nations Screens is not running, and JesusNationsScreens.exe is not next to the connector.");
        return null;
    }
    Log("opening Jesus Nations Screens");
    try { Process.Start(new ProcessStartInfo(app) { UseShellExecute = true, WorkingDirectory = AppContext.BaseDirectory }); }
    catch (Exception e) { Log("could not open it: " + e.Message); return null; }
    for (var i = 0; i < 60; i++)
    {
        Thread.Sleep(500);
        if (client.Read() && client.Ping()) return client;
    }
    Log("Jesus Nations Screens did not answer within 30 seconds (it may be asking something on screen).");
    return null;
}

new McpServer(Connect).Run(stdin, stdout);
