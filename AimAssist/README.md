# shwng's Aim Assist

Small aim assist for offline SPT, made for recording videos. When a hostile bot's head is inside an imaginary circle at the screen center, the view turns toward it smoothly (no snapping).

- **Settings (F12 → Aim Assist):**
  - On/off and an optional Toggle Key; Only While Aiming.
  - Circle Radius (degrees), Max Distance.
  - Smooth Time, Max Turn Speed, Engage Time.
  - Visible Only, Only Hostile Bots.
  - Crosshair and circle drawing.
- **Install:** put `shwng.AimAssist.dll` in `BepInEx\plugins\`.
- **Build:** `dotnet build -c Release` (copies the DLL to `BepInEx\scripts` for hot reload).
