# Steam P2P test results (2026-12-23)

**The automated two-account run (plan step 4) passed once, over Steam.** One lobby, two different Steam accounts,
App ID 480. Reports: `host.json` and `join.json` in this folder.

**Both PCs were on the same network** (ping 5 ms), so this does not prove play across the internet.

## By hand

Gamepad controls were added after the scripted run and the package was rebuilt. The user then tested it by hand and
reported it working. Which of the plan's step 5 cases were tried was not recorded.

## Step 4

| Check | Pass needs | Measured | Result |
| --- | --- | --- | --- |
| Same session | same lobby hash, each names the other | `6BA28C1B`; `...9449` (host) and `...4116` (join) | pass |
| Reliable | no gaps, duplicates or reorders | 0 / 0 / 0 both ways; 221 of 221 and 225 of 226 (one in flight) | pass |
| RPC | acks within 2 of requests | 42 of 42 | pass |
| Variable | synchronised, equals last ack | 42 = 42 | pass |
| Animation | all five looping states seen | Idle, Walk, Run, Walk Back, Dance on both | pass |
| Dash | received = sent | 4 of 4 both ways | pass |
| Push | accepted pushes applied once | 8 requested, 8 accepted, 8 applied, 0 twice | pass |
| Stream | at least 95 %, no silence over 1 s | 100 % both ways; longest silence 146 ms (host), 68 ms (join) | pass |
| Link | `PingMs` 0 or more | 5 ms; round trip 53.5 ms average at the host, 41.1 ms at the client | pass |
| Leave | host saw `PeerLeft` | yes | pass |

The worst round trip was 1007 ms at the host and 440 ms at the client. These are single maxima; the reports don't say
when they happened. The client took 60.6 s from starting its script to connecting, the host 5 s.

## Also verified without Steam

Build, component checks (including the probe over a sound and a lossy in-memory link, and the dash and push rules), and
screenshots of each animation state. Stills don't show foot sliding or blending.

## Not recorded or not tested

- Step 4 with the roles swapped, so that the other account hosts.
- The individual step 5 cases: alt-tabbing, ignored input in the background, leave and rejoin, host leaving, a killed
  process, invites, unplugging the network.
- Play across two separate internet connections.
