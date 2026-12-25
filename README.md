# Sailwind Black Box

A mod for [Sailwind](https://store.steampowered.com/app/1764530/Sailwind/) that helps mod authors find out what went wrong
in your game. It keeps every mod's recent log in memory, records what your ship and the game are doing, and packs it into one zip
when you have a problem to report. It is just as useful for the base game, with no other mods installed.

AI Tools were used in the development of this mod.

## For players

1. Install [BepInEx 5](https://github.com/BepInEx/BepInEx/releases), if you have no mods yet.
2. Download `BlackBox.zip` from the [latest release](https://github.com/JohnGilb/SailwindBlackBox/releases/latest).
3. Unzip it into `BepInEx/plugins` in the game's folder, so that you have `BepInEx/plugins/BlackBox/BlackBox.dll`.

It may come with another mod you have. That is fine: when there are two, the newest is used.

When something goes wrong:

- press **Ctrl+F12** anywhere, or
- open the settings menu (Esc) and click **Report Issue** in the bottom right corner.

Both open the report window. Say what went wrong if you like, choose whether it was in this session or an earlier one, and click
**Write report**. It works in the main menu too, for after a crash. The game keeps running behind the window, unless you opened
it from the settings menu; Esc closes it.

The zip goes in `SailwindReports` in your save folder, which opens when the report is saved. Post it with a description of the issue on the
[official Sailwind Discord](https://discord.gg/u4C8RQG6X9). Black Box never sends anything itself.

- **Modded game** (any mod besides Black Box): in `#modding-discussion`.
- **Base game**: in one of the bug report channels, like `#bugs-boats-and-physics` or `#bugs-ui-and-controls`.

The window says which of the two you have.

### What is in a report

| | |
|---|---|
| `summary.txt` | your note, the game's version, your mods, and what mods had to say |
| `log.txt` | the recent log lines of every mod, in order |
| `logs/` | the game's and BepInEx's own logs |
| `session/` | only for an earlier session: its logs and recordings. After a crash they end at one of its last saves; if that was the last time you played, `logs/Player-prev.log` has the game's log up to the crash |
| `gamesave/` | the save the session was loaded from (in `start/`) and the last one made in it. The summary lists your other backups of that game, which aren't sent |
| `game/` | what the game was doing, with or without mods (below) |
| `mods/` | what mods recorded for the report |
| `config/` | the settings of mods whose authors chose to include them. No other mod's settings are ever in it |

In `game/`, the newest of:

| | |
|---|---|
| `ship.jsonl` | the ship you are on, or were on last, twice a second: place, heading, speed, heel, wind, rudder, sails and what they can do, bilge, water over the rail, and the frame rate |
| `sleep.jsonl` | the ship in every frame and physics step while you sleep aboard, when the game runs 16 times as fast |
| `player.jsonl` | every two seconds: where you are and look, food, water and sleep, frame rate and memory |
| `events.jsonl` | what happened and when: boarding, sleeping, holding and using things, anchor and mooring ropes, hull damage, money, missions, weather, loading and saving, stutters, and ships or players that jump |
| `blueprints/` | how each boat you sailed is built, and your other boats nearby: decks and colliders, parts, sails, joints, and which mod each piece comes from. Not her look |
| `state.txt` | at the moment of the report: your computer's hardware and Windows version, the game's settings, and your needs, missions, boats, sails and everything aboard |

Your Windows user name is taken out of paths, and text that looks like a password or token is removed. That can't catch
everything, and mods decide what they log, so look through the zip before posting it in public if that worries you. Saves
and any files that aren't text go in as they are.

### Settings

In `BepInEx/config/com.johngilb.blackbox.cfg`: the key, the button, how many earlier sessions to keep (3), and how much
memory to use. By default logs take at most 16 MB, recordings of the game 29 MB, and recordings made by mods 64 MB. Memory is only
used as it fills. Each recording of the game has its own limit under `[Recording the game]`; 0 turns it off. Together they take less
than a tenth of a millisecond a frame, and about a millisecond for the few frames after you change boat, when her blueprint is taken.

## For mod authors

Whatever your mod logs through BepInEx is recorded already, Debug lines included, with nothing for you to do.

To record more, copy [one file](https://raw.githubusercontent.com/JohnGilb/SailwindBlackBox/main/client/BlackBoxClient.cs) into your
mod and call it from `Awake`. Players of your mod don't need Black Box:

```csharp
var box = BlackBoxClient.Register("com.example.mymod"); // your GUID
_speeds = box.Buffer("speeds.csv", maxMegabytes: 1);    // a field: write to it whenever you like
_speeds.Write("12.5,270");
box.AddFile("state.json", () => MyState.ToJson());
```

[docs/Modding.md](docs/Modding.md) has a whole example, how to check that it works, and the rest of what you can record.

## Building

`dotnet build BlackBox.csproj -c Release`, with `-p:SailwindDir=...` if the game is somewhere else and `-p:DeployToGame=true` to
copy it into the plugins folder. `dotnet test tests` runs the tests, which don't need the game running. `CreateZip.ps1` makes the
release zip, and says how to release it.

## License

[MIT](LICENSE)
