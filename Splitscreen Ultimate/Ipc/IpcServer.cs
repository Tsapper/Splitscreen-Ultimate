using System;
using System.Net;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Splitscreen_Ultimate.Sessions;

namespace Splitscreen_Ultimate.Ipc;

public sealed class IpcServer : IDisposable
{
    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource cancellation = new();
    public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;
    public IpcServer(SessionInputGate inputGate, Func<IpcPeer, JsonObject, Task> received, Action<IpcPeer> closed) {
        Task Dispatch(IpcPeer peer, JsonObject message)
        {
            if (peer.Player == null || message["type"]?.GetValue<string>() != "input")
                return received(peer, message);
            if (message.ContainsKey("playTime")) message["relayTime"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            inputGate.Forward(peer, message);
            return Task.CompletedTask;
        }

        listener.Start();
        _ = Task.Run(async () => {
            try { while (!cancellation.IsCancellationRequested) {
                var client = await listener.AcceptTcpClientAsync(cancellation.Token);
                new IpcPeer(client).Start(Dispatch, closed, cancellation.Token);
            } } catch (OperationCanceledException) { }
        });
    }
    public void Dispose() { cancellation.Cancel(); listener.Stop(); }
}
