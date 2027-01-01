# Sistema de guardado de Belium

> Documento vivo: recoge lo que Andi decide sobre el guardado. Se actualiza en cada conversación.
> Estado (09-12-2026): **diseño cerrado; primera versión (v1) implementada** (ver §11). Sustituye a `Docs/save_system.md`, que describía el sistema
> anterior en GDScript (`Scripts/Save/save_manager.gd`, versión 2), incompatible con `Docs/esquema_datos.md`.
> Ese sistema no se migra: se rehace desde cero en C# (`Source/Save/`).

## 1. Decisiones de Andi

| Tema | Decisión | Fecha |
|---|---|---|
| Partidas | Una sola partida activa. Un campo indica qué personaje eligió el jugador y se carga su historia. | 09-12-2026 |
| Pokédex | Propia de cada personaje. Empieza en 0 en cada partida nueva. | 09-12-2026 |
| Lucas y Dawn | Comparten historia; algunos eventos cambian según a quién se elige. | 09-12-2026 |
| Sistema anterior | No se migra; todo desde cero. | 09-12-2026 |
| Formato | JSON en desarrollo para leer y editar; en la versión final, archivo binario cifrado y firmado. | 09-12-2026 |
| Partida nueva | Pide confirmación y deja claro que el borrado es permanente. Sin copias de seguridad. | 09-12-2026 |
| Archivo modificado | Si el jugador edita el archivo, la partida queda corrupta y debe empezar una nueva. | 09-12-2026 |
| Perfil | Archivo aparte que recuerda las partidas anteriores para desbloquear eventos y dar contexto a otros personajes. | 09-12-2026 |
| Cajas y dinero | 32 cajas de PC, una por cada fondo de `Resources/Img/box`; se empieza con 16 abiertas (Andi, 27-12-2026). Dinero máximo por jugador: 999.999.999 pokédólares. | 09-12-2026 |
| Datos del Pokémon | Todos los de un juego de Pokémon normal: naturaleza, IVs, EVs, habilidad, movimientos, etc. | 09-12-2026 |
| Guardar | Lo recomendado es guardar desde el menú. Opción de autoguardado cada cierto tiempo. | 09-12-2026 |
| Tiempo y clima | 1 día de juego = 15 minutos reales. Hora, clima y posición se guardan y se cargan tal cual. | 09-12-2026 |
| Perfil: qué registra | Solo partidas con la historia terminada (y, si se decide, su post-game). Una historia sin terminar se desecha. | 09-12-2026 |
| Perfil corrupto | El perfil es sagrado: si se corrompe o se edita, se pierden los datos de las partidas anteriores. | 09-12-2026 |
| Tamaño de caja | 30 Pokémon por caja (6×5, como se ven): 32 × 30 = 960 plazas (Andi). | 27-12-2026 |
| Crianza | Habrá huevos, crianza y Pokérus. | 09-12-2026 |
| Autoguardado | Cada 90 segundos (si el jugador lo activa), solo durante la exploración: caminar, correr, entrar a casas, pueblos. Nunca en combates ni cinemáticas. | 09-12-2026 |
| Calendario | El tiempo no se detiene en menús, combates ni cinemáticas. Hay días de la semana y estaciones; todo se guarda y más adelante se mostrará en el menú. | 09-12-2026 |
| Estaciones | Semanas de 7 días. Mes y estación son lo mismo: 28 días cada uno; 4 = 1 año de juego. | 09-12-2026 |
| Fecha de inicio | Cada historia empieza en un día concreto que define Andi. | 09-12-2026 |
| Eventos canónicos | Los eventos de la última partida terminada con un personaje (incluidas misiones secundarias) son canon para las partidas de los demás. Ej.: Cynthia hizo una misión secundaria y Cyrus, al hablar con ese NPC, se entera. Si el evento no existe en el perfil, se ignora. | 09-12-2026 |
| Personajes | 6 valores de `player_character`: `cynthia_young`, `cynthia_grown`, `belium`, `cyrus`, `lucas`, `dawn`. Belium de joven pasa a llamarse Cyrus de adulto. Los nombres no se pueden cambiar (no se guarda `display_name`). | 09-12-2026 |
| Historias | Siguen siendo 3 historias para 4 personajes. Cynthia y Belium tienen time lapses dentro de su historia en los que crecen (`cynthia_young` → `cynthia_grown`, `belium` → `cyrus`): `player_character` cambia, `story_id` no. La historia nunca cambia a mitad de partida. Cada historia tendrá su subcarpeta de datos con su ID. | 09-12-2026 |
| IDs de entrenador | `trainer_id` de 8 dígitos y `secret_trainer_id`, ambos generados al azar por el juego al crear la partida. Los dos van en `character` y en `original_trainer` de cada Pokémon (necesario para intercambios con NPC). | 09-12-2026 |
| ID de la historia de Belium | `story_id` fijos: `cynthia`, `belium`, `lucas_dawn`. | 09-12-2026 |
| Entrenador original | Se muestra el ID, no el nombre: `original_trainer` guarda solo `trainer_id` y `secret_trainer_id` (sin `character`). | 09-12-2026 |
| Mapa | El `map_id` pasa a `map_001_leaftown_201_verity_sandgem_town_202`. No se renombra el archivo `.tscn`. | 09-12-2026 |
| Nodo de personaje | Un nodo genérico en C# reemplaza a CynthiaPlayer3D: toma `player_character` y aplica sus sprites. Sirve para el jugador y para NPC (todos los personajes aparecen en todas las historias). Sprites de tamaño variable; todos comparten un conjunto base de animaciones y algunos tienen más. Hecho: `CharacterVisual3D` + `Scenes/Character/player_3d.tscn` (`Player3D`), ver `Docs/personajes.md`. | 09-12-2026 |
| Carpeta de personajes | `Resources/Trainer` pasa a `Resources/Character/<id>/`. Catálogo personaje → spritesheet en `Resources/Character/characters.json` (idea de Andi: un objeto `{ "cynthia_grown": "Cynthia-Grown.png" }`, ampliado con tamaño de cuadro, colisión y animaciones). | 09-12-2026 |
| Seguidor volador | La partida recuerda qué Pokémon te siguen volando, por línea evolutiva (los que caminan no se guardan): `character.flying_lines` (`Docs/seguidor_volador.md`). | 29-12-2026 |
| Perfil por personaje | Una sola entrada por personaje jugable (4 como máximo). Se crea al terminar la historia, se actualiza durante el post-game y una partida terminada nueva con ese personaje la reemplaza. | 09-12-2026 |

