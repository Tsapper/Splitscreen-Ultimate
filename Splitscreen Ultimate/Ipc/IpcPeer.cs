using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Splitscreen_Ultimate.Sessions;

namespace Splitscreen_Ultimate.Ipc;

public sealed class IpcPeer : IDisposable
{
    private readonly TcpClient client;
    private readonly BlockingCollection<string> outgoing = new(512);
    private readonly object sendLock = new();
    public PlayerInstance? Player { get; set; }
    public string CloseReason { get; private set; } = "Peer closed connection";
    public IpcPeer(TcpClient client) { this.client = client; }
    public bool Send(JsonObject message) {
        lock (sendLock) {
            if (outgoing.IsAddingCompleted) return false;
            if (outgoing.TryAdd(message.ToJsonString())) return true;
        }
        Dispose(); return false;
    }

    // A session has at most four game clients. Keep their socket completions off the
    // shared worker pool so a delayed continuation cannot back up all guest input.
    public void Start(Func<IpcPeer, JsonObject, Task> received, Action<IpcPeer> closed, CancellationToken cancellation) {
        new Thread(() => Run(received, closed, cancellation)) { IsBackground = true, Name = "Minecraft IPC reader" }.Start();
    }

    private void Run(Func<IpcPeer, JsonObject, Task> received, Action<IpcPeer> closed, CancellationToken cancellation) {
        try {
            using var stop = cancellation.Register(Dispose);
            client.NoDelay = true;
            client.ReceiveTimeout = 10000;
            var stream = client.GetStream();
            using var reader = new StreamReader(stream, new UTF8Encoding(false), false, 4096, true);
            new Thread(() => Write(stream)) { IsBackground = true, Name = "Minecraft IPC writer" }.Start();
            long previous = 0;
            bool trace = Environment.GetCommandLineArgs().Contains("--smoke-play");
            while (!cancellation.IsCancellationRequested) {
                string? line = ReadBoundedLine(reader); if (line == null) break;
                var message = JsonNode.Parse(line)?.AsObject() ?? throw new IOException("Invalid IPC JSON");
                if (trace && Player?.Slot == 1) {
                    long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                    if (previous != 0 && now - previous >= 200 && message.ContainsKey("playTime"))
                        File.AppendAllText("prototype-session.log", $"SPLITSCREEN_PLAY reader at={now} gap={now - previous} age={now - message["playTime"]!.GetValue<long>()} thread={Environment.CurrentManagedThreadId}{Environment.NewLine}");
                    previous = now;
                }
                bool registering = Player == null;
                received(this, message).GetAwaiter().GetResult();
                if (registering && Player != null) client.ReceiveTimeout = 0;
            }
        }
        catch (Exception e) when (e is IOException or SocketException or OperationCanceledException or System.Text.Json.JsonException or InvalidOperationException or ObjectDisposedException) { CloseReason = e.Message; }
        finally { Dispose(); closed(this); }
    }
    private void Write(NetworkStream stream) {
        try {
            using var writer = new StreamWriter(stream, new UTF8Encoding(false), 4096, true) { AutoFlush = true };
            foreach (var line in outgoing.GetConsumingEnumerable()) writer.WriteLine(line);
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException) {
            Dispose();
        }
    }

    private static string? ReadBoundedLine(StreamReader reader) {
        var text = new StringBuilder();
        int c;
        while ((c = reader.Read()) != -1) {
            if (c == '\n') return text.ToString();
            if (c != '\r') text.Append((char)c);
            if (text.Length > 65536) throw new IOException("IPC frame too large");
        }
        return text.Length == 0 ? null : text.ToString();
    }
    public void Dispose() {
        lock (sendLock) outgoing.CompleteAdding();
        client.Dispose();
    }
}
