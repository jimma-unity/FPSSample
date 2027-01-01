# Follow-ups

Running list of things noticed during the Unity 6 / Entities 1.x modernisation that are worth looking at later.
Add new items as they come up; delete them when done or decided against.

## ECS / systems

- **Project-wide audit: how systems treat `DespawningEntity` (needs an in-depth pass).**
  `GameWorld.RequestDespawn` tags an entity with `DespawningEntity`, and `GameWorld.ProcessDespawns` destroys it at the end of the frame. Any system without a filter still sees the entity for that frame. Handling is inconsistent across the project. The old base classes (`ExtraComponentRequirements`, the Init/Deinit pairs) hid much of this, and hand-written systems each picked their own filters.
  Working assumption (Jim's intuition, not yet validated): **the vast majority of systems should ignore despawning entities.** Expected exceptions are the despawn handlers that target them on purpose, and systems over transient request entities that never get despawn-tagged.
  Census, 2026-12-15 (rough grep of query definitions, so verify each one): 104 systems with queries. 51 exclude `DespawningEntity`, 7 target it (despawn handlers), 12 use the Init/Deinit lifecycle bases, and **34 have no filter either way**:
  - Character: `HandleCharacterEvents`, `HandleCharacterSpawnRequests`, `HandleCharacterDespawnRequests`, `HandleDamage`, `HandleMovementQueries`, `UpdateCharPresentationState`, `GroundTest`, `UpdateCharacter1PSpawn`, `PlayerCharacterControlSystem`, `UpdateCharacterUI`.
    - `UpdateCharacter1PSpawn` also has a controlled-character check (`Exists && HasComponent<CharacterData>`) that treats a despawning character as still controlled.
  - Combat: `StartGrenadeMovement`, `FinalizeGrenadeMovement`, `RaySphereQueryReciever`.
  - Combat: `HandleSplashDamageRequests`.
    - Its `ColliderGroup` (`HitCollisionHistory`) includes despawning entities, so splash damage can hit a character in the frame it's being despawned.
  - Combat: `DamageAreaSystemServer`, `UpdateDestructableProps`, `DestructiblePropSystemClient`.
  - Projectiles: `HandleClientProjectileRequests`, `HandleServerProjectileRequests`, `DespawnProjectiles`.
  - Player / camera: `ResolvePlayerReference`, `UpdateSpectatorCam`, `HandleSpectatorCamRequests`, `UpdateSpectatorCamControl`, `UpdatePlayerCameras`, `UpdateNamePlates`.
  - Misc: `ClientFrontendUpdate`, `UpdatePresentationOwners`, `UpdateReplicatedOwnerFlag`, `GameModeSystemClient`, `GameModeSystemServer`, `SpinSystem`, `TeleporterSystemClient`, `TeleporterSystemServer`.
  
  Some of these are request-entity handlers where the filter doesn't matter. The rest need a decision per system. Also check the 51 that exclude it are excluding for a reason, and that the lifecycle bases behave consistently.
- **Systems that deliberately keep a `ToEntityArray` snapshot**, because their loop makes structural changes that would invalidate a `SystemAPI.Query` enumerator:
  - `UpdateCharacterUI`: calls `m_world.Spawn<IngameHUD>` inside the loop. It could be split into collect and spawn phases like `UpdateCharacter1PSpawn` if we want it on `SystemAPI.Query`.
- **`UpdateDestructableProps` / `DestructiblePropSystemClient`** (`Game/Systems/DestructibleProp/`) still use a `QueryBuilder` + `ToEntityArray(Temp)` snapshot, and their comments claim `SetActive` can create or destroy entities. Checked 2026-12-15, and that's not true: the barrel's collision/shatter objects carry no `GameObjectEntity`, only the root does, and no scene instance adds one. Safe to convert to `SystemAPI.Query` and drop the comments.
- **`CharacterSystemShared.cs` tidy-ups:**
  - `UpdateCharPresentationState`: use `RefRW<CharacterInterpolatedData>` and drop the two `SetComponentData` write-backs and the re-read.
  - Ground-test system: sizes the raycast arrays with `CalculateEntityCount()` and then fills them from a separate query loop plus a `List<Entity>`. Use one `ToEntityArray(Temp)` to remove the count-sync risk.
- **`ECS/BaseComponentDataSystem.cs` Init/Deinit bases:**
  - `IsEmpty` early-outs.
  - Batch `EntityManager.AddComponent(entityArray, type)` instead of an ECB.
  - `Temp` instead of `TempJob`.
  - `GetComponentOrderVersion` could replace the "rebuild everything" Fan/Twist/TranslateScale spawn/despawn pairs.
- **`TempJob` → `Temp`** for arrays that never leave the frame (many call sites).
- **Obsolete `RaycastCommand` constructor** warnings.
- **A character that is teleported out of a damage area keeps taking its damage.** The area's `OnTriggerExit` isn't called, so the character stays in its list, and going back in adds it a second time (double damage). Falling out works. Found 2027-01-01 by moving a character with `CharacterTeleportData` in `preview level_01`; the code from before the conversion to plain data does the same. The cause isn't known yet. The game levels don't show it, because all their areas kill instantly; only `testlevel` has one that doesn't.
- **`MoverUpdate`** (`Game/Systems/Platform/Mover.cs`) has an unconditional `continue` (platforms disabled upstream), which causes a CS0162 unreachable-code warning.

- **Second `preview` in one Play session: fixed for barrels and SubScenes (2026-12-29).** Plain Play, then `boot`, then `preview` keeps the open scenes but replaces the ECS world, and anything registered only in `OnEnable` is then missing.
  - Fixed: barrels lost their `DamageEvent` buffer, which froze the loops. `HitCollisionOwner` now adds it through `IEntitySetup`, which `GameObjectEntity` calls each time it creates the entity.
  - Fixed: SubScenes weren't registered with the new world, so there were no baked spawn points and the character fell out of the level from (0, 0.2, 0). `LevelManager.AreSubScenesLoaded` registers them again. An open SubScene is baked after that, so it now waits for it too (2026-12-31); before, its entities got no network id.
  - Fixed: the barrels' colliders kept pointing to their old entity (`HitCollision.owner`), so a barrel exploding next to another one froze the loops. `DestructiblePropPresentation` now sets the link in `SetupEntity`.
  - Same pattern, not checked: `Character` also uses its entity in `OnEnable`.

- **In the Editor, starting a game loop while another runs fails.** `client localhost` during preview throws `Attempting to add system 'DestroyDespawning' which has already been added to world` from the `GameWorld` constructor, and `Game` falls back to no loop at all. The Editor allows several loops at once, but every `GameWorld` uses the one default ECS world. Workaround: run `boot` first, or repeat the command once the loops are gone. Found 2026-12-29.

- **SubScenes: all spawn points and capture points of the three levels are baked.** They live in `<level>_Entities.unity`: home-base spawns since 2026-12-29, capture points with their spawns since 2026-12-31 (`CapturePointData`, `CapturePointSpawn`). Game code reads only the baked data, so a `SpawnPoint` or `CapturePoint` placed outside a SubScene has no effect.
  - Server camera spots are baked too (2026-12-29). `ServerCameraSystem` reads only the baked `ServerCameraSpotData`, so a `ServerCameraSpot` placed outside a SubScene has no effect.
  - Next candidates: `DamageArea` (15; needs a box check instead of PhysX triggers; 6 of them sit inside elevator and furnace objects). `Spin`, teleporters and barrels need entity rendering, which the project doesn't have.
  - `debug.servercam_shots` can overwrite its own files at low frame rates, because several shots fall in one frame and get the same name.
  - Levels ship as AssetBundles, which needs two workarounds: `LevelSubSceneBuildAdditions` adds the levels' SubScenes to the player build, and `LevelManager.RestoreSubSceneReference` repairs the SubScene reference that the Editor clears when a level comes from a bundle. Both can go if levels move into the player build.
  - A SubScene that fails to load logs `SubScene failed to load` and does not block the level. Players then spawn at (0, 0.2, 0). In `Level_00` and `Level_01` the capture points are missing too, so the network ids of the other scene objects no longer match between server and client.


## Removing GameObjectEntity

Goal: get rid of it. `ComponentDataProxy` is already gone (2026-12-30): a MonoBehaviour that needs data on its entity implements `IEntitySetup` (`ECS/IEntitySetup.cs`) and adds it itself. `GameObjectEntity` can shrink now, but objects that stay GameObjects (characters, weapons, projectiles, barrels) need it until Unity 7, where a GameObject has its own entity.
- Converted (2026-12-29): `HitCollisionOwner`, and the character's `CharacterPredicted`, `CharacterReplicated`, `CharacterInterpolated`, `HealthState`, `DamageHistory` and `RagdollState` (`Character.SetupEntity` adds their data).
- Converted (2026-12-31): `Character`'s simple values, now `CharacterData`, `CharacterGroundData` and `CharacterTeleportData` (`Components/CharacterData.cs`). The presentations are a buffer of entities (`CharacterPresentationElement`). `Character` now only sets up its entity, and no system fetches or queries it.
- Converted (2026-12-30): `UserCommandComponent` (added by `Character` and `SpectatorCamEntityFactory`), `DestructablePropReplicatedState` (added by `DestructiblePropPresentation`), `SpectatorCam` (since 2026-12-31 a pure entity without a prefab), `Movable` and `TeleporterPresentation`. The unused `PresentationOwner` proxy is deleted. `ReplicatedEntity` was the last one. It still saves the prefab's `assetGuid` in `m_SerializedData`, and the scene objects' `netID`.
- `GameMode` is a pure entity since 2026-12-30: `GameModeEntityFactory` creates it with `GameModeData`, and the prefab is gone. Strings are `FixedString64Bytes` (61 bytes of UTF-8), sent without allocating by `NetworkWriter.WriteString(name, FixedString64Bytes)` and `NetworkReader.ReadFixedString64()`.
- `PlayerState` is a pure entity too since 2026-12-30: `PlayerStateEntityFactory` creates it with `PlayerStateData` and `PlayerCharacterControl`, and the prefab is gone. Game code holds the player's `Entity` (`ClientInfo.player`, `LocalPlayerData.playerEntity`). `CapturePoint` is authoring only since 2026-12-31 and gets baked.
- The local player is a pure entity since 2026-12-31, and `LocalPlayer.prefab` is gone. `PlayerModuleClient` creates it with `LocalPlayerData`, `PlayerCameraSettings`, `FirstPersonData` and a buffer of first-person presentations. Commands and the connection are in the plain class `LocalPlayer`. The HUD objects are fields of `UpdateCharacterUI`. `PlayerCamera` stays a GameObject and is fetched through `ManagedRef`.
- Converted (2027-01-01): `CharacterPresentationSetup`. The character, the attachment and the visible and update transform flags are in `CharacterPresentationData`. Code that needs the geometry, attach bone or UI prefabs goes through `ManagedRef`. Change the visibility with `CharacterPresentationSetup.SetVisible`, which updates both the flag and the geometry.
- Converted (2027-01-01): the level objects and grenades. Portals (`TeleporterServerData`, `TeleporterClientData`) and damage areas (`DamageAreaData` and a buffer of the characters inside) are plain data. Their triggers write to the entity, so the object needs a `GameObjectEntity`. Settings are copied when the entity is created, so changing them in the Inspector during Play has no effect until the object is switched off and on. Barrels and grenade visuals keep their state in plain components (`DestructiblePropData`, `DestructiblePropPresentationData`, `GrenadeClientData`) and use `ManagedRef` for their objects. The disabled `Mover` also goes through `ManagedRef`. `PresentationEntityData` links a presentation to its owner.
- Converted (2027-01-01): `ClientProjectile` and `HitCollisionHistory`. The state of a flight is in `ClientProjectileData`. The objects are pooled and get a new entity each time they're activated, so the state starts empty; only the pool slot and the visibility stay on the object. Splash damage and ray hits query `HitCollisionData` and its `BoundsHistory` buffer. `HitCollisionHistory` is fetched through `ManagedRef` for the setup, for recording the bones each tick, and for the cleanup.
- Converted (2027-01-01): `CharacterMoveQuery` is a plain component, no longer a script on `Character.prefab`. It refers directly to the `CharacterController` of the separate `MoveColl_` object, so it needs no `ManagedRef`.
- Converted (2027-01-01): `NamePlateOwner`, `CharacterEvents`, `Character1P`, `CharacterUISetup` and `ItemActionTimelineTrigger`. The scripts only hold the prefab settings and add plain components (`NamePlateData`, `CharacterEventsData`, `Character1PData`, `CharacterUIData`, `ItemActionTimelineData` with a buffer of timelines), which refer directly to the Unity objects, so they need no `ManagedRef`. Footstep and landing animation events write to the entity.
- Converted (2027-01-01): `RobotWeaponA` and `TerraformerWeaponA`. The fire and melee events, the barrel index and recoil, and the fuel movement are in `RobotWeaponData`, the `GunBarrelState` buffer and `TerraformerWeaponData`. The scripts keep the effects, sounds, transforms and recoil curve, and are fetched through `ManagedRef`. The handle of the running fire sound also stays on the script, because it contains a class. The barrel rest positions are read in the first visible update and not when the entity is created, because an Animator moves the barrels too.
- Converted (2027-01-01): `AnimStateController`, `Animator` and `Skeleton`, all fetched through `ManagedRef`. They can't be plain data: the controller owns the animation graph and its nodes, which are classes, and the other two hold Unity objects. `Animator` and `Skeleton` are only looked up while a graph or the hit colliders are being created.
- Converted (2027-01-01): `RagdollOwner` only holds the ragdoll prefab. The phase, the timer and the ragdoll object are in `RagdollData`, and each bone pair (character and ragdoll) is an element of the `RagdollBone` buffer. `InitializeComponentSystem<T>` is deleted; use `InitializeComponentDataSystem<T, K>`, with `ManagedRef<T>` if it's a script.
- Deleted (2027-01-01): the movable cube (`Movable`, its prefab and the `spawnbox`/`despawnboxes` commands). Nothing used it, and `spawnbox` stopped the server because the prefab was never assigned. `ReplicatedEntityCollection` now finds an entity's GameObject through `ManagedRef<ReplicatedEntity>` instead of its `Transform`.
- Player names and other text from users must be copied with `CopyFromTruncated`; assigning a longer string to a FixedString throws.
- `GameModeSystemServer.GetComponentRef<T>` gives direct access to component data. Don't use the reference after a structural change.
- To despawn, call `GameWorld.RequestDespawn(entity)`, which also removes the GameObject.
- Keep prefab values with `[FormerlySerializedAs("m_SerializedData")]`, and rebuild every bundle that contains the prefab.

## Managed component access deprecation (Entities, "first deprecated in 6.6")

**Done 2027-01-01:** the project's own code neither adds nor reads managed components any more. What's left is revisiting `ManagedRef` in 7.0, at the end of this section. The analysis below is from before the conversion.

`AddComponentObject`/`GetComponentObject`/`SetComponentObject` are deprecated and will be removed. Entities 1.5.0 here doesn't warn yet. The whole hybrid layer depends on them: `GameObjectEntity` ([GameObjectEntity.cs:81](../Assets/Scripts/Game/Entity/GameObjectEntity.cs)) adds every MonoBehaviour on an entity's GameObject as a managed component, and systems then read 42 MonoBehaviour types at about 189 sites (86 `GetComponentObject`, 28 `UnityEngineComponent<T>` queries, 34 `ToComponentArray`, plus queries naming MonoBehaviour types). Heaviest: `Character`, `PlayerState`, `CharacterPresentationSetup`. Counted 2026-12-15.
Options, cheapest first:
- Ignore it until an Editor upgrade actually removes the APIs; deprecation is warnings only.
- Isolate: route all managed access through one helper layer, so the deprecated calls live in one file. A few hours, no behaviour change.
- Own the bridge: replace `AddComponentObject` with the project's own entity → components table behind those helpers. A few days. Filters like `WithNone<DespawningEntity>` then have to be applied by hand (ties into the despawn audit), and the table is a static that must be reset (ties into CoreCLR readiness).
- Proper conversion: data-style MonoBehaviours become unmanaged `IComponentData` with `UnityObjectRef<T>`, and presentation MonoBehaviours are updated outside ECS. Weeks, can be incremental.

Spike done 2026-12-15 on `Spin`, and it works. `ECS/ManagedRef.cs` adds `ManagedRef<T>` (an unmanaged component holding `UnityObjectRef<T>`) plus a typed binding table. `GameObjectEntity` adds `ManagedRef<T>` instead of the managed component for listed types, and `SpinSystem` queries `RefRO<ManagedRef<Spin>>`. Results: 89/89 spinners resolved to the right objects with no managed `Spin` left on entities; registered as a 4-byte unmanaged type with `HasUnityObjectRefs`, so asset GC rooting applies; no GC allocation in `SpinSystem`; cost comparable to `GetComponentObject` (176 vs 186 ns per random access in the Editor). Each migrated type needs a binding entry and a `RegisterGenericComponentType` line; a test should check the two lists stay in sync.

Converted so far: `Spin`, since 2026-12-29 `Fan`, `Twist` and `TranslateScale`, and later `ReplicatedEntity`, `PlayerCamera`, `CharacterPresentationSetup`, `DestructibleProp`, `DestructiblePropPresentation`, `GrenadeClient`, `Mover`, `ClientProjectile`, `HitCollisionHistory`, `RobotWeaponA`, `TerraformerWeaponA`, `AnimStateController`, `Animator` and `Skeleton`. `CharacterMoveQuery`, `NamePlateOwner`, `CharacterEvents`, `Character1P`, `CharacterUISetup`, `ItemActionTimelineTrigger` and `RagdollOwner` became plain components. No system reads managed components any more (2027-01-01). Since the same day `GameObjectEntity` only attaches types with a `ManagedRef` binding, so its reflection call to `EntityManager.SetComponentObject` (gone in 7.0) is deleted too. `InitializeComponentGroupSystem` and `DeinitializeComponentGroupSystem` now ask `ManagedRefTypes.GetComponentType<T>()` which component to query, so they work with scripts that have a binding and with plain components. A script without a binding throws an exception.
This is a hard requirement for Unity 7: managed component access gives warnings in 6.6, compile errors in 6.7, and is removed in 7.0. Do small types first, and `Character` last.

`EntityQuery.ToComponentArray<T>` goes the same way as `GetComponentObject`: using it is a compile error from 6.7, and 7.0 no longer has it. There's no direct replacement in 7.0, so use `ToComponentDataArray` on plain components, or `ToEntityArray` and look up each object through its reference. No calls left since 2027-01-01 (checked in the 6.7.0f1 and 7.0.0b2 packages).

**Revisit `ManagedRef` when moving to 6.7 or 7.0, and remove it entirely if possible.** It's a stopgap for 6000.3. Checked 2026-12-30 by reading the 6.7.0f1 and 7.0.0b2 packages; nothing was run.
- **GameObjects having entities doesn't replace it.** In 7.0, `GameObject.GetEntity()` replaces what `GameObjectEntity` does. But 7.0 doesn't allow `UnityEngine.Object` types on entities or in queries, so a system still needs a component that points to the MonoBehaviour.
- **Unity has its own version: `CompanionComponent<T>`**, in 6.7 and 7.0 but not in 6000.3. Like `ManagedRef<T>`, it's an unmanaged component holding a `UnityObjectRef<T>` (`CompanionRef`), and each type needs a `RegisterGenericComponentType` line. Read it with `EntityManager.GetCompanion<T>(entity)`, which throws if the entity doesn't have it. Unity's tests use it with custom MonoBehaviours.
- **To check before switching:** Unity mainly adds it to baked companion objects and keeps track of those types internally. Test that adding it ourselves to the entity of an ordinary GameObject has no side effects.
- **Outcomes, best first:** turn the script's data into plain components, so no reference is needed (as with `GameMode` and `PlayerState`); otherwise replace `ManagedRef<T>` with `CompanionComponent<T>`. Either way `ManagedRef.cs`, its binding table and its lines in `ComponentRegistration.cs` can go.

## FindObjectOfType deprecation (to do for Unity 7)

`FindObjectOfType` and its variants are obsolete and have to be replaced as part of the move to Unity 7. Logged 2027-01-01. Checked by compiling each call against the three installed Editors:

Call | Our uses | 6000.3.30f1 | 6.7.0f1 and 7.0.0b2 | Replace with
---|---|---|---|---
`FindObjectOfType` | 1 | warning | warning | `FindAnyObjectByType`
`FindObjectsOfType` | 12 | warning | warning | `FindObjectsByType`
`FindObjectsByType(FindObjectsSortMode.None)` | 5 | fine | warning | `FindObjectsByType` without the sort mode
`FindFirstObjectByType` | 0 | fine | warning | `FindAnyObjectByType`

- **Still warnings in 7.0.0b2, not compile errors.** Check again with the final 7.0, since they could become errors or be removed.
- **Now, in 6000.3:** replace the first two rows. Use `FindAnyObjectByType`, not `FindFirstObjectByType`, which the 6000.3 warning also suggests but which is obsolete later.
- **Only after upgrading:** `FindObjectsByType` without a sort mode doesn't exist in 6000.3, so all of those calls need a second, mechanical edit.
- **Order:** `FindObjectsOfType` sorts its results and the replacement doesn't. From reading the code, none of our calls needs the order. `MenuButton` and `CharacterDebugWindow` take the first result, so check those two.
- **Where, in the game:** `Game.cs`, `LevelManager.cs` (2), `GameWorld.cs`, `GameModeSystemServer.cs`, `MenuButton.cs`, `SoundSystem.cs`. **In Editor tools:** `CharacterDebugWindow.cs`, `FindTools.cs` (2), `SnapGridManager.cs`, `RefreshLightProbesVolumes.cs`, `MaterialPropertyOverrideAssetEditor.cs` (2), `ClearAllReflectionProbesToBlack.cs`, `ExtractionScript.cs` (2), `ProjectLODLightmapManager.cs`.
- `Resources.FindObjectsOfTypeAll` (used in `Game.cs`) is not affected.

## CoreCLR readiness (statics surviving Play mode)

Assessed 2026-12-15 by static inventory only, not yet run. Without a domain reload between Play sessions (CoreCLR, or today's "Enter Play Mode Options → Do not reload Domain"), static state carries over. Most of the ~112 runtime mutable statics are harmless scratch buffers or lookup tables, and most registries, native containers and the `GameDebug` log hook are already torn down properly. Known problems:
- **`Console` (blocker):** `Console.Shutdown` doesn't reset `s_ConsoleUI`, `s_Commands` or the pending-command state. On the second session, `Console.Init`'s `GameDebug.Assert(s_ConsoleUI == null)` throws, so `Game.Awake` fails. `Game`'s own commands (`serve`, `preview`, `quit`, …) are never removed and stay bound to the destroyed `Game`. The game loops already remove theirs by tag.
- **`ConfigVar`:** `s_Initialized` skips `Init` on later sessions, so values changed in one session (console, cfg files) and `DirtyFlags` carry over. Decide whether to reset to defaults on startup.
- **`SimpleBundleManager.m_levelBundles`:** never cleared. Check whether bundles survive Play mode exit in the Editor.
- **Lower risk:** `GraphVisualizerClient.s_Instance` (plugin), `ReplicatedEntity.netGuidMap` (stale entries get overwritten), `Game.game` and friends (Unity's null check covers destroyed objects), `LoadSpinner.isLoading` (can stick if Play mode exits mid-load).
- **Outside the static issue:** editor tools reflect into Unity internals (`HotKeys`, `CutAndPaste`, `MultiInspector`, `HubOpenProjectAuditor`). Expect breakage from Unity version changes rather than CoreCLR as such. `BuildTools`' IL2CPP→Mono flip will need updating for the new backend.
- **Cheapest validation:** enable "Do not reload Domain" in the current Editor and play twice; it reproduces the CoreCLR static behaviour today.

## Small bugs

- `ProjectileData.teamId` isn't sent to clients (seen 2026-12-31). When the server's copy replaces a client's predicted projectile, it takes over the collision checks (`UpdateProjectileFlag`, `ProjectileSystemsClient.cs`) with team 0. For a player on team 1, the client then checks against teammates instead of enemies. The server decides the damage, so only the projectile's path and impact on that client can look wrong. Older than the ECS conversions. Likely fix: copy `teamId` from the predicted projectile.
- **`respawn` in preview while spectating gives an exception.** `PreviewGameLoop.CmdRespawn` reads `HealthStateData` of the controlled entity, and the spectator cam has none. Harmless, the command just does nothing. The server's version checks for a character first.
- **`preview <level>` while a preview is already running in the Editor leaves you without a character.** The Editor keeps the old game loop running next to the new one (`Game.Update` only shuts it down in a player). Type `boot` first. The same goes for a second `serve`.
- **The capture progress bar may get stuck on one client** (seen once, 2026-12-31, not reproduced since). Assault on level_01, standalone server and two clients: an attacker captured part of a point and was killed inside it. The defender's bar stayed where it was, while the attacker's was at 0. The server was right: its log shows the point healing. Repeating it by hand and by script, and sending a slowly changing value through the network code with stalls and lost packets, gave no wrong values. If it happens again, check on the stuck client whether the match clock still counts (if not, it isn't getting snapshots) and whether the number of attackers next to the bar is still shown (if it's gone, the fault is in the bar). Keep both logs: two clients started from the same folder overwrite each other's `game.log`.
- **Only one thin client works at a time** (seen 2026-12-31). `thinclient` creates 4 by default (`thinclient.requested`), but the second one throws `Attempting to add system 'DestroyDespawning' which has already been added`, and the game loop stops. Each thin client creates its own `GameWorld`, but they all use the same default ECS world. Use `+thinclient.requested 1` until then. Thin clients need no ECS world at all, so giving them a `GameWorld` without one would fix it.
- **Name plates are hard to read at high resolutions.** The `CanvasScaler` on `Assets/Prefabs/UI/NamePlate.prefab` is set to Constant Pixel Size, so the 16 px name and 8 px icon keep the same number of pixels and look smaller the higher the resolution. The in-game HUD (`CharacterHUD.prefab`) uses Scale With Screen Size with a 1920x1080 reference, matched to the height. The same setting would probably fix it, but the text would then shrink below 1080p, where it is legible now, so check low resolutions too and pick the font size accordingly. Older than the ECS changes. The prefab is in the shared bundles, so they need a rebuild.
- **Characters walk right through each other.** Known issue, and deliberate as far as we can tell, but worth investigating whether it should change: clipping through another character in first person is really ugly. The movement colliders are on the `CharCollisionA` and `CharCollisionB` layers, which collide neither with each other nor with themselves in the physics settings. It has been like that since the first commit (2018). Turning the collisions on isn't enough: from reading the code, a client only moves the collider of its own character, so it would walk through the others while the server blocks it, and get pulled back. To decide: whether teammates block each other, and what happens when characters overlap at a spawn point. If only the look matters, hiding or fading a character that is very close to the first-person camera might be enough.
- **"Indirect rendering with tessellation is not supported on Metal" floods the console on Mac.** Seen hundreds of times in one Play session in the Editor, not in every session. Likely cause, not confirmed: the HDRP asset has the GPU Resident Drawer on with GPU occlusion culling, which draws indirectly, and 37 materials use HDRP's tessellation shaders (24 `LitTessellation`, 13 `LayeredLitTessellation`: sand, moss, dunes and the `Level_01` backdrop). To check: turn off GPU occlusion culling in `HDRenderPipelineAsset` and see if the errors stop, and look for missing or wrongly drawn sand and backdrop objects on Mac. Possible fixes: switch those materials to the normal Lit shaders (loses some surface detail), or leave GPU occlusion culling off (may cost performance).
- **Some ragdoll bodies jerk when the ragdoll starts.** Seen in recordings on 2027-01-01, not by eye, both before and after the fix to the starting spin. In some deaths one body turned at 70 to 510 radians per second in the first physics steps, although the limit is 7. It usually settles within about 0.2 s. Cause unknown. Probably the joints pulling the bodies back into place, because the animation's pose doesn't fit the joints' limits. To check: compare the pose with the joint limits in `Robot_Ragdoll.prefab` and `Terraformer_Ragdoll.prefab`.
- **Three Editor tools use reflection on Unity's internals.** `CutAndPaste.cs` (`EditorSceneManager.GetSceneByHandle`), `HotKeys.cs` (the gizmo toggle, through `AnnotationUtility`) and `MultiInspector.cs` (`CustomEditor.m_InspectedType`). Project Auditor and the compiler can't see these, because the names are strings. The names still exist in 7.0.0b2, but that they still work is untested. Try all three by hand after the upgrade.
- **The Editor sometimes freezes when its window is minimised or covered** (6000.3.30f1 on Mac). Seen four times on 2027-01-01. The main thread waits in `GfxDeviceClient::WaitForPendingPresent` and the render thread in `metal::PrepareEndFrame`, so it waits for a signal that a frame is done. A 4 s Metal System Trace (Instruments) of the frozen Editor showed no GPU work from Unity and no GPU errors, while other programs kept drawing. So the GPU isn't hung, and the signal probably got lost. It can recover when the window is visible again. Three of the four came right after a game build or during the next compile: two after builds that succeeded, one after a build that failed. Two failed bundle builds didn't freeze it straight away. "Ran out of Graphics Ring Buffer space" is usually logged shortly before, but also often without a freeze. Cause unknown. To try: keep the window visible while building, or start the Editor with a larger `-gfx-ring-buffer-size`.

## GC / CPU

- `HandleServerProjectileRequests` (`Game/Modules/Projectile/ProjectileSystemsServer.cs`) allocates `new ProjectileRequest[...]` every tick, even when empty (~32 B/tick). Add an early-out.
- Server capture (2026-11-17): allocation bursts of 0.5–5.6 MB every ~5 s on .NET thread-pool threads with no markers. Probably Editor tooling, not the game. Re-capture with GC.Alloc call stacks to confirm.

## GPU (parked)

Rendering is ~70%+ of the frame on Apple silicon and GPU-bound. Starting points when we come back to it:
- Force a lower resolution to confirm the frame is pixel-bound.
- Check that `HDDynamicResolution` isn't driven twice (it's on both `Game.prefab` and `PlayerCamera.prefab`).
- Rendering Debugger per-pass GPU timings.
- SSGI / SSR / volumetrics cost.
- Forward vs deferred.
- Doors/lamps shadow batching.

## Networking

- **Any connected client can run any console command on the server** with `runatserver`, including `quit`. `ServerGameLoop.HandleClientCommand` passes everything it doesn't know on to the server's console without checking who sent it (there is a TODO). Fine for local testing, but it needs an access check, or a list of allowed commands, before anyone runs a public server.
- **Windows clients that exit the game probably stay on the server for 30 s** (`server.disconnecttimeout`). `Game.OnApplicationQuit` kills the process there before `ShutdownGameLoops`, so the server is never told; a Windows server that quits can't tell its clients either. Fixed for the other platforms on 2026-12-31. Shutting the game loops down before the kill should do it, but find out why the kill is there first. Found by reading the code, needs a Windows machine to test.
- **Snapshots that arrive out of order are still processed** (`NetworkClient.ReadSnapshot`, see its TODOs). A late snapshot can bring back an entity that a newer one already despawned. Found by reading the code while fixing the "Unable to find baseline" assert (2026-12-29); not reproduced. Simply dropping late snapshots isn't enough, because they have already been acked and the server may use them as a baseline.
- **`SocketTransportTests` uses fixed ports 52101-52109**, which macOS also hands out to other programs. On 2027-01-01 `syslogd` held 52104, so `ServerDisconnect_ClientSeesDisconnectForThatConnectionOnly` failed with "Listen can only be called after a successful call to Bind". Use ports below 49152, or let the system pick a free one.

## Repo hygiene
- **Some Editor saves of `Level_01_Gameplay.unity` regenerate three embedded textures** (the save on 2026-12-29 did not, trigger unknown). Three `Small_Emitter_PositionMap` Texture2D objects (16x1, embedded in the scene, referenced by VFX prefab-instance overrides) get new fileIDs on each save with identical data, so any scene commit carries ~400 lines of id churn. Find which VFX property creates them and turn it into a texture asset, so the scene stops owning generated textures.
- **Scenes (and `Assets/**/*.asset`) are in Git LFS, which also cancels Smart Merge.** `.gitattributes` line 27 gives `*.unity` the `unity-yaml` attributes (`merge=unityyamlmerge`), but line 59 (`**/Assets/**/*.unity filter=lfs diff=lfs merge=lfs -text`) wins. So scene diffs show only LFS pointers, scenes can't be staged by hunk, and merges never use UnityYAMLMerge. Fix going forward: drop the LFS line for `*.unity` and re-add the scenes (history stays in LFS). Smart Merge also needs a `unityyamlmerge` merge driver in each clone's git config; it is not configured on this machine, so git would use its normal text merge until then. `*_Entities.unity` (entity SubScenes) already opt out of LFS. `git lfs migrate export` would also convert history, but rewrites every commit.

- `ProfilerCaptures/` isn't git-ignored (one capture is 458 MB).
- `*.slnx` isn't git-ignored.
- Older items to re-check: grenade asset-load failure loop, pipe prefab, `packages-lock.json`, `Editor.meta`.

## Decided to leave alone

- `HDDynamicResolution` per-frame allocation: debug/dev only.
- Standalone IL2CPP → Mono scripting-backend flip in BuildTools: leave until the Unity 7 CoreCLR switch.
