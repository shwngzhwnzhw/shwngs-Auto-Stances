# shwng's Deep Fried Headsets 5.0.0

Client (BepInEx) rewrite of the old Deep Fried Headsets server mod for SPT 4.1.x. Every setting is in F12 and changes the sound **live**: no restart, no re-equipping.

Install: `BepInEx\plugins\` (or `BepInEx\scripts\` with ScriptEngine). Remove the old server mod from `SPT\user\mods\` if you have it, or both will stack.

## Settings (F12)

- **dB settings are added** to every headset's own value (0 = vanilla). **Multipliers** use 1 = vanilla.
- **General**: Enabled (switch it while listening to compare with vanilla), Toggle Key, Affect Helmet Muffling, Log Values.
- **Volume**: Headset, Outside Sound (dry), Ambient, Reverb.
- **What The Headset Amplifies**: Your Sounds, Other Players And Bots, Guns, Ambient, Environment (Common / Nature / Technical), Reverb.
- **Compressor**: Gain, Threshold (dB), Attack, Release (multipliers).
- **EQ And Filters**: EQ band gain / frequency / width, highpass, lowpass.
- **Other**: Distortion, Hearing Distance (rolloff).

Defaults sound close to the old mod's shipped config.

## Changes from the 4.0 server mod

- Runs on the client. The game's headset template is swapped for a tuned copy when it is applied, so settings update instantly.
- dB values are offsets instead of multipliers. The old `HeadphonesMixerVolume x2` did nothing on headsets at 0 dB, and made the one headset at -5 dB quieter.
- New: separate Environment send levels (Common / Nature / Technical), added to headsets in newer Tarkov versions.
- Fixed clamps to real Unity mixer ranges. For example, EQ gain is linear 0.05–3, not ±10.
- Hearing Distance is now a real multiplier. The old "multiplier" was `max(value, headset)`, which did nothing.
- Helmet muffling without a headset is left alone unless you turn it on.
