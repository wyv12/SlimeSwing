# Slime Swing

One fixed-screen, five-arena Unity game. The slime cannot jump. Swing between platforms with a glowing tendril, then destroy every turret in each room.

Open **SlimeSwingArena/** in Unity Hub with Unity **6000.6.0f1**, then press Play in the default scene.

## Controls

- **A / D** or **Left / Right** — move along platforms
- **Aim at a glowing knot and hold Left Mouse** — grapple and swing
- **Release Left Mouse** — detach
- **E** or **Right Mouse** — nearby tendril strike
- **Escape** — pause or resume

A turret can be destroyed by a tendril strike, a fast grapple ram, or rising contact from below. Turret and bullet collisions are handled by 2D trigger contacts. Damage spends one heart and causes a brief knockback, red flash, shake, hit message, sound, and slime squash without restarting the room or restoring destroyed turrets.

The main menu lists controls and toggles sound effects. Noir-jazz music shifts to a faster chase loop when a sentry has an unobstructed line of sight; platforms block both sight and shots. The pause menu includes resume, restart, sound, and return-to-menu options.

The music is generated locally at runtime, so the project needs no external audio packages or downloads.
