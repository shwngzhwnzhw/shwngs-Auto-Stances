# shwng's Auto Stances

Automatic weapon stances for SPT. No hotkeys: the weapon moves between **High Ready**, **Low Ready**, **Canted** and **Tucked** on its own, based on what you're doing. Every move runs on physical springs that stay stable at any frame rate.

## Requirements

- SPT 4.1.x

## Install

Extract the zip into your SPT folder, so you get `BepInEx\plugins\AutoStances\shwng.AutoStances.dll`.

## What it does

Rules are checked top to bottom, and the first match wins:

| Situation | Stance |
|---|---|
| Aiming (ADS) | Default (normal sights) |
| Reloading, inspecting, checking the weapon, clearing a malfunction | High Ready |
| Sprinting | High Ready (optional compact sprint animation for light, short weapons, off by default) |
| Firing from the hip | Canted, or Default if "Use Default Stance Too" is on. The first press only readies the weapon, the next one fires (advanced: "First Shot Readies Weapon"); if the weapon is already ready, it seats into the shoulder |
| Closed door in front of you, walking into a doorway, an enemy about to run into view, peeking around a corner | Ready (Canted, or Tucked / Default like hip fire) for a moment |
| Enemy close (20 m) and near the center of the screen | Canted |
| Corridor, doorway or small room | Tucked (weapon pulled in to the body) |
| Anything else | High Ready while moving, Low Ready while standing |

Also:
- **Pistols never cant.** They use Default instead (configurable).
- **Only compact weapons cant.** Weapons that are too heavy, long or unwieldy for the compact sprint (same limits) use Tucked instead, or Default if "Use Default Stance Too" is on.
- **Weapon light or laser on:** no High/Low Ready (the beam would point at the ceiling or floor), Canted instead (configurable).
- **Aiming in and out:** the weapon comes up to your eye along a curved, weighted path from whatever stance it was in, and the scope zoom waits until it has arrived. Coming out of ADS mirrors this.
- **Camera offset** and an **extended FOV slider** (outside 50-75) are included.

## Settings

Open the Configuration Manager (F12 in SPT):

Shown by default:
- **Use Default Stance Too**: lets the vanilla pose be used for hip fire (and with a light/laser on) instead of Canted.
- **ADS Transition Speed**: speed of every weapon move, keeping its shape: into and out of ADS, and between stances.
- **Wiggle Amount**: one slider for how much the weapon bounces on stance changes and going in/out of ADS. 0 = smooth, no bounce. 0.75 = default. 2 = very springy.

Everything else (stance poses, springs, ADS timing, sensors, camera/FOV) is under **Show advanced settings**, in its own category. All of it applies live.

Transition curves (the path the weapon takes between stances) are in `BepInEx\config\shwng.autostances.curves.json`. The file is created on first start and reloads in game as soon as you save it.

## Credits

- Stance system, camera offset, compact sprint and FOV range carry on from the author's earlier mod (FpsCameraStances).
- Closed-form (analytic) damped harmonic oscillator after Ryan Juckett, ["Damped Springs"](https://www.ryanjuckett.com/damped-springs/) (2012).

## License

CC BY-NC 4.0: free to share and adapt with credit, no commercial use. Full text: https://creativecommons.org/licenses/by-nc/4.0/
