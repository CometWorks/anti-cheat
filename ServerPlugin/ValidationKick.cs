using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Sandbox;
using Sandbox.Engine.Multiplayer;
using Sandbox.Game.Multiplayer;
using Shared.Plugin;

namespace ServerPlugin;

internal static class ValidationKick
{
    private static readonly HttpClient Gateway = new(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseProxy = false
    })
    {
        Timeout = TimeSpan.FromSeconds(5),
        MaxResponseContentBufferSize = 64 * 1024
    };

    internal static void Send(ulong clientId)
    {
        var registry = Environment.GetEnvironmentVariable("CLUSTER_GATEWAY_REGISTRY");
        if (string.IsNullOrWhiteSpace(registry))
        {
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CLUSTER_NODE_ID")))
                Common.Logger?.Warning("No cluster gateway configured. Kicking {0} locally.", clientId);
            MyMultiplayer.Static?.KickClient(clientId);
            return;
        }

        // Only the gateway can remove the Steam session and enforce the cooldown across nodes.
        // A late failure must never kick a replacement connection with the same Steam ID.
        var game = MySandboxGame.Static;
        var clients = Sync.Clients;
        var original = clients != null && clients.TryGetClient(clientId, out var client) ? client : null;
        _ = Task.Run(async () =>
        {
            string error;
            try
            {
                error = await RequestKick(registry, clientId).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                // Never log an authorization header, URI or response body.
                error = ex.GetType().Name;
            }

            game?.Invoke(() =>
            {
                if (error == null)
                {
                    Common.Logger?.Info("Cluster gateway kicked {0}.", clientId);
                    return;
                }

                bool stillHere = original != null && Sync.Clients?.TryGetClient(clientId, out var current) == true
                    && ReferenceEquals(current, original);
                Common.Logger?.Warning("Gateway kick of {0} failed ({1}). Local fallback: {2}.", clientId, error, stillHere);
                if (stillHere)
                    MyMultiplayer.Static?.KickClient(clientId);
            }, "AntiCheat.ValidationKick");
        });
    }

    private static async Task<string> RequestKick(string registry, ulong clientId)
    {
        var gateway = new Uri(registry, UriKind.Absolute);
        if ((gateway.Scheme != Uri.UriSchemeHttp && gateway.Scheme != Uri.UriSchemeHttps)
            || gateway.UserInfo.Length != 0 || gateway.Query.Length != 0 || gateway.Fragment.Length != 0)
            return "invalid gateway";

        // Automated enforcement has no human moderator. Managed nodes already receive
        // the gateway's admin credential. The join token cannot authorize a punitive kick.
        var token = Environment.GetEnvironmentVariable("CLUSTER_ADMIN_TOKEN");
        if (string.IsNullOrWhiteSpace(token) && !gateway.IsLoopback)
            return "missing admin credential";
        using var request = new HttpRequestMessage(HttpMethod.Post,
            new Uri(gateway, $"/admin/v1/clients/{clientId}/kick"));
        if (!string.IsNullOrWhiteSpace(token))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Add("Idempotency-Key", "anticheat-" + Guid.NewGuid().ToString("N"));
        request.Content = new StringContent("{\"reconnect\":false}", Encoding.UTF8, "application/json");
        using var response = await Gateway.SendAsync(request).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            return "HTTP " + (int)response.StatusCode;

        // A failed admin operation (e.g. client already left) can also return HTTP 200.
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        return body.RootElement.GetProperty("data").GetProperty("state").GetString() == "Succeeded"
            ? null : "operation did not succeed";
    }
}
