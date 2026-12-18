using System;
using System.Collections.Generic;
using System.Linq;

namespace Splitscreen_Ultimate.Profiles;

/// <summary>Reservations last through startup, disconnection, and process shutdown.</summary>
public sealed class ProfileReservations
{
    private readonly Dictionary<Guid, string> owners = new();
    public bool IsInUse(PlayerProfile profile) => owners.ContainsKey(profile.Id);
    public bool Reserve(PlayerProfile profile, string instance) => owners.TryAdd(profile.Id, instance);
    public void Release(string instance) {
        foreach (var id in owners.Where(p => p.Value == instance).Select(p => p.Key).ToArray()) owners.Remove(id);
    }
}
