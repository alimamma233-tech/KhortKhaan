# Khort'Khaan Copilot Instructions

- Project: Khort'Khaan, Unity 6 (`6000.6.11f1`) with URP.
- Use the new Input System (`UnityEngine.InputSystem`); do not introduce legacy input APIs.
- Keep gameplay responsibilities decoupled in the existing `Assets/Scripts/` files:
  - `PlayerMotor.cs`: player movement and dash.
  - `PlayerStats.cs`: health, stat scaling, kill milestones, harvest buffs, and run reset.
  - `PlayerCombat.cs`: melee, hitstop, and camera shake.
  - `EnemyTarget.cs` / `EnemyChaser.cs`: enemy health and drops / chase and attack.
  - `PlunderPickup.cs`, `ArenaSpawner.cs`, and `PlunderHud.cs`: pickups, spawning, and HUD.
- Use `Time.deltaTime` for scaled gameplay timing. Use `Time.unscaledDeltaTime` for cooldowns or visual feedback that must continue during hitstop.
- For temporary renderer feedback, prefer `MaterialPropertyBlock` over instantiating or mutating shared materials; support URP color properties.
- Keep scene setup explicit and serialized references assigned. Preserve Unity `.meta` files and avoid hand-editing generated project files.
- Keep changes minimal and consistent with existing patterns. Avoid unrelated features, save/load systems, inventory UI expansion, and extra scenes.

## Required combat architecture
- `PlayerMotor.cs` is the sole owner of `CharacterController.Move()`, gravity, grounding, movement dashes, and external combat impulses.
- `PlayerStats.cs` owns health, damage/speed scaling, kill milestones, harvest buffs, Hunger Overclock momentum, and run reset.
- `PlayerCombat.cs` owns the melee combo, input buffer, Dash-Strike, Runic-Bio Shockwave, hitstop, camera punch, and temporary VFX.
- `ThirdPersonCamera.cs` owns orbit camera behavior, shoulder offset, floor/obstacle clamps, and cursor lock.
- `EnemyTarget.cs` and `EnemyChaser.cs` own enemy health/feedback/drops and chase/telegraph/attack/stagger behavior.
- `DifficultyDirector.cs` and `ArenaSpawner.cs` own time/kill difficulty, threat tiers, and weighted Credit Director waves.
- `PlunderHud.cs` owns gameplay telemetry only.

Use only `UnityEngine.InputSystem`. Gameplay uses `Time.deltaTime`; cooldowns, telegraphs, stagger, and visual feedback use `Time.unscaledDeltaTime` where hitstop is involved. Hitstop must always restore `Time.timeScale = 1f`. Preserve Force Text serialization and Visible Meta Files.

Zero-scope-creep guardrails: no save/load systems, extra scenes, inventory expansion, duplicate scripts, or duplicate runtime GameObjects.
