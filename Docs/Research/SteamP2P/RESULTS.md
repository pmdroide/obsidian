# Steam P2P test results (2026-12-23)

**The test over Steam has not been run.** Steam was not running on the development PC
(`--steam-native`: `connected=False, AppId=480`), so no lobby was created and nothing went over Valve's relays.

## Done and verified without Steam

| What | How | Result |
| --- | --- | --- |
| Build | `dotnet build Engine.slnx` | 0 errors |
| Component checks, including the new probe and player-protocol checks | `dotnet run --project Tests/Components/Components.csproj` | all passed |
| Characters and animations (idle, walk, run, walk back, dance, dash) | screenshots of the scene, standalone, one still per state | visible, on the ground, tinted |
| The whole scripted test, both roles | temporary loopback transport and a simulated second player in one process, removed afterwards | both reports passed |
| Package | `dotnet publish` to `C:\Dev\ObsidianP2P` (about 470 MB), with `host.bat` and `join.bat` | published |

The stills show one moment of each animation, not its motion, so foot sliding and blending have not been judged.

## Not tested

- Anything over Steam: hosting, finding, joining, relay latency, loss, leaving (plan steps 3 to 5).
- That a real window in the background keeps the game running in a lobby and ignores input.
- The dash, push, dance and run keys pressed by hand.

## To finish (two PCs, two Steam accounts)

1. Copy `C:\Dev\ObsidianP2P` to the second PC. Start Steam and sign in on both.
2. Run `host.bat` on one PC, wait for "Hosting a lobby", then run `join.bat` on the other.
3. Both windows close after about 45 s. Compare `host.json` and `join.json`: `passed` should be true and `failures` empty.
4. During a second run, click another window on one PC: the other player must keep moving.