## 2. Archivos

Todos en `user://Saved/`, salvo los que indican otra cosa (en Windows, `%APPDATA%/Godot/app_userdata/belium/Saved`).

| Archivo | Contenido | Se borra al empezar partida nueva |
|---|---|---|
| `partida.dat` | La partida activa: personaje elegido, equipo, cajas, mochila, Pokédex, historia (flags, diálogos y NPC, zonas visitadas), mundo | Sí, tras confirmar |
| `partida.json` (solo desarrollo) | Espejo legible de `partida.dat` (mismo JSON indentado), para ver la estructura real. Nunca en una build exportada | Sí, con el `.dat` |
| `perfil.dat` (`perfil.json` en desarrollo) | Lo que hiciste en partidas anteriores: historias, finales, decisiones clave, desbloqueos | No |
| `opciones.cfg` (en `user://`, fuera de `Saved/`) | Opciones del equipo, no de la partida: calidad de gráficos (`graficos/calidad`) y destellos suaves. Aquí irán el volumen y el autoguardado | No |
| `motor_grafico.cfg` (en `user://`, fuera de `Saved/`) | Solo existe con el renderizador Compatibilidad, y se escribe cuando el juego ya ha funcionado con él; Godot lo lee al arrancar (`Docs/menu_overworld.md`, «Calidad y renderizador») | No |

Durante la escritura se usa un `.tmp` que se renombra al terminar (escritura atómica), para que un corte de luz
no deje el archivo a medias. No se guarda ningún `.backup`.

**Hoy (v1) el juego escribe `user://Saved/partida.dat` y, solo en desarrollo, `user://Saved/partida.json`** (y sus
`.tmp` mientras escribe). En desarrollo = el juego corre con el binario del editor (Play/F5/F6 desde Godot o
`godot --headless` con ese binario): `OS.HasFeature("editor")`. Cada vez que se escribe el `.dat` (Guardar, partida
creada o regenerada desde la semilla) se escribe después el `.json` con el mismo contenido; el juego solo **lee** el
`.dat`. Una build exportada (release o debug) no tiene la característica `editor` y escribe solo `partida.dat`
(09-12-2026, pedido de Andi). No hay pre-save, identidad de jugador ni `save_slot_1.json`. `perfil.dat` aún
no existe. Las opciones gráficas van en `user://opciones.cfg` y `user://motor_grafico.cfg`.
Cambiar el renderizador guarda la partida entera, tras preguntar, porque reinicia el juego.
Junto a `Saved/`, Godot escribe por su cuenta `logs/`, `shader_cache/` y `vulkan/` (motor, no partida).

## 3. La partida (`partida`)

Regla: solo IDs y estado que cambia. Lo fijo (estadísticas base, tipos, descripciones, definición de eventos) se
lee de la Pokédex, Items e Historia, que son datos del juego de solo lectura.

```json
{
  "format_version": 1,
  "game_version": "0.3.0",
  "created_at_utc": "2026-12-09T05:00:00Z",
  "updated_at_utc": "2026-12-09T06:12:00Z",
  "play_time_seconds": 4380,
  "player_character": "cynthia_grown",
  "story_id": "cynthia",
  "world": {
    "calendar": { "year": 1, "season": "spring", "day": 3, "minute": 1170, "start_day": 84 },
    "weather": { "seed": 81234, "planned_from": 86, "planned_until": 92, "fronts": [ { "id": "…", "weather": "rain", "zones": ["route_201"], "starts_at": 124200, "ends_at": 124800 } ] }
  },
  "character": {
    "trainer_id": 48213907,
    "secret_trainer_id": "9f2c…(64 caracteres hex en minúscula)…e1",
    "location": { "map_id": "map_001_leaftown_201_verity_sandgem_town_202", "zone_id": "sandgem_town", "subregion_id": "", "position": [64.0, 10.5, 71.0], "facing": "down" },
    "heal_point": "pc_sandgem",
    "money": 3000,
    "hp": 100,
    "party": [],
    "flying_lines": ["pm0396"],
    "boxes": [ { "name": "Caja 1", "slots": [] } ],
    "unlocked_boxes": 16,
    "daycare": { "slots": [], "egg_ready": false, "steps": 0 },
    "bag": {
      "medicine": [ { "id": "potion", "qty": 3 } ],
      "balls": [ { "id": "poke_ball", "qty": 5 } ],
      "key_items": [ { "id": "town_map", "qty": 1 } ],
      "consumables": []
    },
    "pokedex": { "seen": ["pm0396"], "caught": ["pm0443"] },
    "medals": [
      {
        "id": "coal", "obtained": true, "obtained_at": { "year": 1, "season": "winter", "day": 8, "minute": 980 }, "points": 50,
        "team": [ { "uid": "c0393001", "species": "pm0393", "form": 0, "nickname": "", "gender": "m", "shiny": false, "level": 15 } ]
      },
      { "id": "cobble", "obtained": false, "obtained_at": null, "points": 0, "team": [] }
    ],
    "prestige": 120
  },
  "options": {
    "text_speed": "normal", "battle_style": "switch", "send_to_boxes": "manual",
    "nicknames": "give", "flying_pokemon": "individual", "music_album": "sinnohvation"
  },
  "story": {
    "chapter_id": "cyn_ch1",
    "events": { "CYN_C1_004": { "state": "done", "choice": "help_rowan" } },
    "flags": {},
    "visited_zones": ["leaftown", "route_201", "lake_verity", "sandgem_town"],
    "dialogues": {}
  }
}
```

