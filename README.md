# Sailwind Black Box

A mod for [Sailwind](https://store.steampowered.com/app/1764530/Sailwind/) that helps mod authors find out what went wrong
in your game. It keeps every mod's recent log in memory, and packs it into one zip when you have a problem to report.

Status: 0.1.0, in development. Not released yet.

## For players

Install [BepInEx 5](https://github.com/BepInEx/BepInEx), then put `BlackBox.dll` in `BepInEx/plugins/BlackBox`.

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
| `gamesave/` | the save the session was loaded from (in `start/`) and the last one made in it. The summary lists your other backups of that game, which aren't sent |
| `mods/` | what mods recorded for the report |
| `config/` | the settings of mods whose authors chose to include them. No other mod's settings are ever in it |

Your Windows user name is taken out of paths, and text that looks like a password or token is removed. That can't catch
everything, and mods decide what they log, so look through the zip before posting it in public if that worries you. Saves
and any files that aren't text go in as they are.

### Settings

In `BepInEx/config/com.johngilb.blackbox.cfg`: the key, the button, how many earlier sessions to keep (3), and how much
memory to use. By default logs take at most 16 MB, and recordings made by mods at most 64 MB. Memory is only used as it fills.

## For mod authors

Whatever your mod logs through BepInEx is recorded already, Debug lines included, with nothing for you to do.

To record more, copy one file into your mod. Your mod doesn't need Black Box to be installed:

```csharp
var box = BlackBoxClient.Register("com.example.mymod");
var speeds = box.Buffer("speeds.csv", maxMegabytes: 1);
speeds.Write("12.5,270");
box.AddFile("state.json", () => MyState.ToJson());
```

See [docs/Modding.md](docs/Modding.md).

## Building

`dotnet build BlackBox.csproj -c Release`, with `-p:SailwindDir=...` if the game is somewhere else and `-p:DeployToGame=true` to
copy it into the plugins folder. `dotnet test tests` runs the tests, which don't need the game running. `CreateZip.ps1` makes the
release zip.

## License

[MIT](LICENSE)
