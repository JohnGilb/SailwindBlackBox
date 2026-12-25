# Using Black Box from your mod

Black Box records every line your mod logs through BepInEx, at every level, even those that `LogOutput.log` leaves out. If that
is all you need, you are done.

## Setting up

1. Copy [`client/BlackBoxClient.cs`](../client/BlackBoxClient.cs) into your project. Don't reference `BlackBox.dll`.
2. Add a soft dependency, so that Black Box loads first:

   ```csharp
   [BepInDependency("com.johngilb.blackbox", BepInDependency.DependencyFlags.SoftDependency)]
   ```

3. Register in `Awake`:

   ```csharp
   using BlackBoxReports;

   var box = BlackBoxClient.Register("com.example.mymod");
   ```

Without Black Box, `Register` still gives you an object, and everything on it does nothing. A complete example is in
[`samples/BlackBoxSample`](../samples/BlackBoxSample/SamplePlugin.cs).

## What you can record

**A buffer**, for things that happen too often to log. Lines stay in memory, the oldest going first when it is full.

```csharp
var ship = box.Buffer("ship.csv", maxMegabytes: 2);
ship.Write("time,heading,speed", header: true);     // kept even when it is old enough to be dropped
ship.Write("12.1,270,5.5");
if (ship.Enabled) ship.Write(SomethingCostlyToDescribe());
```

Keep the buffer in a field: writing is fast, but asking for it isn't. Pass `timestamps: true` to put the local time in front of
each line, as in `log.txt`.

**A file**, made when the player writes a report.

```csharp
box.AddFile("state.json", () => MyState.ToJson());
box.AddBinaryFile("map.png", () => MyMap.ToPng());
```

Pass `inSessions: true` if it should also be there when a player reports a problem from an earlier session. It is then made each
time the game saves (at most every two minutes) and when it quits, so it must be quick.

**A few lines in the summary**, which is read first.

```csharp
box.AddSummary(() => "ships tracked: " + ships.Count);
```

**A mark in the log**, to line things up with other mods' lines.

```csharp
box.Mark("storm started");
```

**A last word** before the report is gathered, with the player's note, or null if they left none.

```csharp
box.OnReport(note => ship.Write("# reported"));
```

**A button of your own** for the report window, if your mod has somewhere to put it:

```csharp
if (box.Installed && GUILayout.Button("Report Issue")) box.OpenWindow();
```

## Your settings

Settings are never in a report unless you include your own:

```csharp
box.IncludeConfig(Config, "ApiToken", "Network.Password");
```

Name every entry that holds a token, password or address: players post these reports in public. Named entries are listed as left
out, and their values are never read. If in doubt, don't include your settings.

## What is recorded without you

Black Box records the game itself, so your mod needn't. In a report's `game/` folder: the ship's motion, sails and rudders, sleep in
every physics step, the player, events such as boarding, saving and stutters, how the boat is built (`blueprints/`: every
object, component, collider and joint, with the plain fields of your components on her), and a snapshot of the settings, boats and cargo. The
[README](../README.md#what-is-in-a-report) lists them; what each field means is at the top of its recorder in
[`src/Game`](../src/Game). `g` (game hours) and `rt` (real seconds since start) are in nearly every record, to line yours up with them.

## Good to know

- Buffers can be written from any thread. Callbacks run on the main thread and hold up the game, so keep them short. Any that take
  50 ms or more are named in the summary.
- A callback that throws costs only its own file. The error is in the summary.
- `Lines()` on a buffer gives back what it holds, for your own tests and tools.
- Asking again for the same mod, buffer or file gives the same one, so hot reloading works. New callbacks replace old ones.
- Text is scrubbed of the user's profile folder and of what looks like a token or password. Binary files are not.
- One mod's buffers can hold 32 MB and all mods' 64 MB (the recordings of the game are not counted), unless the player changes it. Past that, the largest gives way first.
- A buffer or file name may have folders in it: `ships/one.csv`. Everything goes in `mods/<your GUID>/`.
- Don't put anything in a report that a player wouldn't expect you to know.
