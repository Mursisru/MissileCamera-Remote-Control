# Changelog

All notable changes to **MissileCamera: Remote Control** are documented in this file.

## [Unreleased]

## [2.1.3] - 2026-08-24

> [!IMPORTANT]
> Pair with MissileCamera **2.1.2**. Game `Gun.Fire` rename (`firingUnit`) used to abort Harmony PatchAll — RC launch stamps never applied, so TAKE (Fullscreen and NOXMFD) did nothing.

### Fixed

- Fire Harmony prefixes no longer bind original argument names (`owner` vs `firingUnit`); launch identity stamps and TAKE work again.
- Harmony class patches are applied one-by-one so a single signature mismatch cannot drop the rest of the launch/TAKE chain.

## [2.1.2] - 2026-08-24

> [!IMPORTANT]
> Pair with MissileCamera **2.1.2** so fullscreen HUD shows RC clone names.

### Fixed

- RC clones no longer revert to vanilla identity when rail/bay spawn is delayed or a stock munition launches in between (`LaunchRcCapture` stamps the firing Weapon, not the next `SpawnMissile` for that aircraft).
- Flying instance binds the cloned `MissileDefinition` so HUD/encyclopedia names stay on the RC designation.

## [2.1.0] - 2026-08-22

> [!IMPORTANT]
> **NOXMFD bridge release** — RC control and feed work when MissileCamera `McBridge.RequestCapture` is active. Pair with MissileCamera **2.1.0**.

### Added

- **NOXMFD bridge capture** — `IsControlAllowed` and feed camera resolve when MissileCamera `McBridge.RequestCapture` is active (headless seeker for browser MFD).
- Release grace (~0.75 s) when bridge/fullscreen gate drops while still controlling.

### Fixed

- Aim reticle / mouse guidance feed-camera fallback for headless bridge rendering.
- `IsRealFullscreenActive` gating for on-screen FS reticle (bridge preview no longer treated as true fullscreen).

## [2.0.2] - 2026-08-20

### Fixed

- Missiles without a target stayed on `IgnoreCollisions` — enemies could not hit them (`RcTangibleEnsure` + Seek postfix).
- `AimInputMode` config: Configuration Manager dropdown; WASD/Arrows via Rewired keyboard (not flight axes); pending aim cleared on mode switch (mouse lag after WASD).
- Manual detonate (FS+RC Space): key poll via passthrough + Rewired when Harmony eats Space.

## [2.0.0] - 2026-08-10

Major release consolidating everything since **1.0.0**.

### Added

- Formation follow (`P`) with optional `Control.AutoFormationFollow`; cruise heading-copy + terminal latch onto shared impact.
- Aim input modes: Mouse / WASD / Arrows / NumPadArrows / Custom (`CustomAim` binds).
- Whitelist expansions: **AGM-68D**, **AAM-46 Longstrong**, **76mm DLG Shell**; shared `WeaponInfo` stacking.
- `General.AllowAnyMunition` (default **false**): official RC clones only unless enabled.
- Manual detonate (FS+RC Space); AAM proximity burst gates; FOLLOW / AFTERBURNER HUD banners.
- Soft Missile Camera dependency: missing MC → EN install prompt; RC stays off until MC is present.
- GitHub update check vs latest full release; one EN prompt per session + Don't show again; silent when offline.
- Hot-path Seek skip-set, proxy/suppress latches, living RC registry, aim write dedupe.

### Fixed

- Formation weave / trail-past-marker (heading copy + impact latch).
- Aim converge to direction marker under gLimit; anti reverse-flip; dive ray-resolve.
- Target-lost cruise loiter; ballistic/long-flight terrain sink; impact fuse / cook-off false detonations.
- Afterburner / FOLLOW split; degraded DL no longer kills AB from optical LoS alone.
- AGM-68D / AAM-46 clone source guards (no AGM-48 / AAM-29).

### Changed

