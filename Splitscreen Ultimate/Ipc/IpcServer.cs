using System;
using System.Net;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Splitscreen_Ultimate.Ipc;

public sealed class IpcServer : IDisposable
{
    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource cancellation = new();
    public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;
    public IpcServer(Func<IpcPeer, JsonObject, Task> received, Action<IpcPeer> closed) {
        listener.Start();
        _ = Task.Run(async () => {
            try { while (!cancellation.IsCancellationRequested) {
                var client = await listener.AcceptTcpClientAsync(cancellation.Token);
                _ = new IpcPeer(client).Run(received, closed, cancellation.Token);
            } } catch (OperationCanceledException) { }
        });
    }
    public void Dispose() { cancellation.Cancel(); listener.Stop(); }
}
