namespace Sandbox
{
    public sealed class MySandboxGame
    {
        public static MySandboxGame Static { get; } = new();
        private readonly System.Collections.Concurrent.BlockingCollection<Action> callbacks = new();
        public void Invoke(Action action, string name) => callbacks.Add(action);

        public void RunCallback()
        {
            if (!callbacks.TryTake(out var action, TimeSpan.FromSeconds(8)))
                throw new TimeoutException("Missing game thread callback");
            action();
        }
    }
}

// The game records a refused event before AntiCheat's real Harmony postfix runs.
namespace Sandbox.Engine.Multiplayer
{
    public sealed class MyMultiplayerServerBase
    {
        public int Rejected;
        public List<ulong> Kicks = new();

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        public void ValidationFailed(ulong clientId, bool kick, string additionalInfo) => Rejected++;

        public void KickClient(ulong id) => Kicks.Add(id);
    }

    public static class MyMultiplayer
    {
        public static MyMultiplayerServerBase Static { get; } = new();
    }
}

namespace Sandbox.Game.Multiplayer
{
    public static class Sync
    {
        public const ulong ServerId = 1;
        public static ClientCollection Clients { get; } = new();
    }

    public sealed class ClientCollection
    {
        private readonly Dictionary<ulong, object> sessions = new();
        public void Connect(ulong id) => sessions[id] = new object();
        public bool TryGetClient(ulong id, out object client) => sessions.TryGetValue(id, out client);
    }
}

namespace Shared.Plugin
{
    public static class Common
    {
        public static readonly PluginState Plugin = new();
        public static readonly PluginState Config = Plugin;
        public static readonly PluginState Logger = Plugin;
    }

    public sealed class PluginState
    {
        public long Tick;
        public bool Enabled = true;
        public bool KickOnValidationFailure = true;
        public int ValidationFailureWindowSeconds = 30;
        public int ValidationFailuresBeforeKick = 3;
        public void Info(string text, params object[] data) => Console.WriteLine(text, data);
        public int Warnings;
        public void Warning(string text, params object[] data)
        {
            Warnings++;
            Console.WriteLine(text, data);
        }
    }
}
