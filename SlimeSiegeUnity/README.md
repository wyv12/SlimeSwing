# Slime Siege

A native Unity 2D platform combat game. The slime cannot jump. Clear ten cumulative rooms by swinging from marked tendril dots and ramming turrets at speed while attached. All ten platform, grapple-point, and turret layouts are randomized when a run starts and stay fixed for that run, with more turrets appearing deeper into the run.

## Controls

- A/D or Left/Right arrows: move and pump the swing
- Hold Space: swing to the nearest marked dot; release to detach
- Aim at a marked dot and hold Left Mouse: swing to that dot; release to detach
- Enter or A/D: start from the main menu
- Escape: pause or resume

## Included

- Main menu with control guide and sound toggle
- Pause menu with resume, restart, sound, and main menu options
- Three-heart damage UI, hit flash, slime reaction, sound, and knockback without room reset
- Turrets that fire only with a clear line of sight; fast grapple rams destroy them
- Procedural noir jazz with chase music when a turret sees the slime
- Ten randomized platform levels with cumulative difficulty and level transitions

## Open in Unity

Open the existing `SlimeSiegeUnity` folder in Unity Hub with Unity 6000.6.0f1 and press Play in `Assets/Scenes/SlimeSiege.unity`. The project uses Unity's built-in 2D physics and legacy input backend, with no third-party input dependency.