- `story_id`: `cynthia`, `belium` o `lucas_dawn`. Se fija al crear la partida y **nunca cambia**.
- `player_character`: uno de 6, siempre de su historia (tabla única en `Source/Save/PlayableCharacters.cs`):

  | `story_id` | `player_character` |
  |---|---|
  | `cynthia` | `cynthia_young`, `cynthia_grown` |
  | `belium` | `belium` (joven), `cyrus` (adulto) |
  | `lucas_dawn` | `lucas`, `dawn` |

  Un time lapse cambia `player_character` dentro de la historia (`Partida.SetPlayerCharacter(id)`, rechaza otro
  personaje o uno de otra historia; aún sin uso). Un evento puede comprobar `player_character` (Lucas o Dawn).
  La relación personaje → spritesheet está en `Resources/Character/characters.json` (paso 2, `Docs/personajes.md`);
  un time lapse cambia los sprites del jugador al momento (señal `PlayerCharacterChanged`).
- `character.trainer_id`: 8 dígitos (10000000–99999999). `character.secret_trainer_id`: 256 bits en hexadecimal
  (64 caracteres en minúscula). Los dos los genera el juego al crear la partida (`TrainerIds`,
  `RandomNumberGenerator`); la semilla no los trae. Solo van en `character` (y en `original_trainer`).
- `character`: un solo bloque, el del personaje elegido. Los demás personajes aparecen como NPC y su estado lo define la historia.
- `money`: entero de 0 a 999.999.999 (cabe en un `int` de 32 bits).
- `options` (31-12-2026, pedido de Andi): las opciones de juego y el álbum del submenú de Opciones (`Docs/menu_overworld.md`). Ids y valores en
  `Source/Save/GameOptionCatalog.cs`: `text_speed` (`normal`, `slow`, `fast`), `battle_style` (`switch`, `set`), `send_to_boxes` (`manual`, `automatic`),
  `nicknames` (`give`, `skip`), `flying_pokemon` (`individual`, `always`) y `music_album` (`sinnohvation`, `brilliant_diamond_shining_pearl`, `platinum`). Una
  partida sin el campo, o con un valor desconocido, toma el primero de cada lista. Se leen y cambian con `Partida.GetOption(id)` y `SetOption(id, valor)` (señal
  `OptionChanged`). `SaveOptions()` escribe **solo este bloque** sobre la última partida guardada: cambiar una opción no guarda el progreso.
- `hp`: vida del personaje, de 0 a 100 (`Partida.GetCharacterHp` / `SetCharacterHp`). Una partida sin este campo empieza con 100.
- `flying_lines`: quién sigue al jugador volando, con el id de la primera especie de cada línea evolutiva (`Docs/seguidor_volador.md`). Los que caminan no
  se guardan. Una partida sin el campo, o con `null`, empieza con la lista vacía; al cargar se quitan repetidos y se recalcula la primera de cada línea.
- `unlocked_boxes`: cuántas cajas se pueden usar, de 1 a 32. Empieza en 16; las otras 16 se abren conforme avanza la historia (Andi, 27-12-2026)
  con `Partida.UnlockBoxes(cantidad)`. Falta decidir en qué momentos.
- `boxes`: 32 cajas fijas de 30 plazas (960 Pokémon). Una partida anterior (36 cajas de 30, o 32 de 36) se adapta sola al cargarla: cada Pokémon
  que cabe sigue en su sitio y los de las plazas 31-36 o las cajas 33-36 pasan a los primeros huecos libres. Si no caben todos, no se carga
  (`LastLoadStatus` = `error`) y el archivo no se toca. Una plaza vacía es `null`, así cada Pokémon conserva su posición.
- `daycare`: Pokémon dejados en la guardería, si hay huevo esperando y el contador de pasos para generarlo.
- `pokedex`: vacía al crear la partida.
- Especies capturadas (`Partida.GetCaughtSpeciesCount()`): las de `pokedex.caught` más las de los Pokémon que tiene el jugador
  (equipo, cajas y guardería), sin repetir. Una mega o una forma cuenta como su especie; un huevo no cuenta.
