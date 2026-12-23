# Square Up

A 1v1 fighting game in Unity: simple shapes, exact hitboxes.

**Run it:** open this folder in Unity Hub with Unity 6.7 LTS (6000.7.1f1), open `Assets/Scenes/Main`, press Play.

| | Player 1 | Player 2 | Gamepad |
|---|---|---|---|
| Move, jump, crouch | WASD | Arrows | Stick or d-pad |
| Light, heavy, special, throw | F, G, H, T | `,` `.` `/` `;` (or numpad 1, 2, 3, 5) | X, Y, B, A |
| Dash | Left Shift or Space | Right Shift or numpad 0 | Right trigger |
| Weave (hold, then up or down) | Q | Right Ctrl or numpad 4 | Left trigger |

Against the CPU and in training you can also move with the arrows and attack with J, K, L, I. P pauses, B shows hitboxes, M mutes. In training: N steps one frame, R resets, V changes the dummy.

- **Block:** hold away. Add down for lows; stand for jumps and overheads.
- **Parry:** tap toward your opponent up to 6 frames before a hit lands. You take nothing and can act at once while they finish the move. It stops strikes and projectiles, not throws, only works on the ground, and mashing won't work: one try every 20 frames.
- **Weave:** hold weave and press down to duck under highs, mids and projectiles, or up to hop over lows, ground waves and throws. The dodge lasts 14 of its 20 frames. You can attack out of it after frame 8, but that ends the dodge. Guess wrong and you get hit.
- **Dash:** press dash with a direction (none = away), or double tap. The start can't be hit, so it doubles as a dodge. Works once per jump in mid-air.
- **Dash cancel:** dash to cut an attack short, on the ground or in the air. Once it hits or is blocked you can dash at once; if it misses, halfway through its recovery. You can attack 4 frames into the dash (9 if they blocked), but this dash can be hit. Up to 2 per combo. Throws and parried attacks can't be cancelled.
- **Sprint:** double tap forward or back and hold the second tap. You can attack or jump out of it, but not block.
- **Double jump:** press up again in the air.
- **Escape a throw:** press throw.
- **Combo:** light, heavy, special, pressing each as the last one connects.

- **Counters and teleport:** you build up to 3 counters over time, faster by hitting and blocking. Tap weave on its own up to 12 frames before a hit, throw or projectile lands to spend one and reappear behind your opponent. Mistimed taps cost nothing, but you can't try again for half a second.
- **Juggle:** the uppercut (away + heavy) launches. Hold up as it hits to jump after them, then chain lights into a heavy in the air, or double jump or air dash to keep going. You can also hit them as they fall. Each hit lifts less, and after 6 they can't be hit until they land.
- **Recover:** knocked down, press any attack within 10 frames to get straight up, holding a direction to roll. Launched, press one once 24 frames have passed without being hit to flip out.
- **Clash:** equal strikes landing within 3 frames of each other cancel out. Press again: special beats heavy, heavy beats light, equal clashes again. Press nothing and you can block instead.
- **Reading attacks:** the fist or foot about to hit glows. White: block either way. Green: crouch. Orange: stand. Purple: can't be blocked.

## Play online with Tailscale

1. Both players install [Tailscale](https://tailscale.com/download) and sign in. You need to be on the same tailnet, or one of you shares their computer with the other.
2. Both open the same version of the game, pick a fighter, then choose Online and Connect.
3. One player clicks the other's computer, or types its Tailscale address.

No server or port forwarding. If a call isn't answered, allow the game (or the Unity editor) through the firewall: it uses UDP port 47777.

## Code

- `Scripts/Core`: the fight itself, plain C# at a fixed 60 fps. `Moves.cs` holds every pose and move, `Sim.cs` the rules, `Cpu.cs` the opponent.
- `Scripts/Core/Net`: online play. `Rollback.cs` keeps both sides in step from inputs alone, `NetGame.cs` is the connection, `Tailnet.cs` finds devices. If you change the rules in `Sim.cs`, bump the number in `HashRules` in `Moves.cs` so old versions refuse to connect.
- `Scripts/Game`: drawing (`View.cs`), animation smoothing (`Motion.cs`), input, sound and menus. Rebind keys in `Controls.cs`.
- `Tests`: run them from Window > General > Test Runner, EditMode.

Hitboxes are computed from the pose on screen, so editing a move in `Moves.cs` changes how it looks and how it hits together. Movement between poses is smoothed for display only; strikes are drawn exactly, and the hitbox view shows the exact pose.
