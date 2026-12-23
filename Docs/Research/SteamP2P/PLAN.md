# Steam P2P test plan

For Claude Sonnet (Implementer agent or a normal session). Written 2026-12-23. Nothing here is implemented yet.

**Goal:** prove that `NetworkSession` works between two real Steam accounts over Valve's network: lobby, movement,
animations, player actions,
RPCs, host variables, leaving and rejoining. Leave behind a test that can be repeated.

## Decisions (don't reopen)

- **Reuse `Scenes/MultiplayerTest.obsc`.** It already has the arena, HUD, lobby keys and capsules. No new scene, and
  nothing is deleted.
- **Add a scripted probe to that scene.** Today it only sends unreliable movement. Reliable messages, RPCs and
  variables have only been tested with the in-memory transport.
- **Animated characters replace the capsules** in that scene (step 2b), with animation and actions sent over the network.
- **Two PCs**, each with its own Steam client and account. The user confirmed this on 2026-12-23.
- **App ID 480** (Spacewar). Lobbies are filtered by the game key, which becomes `obsidian-players-v3` because the
  state message changes.
- **Test a published build kept outside the repo**, the same files on both machines.
- Don't touch `SteamP2PSession` or `NetworkSession` unless a test exposes a bug in them.

## Facts already checked in the code

| Fact | Consequence |
| --- | --- |
| `Engine.Update` returns before scripts when the standalone window is unfocused (`Engine.cs:258`). Steam callbacks still run, but `NetworkSession` is not polled. | Alt-tabbing freezes that player for everyone, and stops the host's variables and RPCs. Fixed in step 1. |
| `steam_appid.txt` is excluded from `dotnet publish`. | A published exe started outside Steam can't initialise. Copy the file into the **test package** by hand. Don't change `Engine.csproj`; excluding it is right for shipping. |
| `SteamSettingsStore` walks up from the exe and, inside the checkout, writes `Engine/Content/System/SteamSettings.json`. | Pressing C in a checkout build dirties a tracked file. A package outside the repo uses its own copy. |
| `--scene X --play --shot out.png --frames N` skips the intro, runs the scene in Play even when unfocused, saves a PNG and quits. | No menu driving needed for the automated run. It also **hides the focus bug**, so step 5 tests that separately without these options. |
| `FindAndJoin` searches once. | A client that starts before the host's lobby is listed must retry. |
| If the host leaves, clients end their session (no host migration). | Expected result, not a bug. |

## What the user has to do

1. Have two Steam accounts signed in at the same time, **each in its own Steam client**. Two PCs is the supported
   setup. The same account on both sides can't work: peers are told apart by Steam ID.
2. Copy the package to PC B and start it there (steps 3 and 4).
3. For the invite test only: the two accounts must be Steam friends.

Never ask for, type or store Steam passwords. Mask Steam IDs and account names in anything committed.

## Step 0: baseline

- The working tree has a lot of uncommitted work by others. Record `git status --short`; don't revert, stash or commit.
- Build `Engine.slnx`, then run the component checks with `--no-build -- --networking`, and the full checks.
  These two check runs are independent, so run them at the same time.
- Start Steam on PC A, then run the checks with `--no-build -- --steam-native`.

**Pass:** checks are green and the native line says `connected=True, AppId=480`. It also exits successfully with
`connected=False`, so read the line. If it is False, fix Steam first.

## Step 1: keep a networked game running in the background

- `Engine/Networking/SteamNetworkTransport.cs`: add `internal static bool AnyConnected => _active?.IsConnected == true;`
- `Engine/Engine.cs`, `Update` only: add `|| SteamNetworkTransport.AnyConnected` to `bool active`. Leave the `Draw`
  gate alone, so an unfocused window doesn't render.
- An unfocused window must not react to input. Check what `Input.Update` and `GameInput` return without focus
  (keyboard, mouse, gamepad, and Escape which quits the game). If anything gets through, ignore it when
  `GameInput.WindowActive` is false, for the standalone game only. Anvil and `--bench` must behave as before.

**Pass:** full component checks are green, and single-player scenes still pause when unfocused.

## Step 2: the probe

**New file `Engine/Content/Scripts/MultiplayerTestProbe.cs`**: a plain class, not a registered script, that takes a
`NetworkSession`. Taking the session lets it be checked with the in-memory transport.

| Route | Sent by | Measures |
| --- | --- | --- |
| Message `test/reliable` (sequence number), 5 per second | both | must arrive with no gap, duplicate or reorder |
| Message `test/stream` (sequence number), 20 per second, `UnreliableSequenced` | both | received / expected, longest silence in ms |
| Message `test/echo` (timestamp), 1 per second, reliable; the peer returns it to the sender | both | round-trip average and maximum |
| Server RPC `test/request`, 1 per second | client | host adds 1 to a variable, then calls the client RPC |
| Client RPC `test/ack` (to the requester) | host | acks received / requests sent |
| Variable `test/counter` (int) | host | client is synchronised and its last value equals the last acked one |