- `medals` (31-12-2026, pedido de Andi): siempre las 8 medallas de Sinnoh, en orden: `coal` (Lignito), `forest` (Bosque), `cobble` (Adoquín),
  `fen` (Ciénaga), `relic` (Reliquia), `mine` (Mina), `icicle` (Carámbano) y `beacon` (Faro). El nombre visible y la imagen de cada una están en
  `Source/Save/GymMedals.cs`. Cada una guarda:
  - `obtained`: si ya se tiene.
  - `obtained_at`: cuándo, en la fecha del juego (`year`, `season`, `day`, `minute`); `null` si no se tiene.
  - `points`: puntos de Prestigio que dio.
  - `team`: el equipo que venció al líder, tal como era ese día (copia; no cambia si luego un Pokémon evoluciona o sube de nivel).
  - Una partida anterior se completa sola al cargarla con las 8 sin obtener. Su lista `badges`, siempre vacía, ya no se usa. El campo es nuevo a
    propósito: una build exportada antes de este cambio trataría un `badges` con otro formato como partida corrupta y la regeneraría.
  - Aún no hay código que las entregue: lo hará el combate de gimnasio. Las de Lignito y Bosque de la partida de Andi son datos inventados de prueba.
- `prestige`: Puntos de Prestigio, 0 o más. Número provisional: Andi definirá cómo se ganan con el sistema de batallas.
- `story.visited_zones`: los `zone_id` de las CameraZones (`map_zones_3d.gd`).
- `story.flags`: flags de historia de los diálogos (efecto `set_flag`), `{ "clave": valor }`.
- `story.dialogues`: progreso de diálogos y NPC (antes `save_slot_1.json` de `SaveManager`):
  `areas.<area_id>` = `{ map_id, area_type, characters.<character_id>.npcs.<npc_id> }`, cada NPC con `interacted`,
  `first_interaction_at_utc`, `first_conversation_id` y `chapters.<chapter_id>` = `{ checkpointDialogueId, reward,
  resolved_at_utc }`; `history.<conversation_id>` = `{ completion_count, last_completed_at_utc }`.
- El texto visible (nombre del capítulo, medallas) no se guarda: se obtiene del ID.

## 4. Pokémon

Cada ejemplar guarda lo propio; la especie (estadísticas base, tipos, aprendizaje) viene de la Pokédex.

| Campo | Ejemplo | Nota |
|---|---|---|
| `uid` | `"a1f3c2d4"` | Identifica al ejemplar aunque cambie de caja o equipo |
| `species`, `form` | `"pm0443"`, `0` | Mismo ID que `Resources/Pokemon/3D/pmXXXX` |
| `nickname` | `""` | Vacío = nombre de la especie |
| `gender`, `shiny` | `"f"`, `false` | |
| `nature` | `"jolly"` | |
| `ability`, `ability_slot` | `"sand_veil"`, `0` | `ability_slot` 0, 1 u oculta (2) |
| `level`, `exp` | `7`, `343` | |
| `ivs` | `[31, 20, 14, 8, 30, 12]` | PS, Ataque, Defensa, At. Esp., Def. Esp., Velocidad; 0-31 |
| `evs` | `[0, 4, 0, 0, 0, 0]` | Mismo orden; 0-252 cada uno, 510 en total |
| `moves` | `[{ "id": "tackle", "pp": 35, "pp_ups": 0 }]` | Hasta 4 |
| `hp`, `status` | `24`, `""` | PS actuales y estado alterado |
| `held_item` | `""` | |
| `friendship` | `70` | 0-255 |
| `ball` | `"poke_ball"` | Ball de captura |
| `met` | `{ "zone_id": "route_201", "level": 5, "day": 2 }` | Dónde y cuándo se capturó |
| `original_trainer` | `{ "trainer_id": 48213907, "secret_trainer_id": "9f2c…e1" }` | IDs del entrenador que lo obtuvo. En el juego se muestra el ID, no el nombre (un time lapse no lo cambia). Necesario para intercambios con NPC |
| `emblems`, `markings` | `[]`, `0` | Emblemas (cintas) y marcas de la caja |
| `is_egg`, `egg_steps` | `false`, `0` | Si es huevo y los pasos que faltan para eclosionar |
| `pokerus` | `{ "strain": 3, "days_left": 2, "cured": false }` | Pokérus: cepa, días de contagio restantes y si ya se curó |

Las estadísticas finales (Ataque, Velocidad…) no se guardan: se calculan con especie, nivel, IVs, EVs y naturaleza.

Un huevo es un Pokémon más con `is_egg: true`: ya tiene especie, naturaleza, IVs y movimientos al crearse, y el
juego los oculta hasta que eclosiona. Los días del Pokérus avanzan con el reloj del juego.

## 5. Perfil (`perfil`)

Recuerda las partidas anteriores. No se borra al empezar una partida nueva.

```json
{
  "format_version": 1,
  "characters": {
    "cynthia": {
      "story_id": "cynthia",
      "story_completed_at_utc": "2026-12-20T21:00:00Z",
      "updated_at_utc": "2026-12-28T18:30:00Z",
      "play_time_seconds": 120000,
      "events": { "CYN_C1_004": { "state": "done", "choice": "help_rowan" }, "CYN_SIDE_012": { "state": "done" } },
      "postgame": { "memories_found": ["MEM_BEL_01"], "events": {} }
    }
  }
}
```

- `characters`: **una entrada por personaje jugable** (`belium`, `cynthia`, `lucas`, `dawn`), con todos los eventos de esa partida (historia y misiones secundarias, con su estado y elección) y el post-game.
  - Se crea al terminar la historia (a la partida se le marca que ya escribió su entrada).
  - Cada guardado posterior durante el post-game la actualiza.
  - Si el jugador vuelve a terminar la historia con ese personaje en otra partida, la entrada se reemplaza por la de la partida nueva.
  - Una partida sin terminar no deja rastro y no toca la entrada anterior.
- No hay finales alternativos: principio y final de cada historia son siempre los mismos. Por eso el perfil no
  guarda finales; lo que distingue una partida de otra son los `key_events` intermedios y el post-game.
