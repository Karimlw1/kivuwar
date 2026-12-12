# KivuVita — Phase 1 (Foundation) and Phase 2 (Player systems)

## Objective

A small night-time section of Sake where you control Lwano, switch between first-person and third-person views, walk, run, crouch, jump, open doors, use a light switch and explore. Everything visible is greybox (simple boxes) so the systems can be tested before real models exist.

## What is in this package

Copy the `Assets` folder from this package into your Unity project's `Assets` folder (merge, don't replace).

| File | Folder | What it does |
|---|---|---|
| PlayerInputReader.cs | Scripts/Player | All keyboard, mouse and gamepad input, defined in code |
| PlayerMotor.cs | Scripts/Player | Walking, running, crouching, jumping, gravity |
| IInteractable.cs | Scripts/Player | Contract for anything Lwano can use |
| Interactor.cs | Scripts/Player | Finds the usable object at the screen centre and uses it |
| CameraModeController.cs | Scripts/Camera | First/third person, smooth switching, wall collision, cutscene override |
| Stamina.cs | Scripts/Survival | Stamina for running and jumping, with exhaustion |
| Door.cs | Scripts/Environment | Hinged door that opens away from the player, can be locked |
| LightSwitch.cs | Scripts/Environment | Switch for one or more lights, power can be cut by story scripts |
| FlickeringLight.cs | Scripts/Environment | Unstable electricity effect |
| Loc.cs | Scripts/Localization | Localization: every player-facing text uses keys |
| en.json, fr.json | Resources/Localization | English and French text tables |
| InteractionPromptUI.cs | Scripts/UI | "[E] Open door" prompt |
| StaminaBarUI.cs | Scripts/UI | Stamina bar that fades when full |
| DevLanguageToggle.cs | Scripts/Settings | F2 switches EN/FR while testing |
| KivuVitaProjectSetup.cs | Scripts/Editor | Menu that creates folders and builds the test scene |

## Setup, step by step

1. **Unity Hub → Installs**: install **Unity 6 LTS** (6000.0.x). Add the **Windows Build Support (Mono)** module. Android Build Support can wait.
2. **New project**: template **Universal 3D** (this is URP). Name it `KivuVita`.
3. **Check the input setting**: Edit → Project Settings → Player → Other Settings → **Active Input Handling** = *Input System Package (New)* or *Both*. If Unity asks to restart, accept. Check Window → Package Manager that **Input System** is installed (the Universal 3D template includes it).
4. **Copy the files**: close Unity, copy this package's `Assets` folder into the project folder, reopen Unity. Wait for scripts to compile. The Console (Window → General → Console) must show **no red errors**.
5. **Import TextMeshPro resources**: Window → TextMeshPro → **Import TMP Essential Resources** → Import.
6. **Create folders**: top menu **KivuVita → 1. Create Project Folders**.
7. **Build the scene**: **KivuVita → 2. Build Sake Test Area**. It creates and saves `Assets/Scenes/Act01_Sake/Sake_TestArea.unity`.
8. Press **Play**. Click inside the Game view if the mouse is not captured.

## Settings for integrated Intel graphics

Find the URP asset in use: Edit → Project Settings → Quality → the **Render Pipeline Asset** of the active level (usually `PC_RPAsset` in `Assets/Settings`). Select it and set:

- Rendering → **HDR**: off for now
- Quality → **Anti Aliasing (MSAA)**: Disabled or 2x
- Quality → **Render Scale**: 1 (drop to 0.85 if the frame rate is low)
- Shadows → **Max Distance**: 40, **Cascade Count**: 2, **Soft Shadows**: off
- Lighting → **Additional Lights**: Per Pixel, **Cast Shadows**: off

Also in Project Settings → Quality, select the medium level as the default for PC. Turn on the **Stats** button in the Game view to watch the FPS. Target: a steady 60 FPS in this scene.

## Controls

| Action | Keyboard / mouse | Gamepad |
|---|---|---|
| Move | WASD or arrows | Left stick |
| Look | Mouse | Right stick |
| Run | Left Shift (hold, forward only) | Left stick press |
| Jump | Space | A / Cross |
| Crouch (toggle) | C or Left Ctrl | B / Circle |
| Interact | E | X / Square |
| Switch view | V | Right stick press |
| Free / capture mouse | Esc / left click | — |
| Switch EN/FR (testing) | F2 | — |

## What to test

1. Play starts **in first person, inside Lwano's house**, facing the door. The bulb flickers and sometimes dips.
2. **Walk** around the room. You should not pass through walls or furniture.
3. Look at the **light switch** beside the door: the prompt shows `[E] Turn off light`. Press E: the room goes dark. Press again: light returns.
4. Look at the **door**: `[E] Open door`. It swings outward. Walk out onto the street.
5. **Run** with Shift: the stamina bar appears at the bottom. Keep running until it empties: the bar turns orange, you slow down, and you cannot run until it recovers. Stop and the bar refills and fades.
6. **Jump** onto a volcanic rock. Each jump costs stamina.
7. **Crouch** with C: the view lowers and movement slows. Crouch under nothing in particular, then press C again to stand.
8. Press **V**: smooth switch to third person behind Lwano's shoulder. He turns toward where he walks. Back into a wall: the camera moves in instead of going through it. Press V again: back to first person, the body disappears.
9. Try the **neighbours' doors**: most show `Locked`; one house is open.
10. Press **F2**: prompts switch to French (`Ouvrir la porte`, `Verrouillée`). Press again for English.
11. Walk to the edge of the area: an invisible wall stops you.

