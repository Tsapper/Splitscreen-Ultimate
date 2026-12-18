using System.Linq;
using Splitscreen_Ultimate.Sessions;

namespace Splitscreen_Ultimate.UI.Shell;

public partial class MainWindow
{
    private void NotifyPlayerChanges()
    {
        foreach (var player in instances.Values) {
            string state = PlayerStatus(player);
            bool changed = !playerNotifications.TryGetValue(player.Id, out var previous) || previous != state;
            playerNotifications[player.Id] = state;
            if (!changed || player.Process == null && player.Startup == null) continue;
            string name = player.Profile == null ? $"Player {player.Slot}" : $"Player {player.Slot} ({player.Profile.Name})";
            notifications.Show($"{name}: {state}", player.Join.Phase == GuestPhase.Failed || hostingError != null ? Retry : null);
        }
        foreach (string id in playerNotifications.Keys.Where(id => !instances.Values.Any(p => p.Id == id)).ToArray())
            playerNotifications.Remove(id);
        if (launchError != notifiedLaunchError) {
            notifiedLaunchError = launchError;
            if (launchError != null) notifications.Show(launchError);
        }
    }
}
