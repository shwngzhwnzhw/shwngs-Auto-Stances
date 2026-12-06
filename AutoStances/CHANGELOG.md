# Changelog

## Unreleased

### Added
- **First Shot Readies Weapon** (on by default, advanced settings): pressing fire without aiming while in High Ready or Low Ready no longer shoots. It only brings the weapon into its hip-fire stance (Canted, Tucked or Default, whichever fits), and the next press shoots.
  - The weapon stays ready for 3 seconds (*First Shot Ready Hold*).
  - In any other stance (Tucked, Canted, Default) or while aiming, the first press shoots right away, without waiting for the weapon to move.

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
