# Slime Swing

A five-room, side-view platform combat game for Unity. The slime cannot jump and must swing between the marked tendril dots to cross each arena.

## Controls

- **A / D** or **Left / Right** — move and pump your swing
- **Hold Space** — swing to the nearest marked dot
- **Aim at a marked dot and hold Left Mouse** — swing to that dot
- **Release Space or Left Mouse** — detach
- **Escape** — pause or resume

There is no jump or standalone attack. A fast collision with a turret while attached to a marked dot destroys it; other turret contact damages the slime.

## Feedback and audio

- Three health pips show remaining hits.
- Taking damage flashes and shakes the screen, shows a hit message, plays a cue, and briefly knocks, flashes, tilts, and squashes the slime in place.
- Damage keeps the current room, score, and destroyed turrets. Falling out of the arena returns the slime to the room entrance.
- Original noir-jazz music plays between threats. It crossfades to a faster chase loop when a sentry has a clear line of sight to the slime; platforms block sight and turret fire.
- The main menu explains the controls and includes a sound-effects toggle. Escape opens the pause menu with resume, restart, sound, and main-menu options.

## Open in Unity

Open this folder in Unity Hub with **Unity 6000.6.0f1**, then press **Play** in the default scene. The arena, menus, sentries, and effects are created by the runtime bootstrap.

