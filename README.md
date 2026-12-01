# ᚲᚺᛟᚱᛏ×ᚲᚺᚨᚨᚾ — Khort'Khaan

Team: `ᛖᚨᛖ`

Khort'Khaan is a third-person Unity 6 URP arena combat prototype built for `6000.6.11f1`. It uses the Unity new Input System and a decoupled C# gameplay architecture.

## Stack
- Unity 6 / Universal Render Pipeline
- `UnityEngine.InputSystem`
- `CharacterController` player movement
- Text-serialized Unity scenes and visible `.meta` files

## Architecture
- `PlayerMotor.cs`: movement, gravity, movement dash, and the only `CharacterController.Move()` authority.
- `PlayerStats.cs`: health, scaling, kills, milestones, harvest buffs, Hunger Overclock, and resets.
- `PlayerCombat.cs`: melee combo, input buffer, Dash-Strike, shockwave, hitstop, punch, and VFX.
- `ThirdPersonCamera.cs`: RoR2-style shoulder camera, orbit, safety clamp, and cursor lock.
- `EnemyTarget.cs` / `EnemyChaser.cs`: enemy health, feedback, drops, knockback, stagger, telegraphs, and attacks.
- `DifficultyDirector.cs` / `ArenaSpawner.cs`: run difficulty coefficient, tiers, and weighted Credit Director waves.
- `PlunderHud.cs`: HP, kills, damage, speed, overclock, cooldown, run timer, and difficulty telemetry.

## Controls
- Primary: Left Mouse / J
- Secondary Dash-Strike: Right Mouse / E
- Utility Shockwave: Q / R
- Movement: WASD / Arrow keys
- Movement dash: Left Shift