If anything fails, send me the **exact red error from the Console** (or a screenshot) and which test step failed.

## Temporary substitutes and how to replace them

- **Lwano** is a capsule. Later: import a rigged model (FBX) into `Assets/Models/Characters`, drag it under `Player_Lwano`, delete `Body_Placeholder`, and add its renderers to the camera's *Hide In First Person* list. Leave the motor's *Body Visual* empty once the model is animated.
- **Houses, rocks and trees** are boxes. Replace each with a prefab when the real models exist; keep colliders on walls.
- **Sounds**: Door and LightSwitch already accept an AudioSource and clips; they are empty until we do the audio pass.
- **Animations**: the motor exposes `HorizontalSpeed`, `IsGrounded`, `IsCrouching` and `IsSprinting`, ready for an Animator in Phase 2.

## Notes for later phases

- `PlayerInputReader.SetGameplayInputEnabled(false)` and `PlayerMotor.SetMovementEnabled(false)` stop the player for dialogue and cutscenes.
- `CameraModeController.SetStoryOverride(shot)` / `ClearStoryOverride()` let a cutscene take the camera; the view never changes by itself otherwise.
- `PlayerMotor.Teleport(position, yaw)` is ready for checkpoints and the save system.
- To add Swahili: create `Resources/Localization/sw.json` with the same keys and add `"sw"` to `Loc.SupportedLanguages`.


---

# Phase 2: Player systems

## What it adds

| File | Folder | What it does |
|---|---|---|
| Health.cs | Scripts/Survival | Health; does not regenerate by itself |
| SurvivalNeeds.cs | Scripts/Survival | Food and water drop over time; low values slow stamina recovery, empty values hurt |
| ItemDefinition.cs | Scripts/Inventory | Data for each item (Assets/Resources/Items) |
| Inventory.cs | Scripts/Inventory | 6 slots, stacking |
| ItemPickup.cs | Scripts/Inventory | Items lying in the world |
| PlayerItemEffects.cs | Scripts/Inventory | What happens when an item is used |
| Flashlight.cs | Scripts/Player | F toggles a torch if one is in the inventory |
| PlayerDeathHandler.cs | Scripts/Player | On death: message, then back to the last checkpoint |
| IPromptText.cs | Scripts/Player | Lets pickups say "Take Water bottle" |
| SaveManager.cs | Scripts/SaveSystem | JSON save file; F5 save, F9 load |
| Checkpoint.cs | Scripts/Missions | Saves when Lwano walks through it |
| InventoryUI.cs | Scripts/UI | Inventory screen (Tab / I) |
| StatBarUI.cs, HudMessageUI.cs, HudMessages.cs | Scripts/UI | Health, food, water bars and short messages |
| DevTestKeys.cs | Scripts/Settings | F6 lose health, F7 lose food and water (testing only) |

Run **KivuVita > 2. Build Sake Test Area** again after copying. It also creates the 10 item assets in `Assets/Resources/Items`.

## New controls

| Action | Key |
|---|---|
| Inventory | Tab or I (Esc also closes) |
| Flashlight | F |
| Quick save / load | F5 / F9 |
| Test damage / hunger | F6 / F7 |

## What to test

1. Bottom-left shows **Health, Food, Water** bars. Food and water drop slowly.
2. Look at items in the house (on the table, stool, crate, bed, floor): the prompt says `[E] Take Radio` etc. Take them. There are **11 items for 6 slots**: the 7th should say *No space left*.
3. Press **Tab**: the inventory opens, the mouse is free, Lwano cannot move. Click a slot to read its description.
4. **Use** a water bottle: Water goes up and the bottle count drops. Same for canned beans (Food).
5. Press **F6** a few times, then **Use** the first aid kit: Health goes up.
6. **Drop** an item: it appears on the floor in front of Lwano and can be picked up again.
7. Take the **flashlight**, close the inventory and press **F**: a beam lights where you look. Drop it: the light goes off.
8. Walk out through the compound gate to the road: **Checkpoint** appears.
9. Press **F7** several times until Food and Water are empty: the bars flash and Health starts dropping. Keep going (or press F6) until Lwano dies: *You did not survive*, then the game returns to the checkpoint with the inventory you had there. Items you had already taken stay gone from the house.
10. **F5** saves anywhere, **F9** loads. Press **F2** to check that all new text switches to French.

## Known limits (on purpose for now)

- Items dropped from the inventory are not kept in saves.
- Doors and lights return to their default state when loading.
- Food and water drop per real minute; Phase 3 links them to the in-game clock and rest.
- No knife or machete actions yet; they are carried for later systems and story choices.
- Lwano is still a capsule; animations come with the character model.