- **Desbloqueos y conocimiento no se guardan: se calculan** a partir de las entradas de `characters`. Las reglas
  («si Cynthia terminó su historia y eligió `help_rowan`, Belium puede ver el evento X» o «Lucas sabe Y») viven
  en los datos de Historia, no en el guardado.
  - Lo que depende solo de haber terminado una historia (por ejemplo desbloquear a otro personaje) no se pierde
    nunca, porque el final siempre es el mismo.
  - Lo que depende de un evento intermedio refleja la **última** partida terminada con ese personaje: si al rejugar
    se elige otra cosa, ese desbloqueo cambia por el de la nueva elección. Esto anima a rejugar.
  - Calcularlo evita que el perfil se contradiga y permite ajustar las reglas sin tocar perfiles existentes.
- **Eventos canónicos entre personajes**: los `events` de la entrada de un personaje son canon para las partidas
  de los demás. Un diálogo o evento puede preguntar «¿Cynthia completó `CYN_SIDE_012`?». Si la entrada o el evento
  existen, se usa; si no, se ignora y el juego sigue su versión por defecto.
  - Ejemplo: Cynthia termina su historia tras hacer una misión secundaria; después, jugando con Cyrus, un NPC le
    cuenta lo que Cynthia hizo.
- La historia consulta el perfil igual que consulta `story.events`.
- El perfil se protege igual que la partida (cifrado y firmado). Si la firma falla, se borra y empieza vacío: se
  pierden las partidas anteriores y los desbloqueos.
- Se escribe con escritura atómica (`.tmp` + renombrar), así que un corte de luz no lo corrompe; solo un cambio
  externo lo invalida.

## 6. Tiempo y clima

- 1 día de juego = 15 minutos reales: 1 hora de juego = 37,5 s; 1 minuto de juego = 0,625 s.
- El tiempo corre siempre que el juego está abierto, también en menús, combates y cinemáticas. Con el juego
  cerrado no avanza: al cargar sigue donde se guardó.
- Calendario: semanas de 7 días; mes y estación son lo mismo (verano, otoño, invierno, primavera); cada estación dura 28 días (4 semanas = 7 horas reales); 4 estaciones
  = 1 año de juego (112 días = 28 horas reales).
- Se guardan `year`, `season`, `day` (1-28) y `minute` (0-1439). Sky3D se ajusta a esa hora al cargar.
- El día de la semana no se guarda: como 28 es múltiplo de 7, cada estación empieza el mismo día de la semana y
  se calcula a partir de `day`. Así nunca puede quedar desajustado.
- Cada historia define su fecha y hora de inicio en sus datos (no en el guardado); Andi decide cuáles son.
- Implementado el 26-12-2026: el autoload `Clima` lee y escribe `world.calendar` y `world.weather`. Se guardan el pronóstico de 7 días y
  sus frentes, así una tormenta sigue al cargar (`Docs/clima_estaciones.md` §6.6). `weather_by_zone` ya no existe; las partidas que lo
  tenían se cargan igual y reciben un pronóstico nuevo.
- `start_day` es el día absoluto en que empezó la historia (0 = día 1 de verano del año 1).
- La posición se guarda exacta: mapa, zona, subzona, casilla y orientación. En v1 la casilla se guarda como
  `position` (posición de mundo en metros, `[x, y, z]`) en lugar de `cell`: la cuadrícula de MovementGrid3D es de
  1 m con origen 0, así que x/z son la casilla; `y` es informativa y se recalcula con el suelo al cargar.

## 7. Guardar, cargar y partida nueva

- **Guardar desde el menú**: lo recomendado. Solo en el mundo abierto, nunca en combate ni en cinemática. La opción «Guardar» abre el submenú de
  Guardado y no guarda por sí sola (31-12-2026, pedido de Andi); se guarda con «Guardar tu progreso». Guía: `Docs/menu_overworld.md`.
- **Autoguardado**: opción en ajustes, desactivada por defecto. Si está activa, guarda cada 90 segundos en el mismo archivo, solo durante la exploración. Si a los 90 s hay un combate o una cinemática, espera a que termine y guarda en cuanto se vuelve a explorar. Una partida completa pesa unas decenas de KB, así que guardar tan seguido no afecta al rendimiento si se escribe fuera del hilo principal.
- **Partida nueva con una existente**: aviso de que el borrado es permanente y confirmación. Se borran `partida` y su `.tmp`; el perfil se conserva.
- **Cargar**: se comprueba la firma. Si no es válida, la partida se trata como corrupta y solo se ofrece empezar una nueva.

## 8. Formato y protección

- **Desarrollo**: el juego escribe `partida.json` legible junto al `.dat` en cada guardado (solo con el binario del
  editor, `OS.HasFeature("editor")`), para ver la estructura real. Es un espejo: editarlo no cambia la partida hasta
  pasarlo al `.dat` con `json2dat`. El conversor también sirve para otras rutas.
- **Versión final**: `.dat` = cabecera + JSON comprimido (gzip) + cifrado y firmado con AES-GCM.

| Parte del `.dat` | Para qué sirve |
|---|---|
| Firma `BLM1` (4 bytes) | Reconocer el archivo |
| `format_version` | Saber qué migraciones aplicar |
| Nonce (12 bytes) | Necesario para AES-GCM; nuevo en cada guardado |
| Datos cifrados | El JSON comprimido, ilegible |
| Etiqueta (16 bytes) | Firma: cualquier cambio de un solo byte hace fallar la lectura |

