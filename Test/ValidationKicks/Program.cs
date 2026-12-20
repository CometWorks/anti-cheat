using System.Collections.Concurrent;
using HarmonyLib;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Sandbox;
using Sandbox.Engine.Multiplayer;
using Sandbox.Game.Multiplayer;
using Shared.Patches;
using Shared.Plugin;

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

var builder = WebApplication.CreateSlimBuilder();
builder.WebHost.UseUrls("http://127.0.0.1:0");
builder.Logging.ClearProviders();
await using var gateway = builder.Build();
var requests = new ConcurrentQueue<(string Path, string Auth, string Key, string Body)>();
gateway.MapPost("/admin/v1/clients/{id}/kick", async (HttpRequest request, int id) =>
{
    using var reader = new StreamReader(request.Body);
    requests.Enqueue((request.Path, request.Headers.Authorization, request.Headers["Idempotency-Key"],
        await reader.ReadToEndAsync()));
    return id switch
    {
        4 => Results.Json(new { data = new { state = "Succeeded" } }),
        5 => Results.StatusCode(403),
        6 => Results.Json(new { data = new { state = "Failed" } }),
        _ => Results.Text("malformed")
    };
});
await gateway.StartAsync();
Environment.SetEnvironmentVariable("CLUSTER_GATEWAY_REGISTRY", gateway.Urls.Single());
Environment.SetEnvironmentVariable("CLUSTER_ADMIN_TOKEN", "test-token");
Environment.SetEnvironmentVariable("CLUSTER_NODE_ID", "test-node");

void TriggerKick(ulong id)
{
    Sync.Clients.Connect(id);
    foreach (var failure in new[] { light, enabled, light, enabled })
        game.ValidationFailed(id, true, failure);
}

game.Kicks.Clear();
Sync.Clients.Connect(4);
var warnings = Common.Logger.Warnings;
foreach (var failure in new[] { cockpit, store, cockpit, store })
    game.ValidationFailed(4, true, failure);
game.ValidationFailed(4, true, light);
game.ValidationFailed(4, true, enabled);
Check(Common.Logger.Warnings == warnings && game.Kicks.Count == 0 && requests.IsEmpty,
    "clustered clients keep the same two exclusions");
game.ValidationFailed(4, true, light);
game.ValidationFailed(4, true, enabled);
MySandboxGame.Static.RunCallback();
var kick = requests.Single();
Check(kick.Path == "/admin/v1/clients/4/kick" && kick.Auth == "Bearer test-token"
    && kick.Key.Length > 0 && kick.Body == """{"reconnect":false}""" && game.Kicks.Count == 0,
    "one authenticated punitive gateway kick, no extra local kick");

TriggerKick(5);
Check(game.Kicks.Count == 0, "HTTP fallback waits for the game thread");
MySandboxGame.Static.RunCallback();
Check(game.Kicks.SequenceEqual([5UL]), "HTTP failure falls back locally");

TriggerKick(6);
MySandboxGame.Static.RunCallback();
Check(game.Kicks.SequenceEqual([5UL, 6UL]), "unsuccessful operation in HTTP 200 falls back locally");

TriggerKick(7);
Sync.Clients.Connect(7);
MySandboxGame.Static.RunCallback();
Check(game.Kicks.SequenceEqual([5UL, 6UL]), "a late failure cannot kick a replacement connection");
Check(requests.Count == 4 && requests.Select(r => r.Key).Distinct().Count() == 4,
    "each separate kick has a unique idempotency key and no duplicates");

Environment.SetEnvironmentVariable("CLUSTER_GATEWAY_REGISTRY", null);
TriggerKick(8);
Check(game.Kicks.SequenceEqual([5UL, 6UL, 8UL]), "a missing gateway address preserves local enforcement");
