# Fruit Archer VR 🏹🍉

**A VR fruit-slicing arcade game where your weapon is a bow.**
Built in Unity for Meta Quest 2/3 as my final project for the Unity Learn *VR Development Pathway*.

> **Status: in development.** This repository currently holds the game's C# source code.
> The Unity scenes, prefabs and project settings will be added once the Unity project is set up.

## The Twist
Inspired by fruit-slicing VR games, but instead of swords you use a **physically drawn bow**:

1. **Draw length is power.** How far you pull the string sets arrow speed (8 to 38 m/s along an ease curve) and so how flat it flies. Under 8 cm the shot cancels.
2. **Arrows pierce.** One arrow can go through several fruits in a row for a **MULTI-HIT** multiplier.
   `score = base points × combo (up to x5) × fruits pierced`

## What I Built
Everything below is custom C#, going beyond XR Interaction Toolkit's default grab/teleport/socket interactions.

| System | Highlights |
|---|---|
| **Bow** (`Bow.cs`) | Two-handed bow built on XRI 3 using **custom `IXRSelectFilter` / `IXRHoverFilter`**: the string only accepts the *other* hand, within 0.3 m, never a ray, and the string hand can't steal the bow. Draw measured in the bow's local space, 3-point `LineRenderer` string with a **damped spring** after release, arrow spawned on the nock, haptic clicks every 1/8 of the draw, power-scaled release pulse on both hands, creak audio whose pitch follows the draw. Dropping the bow cancels the shot. |
| **Arrow** (`Arrow.cs`) | **No Rigidbody.** Custom gravity integration, always faces its velocity, **per-frame sweep from the previous tip position to the new one** (no tunnelling at 38 m/s), distance-sorted hits, pierces any `IArrowTarget`, sticks 5 cm into anything else and parents to it. |
| **Fruit** (`Fruit.cs`) | Implements `IArrowTarget`. On hit, swaps to two pre-made halves pushed apart **perpendicular to the arrow's direction** with random spin, juice burst, sound. Bombs subtract points, reset the combo and rumble both controllers. |
| **Fruit Launcher** (`FruitLauncher.cs`) | **Ballistic solver** `v = (target − start)/t − ½·g·t` so every fruit crosses a random point in the aim zone at an exact flight time. Difficulty driven by **AnimationCurves** (spawn interval, burst size, bomb chance) over round progress. Gizmos draw the aim zone and predicted arcs. |
| **Game Manager** (`GameManager.cs`) | Singleton state machine (Menu / Playing / GameOver), timer, combo window, misses, PlayerPrefs best score. Exposes UnityEvents for the Inspector and C# events for code, so the UI is fully decoupled. |
| **Diegetic UI** (`StartTarget.cs`, `GameHUD.cs`, `ScorePopup.cs`) | No laser-pointer menus: you **shoot a melon to start**. World-space scoreboard, floating score popups that face the player and stay upright. |
| **Utilities** (`Utils.cs`) | `IArrowTarget` interface, cached `XRHaptics` helper on `HapticImpulsePlayer`, Rigidbody helpers compatible with Unity 2022 (`velocity`) and Unity 6 (`linearVelocity`). |
| **Editor tooling** (`FruitArcherProjectSetup.cs`, `FruitArcherSceneBuilder.cs`) | One-click menus that create the physics layers and collision matrix, and build every prefab and the whole playable scene with all Inspector references wired through `SerializedObject`. |

## VR Comfort and Performance (design goals)
- Stationary experience: no locomotion, no forced camera movement (bomb feedback is haptic, never camera shake).
- All text at least 2 m from the player, outlined for readability.
- Physics layers (Player, Bow, Fruit, Debris, Environment) so fruit debris never hits the player.
- URP mobile settings, static batching, GPU instancing and foveated rendering, targeting 72 FPS on Quest 2.

## Quick Start (one-click scene builder)
1. Create a Unity 6 project with the **Universal 3D** template and copy this repo's `Assets/_Project` into it.
2. Install **XR Interaction Toolkit 3.x** and import its **Starter Assets** sample. Enable **OpenXR** with the **Meta Quest** feature group and run **Project Validation → Fix All**.
3. Run **Window → TextMeshPro → Import TMP Essential Resources**.
4. Run **Tools → Fruit Archer → Build Prototype Scene**. It creates the layers, materials, prefabs and the Main scene with every reference wired, and applies Quest player settings.
5. Connect your Quest with Link and press **Play**.

## Controls
| Action | Input |
|---|---|
| Grab bow | Grip (either hand) |
| Grab string | Grip with the other hand near the string |
| Aim and fire | Pull back, then release the grip |
| Start the game | Shoot the "SHOOT TO START" melon |

## Rules
60-second rounds. Hits within 1.5 s build a combo (up to x5). Bombs cost 50 points and reset the combo. Five missed fruits end the round early.

## Tech
Unity 6 · URP · XR Interaction Toolkit 3.x · OpenXR (Meta Quest feature group) · Input System · TextMeshPro
Target: Meta Quest 2/3 standalone (Android, IL2CPP, ARM64, Vulkan)

## Project Structure
```
Assets/_Project/
  Scripts/Core      GameManager, Utils, QuestPerformance
  Scripts/Bow       Bow, Arrow
  Scripts/Gameplay  Fruit, FruitLauncher
  Scripts/UI        StartTarget, ScorePopup, GameHUD
  Scripts/Editor    FruitArcherProjectSetup, FruitArcherSceneBuilder
  Scripts/Debug     TestTarget, FpsCounter, GameManagerDebugInput
```

## Roadmap
- [x] Gameplay scripts (bow, piercing arrows, fruit, launcher, game loop, HUD)
- [ ] Unity project, scenes and prefabs
- [ ] Standalone Quest build and APK release
- [ ] Low-poly orchard art, full sound set, golden fruit (+5 s)

## Credits
Built with guidance from the Unity Learn VR Development Pathway.
