using System;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Splitscreen_Ultimate.Profiles;
using Splitscreen_Ultimate.Ipc;

namespace Splitscreen_Ultimate.Sessions;

public sealed class PlayerInstance
{
    public PlayerProfile? Profile { get; set; }
    public TaskCompletionSource<bool>? ProfileAccepted { get; set; }
    public long GateAcknowledged { get; set; } = -1;
    public int Slot { get; init; }
    public string Id { get; } = Guid.NewGuid().ToString();
    public string Token { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    public string Route { get; init; } = "";
    public string Request { get; init; } = "";
    public Process? Process { get; set; }
    public IpcPeer? Peer { get; set; }
    public IntPtr Hwnd { get; set; }
    public string? WindowError { get; set; }
    public bool InputActive { get; set; }
    public bool HostWorldReady { get; set; }
    public bool WorldReady => Slot == 1 ? HostWorldReady : Join.Phase == GuestPhase.InWorld;
    public GuestJoin Join { get; } = new();
    public bool ControllerConnected { get; set; }
    public string Status { get; set; } = "Launching";
    public long CreatedAt { get; } = Environment.TickCount64;
    public long StartedAt { get; set; }
    public CancellationTokenSource? Startup { get; set; }
    public long? ClosingSince { get; set; }
}

