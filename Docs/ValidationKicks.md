# Validation kicks

Space Engineers rejects invalid requests before AntiCheat counts them. With
`KickOnValidationFailure` enabled, the server counts kick-eligible failures per
player. The default threshold is three in 30 seconds.

Two exact validation messages neither advance nor reset that counter.

- `Kick, Controlled MyCockpit.SyncHeadOffsetToServer` can occur when a seated player responds to a head position request without controlling the grid.
- `Kick, Access MyStoreBlock.GetStoreItems` can occur when a vending machine loads. The validation message cannot distinguish automatic and manual list requests, so both are excluded.

The game still rejects both requests. Buy, sell, ownership, distance and other
checks are unchanged.

Standalone servers kick locally. A node with `CLUSTER_GATEWAY_REGISTRY` set
requests a punitive kick from the gateway so its cooldown applies across nodes.
Managed nodes use the existing `CLUSTER_ADMIN_TOKEN`. Remote gateways require
a credential. The request runs off the game thread with a five-second timeout.
If the gateway fails to confirm success, AntiCheat logs a warning and kicks
locally only if the original connection is still present. A local fallback
alone cannot enforce a cluster-wide cooldown.

Run `dotnet run -c Release --project Test/ValidationKicks` from the repository
root to test the Harmony patch with a simulated game and a loopback gateway.
