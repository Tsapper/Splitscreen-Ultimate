using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Threading;
using Splitscreen_Ultimate.Native;
using Splitscreen_Ultimate.Sessions;

namespace Splitscreen_Ultimate.UI.Shell;

public partial class MainWindow
{
    private void SendInputGate(PlayerInstance instance)
    {
        var message = SessionRules.Message("inputGate");
        message["epoch"] = inputEpoch; message["blocked"] = inputSuspended;
        instance.Peer?.Send(message);
    }
    private void SetInputGate(bool blocked)
    {
        if (!inputGate.Set(blocked)) return;
        Record($"Input gate {inputEpoch}: {(blocked ? "suspended" : "resumed")}");
        foreach (var instance in instances.Values) SendInputGate(instance);
        ApplyNativeLayout();
    }
    private async Task WaitForInputGate()
    {
        long epoch = inputEpoch;
        long deadline = Environment.TickCount64 + 10000;
        while (!stopping && inputEpoch == epoch && instances.Values.Any(i => i.Peer != null && i.ClosingSince == null && i.GateAcknowledged != epoch)) {
            if (Environment.TickCount64 >= deadline) throw new TimeoutException("Minecraft did not release input. Try joining again.");
            await Task.Delay(20, lifetime.Token);
        }
    }
    private void RestoreMainFocus()
    {
        // Wait for gate acknowledgments/layout before restoring a live enabled main HWND.
        Dispatcher.UIThread.Post(FocusMainGame, DispatcherPriority.Background);
    }

    private void FocusMainGame()
    {
        if (stopping || inputSuspended || menus.Current != null ||
            !instances.TryGetValue(1, out var main) || main.GateAcknowledged != inputEpoch ||
            !WindowEmbedder.BelongsToProcess(main.Hwnd, main.Process?.Id)) return;
        WindowEmbedder.RestoreKeyboardFocus(main.Hwnd, TryGetPlatformHandle()?.Handle ?? IntPtr.Zero);
    }
}
