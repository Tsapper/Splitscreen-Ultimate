using System;
using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace Splitscreen_Ultimate.Sessions;

public static class SessionRules
{
    public const int ProtocolVersion = 4;
    public static bool MatchesProfileAcknowledgment(PlayerInstance instance, JsonObject message) =>
        instance.Slot > 1 && instance.Process == null && instance.ClosingSince == null && instance.ProfileAccepted is { Task.IsCompleted: false } &&
        message["slot"]?.GetValue<int>() == instance.Slot && message["request"]?.GetValue<string>() == instance.Request &&
        message["profileId"]?.GetValue<string>() == instance.Profile?.Id.ToString();
    public static bool IsCurrentWorld(long incoming, long current, bool active) => active && incoming == current;
    public static Tile[] Layout(int count) => count switch {
        1 => new[] { new Tile(0, 0, 2, 2) },
        2 => new[] { new Tile(0, 0, 1, 2), new Tile(1, 0, 1, 2) },
        3 => new[] { new Tile(0, 0, 1, 2), new Tile(1, 0, 1, 1), new Tile(1, 1, 1, 1) },
        4 => new[] { new Tile(0, 0, 1, 1), new Tile(0, 1, 1, 1), new Tile(1, 0, 1, 1), new Tile(1, 1, 1, 1) },
        _ => throw new ArgumentOutOfRangeException(nameof(count)) };
    public static bool Authenticates(JsonObject hello, string session, PlayerInstance instance) {
        try { return hello["type"]?.GetValue<string>() == "hello" && hello["version"]?.GetValue<int>() == ProtocolVersion &&
            hello["session"]?.GetValue<string>() == session && hello["instance"]?.GetValue<string>() == instance.Id &&
            hello["slot"]?.GetValue<int>() == instance.Slot &&
            CryptographicOperations.FixedTimeEquals(System.Text.Encoding.UTF8.GetBytes(hello["token"]!.GetValue<string>()),
                System.Text.Encoding.UTF8.GetBytes(instance.Token)); }
        catch { return false; }
    }
    public static JsonObject Message(string type) => new() { ["type"] = type };
}
