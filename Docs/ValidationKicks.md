# Validation kicks

As of 1.4.0, AntiCheat counts strikes only when its own request guard
identifies one of the following conditions.

- An inventory transfer or planner transfer specifies a negative amount.
- An area build names a placing player different from the authenticated sender.
- A toolbar request specifies a negative slot index with an otherwise valid request shape.
- Camera settings or a 14-slot player color list contain NaN or infinity.

With `KickOnValidationFailure` enabled, `ValidationFailuresBeforeKick` sets
the per-player threshold within `ValidationFailureWindowSeconds` on that
server. The defaults are three strikes in 30 seconds. Disabling kicks leaves
the request guards active.

The game can mark a validation failure as kickable during normal replication
or mod initialization. AntiCheat never adds strikes from those reports,
regardless of the message or frequency. This includes turret targets, block
toggles, cockpit head sync and store queries. AntiCheat also rejects and records
invalid floating-item pickups, ordinary authority failures and configured
limit violations without adding strikes. These rejections neither advance
nor reset the strike window. The game keeps its validation records in memory.

Standalone servers kick locally. A node with `CLUSTER_GATEWAY_REGISTRY` set
requests a punitive kick from the gateway so its cooldown applies across nodes.
Managed nodes use the existing `CLUSTER_ADMIN_TOKEN`. Remote gateways require
a credential. The request runs off the game thread with a five-second timeout.
If the gateway fails to confirm success, AntiCheat logs a warning and kicks
locally only if the original connection is still present. A local fallback
alone cannot enforce a cluster-wide cooldown.

Run `dotnet run -c Release --project Test/ValidationKicks` from the repository
root to test the Harmony patch with a simulated game and a loopback gateway.