- Soft `BepInDependency` on Missile Camera (was hard fail).
- Official RC identity no longer treats bare `[DL]` / `[SATCOM]` name prefixes as controllable.

## [1.9.9] - 2026-08-09

Pre-release on `dev` since **1.0.0**.

### Added

- GitHub update check (`Updates.CheckForUpdates`): compare `AppVersion` to latest full release; one EN prompt per session with “Don't show again”; silent when offline. Shows as soon as the check finishes (no delay); notes if MC is also outdated.
- Soft MC dependency gate: if Missile Camera is missing, offer install URL; decline keeps RC off until MC is present.
- Formation follow (`P`): allied RC missiles hold ahead/behind slots parallel to the lead aim ray; optional `Control.AutoFormationFollow`.
- Aim input modes: Mouse / WASD / Arrows / NumPadArrows / Custom (`CustomAim` binds).
- Whitelist expansions: **AGM-68D** (AGM-68 / `AGM_heavy*` only), **AAM-46 Longstrong** (AAM-36 only), **76mm DLG Shell** (player-controllable).
- Shared `WeaponInfo` so RC mounts stack correctly in loadouts.
- `General.AllowAnyMunition` (default **false**): when off, only official RC clones are remote-controllable; when on, any allied LocalSim munition.
- FOLLOW / AFTERBURNER status HUD while controlling.
- Hot-path Seek skip-set, proxy/suppress latches, living RC registry, aim write dedupe.

### Fixed

- Target-lost cruise loiter (DetonateGate only while player owns the missile).
- Ballistic / long-flight terrain tunneling and soft-land sink.
- Dive flattened by height clamp → ray-resolve along look / sea plane.
- Random sharp reverse turns (zenith snap, mouse spikes, aim behind nose, formation lateral).
- Formation chasing a marker behind the nose (braking / weird turns).
- FOLLOW forcing afterburner; AB gated on motor fuel.
- Mid-flight blast cook-off false detonations; raised lethal cook-off thresholds.
- AGM-68D never cloned from AGM-48 (`AGM1*`); AAM-46 never from AAM-29.

### Changed

- Official RC identity no longer treats bare `[DL]` / `[SATCOM]` name prefixes as controllable (blocks third-party naming hijacks).
- Afterburner / FOLLOW UX split; degraded DL no longer kills AB solely from optical LoS.

## [1.0.0] - 2026-08-01

First public release.

### Added

- BepInEx 5 addon with hard dependency on [MissileCamera](https://github.com/Mursisru/MissileCamera).
- Whitelisted RC mount clones (DL / SATCOM) with hardpoint-compatible injection and encyclopedia entries.
- Fullscreen remote control: world-space mouse aim, throttle, afterburner, FS missile picker (`L`).
- Datalink quality for DL clones; SATCOM always full link; host→client afterburner VFX sync.
- MP server presence handshake (fail-closed for clients when the server lacks this addon).
- AI loadout swap to RC clones (`AiEquipRcClones`, default on). Bots do not remote-pilot.
- Auto-exit MissileCamera Fullscreen when the tracked local aircraft is destroyed.
- Hot-path performance pass (no render Hz / quality changes): Seek early-out, FS frame cache, edge-only VFX/throttle/proxy writes, Steering-only seeker suppress, allocation-free retarget input.

### Changed

- Default binds: `T` take/release, `L` list, Left Shift afterburner, Right Shift / Right Ctrl throttle, mouse aim.
- RC munitions cost **+10%** vs stock (persists across `WeaponMount.Initialize`).
- Spectator `K`→RC engage removed — RC only from MissileCamera Fullscreen while flying.

### Fixed

- Afterburner / `Motor.Thrust` Harmony chain (Spawn parameter name + PatchAll isolation).
- Terminal cruise seeker stealing aim under RC; proximity fly-by airburst while controlling.
- Aim/reticle sync after feed `SyncPose`; RC display names on HUD / map / killfeed.

### Pre-release

Internal `0.0.x` builds (2026-08-01) covered scaffolding and the fixes listed above before this public tag.
