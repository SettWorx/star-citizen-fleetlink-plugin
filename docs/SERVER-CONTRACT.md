# Run a FleetLink-compatible service

Azimuth and Blip discover an independently operated service from an address the member enters. Implement the pairing and telemetry interfaces below for a basic live board. Fleet membership, scoped telemetry and orders are optional. Your service owns sign-in, access policy, branding, the live board and deployment. This repository supplies the Windows plugin and a loopback test harness.

## Discovery

Serve `GET /.well-known/fleetlink.json` as public JSON from the address members enter, or redirect it to the API host. Hosted endpoints use HTTPS and WSS. HTTP and WS are supported for loopback testing. Pairing, discovery and telemetry endpoints must match the advertised API origin (using the corresponding WebSocket scheme for sockets). The example timings and limits are starting values.

```json
{
  "fleetlink": 1,
  "service": { "name": "Example Flight Group", "api": "https://api.org.example" },
  "pairing": {
    "url": "https://api.org.example/pair",
    "unpairUrl": "https://api.org.example/unpair",
    "instructions": "Sign in to your fleet site and generate a device code.",
    "code": { "length": 6, "alphabet": "ABCDEFGHJKMNPQRSTUVWXYZ23456789" }
  },
  "telemetry": {
    "url": "wss://api.org.example/telemetry/agent",
    "protocol": 2,
    "auth": "bearer",
    "compression": ["permessage-deflate"],
    "timing": {
      "sendIntervalMs": 250,
      "sameIntervalMs": 1000,
      "spawnGraceMs": 30000,
      "reconnectMaxMs": 30000
    },
    "limits": { "maxMessageBytes": 65536, "maxMessagesPerSecond": 40 },
    "streams": { "frames": { "send": true, "strip": [] } }
  }
}
```

The server chooses its paths. The client displays the advertised service name and instructions. To ship your own default website and server address, distribute a [configuration file alongside the installer](HOST-INTEGRATION.md#pairing-website-and-default-server).

## Pairing

- Give a signed-in member a short-lived, single-use device code from the configured alphabet. Apply expiry and rate limits before exchanging it.
- Pair with `POST` JSON `{"code":"ABC234","label":"Blip on desktop"}`. Return `200` with `{"userName":"Pilot","token":"<opaque device token>"}`, `404` for an unknown or expired code, or `429` if rate-limited. Bind each device token to its member and keep a revocable record. Treat it as a credential and avoid logging it.
- Unpair with a bearer-authenticated `POST`. Return success after revocation, or `401` for an invalid token. Expose server-side revocation as well so an operator or member can revoke a device that was forgotten locally.

## Telemetry WebSocket

Authenticate the upgrade with `Authorization: Bearer <token>`. Return `401` for an invalid or revoked credential, `403` for denied fleet access, and `409` if another device owns the member's active source. Optional compression uses `permessage-deflate`. Accept and send complete JSON text messages.

The client sends `{"type":"hello","agent":"fleetlink-forwarder","version":"0.5.4","protocol":2}` and waits for `{"type":"welcome"}` before sending telemetry. Apply the advertised pacing and limits server-side. The client may send:

| Type | Meaning |
|---|---|
| `frame` | The `frame` object contains protobuf JSON from the [bundled schema](../Core/Telemetry/star_citizen.proto), using original field names. Missing readings are normal. |
| `same` | The previous frame is still current. |
| `log` | Optional canonical `lines` from the client privacy filter. Advertise `streams.log: {"send":true,"filterVersion":3}` only if you consume that format. |
| `wallet` | Optional `wallet` object with session balance, totals and age-based series. Advertise `streams.wallet: {"send":true}` only if supported. The member must opt in. A null wallet clears the report. Ignore wallet messages on fleet sockets. |
| `bye` | The stream is ending. Typical `reason` values are `paused`, `quit` and `not_spawned`. Release the active source. |

See [TelemetryForwarder](../Core/TelemetryForwarder.cs), [FrameEncoder](../Core/FrameEncoder.cs), [LogFilter](../Core/LogFilter.cs) and [WalletSession](../Core/WalletSession.cs) for the emitted payloads. The encoder always strips force feedback, turret data and wallet balance from frames. A manifest can add exclusions via `streams.frames.strip`. Close live sockets with `4001` on device revocation, or `4003` on loss of fleet access.

## Optional fleet capabilities

Add a `fleetDiscovery` manifest object with `url` (same API origin), `protocol: 1`, `auth: "bearer"` and `pollIntervalMs`. Return a fresh bearer-authenticated `{"fleets":[{"id":"op-1","name":"Training"}]}` snapshot each poll. Include only live fleets the member may discover. Return `401` on token revocation, `403` on lost access or `404` when the capability is disabled.

- With `membership: true`, include each fleet's `membership` state. Support bearer-authenticated `PUT {url}/{fleetId}/membership` for requesting admission and `DELETE` for cancelling or leaving. Return `{"state":"pending"}` or another current state (`none`, `joined`, `rejected`, `ended`). Repeated requests should preserve existing decisions.
- With `telemetryBaseUrl`, accept protocol 2 at `{telemetryBaseUrl}{fleetId}/agent`. The base is an absolute WebSocket URL with a trailing slash. Require active admission for every scoped connection and end access on leave, removal or fleet closure. Route fleet telemetry only to authorized fleet viewers. Advertise `concurrentOrgSharing: true` only if a single device token can hold an org stream and a fleet stream independently.
- For orders, include `orders` (or the legacy `order`) for the intended recipients. Each order has string `id` and `text`, integer `issuedAt`, and optional `acknowledgedAt` (timestamps in Unix milliseconds), `scope` (`fleet`, `squad`, `individual`) and `requiresAcknowledgement`. Accept bearer-authenticated `PATCH {url}/{fleetId}/order` with `{"id":"order-1"}` to acknowledge an order assigned to that member.
- Optionally include `squad: {"name":"Alpha"}`, `vip`, `missingSharing` (`location`, `ship`, `vitals`, `gameLog`), and `telemetry` for joined members. Telemetry entries require `name` and may include `ship`, `speed`, `heading`, `health`, `hull`, `shields`, `status`, `role` and `vip`. See [FleetDiscovery](../Core/FleetDiscovery.cs) for the client parser. Apply visibility before serializing each member's response.

## Verify an implementation

1. Run `dotnet run --project Checks -c Release` on Windows to exercise the client's loopback fixtures. To compare your service's log filter, set `FLEETLINK_LOG_FILTER_VECTORS` to a JSON fixture with a `cases` array of objects containing `in` and `out` (string or null).
2. Point Blip and Azimuth at your service in turn. Verify advertised branding, an expired code, successful pairing, and revocation during a live stream.
3. With the simulator, confirm initial and changing readings, repeat frames, reconnect and shutdown. Confirm that the server receives no wallet balance by default and that one member's second device waits when your service enforces exclusive sharing.
4. If you support fleets, test two fleets and an org viewer. Verify admission and orders, then remove a sharing member and confirm that the scoped feed stops. Enable org and fleet sharing independently and verify that pausing either leaves the other active when advertised.
