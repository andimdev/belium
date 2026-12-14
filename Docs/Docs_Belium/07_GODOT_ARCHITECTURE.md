# Belium — Godot Architecture

# 1. Engine

Current direction:

- Godot 4.7.2 .NET
- renderer Forward+ y física Jolt
- presentación 2.5D: mapa y combates 3D, personajes y NPC 2D dentro del mundo 3D

Estado de implementación:

- GDScript sigue a cargo de SceneLoader, UI, diálogos y coordinación de efectos.
- C# ya se usa en guardado, movimiento y cámara 3D, personajes, Pokémon 3D,
  hierba y luciérnagas.

The project owner is an experienced software engineer but a Godot beginner, so architecture should be clean without over-engineering early.

---

# 2. Recommended repository structure

```text
Belium/
├── AGENTS.md
├── docs/
├── scenes/
│   ├── overworld/
│   ├── map/
│   ├── character/
│   ├── battle/
│   ├── cutscene/
│   └── ui/
├── scripts/
│   ├── core/
│   ├── story/
│   ├── overworld/
│   ├── battle/
│   ├── ui/
│   └── data/
├── resources/
│   ├── pokemon/
│   ├── moves/
│   ├── item/
│   ├── trainer/
│   ├── encounter/
│   └── story/
├── assets/
│   ├── sprite/
│   ├── tileset/
│   ├── portrait/
│   ├── illustration/
│   ├── audio/
│   └── source/
├── shaders/
├── tests/
└── project.godot
```

La estructura actual conserva esas responsabilidades con los nombres ya presentes:

```text
Belium/
├── Maps/                  mapas 3D y subescenas de zonas
├── Scenes/                escenas reutilizables de personaje, interfaz y mundo
├── Scripts/               coordinación GDScript, UI, diálogos y efectos
├── Source/                sistemas C# y modelos de guardado
├── Resources/             datos, audio, materiales y modelos
├── Shaders/               shaders 2D y 3D
├── Tools/                 validadores y pruebas headless
├── Docs/                  documentación de diseño y técnica
└── project.godot
```

---

# 3. Early system boundaries

Recommended conceptual services/managers:

## GameState / StoryState

Owns persistent narrative state.

## MapManager

Handles:

- map loading;
- transitions;
- spawn points;
- map-entry metadata.

## InteractionSystem

Handles player interaction with:

- NPCs;
- signs;
- doors;
- objects;
- event hotspots.

## DialogueSystem

Loads and presents dialogue while evaluating conditions.

## EventRunner / CutsceneRunner

Executes authored event sequences.

## SaveSystem

Serializes/deserializes versioned save data.

## AudioManager

Handles:

- music;
- loops;
- crossfades;
- buses;
- persistent track state.

## BattleManager

Future system for starting/resolving battles.

---

# 4. Avoid map-local story coupling

Bad pattern:

```text
Route201.gd
if player_has_badge_4 and cynthia_route and not event_72:
    ...
```

Preferred pattern:

```text
Map trigger -> Event ID -> Story/Event system -> conditions/effects
```

Maps should host triggers, not own the entire story logic.

---

# 5. Data-driven content

Long-lived content should prefer:

- Godot `Resource` types;
- external JSON where appropriate;
- stable IDs;
- references by ID rather than fragile scene-path assumptions.

Candidate data:

- Pokémon species;
- moves;
- items;
- trainer teams;
- encounter tables;
- dialogue;
- story event definitions;
- battle variants;
- cutscene metadata.

---

# 6. Story state model

Conceptual structure:

```text
StoryState
├── world
├── route
├── player_knowledge
├── character_knowledge
├── relationships
├── battle_profile
└── postgame_memories
```

Exact class/resource design: **TBD**.

---

# 7. Character controller

The active overworld controller is 3D:

- `CharacterBody3D` with `OverworldPlayer3D` (`Source/World/Movement/`);
- `MovementGrid3D` for cardinal steps on the terrain;
- `CharacterVisual3D` para el billboard 2D y sus animaciones;
- `CameraRig/Camera3D` with `FixedFollowCamera3D`;
- `World/Player3D` inside the current map
  `Maps/Map_001_leaftown_201_verity_sandgemtown_202.tscn`.

The player advances one grid cell at a time, interpolates the visual position and
keeps the camera facing forward without orbiting. Collision and interaction are
resolved in the 3D world. The former 2D controller remains only as historical
prototype code; it is not part of the active map flow.

---

# 8. Maps

The active overworld is `Maps/Map_001_leaftown_201_verity_sandgemtown_202.tscn`.
It uses Terrain3D for the terrain, Sky3D/TimeOfDay for the sky and clock, and
subscenes in `Maps/WorldMaps/` for Leaftown, Route 201, Lake Verity and SandGem
Town. The zones are loaded by `ZoneStreamer3D` according to the camera regions.

The scene also contains `World/Player3D`, `World/CameraZones`, `CameraRig` and
the world systems for wind, grass interaction, cloud shadows, fireflies and
music. The UI remains in `UIRoot`, independent of the world geometry.

Animated environment content is implemented with 3D shaders, C# world systems and
the resources attached to the relevant model or zone; it is not tied to the old
2D TileMap composition.

---

# 9. Event/cutscene implementation

Godot tools likely involved:

- `AnimationPlayer`;
- signals;
- tweens;
- reusable event commands;
- camera control;
- dialogue callbacks.

Potential authored commands:

```text
move_actor
face_actor
play_animation
camera_pan
camera_shake
fade
play_music
crossfade_music
play_sfx
show_dialogue
wait
set_flag
start_battle
change_map
```

This command-based system is a recommendation, not yet implemented.

---

# 10. C# usage

C# is already part of the active implementation where typed, reusable systems
benefit from it: save/load, player movement and camera, character visuals, Pokémon
views, grass interaction and fireflies. GDScript remains for the existing scene,
UI, dialogue and effect coordination. New code should follow the same boundary
instead of duplicating a system in both languages.

---

# 11. Framework history

Pokémon-Godot-style frameworks were discussed as possible accelerators.

However, the preferred early strategy became:

1. learn Godot fundamentals;
2. build a small vertical slice;
3. evaluate external frameworks later;
4. avoid importing a huge framework before understanding the engine.

Any named third-party Pokémon Godot framework should be re-verified before adoption.

---

# 12. First vertical-slice architecture

Target sequence:

```text
Boot
→ Load Map
→ Player Movement
→ NPC Interaction
→ Dialogue
→ Story Trigger
→ Cutscene
→ Map Transition
→ Audio Loop
→ Save
```

This should exist before implementing the full Pokémon battle engine.
