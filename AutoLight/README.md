# shwng's Auto Light

When you press the tactical device key, the mod reads the brightness of a circle at the screen center and picks the mode for you:

- **Dark:** flashlight + laser.
- **Bright:** laser only.

It works with combo devices (light and laser in one) and with a separate light and laser. Pressing again while a device is on turns everything off. With night vision or thermals on, the key works as in vanilla.

- **Settings (F12 → Auto Light):** Enabled, Dark Threshold, Sample Radius, Show Reading (shows the measured brightness, for tuning).
- **Install:** put `shwng.AutoLight.dll` in `BepInEx\plugins\`.
- **Build:** `dotnet build -c Release` (copies the DLL to `BepInEx\scripts` for hot reload).