- AES-GCM viene en .NET (`System.Security.Cryptography.AesGcm`): cifra y firma a la vez, sin librerías externas.
- La clave va dentro del juego. Impide editar el archivo con un editor o una herramienta genérica, pero alguien
  que descompile el juego podría sacarla; es lo habitual en juegos de un jugador.
- El conversor `.json` ↔ `.dat` vive en `Tools/Save/` y no se incluye en la exportación, para que el jugador no lo tenga.
- Versionado: el formato nuevo empieza en `format_version: 1`. Cada cambio de estructura sube la versión y añade
  una migración (`v1→v2`…) que se aplica antes de leer.

## 9. Pendiente de decidir

Nada pendiente.

## 10. Plan de implementación (historial)

1. Clases en `Source/Save/`: `SaveFile`, `WorldState`, `CharacterState`, `PokemonInstance`, `PcBoxes`, `DaycareState`, `BagState`, `PokedexState`, `StoryProgress`, `ProfileFile`.
2. `SaveStore`: lectura y escritura JSON / `.dat`, escritura atómica, cifrado y firma.
3. Nueva partida con elección de personaje y confirmación de borrado.
4. Reloj de juego (15 min = 1 día, días de la semana, estaciones) y clima por zona guardables. **Hecho (26-12-2026).**
5. Conectar `ui_root.gd`, diálogos, `load_new_play.gd` y Guardar del menú; retirar `save_manager.gd` y `player_identity.json`. *(Hecho 09-12-2026: `save_manager.gd` queda como fachada sin disco; `player_identity.json` eliminado.)*
6. Conversor `.json` ↔ `.dat` y pruebas en `Tools/Save/`.

## 11. Estado de implementación (v1, 09-12-2026; actualizado)

Pedido de Andi: archivo con el personaje elegido y su equipo (fijo: Cynthia con un Milotic `pm0350`) y que el juego
arranque en el último lugar y CameraZone guardados, tanto desde el bootstrap como al ejecutar un mapa suelto (F6).

### Qué existe

| Archivo | Qué hace |
|---|---|
| `Resources/Save/partida_inicial.json` | Semilla de la partida nueva: `cynthia_grown` (historia `cynthia`) en Pueblo Arena (64, 71) mirando abajo, Milotic nv. 35 en el equipo y todos los demás Pokémon del juego en las cajas; sin IDs de entrenador |
| `Resources/Save/partida_incluida.dat` | Copia de la partida de Andi que viaja en la build (ver «Partida incluida») |
| `Source/Save/Model/SaveFile.cs`, `PokemonInstance.cs` | Clases tipadas de §3 y §4 (`SaveFile`, `CharacterState`, `Location`, `PokemonInstance`…) |
| `Source/Save/SaveJson.cs` | JSON snake_case (System.Text.Json); completa lo que falte (32 cajas × 30 plazas) y valida |
| `Source/Save/SaveCodec.cs` | `.dat`: `BLM1` + versión (uint16) + nonce 12 + gzip cifrado AES-GCM + etiqueta 16; la cabecera también va firmada |
| `Source/Save/SaveStore.cs` | Rutas y escritura atómica (`.tmp` + renombrar), sin `.backup` |
| `Source/Save/SaveFactory.cs` | Partida nueva desde la semilla (fechas, `trainer_id` y `secret_trainer_id` nuevos, también en `original_trainer` de sus Pokémon) |
| `Source/Save/PlayableCharacters.cs` | Tabla única historia ↔ personaje (3 historias, 6 personajes) |
| `Source/Save/TrainerIds.cs` | Genera y valida los IDs de entrenador (8 dígitos; 64 hex) |
| `Source/Save/MapLocationBinder.cs` | Coloca al jugador al entrar su mapa al árbol (antes de su `_Ready`) |
| `Source/Save/SaveService.cs` | Autoload **`Partida`** (después de `Rendimiento` en `project.godot`) |
| `Tools/Save/save_convert.gd` | Conversor `.dat` ⇄ `.json` (excluido de la exportación: `exclude_filter="Tools/Save/*"`) |
| `Scripts/Save/save_manager.gd` | Autoload `SaveManager`: fachada de diálogos y NPC sobre `Partida`; no escribe a disco |
| `Tools/Save/test_save_v1.gd` | Prueba headless (incluye diálogos/NPC y que `Saved` tenga exactamente `partida.dat` y `partida.json` con el mismo contenido) |

Archivos en `user://Saved/`: **`partida.dat` y, solo en desarrollo, su espejo `partida.json`** (09-12-2026, pedidos
de Andi: primero «solo partida.dat, ningún otro»; corregido el mismo día: también `partida.json` para ver la estructura
real, pero solo en esta fase, no en la build). `SaveStore.Write` escribe el `.dat` y, si
`SaveService.JsonMirrorEnabled` (`OS.HasFeature("editor")`), el `.json`; GDScript lo consulta con
`IsJsonMirrorEnabled()`. El juego solo lee el `.dat`. Los archivos viejos de `SaveManager` (`save_slot_1.json`, `pre_save_slot_1.json`,
`player_identity.json` y sus `.backup`) se borraron y ningún código los crea ya (copia en
`belium_backups/save_only_dat_20261209/`).

### Partida incluida en la build (27-12-2026, pedido de Andi)

Para que los amigos de Andi empiecen con su partida, la build lleva `Resources/Save/partida_incluida.dat`
(`include_filter="Resources/Save/*.dat"` en `export_presets.cfg`; un `.dat` no es un recurso y sin eso no se exporta).

- Si el jugador no tiene `user://Saved/partida.dat`, `SaveService` lo crea con ella (estado `created_from_bundled`) y
  aparece «Continuar». Si ya tiene uno, no se toca. Si falta o no es válida, se usa la semilla.
