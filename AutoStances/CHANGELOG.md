# Changelog

## Unreleased

### Changed
- **ADS Transition Speed now also sets the speed of stance changes** (High Ready, Low Ready, Canted, Tucked), not only going into and out of ADS. At 1 stance changes are as before; the default 1.25 makes them a bit faster.

## 1.1.0

### Added
- **First Shot Readies Weapon** (on by default, advanced settings): pressing fire without aiming no longer shoots when the weapon isn't ready. The first press brings it into its hip-fire stance (Canted, Tucked or Default, whichever fits), and the next press shoots.
  - The weapon stays ready for 3 seconds (*First Shot Ready Hold*).
  - This works from every stance (*10. Ready Triggers* > *First Shot Readies In Every Stance*). If the weapon is already in its hip-fire stance, the first press seats it into the shoulder instead.
  - While aiming, right after a ready trigger, or with an enemy ahead, the first press shoots right away.
- **Ready Triggers** (on by default, advanced settings, *10. Ready Triggers*): the weapon comes up into its hip-fire stance (Canted, Tucked or Default) a moment before a fight can start, and stays there for Hip Fire Hold seconds:
  - **Closed door:** while you look at a closed door (its action menu is up) and while it opens.
  - **Doorway:** while you walk into a door opening (open door, empty door frame, corridor mouth into a room). Walking down a narrow corridor doesn't count.
  - **Approaching enemy:** a running enemy's path is about to cross the enemy screen circle, with a clear view. Works with any bot AI (it uses the enemy's movement, not its brain).
  - **Peek:** the view straight ahead was blocked by a nearby corner or wall, then suddenly opens up while you step or lean out. Looking around doesn't count.

### Changed
- **New defaults:** ADS Transition Speed 1.5 -> 1.25, Wiggle Amount 0.5 -> 0.75. Settings you already have are kept.

### Fixed
- **Offset Up and Offset Forward now do what their names say.** Before, "Offset Up" moved the weapon toward or away from you and "Offset Forward" moved it up or down. The same was true for the ADS kicks and the `up` / `forward` curves in `shwng.autostances.curves.json`.
  - Your settings and curves file are converted automatically on the first start: the weapon moves exactly as before, only the values move to the right slider.
  - If you shared or copied values from an older version, swap them: new Up = old Forward, new Forward = minus old Up.
  - Yaw and Roll descriptions now say which way + goes.
  - Animation Event Kicks (off by default) now push in the direction their names say.

## 1.0.1

### Changed
- **Enemies ahead are noticed faster:** checked every 0.05 s instead of 0.2 s, and the weapon starts canting 0.05 s after that instead of 0.2 s.
- **New defaults:** ADS Transition Speed 1 -> 1.5, Wiggle Amount 0.75 -> 0.5. Settings you already have are kept.
- **Compact Sprint Animation is now off by default.** If you already have the mod, turn it off in F12 (advanced settings, *8. High Ready Sprint*).

### Fixed
- A visible enemy could be missed when another one behind a wall was closer to the screen center.

### Planned
- Going from some stances into a sprint still needs adjustments. These will come in later versions.

## 1.0.0

- First release.
