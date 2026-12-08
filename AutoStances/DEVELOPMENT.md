# AutoStances: development notes

## Build

```powershell
dotnet build -c Release                                      # -> BepInEx\scripts (hot reload)
dotnet build -c Release -p:DeployMode=plugins                # -> BepInEx\plugins (normal install)
dotnet build -c Release -p:Pack=true -p:DeployToGame=false   # -> dist\AutoStances-<version>.zip
```

`GameDir` defaults to two folders up (`dev\..\..`); override it with `-p:GameDir="X:\EFT"`. Only one copy of the DLL may be installed. Each deploy deletes the copy in the other folder.

`DebugType=embedded` is required: ScriptEngine reads the DLL with symbols and refuses to load it without them.

## Hot reload (no game restart)

`BepInEx\plugins\ScriptEngine.dll` (BepInEx.Debug r11.2) loads plugins from `BepInEx\scripts`. Its config is `BepInEx\config\com.bepis.bepinex.scriptengine.cfg`:

- `LoadOnStart = true`
- `EnableFileSystemWatcher = true` (reloads ~1 s after the DLL changes)
- F6 reloads manually

On reload the old copy removes its patches and offsets (`Plugin.OnDestroy`). Every load gets its own Harmony id (`Plugin.PatchId`), so the old copy can't remove the new copy's patches. Every new patch needs this constructor:

```csharp
public MyPatch() : base(Plugin.PatchId(nameof(MyPatch))) { }
```

## Tests (no game needed)

```powershell
dotnet run --project ..\AutoStances.Tests
```

Covers spring FPS independence, the FOV clamp lookup, the tight-space scoring scenes, the tight-space ray budget (`RingBudget`) and the ready-trigger math (peek, approaching enemy path, doorway).

## Code layout

| File | What |
|---|---|
| `Plugin.cs` | Entry point: binds config, enables each patch on its own, ticks once per frame, saves config changes, `Perf` |
| `Settings.cs` | All config entries (everything advanced except "Use Default Stance Too", "ADS Transition Speed", "Wiggle Amount") |
| `StanceDirector.cs` | Stance rules, springs, ADS entry/exit coupling, once per frame |
| `DampedSpring.cs` | Closed-form damped spring, stable at any FPS |
| `CurveTransition.cs` | Curve-shaped transitions, `BepInEx\config\shwng.autostances.curves.json` |
| `Sensors.cs` | Enemy in the screen circle |
| `SpaceSensor.cs`, `SpaceScore.cs` | Tight-space ring of rays + pure scoring and ray budget (`RingBudget`) |
| `WeaponActivity.cs` | Reload / inspect / malfunction detection |
| `WeaponDevices.cs` | Flashlight / laser on |
| `ReadyTriggers.cs`, `ReadyMath.cs` | Ready triggers (closed door, doorway, approaching enemy, peek, first press in every stance) + their pure math |
| `HipFire.cs` | Holds the first hip shot until the weapon is in its hip-fire stance |
| `TacSprint.cs` | Compact sprint animation in high ready |
| `EventKicks.cs` | Optional spring kicks on weapon animation events |
| `Patches/*` | Harmony patches (springs, ADS camera, FOV, trigger, animation events, inspect) |

## Weapon offset axes

From the decompiled `ProceduralWeaponAnimation` (`WeaponRootAnim.localPosition = HandsPosition.Get() + recoil`, rotation `Euler(x, 0, z) * Euler(0, y, 0)` in `WeaponRootAnim.parent` space):

| Spring | X | Y | Z |
|---|---|---|---|
| `HandsRotation` | pitch, + = muzzle down | roll, + = top of the weapon right | yaw, + = muzzle right |
| `HandsPosition` | + = right | + = **back** (toward the shooter) | + = **up** |

- **Settings and curves:** use (pitch, yaw, roll) and (right, up, forward) with their plain meaning. `PoseConfig.Rotation` and `Settings.SpringPosition` convert to the spring order: `(right, -forward, up)`.
- **Before 1.1.0:** "Up" drove spring Y and "Forward" drove spring Z. `Settings.MigratePositionAxes` (cfg without `Position Axes Version`) and `CurveTransition.MigrateAxes` (curves file without `"axes": 2`) convert old values once, keeping the motion.

## Performance notes

- Config: `Settings.Bind` turns `SaveOnConfigSet` off (BepInEx would rewrite the whole file on every `Bind` and every change). `Plugin` saves 1 s after the last change and in `OnDestroy`. Don't call `Config.Save()` elsewhere.
- Tight-space rays run on a time budget (`RingBudget`): the ring refreshes in "Ring Refresh Time" (0.075 s) while moving, in 0.75 s while standing still (within 10 cm of the last full ring) or aiming; a full ring is cast at once when aiming ends.
- Cached weapon data (`WeaponDevices`, `TacSprint` stats) refreshes on weapon change, on the `ModChanged` / `FoldOn` / `FoldOff` / `MagIn` animation events, and every 3 s as a fallback.
- Measuring in game: F12 > advanced > "3. Debug" > "Log Performance". Every 10 s a `perf ...` line goes to `BepInEx\LogOutput.log` (Tick average / max and tight-space ray cost, in microseconds).
- Ready triggers (only while no higher rule decides): doorway probes ~13 rays every 0.1 s while walking, peek 1 sphere cast every 0.05 s, approaching enemy pure math every 0.1 s plus at most 2 linecasts for a fast enemy whose path enters the circle, door is a field read. Log strings are only built when "Log Ready Triggers" is on.
- `Plugin.Update` backs off for 2 s after 5 quick `Tick` exceptions.
- Hot paths: no LINQ, no string building, no 3+ argument `Mathf.Max` / `Min`.
