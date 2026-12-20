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
        public void Warning(string text, params object[] data) => Console.WriteLine(text, data);
    }
}
