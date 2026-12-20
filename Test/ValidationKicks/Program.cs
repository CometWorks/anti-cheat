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
using VRage.Network;

static void Check(bool condition, string message)
{
    if (!condition)
        throw new Exception(message);
    Console.WriteLine("PASS " + message);
}

Environment.SetEnvironmentVariable("CLUSTER_GATEWAY_REGISTRY", null);
Environment.SetEnvironmentVariable("CLUSTER_NODE_ID", null);
Environment.SetEnvironmentVariable("CLUSTER_ADMIN_TOKEN", null);
new Harmony("AntiCheat.ValidationKicks").PatchAll(typeof(ValidationEnforcement).Assembly);
var game = MyMultiplayer.Static;

void Strike(ulong id)
{
    MyEventContext.Current = new(new EndpointId(id));
    MyToolBarCollection.OnClearSlotRequest(-1);
}

void ReplayRoutineFailures(ulong id)
{
    MyEventContext.Current = new(new EndpointId(id));
    string[] failures =
    [
        "Kick, Controlled MyCockpit.SyncHeadOffsetToServer",
        "Kick, Access MyStoreBlock.GetStoreItems",
        "Kick, Access <IntensitySync>k__BackingField",
        "Kick, Ownership MyLargeTurretBase.SetTargetPosition",
        "Kick, Ownership m_enabled",
        "Kick, Access MyLargeTurretBase.SetTargetPosition",
        "Kick, Access m_enabled",
        "unrecognized game validation",
        "toolbar clear slot index -1" // Matching text alone cannot supply evidence.
    ];
    var before = game.Rejected;
    foreach (var failure in failures)
        for (var i = 0; i < 3; i++)
            game.ValidationFailed(id, true, failure);

    for (var i = 0; i < 6; i++)
        if (ValidationEnforcement.Reject("invalid floating-item pickup request"))
            throw new Exception("Pickup guard allowed an invalid request");

    MyToolBarCollection.OnClearSlotRequest(81);
    Check(game.Rejected == before + failures.Length * 3 + 7 && MyToolBarCollection.Applied == 0,
        "game refusals, pickup bursts and toolbar limits stay rejected and recorded");
}

ReplayRoutineFailures(2);
Check(game.Kicks.Count == 0, "routine failures alone never kick");
Strike(2);
Strike(3);
Strike(2);
ReplayRoutineFailures(2);
Check(game.Kicks.Count == 0, "routine failures cannot supply a strike, and players count separately");
Strike(2);
Strike(2);
Check(game.Kicks.SequenceEqual([2UL]) && MyToolBarCollection.Applied == 0,
    "three malformed requests still kick once across intervening routine rejections");

Common.Config.KickOnValidationFailure = false;
var rejected = game.Rejected;
for (var i = 0; i < 3; i++)
    Strike(3);
Check(game.Kicks.Count == 1 && game.Rejected == rejected + 3, "disabling kicks leaves the guard active");
Common.Config.KickOnValidationFailure = true;
Common.Config.ValidationFailuresBeforeKick = 1;
Strike(0);
Strike(Sync.ServerId);
MyEventContext.Current = new(new EndpointId(9), IsLocallyInvoked: true);
MyToolBarCollection.OnClearSlotRequest(-1);
Check(game.Kicks.Count == 1, "local events, zero and server IDs cannot trigger a kick");
Strike(9);
Check(game.Kicks.SequenceEqual([2UL, 9UL]), "the configured strike threshold still applies");
Common.Config.ValidationFailuresBeforeKick = 3;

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
    for (var i = 0; i < 4; i++)
        Strike(id);
}

game.Kicks.Clear();
Sync.Clients.Connect(4);
var warnings = Common.Logger.Warnings;
Strike(4);
Strike(4);
ReplayRoutineFailures(4);
Check(Common.Logger.Warnings == warnings && game.Kicks.Count == 0 && requests.IsEmpty,
    "routine failures cannot trigger a gateway kick");
Strike(4);
Strike(4);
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

MyToolBarCollection.OnClearSlotRequest(80);
Check(MyToolBarCollection.Applied == 1, "valid toolbar requests still reach the game");