- Start each sequence at the peer's first received packet, and reset it when a peer leaves.
- Allow for requests still in flight at the end: up to 2 missing acks is not a failure.
- An RPC ack can arrive before the variable update (documented). Compare the counter after 1 s without new requests.

**Options**, parsed in a small static class `Engine/Networking/NetworkTestOptions.cs` in the style of `ModelCommand`
(`Program.Main` must call it before the current directory changes, so the report path becomes absolute):

```
--net-test host|join   --net-seconds 45   --net-report report.json
```

**In `MultiplayerTestScript`**, only when `--net-test` is given:

- `host`: call `Host` once Steam is ready. `join`: call `FindAndJoin` every 5 s until connected.
- Walk the local capsule in a circle, so remote movement is visible in the screenshots.
- Start the clock when the first peer joins. The client stops after `--net-seconds`, writes its report, calls `Leave`
  and then `GameFlow.Quit`. The host runs until it sees `PeerLeft` (at most 20 s longer), then does the same.
- With no peer after 180 s: write a failed report that includes `Network.Status`, then quit with exit code 1.
- Report JSON: role, masked local and peer IDs (last 4 digits), a short hash of the lobby ID, seconds to connect,
  `PingMs`, every number from the table, whether `PeerLeft` was seen, and `passed` with a list of failures.

Without the option the scene must behave exactly as it does now.

**Check:** extend `NetworkingChecks` with two probes over `MemoryTransport`: a clean run passes, and a dropped reliable
packet is reported as a failure. Run `--networking` and the full checks.

## Step 2b: animated players and actions

Send **what a player is doing**, never bones or clip times. Each PC plays the clip itself, so feet may be out of phase
between screens; that is accepted.

**Character.** In `MultiplayerTestScript.SpawnBody`, spawn `PlayerYBot` with an `AnimatorComponent`: Source
`GameObjects/Player/Walking`, In Place on, Fade 0.25, and the actions of `Y Bot - Actions` in `AnimationTest.obsc`
(Idle, Walk, Run, Walk Back, Dash), plus `Dance` (Source `GameObjects/Player/Silly Dancing`, looping).

- Y Bot's origin is at its feet and it faces local -Y. The capsule's origin is 1 m up and it faces +Y. Correct both when
  placing the body only; keep the networked position and yaw as they are.
- Tint it with the player's colour if `MaterialComponent` works on it. No visor.
- If `PlayerYBot` isn't available, fall back to capsule and visor. `MultiplayerChecks` runs without that model, so its
  existing checks must keep passing.
- There is no real idle, jump or push clip. Idle is the walk's first frame, a jump shows only as height, a push uses Dash.
  Don't add new assets for this.

| What | Input | How it is sent |
| --- | --- | --- |
| Idle, Walk, Run, Walk Back, Dance | movement, Shift, S, hold F to dance | one byte added to `player/transform` (20 per second). A lost packet or a late joiner corrects itself |
| Dash | Q | reliable message `player/action`: action byte + counter. Played once; not replayed for late joiners |
| Push another player | E | server RPC `player/push` with the target ID. The host checks range (2 m) and cooldown (1 s) using the positions it knows, then tells everyone through client RPC `player/pushed` |

Rules that are easy to get wrong:

- Validate the received byte before using it; drop unknown values.
- Check that the new keys don't clash with engine shortcuts in standalone play.
- Walk Back needs its own facing rule: today S turns the player around. Keep the facing while S is held.
- `Play("Walk")` during `PlayOnce("Dash")` cuts the dash off. Hold the looping state until `ActionFinished`, with a
  1 s limit. This applies to the local player and to remote ones.
- `CallClientRpc` doesn't run on the host, so the host must apply the push itself too.
- Only the pushed player's own PC moves that player; the others see it through the normal position updates.
- `player/action` can arrive before a peer's first state, when there is no body yet. Ignore it then.

**Probe additions.** During `--net-test`, walk, run, walk back, dance and dash on a fixed schedule, and have the client
request a push every 5 s (the characters must be placed within 2 m for it). Report the actions sent, the actions
received per peer, the looping states seen, and pushes requested / accepted / applied.

**Checks:** over `MemoryTransport`, an unknown state byte is dropped, an out-of-range push and one inside the cooldown are
refused, and an accepted push reaches both players once. Then run the scene on one PC and look at every animation before
packaging.

## Step 3: the package

Publish once, outside the repo:

```powershell
$out = "C:\Dev\ObsidianP2P"   # stop if it already exists and you didn't create it
dotnet publish Engine\Engine.csproj -c Release -r win-x64 --self-contained true -o $out `
  -p:VlcWindowsX86Enabled=false -p:SatelliteResourceLanguages=en
