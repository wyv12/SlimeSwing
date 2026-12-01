# Slime Swing

A fixed-screen, five-arena slime combat game for Unity. The slime cannot jump. Swing from the glowing tendril knots, then destroy every sentry in each room.

## Controls

- **A / D** or **Left / Right** — move along the platforms
- **Click a glowing knot** — latch the tendril and swing
- **Release Left Mouse** — detach
- **E** or **Right Mouse** — strike the nearest turret in range
- **Escape** — pause or resume

Touch a turret from below while rising, swing into it at speed, or strike it nearby with the tendril. Each turret is removed once and the room counter advances reliably.

## Feedback and audio

- Three health pips show remaining hits.
- Taking damage flashes and shakes the screen, shows a hit message, plays a cue, and briefly knocks, flashes, tilts, and squashes the slime in place.
- Damage keeps the current room, score, and destroyed turrets. Falling out of the arena returns the slime to the room entrance.
- Original noir-jazz music plays between threats. It crossfades to a faster chase loop when a sentry has a clear line of sight to the slime; platforms block sight and turret fire.
- The main menu explains the controls and includes a sound-effects toggle. Escape opens the pause menu with resume, restart, sound, and main-menu options.

## Open in Unity

Open this folder in Unity Hub with **Unity 6000.6.0f1**, then press **Play** in the default scene. The arena, menus, sentries, and effects are created by the runtime bootstrap.