- «Partida nueva» y la regeneración de un `.dat` corrupto siguen usando la semilla.
- Solo en una build exportada (`UseBundledSave`): con el binario del editor se sigue creando desde la semilla.
- Es una foto. Para actualizarla antes de exportar: guardar en el juego y copiar `user://Saved/partida.dat` encima de
  `Resources/Save/partida_incluida.dat`. Si sube `format_version`, hay que renovarla o tener la migración.

### Pokémon de la partida nueva (27-12-2026, pedido de Andi)

`partida_inicial.json` lleva a Milotic en el equipo y los otros 59 en las Cajas 1 y 2, por número de Pokédex y con las
megas junto a su especie: copias de los de Andi, más Lucario y la Forma Modificada de Giratina, que no estaban en su
partida. Al integrar un Pokémon con modelo hay que añadirlo aquí (nueva línea en `boxes`, `uid` propio y
`original_trainer: {}`) y subir la cuenta de `_check_seed_boxes`.

### Paso 1: IDs, historias y map_id (09-12-2026)

- `story_id` (3) y `player_character` (6) validados juntos: un personaje de otra historia, o un valor desconocido,
  hace la partida inválida (igual que un archivo corrupto). `SetPlayerCharacter` deja preparado el time lapse.
- `trainer_id` de 8 dígitos y `secret_trainer_id` de 64 hex generados al crear la partida; se validan en
  `character` y en `original_trainer` de cada Pokémon (que ya no tiene `character`).
- `map_id` del mapa principal: `map_001_leaftown_201_verity_sandgem_town_202` (el `.tscn` conserva su nombre). Clave
  del catálogo de `SceneLoader`, `DEFAULT_MAP_ID` de `load_new_play.gd`, valor por defecto de `map_zones_3d.gd`,
  semilla y validadores. `Maps/map_001_3d_data` (datos de Terrain3D) no cambia.
- `format_version` sigue en 1 (aún no hay jugadores). Una partida del formato anterior (`player_character`
  `cynthia`, `story_id` `cynthia_grown`, `trainer_id` de 5 dígitos, sin `secret_trainer_id`) ya no pasa la
  validación y el juego la regeneraría desde la semilla. La de Andi se convirtió a mano (copia previa en
  `belium_backups/save_step1_ids_20261209/Saved`).

### Paso 2: nodo genérico de personaje (09-12-2026)

- `Resources/Trainer` → `Resources/Character/cynthia_grown/` (`Cynthia-Grown.png`, `cynthia_grown_frames.tres`) y
  `Resources/Character/cyrus/` (`Cyrus.png`), con los mismos uid.
- Catálogo `Resources/Character/characters.json` (los 6 `player_character`; sin hoja → respaldo `cynthia_grown` con
  aviso) y nodo `Source/Characters/CharacterVisual3D.cs`. Detalle: `Docs/personajes.md`.
- El jugador del mapa principal es `World/Player3D` (`Scenes/Character/player_3d.tscn`): toma `player_character` de
  la partida al entrar (también con F6) y sigue `Partida.PlayerCharacterChanged` (nueva señal, emitida por
  `SetPlayerCharacter`, `LoadOrCreate` y `StartNewGameFromSeed` cuando cambia el personaje). Sustituye a
  `CynthiaPlayer3D`; `cynthia_player_3d.tscn` se quitó del proyecto (copia en
  `belium_backups/save_step2_character_20261209/`).
- Prueba: `GODOT --headless --path . -s res://Tools/Characters/test_character_visual.gd` (`user://CharacterTest`,
  se borra; 88 comprobaciones): cynthia_grown, cyrus (historia belium, guardado en Hojaverde) y lucas (respaldo) con
  posición, zona y orientación guardadas, 12 animaciones base, material, altura y colisión; time lapse en caliente;
  NPC con `CharacterId` fijo.

### Flujo

1. **Arranque** (bootstrap o cualquier escena suelta): el autoload `Partida` carga `partida.dat` al entrar al árbol
   (en `_EnterTree`, antes que la escena principal). Sin `.dat` lo crea desde la semilla (en una build
   exportada, desde la partida incluida). Si la firma falla:
   error en consola y se regenera desde la semilla (**TODO**: pantalla «partida corrupta / nueva partida»).
2. **Entrar a un mapa** (SceneLoader, Continuar o F6): cuando el `OverworldPlayer3D` del mapa entra al árbol,
   `MapLocationBinder` lo pone en la posición y orientación guardadas antes de su `_Ready`. Así MapZones3D calcula
   ya la zona guardada en su primer `_ready` (música, cartel y diálogos sin transición rara), la cámara se ajusta
   ahí y ZoneStreamer3D carga lo cercano en su primera pasada. El control se desactiva hasta comprobar que las zonas
   transmitidas bajo el jugador están cargadas y que la zona/subzona activa es la guardada (si no, aviso en el log).
   - Solo si el `map_id` del mapa (MapZones3D) es el guardado. Otro mapa: aparición por defecto y mensaje
     `[Partida] La partida está en «…» y se abrió «…»`.
   - Si el SceneLoader trae `spawn_point` en el payload (puertas, en el futuro), manda ese.
3. **Pantalla de título** (`Scripts/load_new_play.gd`): «Continuar» aparece si hay partida y muestra su tiempo de
   juego, capítulo, medallas y vistos; abre el mapa guardado. «Partida nueva» crea la partida desde la semilla **solo
   en memoria** (el `.dat` no se toca hasta guardar; **TODO**: elección de personaje y confirmación de borrado) y conserva las
   opciones de juego que hubiera. «Opciones» abre el submenú del mapa (`Docs/menu_overworld.md`).
