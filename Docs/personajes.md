# Personajes: catálogo de sprites y nodo genérico

> Paso 2 del guardado (09-12-2026). Decisiones en `Docs/sistema_guardado.md` §1 (filas «Nodo de personaje» y
> «Carpeta de personajes»).

## Piezas

| Archivo | Qué hace |
|---|---|
| `Resources/Character/<player_character>/` | Hoja de sprites de cada personaje (`cynthia_grown/Cynthia-Grown.png`, `cyrus/Cyrus.png`). Antes `Resources/Trainer` |
| `Resources/Character/characters.json` | Catálogo: personaje → hoja, tamaño de cuadro, pies, `pixel_size`, colisión, animaciones extra |
| `Source/Characters/CharacterCatalog.cs` | Lee y valida el JSON (System.Text.Json); sin Godot |
| `Source/Characters/CharacterLibrary.cs` | Carga el catálogo y las hojas y construye un `SpriteFrames` por personaje (compartido, en caché) |
| `Source/Characters/CharacterVisual3D.cs` | Nodo que aplica el aspecto a un cuerpo: jugador o NPC |
| `Scenes/Character/player_3d.tscn` | Jugador genérico `Player3D` = `OverworldPlayer3D` (movimiento) + `CharacterVisual` (aspecto de la partida) |
| `Tools/Characters/test_character_visual.gd` | Prueba headless (88 comprobaciones) |

## Catálogo (`characters.json`)

```json
{
  "format_version": 1,
  "fallback_character": "cynthia_grown",
  "base_animations": {
    "direction_rows": { "down": 0, "left": 1, "right": 2, "up": 3 },
    "animations": {
      "idle": { "columns": [0], "speed": 1.0, "loop": true },
      "walk": { "columns": [0, 1, 2, 3], "speed": 5.0, "loop": true },
      "run": { "columns": [0, 1, 2, 3], "speed": 8.0, "loop": true }
    }
  },
  "characters": {
    "cyrus": {
      "display_name": "Cyrus",
      "spritesheet": "cyrus/Cyrus.png",
      "frame_size": [48, 64],
      "feet_pixel": 62,
      "pixel_size": 0.026,
      "collision": { "radius": 0.3413086, "height": 1.4854492 },
      "extra_animations": {}
    }
  }
}
```

- **Animaciones base** (todas las tienen): `idle`, `walk` y `run` en `down`, `left`, `right`, `up` → 12 animaciones
  `idle_down`, `walk_left`… Cada dirección es una fila de la hoja (`direction_rows`) y cada animación usa esas
  columnas. Es la misma disposición que tenía `cynthia_grown_frames.tres`: hoja de 4×4 cuadros, fila = dirección,
  `walk` y `run` usan los mismos 4 cuadros (a 5 y 8 fps), `idle` el primero.
- **Por personaje**:
  - `display_name`: nombre que ve el jugador (tarjeta del personaje). Obligatorio.
  - `spritesheet`: ruta relativa a `Resources/Character/`. Vacía = aún sin sprites: se usa la hoja de
    `fallback_character` (con su tamaño, pies y colisión) y sale un aviso en el log.
  - `frame_size`: [ancho, alto] de un cuadro en píxeles. Cada uno puede tener el suyo (Belium y Cynthia joven
    serán más pequeños).
  - `feet_pixel`: fila del cuadro (desde arriba) donde apoyan los pies en `idle_down`. El sprite se sube
    `(feet_pixel − alto/2) × pixel_size` m para que los pies toquen el suelo (Cynthia 0.728 m, Cyrus 0.78 m).
  - `pixel_size`: metros por píxel (0.026 = Cynthia mide ~1.66 m con 64 px).
  - `collision`: cápsula (`radius`, `height` total, ≥ 2 × radio), con la base en los pies.
  - `direction_rows` (opcional): filas propias si la hoja no sigue el orden base.
  - `extra_animations`: animaciones propias, `"nombre": { "frames": [[columna, fila], …], "speed": 6, "loop": false }`.
    No pueden llamarse como una base.
  - `note`: texto libre, el juego lo ignora.
- **Validación** (al primer uso; un error deja el personaje sin cambiar y lo escribe en el log): las claves deben
  ser exactamente los 6 `player_character` de `Source/Save/PlayableCharacters.cs`; el respaldo debe tener hoja;
  tamaños, pies, colisión y velocidades válidos; los cuadros deben caber en la hoja.

