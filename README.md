# Square Up

A 1v1 fighting game in Unity: simple shapes, exact hitboxes.

**Run it:** open this folder in Unity Hub with Unity 6.7 LTS (6000.7.1f1), open `Assets/Scenes/Main`, press Play.

| | Player 1 | Player 2 | Gamepad |
|---|---|---|---|
| Move, jump, crouch | WASD | Arrows | Stick or d-pad |
| Light, heavy, special, throw | F, G, H, T | `,` `.` `/` `;` (or numpad 1, 2, 3, 5) | X, Y, B, A |
| Dash | Left Shift or Space | Right Shift or numpad 0 | Right trigger |

Against the CPU and in training you can also move with the arrows and attack with J, K, L, I. P pauses, B shows hitboxes, M mutes. In training: N steps one frame, R resets, V changes the dummy.

- **Block:** hold away. Add down for lows; stand for jumps and overheads.
- **Dash:** press dash with a direction (none = away), or double tap. The start can't be hit, so it doubles as a dodge. Works once per jump in mid-air.
- **Double jump:** press up again in the air.
- **Escape a throw:** press throw.
- **Combo:** light, heavy, special, pressing each as the last one connects.

## Code

- `Scripts/Core`: the fight itself, plain C# at a fixed 60 fps. `Moves.cs` holds every pose and move, `Sim.cs` the rules, `Cpu.cs` the opponent.
- `Scripts/Game`: drawing, input, sound and menus. Rebind keys in `Controls.cs`.
- `Tests`: run them from Window > General > Test Runner, EditMode.

Hitboxes are computed from the pose on screen, so editing a move in `Moves.cs` changes how it looks and how it hits together.