4. **Guardar** («Guardar tu progreso» del submenú de Guardado, `Source/UI/Save/SaveScreen.cs`): `Partida.SaveFromMap(mapa)` escribe mapa, zona,
   subzona, casilla (la del final del paso si se guarda andando), orientación y tiempo de juego, y añade la zona a
   `story.visited_zones`. El menú muestra el tiempo de juego de `Partida`.
5. **Tiempo de juego**: cuenta desde que el jugador aparece en el mapa, también con menús abiertos.
6. **Diálogos y NPC** (`ui_root.gd`, efectos de diálogo): siguen llamando a `SaveManager` con los mismos métodos
   (`record_npc_contact`, `set_story_checkpoint`, `resolve_story_reward`, `set_story_flag`,
   `record_dialogue_completed`, `update_pre_save_context`…), que ahora escribe en la partida en memoria de `Partida`
   (`story.dialogues`, `story.flags`; el área de diálogo se añade a `story.visited_zones`). Es el «pre-save»: solo
   memoria, sin archivo; llega a disco al Guardar y se pierde si se cierra sin guardar. «Partida nueva» lo reinicia
   con la partida (semilla). `save_progress()` se mantiene como compatibilidad de la fachada y escribe la partida
   activa con `WriteCurrent`; el flujo del mapa actual usa `Partida.SaveFromMap`.

API desde GDScript (`get_node("/root/Partida").call(&"…")`): `SaveFromMap(mapa)`, `HasActiveGame()`,
`GetContinueSummary()`, `GetLocationSummary()`, `GetPartySummary()`, `GetPlayTimeSeconds()`, `GetPlayerCharacter()`,
`GetStoryId()`, `GetTrainerIds()`, `SetPlayerCharacter(id)` (time lapse, misma historia),
`StartNewGameFromSeed()`, `LoadOrCreate()`, `WriteCurrent()`; historia: `GetStoryFlag(clave, defecto)`,
`SetStoryFlag(clave, valor)`, `GetStoryFlags()`, `GetStoryDialogues()`, `SetStoryDialogues(dict)`,
`MarkZoneVisited(zona)`, `GetChapterId()` (solo memoria; los números vuelven como float); señales
`LocationApplied(report)` y `GameSaved(path)`.

### Conversor

Con el juego cerrado, desde la carpeta del proyecto (`GODOT` = `Godot_v4.7.2-stable_mono_win64_console.exe`):

```
GODOT --headless --path . -s res://Tools/Save/save_convert.gd -- dat2json   # user://Saved/partida.dat → partida.json
GODOT --headless --path . -s res://Tools/Save/save_convert.gd -- json2dat   # partida.json → partida.dat (valida)
GODOT --headless --path . -s res://Tools/Save/save_convert.gd -- verify     # comprueba la firma del .dat
```

Admiten rutas propias: `-- dat2json entrada.dat salida.json`. `json2dat` rechaza un JSON imposible (nivel 900,
IV 40, 7 Pokémon en el equipo…). Con el conversor, el autoload no crea ni regenera archivos. En desarrollo el juego ya
escribe `partida.json`, así que `dat2json` solo hace falta para otras rutas o para regenerarlo. Para editar la
partida: con el juego cerrado, editar `Saved/partida.json` y `json2dat`; el `.json` **no** se borra y queda igual que
el `.dat`.

### Prueba

`GODOT --headless --path . -s res://Tools/Save/test_save_v1.gd` (usa `user://SaveTest_v1` y la borra; 132 comprobaciones): IDs de
entrenador (formato, distintos entre dos partidas nuevas, iguales en `original_trainer`), `player_character`/`story_id`
inválidos o cruzados rechazados (`json2dat` y `SetPlayerCharacter`), `map_id` nuevo registrado en `SceneLoader`; semilla → `.dat` →
releer; ida y vuelta `.dat` ⇄ `.json`; un byte cambiado en 4 sitios → corrupto; mapa instanciado solo (como F6);
guardar en Hojaverde mirando arriba, releer y reabrir; mismo mapa por `SceneLoader.load_map`; mapa con otro `map_id`;
diálogo con NPC (contacto, checkpoint, recompensa por personaje/capítulo, flag, historial) que no toca el `.dat` hasta
Guardar, queda en `story.*` del `.dat` tras releerlo; espejo: la condición es `OS.HasFeature("editor")` y, con el
binario del editor, tras crear, regenerar y Guardar la carpeta contiene exactamente `partida.dat` y `partida.json` y
el `.json` coincide byte a byte con el `.dat` descifrado. Una build exportada no se puede probar headless: ahí
debería quedar solo `partida.dat`.
`Tools/Dialogue/validate_dialogue_system.gd` prueba lo mismo con el grafo compilado (`user://DialogueTest`, se borra).

### TODO

- Pantalla «partida corrupta / nueva partida» (hoy se regenera desde la semilla).
- Partida nueva con elección de personaje y confirmación de borrado permanente; fecha de inicio de cada historia.
- ~~Reloj de juego propio y clima por zona.~~ Hecho el 26-12-2026 (autoload `Clima`).
- Autoguardado (90 s, solo explorando), escribir fuera del hilo principal, perfil (`perfil.dat`) y migraciones.
- Llamar directamente a `Partida` desde `ui_root.gd` y retirar la fachada `SaveManager` (opcional).
- Datos de especie (Pokédex): hoy los PS 122 del Milotic de la semilla están calculados a mano (base 95, nv. 35, IV 31).