Estado (09-12-2026): con hoja `cynthia_grown` y `cyrus`; `cynthia_young`, `belium`, `lucas` y `dawn` usan el
respaldo `cynthia_grown`.

## Nodo `CharacterVisual3D`

Hijo del cuerpo, junto a `AnimatedSprite3D` y `CollisionShape3D` (rutas `SpritePath`/`CollisionPath`). En su
`_Ready` (antes que el del cuerpo) pone:

- el `SpriteFrames` construido en tiempo de ejecución desde el catálogo;
- el material de sprite iluminado: duplica el `material_override` del sprite (`character_sprite_lit.gdshader`; sus
  parámetros se ajustan en la escena) y le pone la hoja en `sprite_texture` (si no hay material, crea uno);
- `pixel_size`, la altura del sprite y una cápsula de colisión propia.

Exports: `CharacterId` (personaje a mostrar; en el jugador, el que se ve si no hay partida) y
`UseSavedPlayerCharacter` (toma `player_character` de `Partida` y sigue su señal `PlayerCharacterChanged`: time
lapse, partida nueva o cargada). Desde GDScript: `visual.call(&"SetCharacter", "cyrus")`; propiedades
`RequestedCharacterId`, `AppliedCharacterId`, `UsingFallback`; señal `CharacterApplied(requested, applied, fallback)`.

En el jugador, el sprite va en `top_level` tras el `_Ready` de `OverworldPlayer3D` (interpolación visual), así que
un cambio posterior de altura pasa por `OverworldPlayer3D.SpriteOffset`.

## Jugador

`Scenes/Character/player_3d.tscn` (nodo `Player3D`) sustituye a `cynthia_player_3d.tscn` (`CynthiaPlayer3D`) en el
mapa principal: `World/Player3D`, misma posición, señales y exports; `player_path` de MapZones3D, puertas
(`leaftown.tscn`, `sandgem_town.tscn`), CameraRig, WindLines, GrassInteraction, Fireflies y ZoneStreamer apuntan a
`Player3D`. Funciona igual con F6: `Partida` carga en `_EnterTree`, antes de que el jugador entre.

En el editor `Player3D` no muestra sprite ni cápsula: los dos se ponen al ejecutar (Play, F6).

### Girar sin dar un paso (2026-12-26)

Un toque suave hacia el lado **contrario** al que mira solo voltea al jugador. Si la tecla sigue pulsada `TapTurnSeconds` (0,15 s, en
`OverworldPlayer3D`), camina. Hacia el mismo lado o en cruz no cambia nada: el paso sale al pulsar. La misma regla vale al terminar un paso;
el tiempo cuenta desde que se pulsó la tecla. Prueba: `Tools/Overworld/test_tap_turn.gd`.

## Añadir un personaje / sus sprites

1. Copiar la hoja a `Resources/Character/<id>/<Nombre>.png` (importar como la de Cyrus: sin compresión con
   pérdida, sin mipmaps, filtro nearest lo pone el sprite).
2. En `characters.json`, en la entrada del personaje: `spritesheet`, `frame_size`, `feet_pixel` (mirar la fila más
   baja con píxeles en `idle_down`), `pixel_size` y `collision`. Si la hoja tiene más animaciones, añadirlas en
   `extra_animations`.
3. Ejecutar `GODOT --headless --path . -s res://Tools/Characters/test_character_visual.gd`.

Un `player_character` nuevo (otro jugable) requiere primero añadirlo a `PlayableCharacters.cs`; el catálogo
rechaza claves que no estén allí.

## NPC (aún no convertidos)

Para un NPC 3D: `CharacterBody3D` (o `Node3D`) con `AnimatedSprite3D` (billboard Y, shaded, alpha cut, filtro
nearest y el material de `player_3d.tscn`), `CollisionShape3D` y un hijo `CharacterVisual3D` con `CharacterId` fijo
y `UseSavedPlayerCharacter = false`. Si el NPC usa el `top_level` como el jugador, la altura del sprite debe leerse
antes de activarlo.

## Pendiente

- Hojas de `cynthia_young`, `belium`, `lucas` y `dawn`.
- `Cynthia-Grown.png` sigue importada con compresión VRAM y mipmaps (como estaba); `Cyrus.png`, sin pérdida.
- `cynthia_grown_frames.tres` ya no lo usa el jugador 3D; solo lo usa la escena 2D antigua `Scenes/Character/cynthia_player.tscn`.
