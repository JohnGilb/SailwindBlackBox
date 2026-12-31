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
| `state.txt` | at the moment of the report: details of your PC if you allow it (below), the game's settings and key bindings, and your needs, missions, boats, sails and everything aboard |

Black Box only includes details of your PC if you allow it. It asks once, at the main menu, and collects none until you have
answered. The details are these, and no others:

- Windows version
- processor model and number of threads
- amount of memory
- graphics card, its memory and graphics API version
- display resolution and refresh rate
- system language and how it writes numbers
- names of connected controllers

To change your answer, set `IncludePcDetails` under `[Report]` in the settings; when it is `false`, they are not read at all. To be
asked again, set `PlayerChoseCollectionLevel` to `false`. The game's own log, `logs/Player.log`, names your graphics card and its driver
either way, as the game writes that itself, and mods may log more. Records of earlier sessions keep what was in them when they were
made.

Your Windows user name is taken out of paths, and text that looks like a password or token is removed. That can't catch
everything, and mods decide what they log, so look through the zip before posting it in public if that worries you. Saves
and any files that aren't text go in as they are.

### Settings

In `BepInEx/config/com.johngilb.blackbox.cfg`: the key, the button, whether to include details of your PC, how many earlier sessions to keep (3), and how much
memory to use. By default logs take at most 16 MB, recordings of the game 29 MB, and recordings made by mods 64 MB. Memory is only
used as it fills. Each recording of the game has its own limit under `[Recording the game]`; 0 turns it off. Together they take less
than a tenth of a millisecond a frame, and about a millisecond for the few frames after you change boat, when her blueprint is taken.

## How it works

Black Box records into memory, in ring buffers: each has a fixed size, and new lines push out the oldest. They are only copied to
disk at a few moments, so your disk isn't kept busy.

```mermaid
%%{init: {"layout": "dagre", "flowchart": {"wrappingWidth": 260, "curve": "basis", "subGraphTitleMargin": {"top": 6, "bottom": 10}}}}%%
flowchart TB
    game["<b>Sailwind</b><br/>ship, player, events"]
    logs["<b>Every mod's log</b><br/>with no work for the mod"]
    mods["<b>Mods that join in</b><br/>whatever they record"]

    subgraph memory["In memory only: each ring keeps the newest and drops the oldest"]
        direction LR
        b1[("Game<br/>recordings")] ~~~ b2[("Log lines")] ~~~ b3[("Mods' own<br/>buffers")]
    end

    game --> memory
    logs --> memory
    mods --> memory

    memory --> save(["<b>The game saves or quits</b>"])
    memory --> key(["<b>You press Ctrl+F12</b>"])

    save -->|copied to disk| session["<b>Session record</b><br/>the last few are kept"]
    key -->|copied to disk| report["<b>Report zip</b><br/>ready to post"]
    session -->|"to report it later,<br/>as after a crash"| report

    classDef source fill:#e6f1fb,stroke:#185fa5,color:#0c447c
    classDef ring fill:#faeeda,stroke:#854f0b,color:#633806
    classDef moment fill:#fbeaf0,stroke:#993556,color:#72243e
    classDef disk fill:#eaf3de,stroke:#3b6d11,color:#27500a
    class game,logs,mods source
    class b1,b2,b3 ring
    class save,key moment
    class session,report disk
```

Each time the game saves, the session is recorded too, though no more than once every two minutes. It is recorded once more when
the game quits.

Much is recorded with no other mods. A mod can add its own part, as [Virtual Crew](https://github.com/JohnGilb/SailwindVirtualCrew)
does.

```mermaid
%%{init: {"layout": "dagre", "flowchart": {"wrappingWidth": 260, "curve": "basis", "rankSpacing": 10, "nodeSpacing": 30, "padding": 10, "subGraphTitleMargin": {"top": 6, "bottom": 14}}}}%%
flowchart TB
    subgraph auto["Black Box records by itself"]
        direction TB
        a1["<b>Ship</b><br/>place, speed, heel, wind,<br/>sails, rudder, bilge"]
        a2["<b>Player and events</b><br/>needs, boarding, mooring,<br/>damage, stutters"]
        a3["<b>Sleep</b><br/>the ship in every frame<br/>while you sleep aboard"]
        a4["<b>Boats</b><br/>decks, parts, sails, joints"]
        a5["<b>Logs</b><br/>every mod's recent lines"]
        a6["<b>State and saves</b><br/>settings, items, and your<br/>PC if you allow it"]
        a1 ~~~ a2 ~~~ a3 ~~~ a4 ~~~ a5 ~~~ a6
    end

    subgraph crew["Example: Virtual Crew adds"]
        direction TB
        c1["<b>Crew log</b><br/>every line, in detail"]
        c2["<b>Orders and actions</b><br/>what was ordered, and<br/>what each crewman did"]
        c3["<b>Other ships</b><br/>a log for each ship<br/>in the flotilla"]
        c4["<b>Decks</b><br/>where the crew can<br/>walk and work"]
        c5["<b>Decisions</b><br/>why the crew docked or<br/>set sail as they did"]
        c6["<b>Crew and settings</b><br/>the roster and options"]
        c1 ~~~ c2 ~~~ c3 ~~~ c4 ~~~ c5 ~~~ c6
    end

    auto ---> zip["<b>One report zip</b>"]
    crew ---> zip

    classDef box fill:#e6f1fb,stroke:#185fa5,color:#0c447c
    classDef mod fill:#eeedfe,stroke:#534ab7,color:#3c3489
    classDef disk fill:#eaf3de,stroke:#3b6d11,color:#27500a
    class a1,a2,a3,a4,a5,a6 box
    class c1,c2,c3,c4,c5,c6 mod
    class zip disk
```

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
