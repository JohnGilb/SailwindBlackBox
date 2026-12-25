# Using Black Box from your mod

Black Box records every line your mod logs through BepInEx, at every level, even those that `LogOutput.log` leaves out. If that
is all you need, you are done.

## Setting up

1. Copy [`BlackBoxClient.cs`](https://raw.githubusercontent.com/JohnGilb/SailwindBlackBox/main/client/BlackBoxClient.cs) into your
   project, as it is. Don't reference `BlackBox.dll`.
2. Register in `Awake`, and record something:

   ```csharp
   using BepInEx;
   using BlackBoxReports;

   [BepInPlugin("com.example.mymod", "My Mod", "1.0.0")]
   public class MyPlugin : BaseUnityPlugin
   {
       private BlackBoxClient.Buffer _speeds;

       private void Awake()
       {
           var box = BlackBoxClient.Register("com.example.mymod"); // your own GUID
           _speeds = box.Buffer("speeds.txt");
           _speeds.Write("My Mod is recording");
           box.AddSummary(() => "everything is fine");
       }
   }
   ```

That is all. Players don't need Black Box: without it, the same calls do nothing.

[`samples/BlackBoxSample`](../samples/BlackBoxSample/SamplePlugin.cs) is a complete mod that uses nearly everything below.

### Check that it works

Start the game with Black Box and your mod. In the main menu, press **Ctrl+F12** and click **Write report**: the folder with the zip
opens. In the zip, `mods/com.example.mymod/speeds.txt` has your line, and `summary.txt` lists your mod under "mods recording here".

If something is missing, look in `summary.txt` under "trouble making this report", which has whatever your callbacks threw, and in the
BepInEx log for a warning from "Black Box client". Each kind of call that fails is logged there once.

### Loading order

You don't have to care. If Black Box loads after your mod, what you set up and wrote until then (up to 100 calls) is passed on to it.

Only `box.Installed` and `buffer.Enabled` can still be false in your `Awake` for that reason. If you look at them there, have Black Box
load first:

```csharp
[BepInDependency("com.johngilb.blackbox", BepInDependency.DependencyFlags.SoftDependency)]
```

### Keeping your copy up to date

You don't need to. Your copy goes on working with newer versions of Black Box. Copy the file again when you want something it
doesn't have yet.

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
