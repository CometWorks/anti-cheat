#if DEDICATED || MAGNETAR
using System;
using System.Collections.Generic;
using Sandbox.Engine.Multiplayer;
using Sandbox.Game.Multiplayer;
using Shared.Plugin;
using VRage.Network;

namespace Shared.Patches;

internal static class ValidationEnforcement
{
    private sealed class FailureWindow
    {
        public int Count;
        public DateTime First;
        public DateTime Last;
    }

    private static readonly Dictionary<ulong, FailureWindow> Failures = new Dictionary<ulong, FailureWindow>();
    private static readonly HashSet<ulong> Kicked = new HashSet<ulong>();
    private static readonly List<ulong> Expired = new List<ulong>();

    // The game also flags routine authority and replication failures as kickable.
    // Only the guard that inspected the request can opt into counting a strike.
    internal static bool Reject(string reason, bool countStrike = false)
    {
        if (MyEventContext.Current.IsLocallyInvoked || MyMultiplayer.Static is not MyMultiplayerServerBase server)
            return false;

        var clientId = MyEventContext.Current.Sender.Value;
        server.ValidationFailed(clientId, countStrike, reason, false);
        if (countStrike)
            RecordStrike(clientId, reason);

        return false;
    }

    private static void RecordStrike(ulong clientId, string reason)
    {
        var config = Common.Config;
        if (config == null || !config.Enabled || !config.KickOnValidationFailure || clientId == 0 || clientId == Sync.ServerId)
            return;

        var now = DateTime.UtcNow;
        var windowSeconds = Math.Max(1, config.ValidationFailureWindowSeconds);
        if (!Failures.TryGetValue(clientId, out var failure) || (now - failure.First).TotalSeconds > windowSeconds)
        {
            failure = new FailureWindow { First = now };
            Failures[clientId] = failure;
        }

        failure.Count++;
        failure.Last = now;

        var threshold = Math.Max(1, config.ValidationFailuresBeforeKick);
        if (failure.Count < threshold || !Kicked.Add(clientId))
            return;

        Common.Logger?.Warning(
            "Kicking {0}: {1} AntiCheat strikes in {2}s. Last: {3}",
            clientId,
            failure.Count,
            windowSeconds,
            reason);
        ServerPlugin.ValidationKick.Send(clientId);
    }

    public static void Update()
    {
        if (Common.Plugin == null || Common.Plugin.Tick % 60 != 0)
            return;

        var config = Common.Config;
        if (config == null)
            return;

        var cutoff = DateTime.UtcNow.AddSeconds(-Math.Max(1, config.ValidationFailureWindowSeconds) * 2);
        Expired.Clear();
        foreach (var item in Failures)
        {
            if (item.Value.Last < cutoff)
                Expired.Add(item.Key);
        }

        foreach (var clientId in Expired)
        {
            Failures.Remove(clientId);
            Kicked.Remove(clientId);
        }
    }
}
#endif
