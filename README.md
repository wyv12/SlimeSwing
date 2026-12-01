# Slime Siege

A native Unity 2D platform combat game. The slime cannot jump; cross five rooms by swinging from marked tendril dots and destroy turrets with fast grapple rams.

Open **SlimeSiegeUnity/** in Unity Hub with Unity **6000.6.0f1**, then press Play in the default scene.

## Controls

- **A / D** or **Left / Right** — move and pump the swing
- **Hold Space** — swing to the nearest marked dot; release to detach
- **Aim and hold Left Mouse** — swing to a marked dot; release to detach
- **Enter** or **A/D** — start from the main menu
- **Escape** — pause or resume

The game includes a main menu, control guide, pause menu, three-heart damage UI with a brief hit reaction, turret sentries, and five side-view platform rooms. Turrets are destroyed only when the slime rams them at speed while attached to a marked dot.

Noir jazz and chase music are generated at runtime. Chase music starts when a turret has a clear line of sight to the slime; platforms block sight and shots. The project uses Unity's built-in 2D physics and legacy input backend without external input packages.