Copy-Item Engine\thirdparty\steam\steam_appid.txt $out
'{ "Enabled": true, "AppId": 480 }' | Set-Content -Encoding ascii "$out\Content\System\SteamSettings.json"
```

Add `host.bat` and `join.bat` to the package. Each does `cd /d "%~dp0"` and then runs (with `join` for the other):

```
Engine.exe --scene Scenes/MultiplayerTest.obsc --play --size 1280x720 --shot host.png --frames 1000000 --net-test host --net-seconds 45 --net-report host.json
```

The huge `--frames` keeps the screenshot from ending the run early. Since the probe quits first, `--shot` never fires:
take pictures with the `run-obsidian` driver or ask the user for them.

Run `host.bat` alone on PC A first. **Pass:** the HUD says "Hosting a lobby". Then give the user the folder to copy to
PC B. It is self-contained, so PC B needs only Steam and a DirectX 11 GPU.

## Step 4: automated run on two accounts

1. PC A: start `host.bat`. PC B: the user starts `join.bat` within 3 minutes.
2. Collect `host.json` and `join.json`, plus `%LOCALAPPDATA%\Anvil\Logs\anvil-bridge.log` from both PCs.
3. Swap roles and repeat, so each account has hosted once.

| Check | Pass |
| --- | --- |
| Same session | both reports have the same lobby hash and each names the other's ID |
| Reliable | 0 gaps, 0 duplicates, 0 reorders, both directions |
| RPC | acks are within 2 of requests |
| Variable | synchronised, and equal to the last acked value |
| Animation | each side saw all five looping states of the other |
| Dash | received count equals the other report's sent count, allowing 1 in flight at the end |
| Push | every accepted push was applied once by the pushed player; none applied twice |
| Stream | at least 95 % received, no silence over 1 s |
| Link | `PingMs` is 0 or more at the end; record ping and round trip, don't fail on them |
| Leave | host saw `PeerLeft` |

The stream limits assume a normal home connection. If only those fail, rerun once and report both results.

## Step 5: by hand, both windows visible

Start `Engine.exe` with **no options** and choose MultiplayerTest from Main Menu > Scenes. The user drives PC B.

| # | Do | Expect |
| --- | --- | --- |
| 1 | A presses H, B presses J | both HUDs list 2 players; each player has the same colour on both screens |
| 2 | Walk and jump on each side | the other side follows smoothly, facing the right way |
| 2a | Walk, run, walk back, stop and dance on each side | the other screen shows the same animation, starting within about half a second, without foot-sliding much worse than locally |
| 2b | Q while standing, then while running | one dash on both screens, then back to the earlier animation |
| 2c | E next to the other player, then from far away, then twice quickly | pushed once on both screens; the far and the too-early ones do nothing. Try it as host and as client |
| 2d | B joins while A is already dancing | B sees A dancing, and sees no old dashes |
| 3 | Alt-tab away on A for 15 s while B walks, then go back | B still sees A listed; on return A shows B's current position. Repeat with A as client. This is the step 1 fix |
| 4 | Type and press Escape in another app while A is unfocused | A's capsule doesn't move and the game doesn't quit |
| 5 | B presses L, then J | capsule disappears on A, then comes back; no duplicate |
| 6 | Host presses L | the client returns to "No lobby"; hosting again works |
| 7 | End B's process in Task Manager | A drops B eventually; record how long. Then B can rejoin |
| 8 | A presses I and invites B | B joins. If the overlay doesn't open, record it as an overlay problem, not a P2P one |
| 9 | Unplug B's network for 10 s, reconnect | record what happens; there is no required result |

Cases 1, 2, 2a to 2d, 3, 5 and 6 must pass.

## If it fails

| Symptom | Look at |
| --- | --- |
| "Unable to connect" | Steam running and signed in, `steam_appid.txt` beside the exe, folder writable, Steam and the game both non-admin |
| "No open lobby found" for over a minute | HUD on both shows App 480 and is online; the host is still in its lobby; both use the same package |
| In the lobby but "Connecting" or "no data yet" | `session with ... failed` in either log, then `OnSessionRequest` / `Accept` in `SteamP2PSession` |
| Reliable works, stream doesn't | sequence handling in `NetworkSession.Receive` |
| Moves but plays the wrong animation, or slides | the state byte, then the hold rule for `PlayOnce` in step 2b |
| One side freezes | the step 1 fix, or a script fault in the log |

Fix a bug only when its cause is known and the fix is small; add a check for it, rebuild the package for **both** PCs and
rerun step 4. For anything larger, stop and report.

## Finish

- Write `Docs/Research/SteamP2P/RESULTS.md`: date, setup (two PCs, same or different networks), the pass tables, pings,
  and what was not tested. If both PCs were on one network, say so: it doesn't prove play across the internet.
- Update `Docs/markdown/Steam_Multiplayer.md` (characters, actions, controls, new game key, probe, package, background behaviour), `Engine_Wiring.md`
  (`Engine.Update` gate) and `Docs/Agent/Repo_Map.md`.
- `ISSUES.md`: remove "still needs two-account/two-PC testing" **only if step 4 passed on two accounts**. Add new issues.
- `CHANGELOG.md` entry signed "- Claude", and a MINOR bump of the Obsidian version in `README.md`.
- Check that `Engine/Content/System/SteamSettings.json` is unchanged in git (`"Enabled": false`).
- Ask the user before deleting `C:\Dev\ObsidianP2P`. Don't commit unless asked.
