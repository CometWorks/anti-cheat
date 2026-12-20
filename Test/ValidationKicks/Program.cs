using HarmonyLib;
using Sandbox.Engine.Multiplayer;
using Shared.Patches;

static void Check(bool condition, string message)
{
    if (!condition)
        throw new Exception(message);
    Console.WriteLine("PASS " + message);
}

Environment.SetEnvironmentVariable("CLUSTER_GATEWAY_REGISTRY", null);
Environment.SetEnvironmentVariable("CLUSTER_NODE_ID", null);
Environment.SetEnvironmentVariable("CLUSTER_ADMIN_TOKEN", null);
new Harmony("AntiCheat.ValidationKicks").CreateClassProcessor(typeof(ValidationEnforcementPatch)).Patch();
var game = MyMultiplayer.Static;
const string cockpit = "Kick, Controlled MyCockpit.SyncHeadOffsetToServer";
const string store = "Kick, Access MyStoreBlock.GetStoreItems";
const string light = "Kick, Access <IntensitySync>k__BackingField";
const string enabled = "Kick, Ownership m_enabled";

foreach (var failure in new[] { cockpit, cockpit, cockpit, store, store, light })
    game.ValidationFailed(2, true, failure);
Check(game.Rejected == 6 && game.Kicks.Count == 0, "automatic requests are still rejected without triggering a kick");

game.ValidationFailed(2, true, light);
game.ValidationFailed(2, true, store);
Check(game.Kicks.Count == 0, "a store query cannot supply the third strike");
game.ValidationFailed(2, true, enabled);
game.ValidationFailed(2, true, enabled);
Check(game.Kicks.SequenceEqual([2UL]), "the two lighting failures and ownership failure still kick exactly once");

game.ValidationFailed(3, true, "Kick, Ownership MyCockpit.SyncHeadOffsetToServer");
game.ValidationFailed(3, true, "Kick, Access MyStoreBlock.BuyItem");
game.ValidationFailed(3, false, "Access MyStoreBlock.GetStoreItems");
Check(game.Kicks.Count == 1, "non-punitive failures stay non-punitive");
game.ValidationFailed(3, true, "Kick, Access MyStoreBlock.GetStoreItemsExtra");
Check(game.Kicks.SequenceEqual([2UL, 3UL]), "other rights, purchases and similar names count normally");
