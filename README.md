# Slime Swing

One five-room, side-view Unity platform combat game. The slime cannot jump and swings between marked tendril dots to cross each arena.

Open **SlimeSwingArena/** in Unity Hub with Unity **6000.6.0f1**, then press Play in the default scene.

## Controls

- **A / D** or **Left / Right** — move and pump your swing
- **Hold Space** — swing to the nearest marked dot
- **Aim at a marked dot and hold Left Mouse** — swing to that dot
- **Release Space or Left Mouse** — detach
- **Escape** — pause or resume

There is no jump or standalone attack. A fast collision with a turret while attached to a marked dot destroys it; other turret contact damages the slime. Damage causes a brief knockback, red flash, shake, hit message, sound, and slime squash without restarting the room or restoring destroyed turrets.

The main menu lists controls and toggles sound effects. Noir-jazz music shifts to a faster chase loop when a sentry has an unobstructed line of sight; platforms block both sight and shots. The pause menu includes resume, restart, sound, and return-to-menu options.

The music is generated locally at runtime, so the project needs no external audio packages or downloads.
