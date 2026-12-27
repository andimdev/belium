# Encuentros salvajes en hierba alta (borrador)

> Borrador del 21-12-2026, a petición de Andi. **Nada implementado.** Es una propuesta para revisar: detección,
> regiones, slots, frecuencia, generación del Pokémon, formatos json, limitaciones, dudas y mejoras.
> Relacionado: `Docs/esquema_datos.md`, `Docs/integración_pokemon.md`, `Docs/sistema_guardado.md` §4,
> `Docs/camera_regions.md`, `Docs/zone_streaming.md`.

## 0. Respuesta corta

| Pregunta | Respuesta |
|---|---|
| ¿Se puede detectar cuándo pisamos hierba alta? | **Sí, ya se hace.** `GrassInteraction3D` indexa al arrancar todos los mechones de Terrain3D (ids 0-3, `tall_grass_a..d`) y responde `IsOnGrass(posición)`. Solo falta escuchar el final de cada casilla del jugador (`GridStepCompleted`) y preguntar. |
| ¿Regiones independientes por parche (3 en Ruta 201)? | Con un nodo `EncounterRegion3D` (Area3D con cajas, igual que las CameraZones) dentro de la subescena de cada zona. Cada región apunta a una tabla de encuentros en json. |
| ¿12 slots con probabilidades distintas? | Sí. Cada tabla tiene 12 slots con peso, especie y rango de nivel. Por defecto los pesos clásicos de Sinnoh: 20, 20, 10, 10, 10, 10, 5, 5, 4, 4, 1, 1 (suman 100). |
| ¿Frecuencia modificable (más, menos, nula, repelente)? | Sí, con una pila de **modificadores** (multiplicar, fijar, anular, nivel mínimo, nivel máximo) que pueden venir de objetos, habilidades, historia o depuración, y caducar tras N pasos. |
| ¿Generar especie, nivel, shiny, naturaleza, habilidad, movimientos desde json? | Sí. El resultado es un `PokemonInstance` normal (la misma clase que el guardado), así el combate no distingue salvajes de los del equipo. |

## 1. Lo que ya existe y se reutiliza

- **Detección de hierba**: `Source/World/Vegetation/GrassInteraction3D.cs` + `GrassLookup.cs` (rejilla XZ de 1 m).
  `IsOnGrass(pos)` = hay un mechón a menos de `GrassDetectRadius` (0,55 m). Solo cuenta la hierba alta
  (ids 0-3); la decorativa (ids 4-7) no, que es justo lo que queremos.
- **Pasos del jugador**: `OverworldPlayer3D` emite `GridStepStarted` y `GridStepCompleted(worldPosition, direction)`
  y expone `ActiveRunning`, `CellSize`.
- **Zonas**: `MapZones3D` (zone_id activo) y `ZoneStreamer3D` (subescenas de `Maps/WorldMaps/` cargadas por
  distancia; regla: usar grupos, no NodePath a nodos de dentro de una zona).
- **Bloqueo del jugador**: autoload `ControlJugador` con el motivo `&"battle"`.
- **Datos de especie**: `Resources/Pokemon/species/pmXXXX.json` (`species.abilities.normal/hidden`,
  `gender_ratio_female`, `wild_held_items`, `base_friendship`, `growth_rate`, `learnset.level_up`, `forms`).
  `PokemonSpeciesCatalog` ya los lee (hoy solo identidad + visual; habrá que ampliarlo a `species` y `learnset`).
- **Ejemplar**: `Source/Save/Model/PokemonInstance.cs` ya tiene `Shiny`, `Nature`, `Ability`, `AbilitySlot`,
  `Ivs`, `Moves`, `Met`, `HeldItem`… y `PokemonStatCalculator` calcula PS y estadísticas.
- **Shiny visual**: los 16 modelos actuales ya tienen textura/paleta shiny y `PokemonView3D.Shiny`.
- **Reloj y clima**: Sky3D (hora del día) y el clima atado a CameraZones (esquema de datos) sirven para tablas
  por hora o clima.

## 2. Arquitectura propuesta

```
OverworldPlayer3D ──GridStepCompleted──► WildEncounterService (C#, nodo en World/Systems)
                                             │ 1. ¿hierba?      → GrassInteraction3D.IsOnGrass
                                             │ 2. ¿qué región?  → EncounterRegion3D (grupo encounter_regions)
                                             │ 3. ¿hay combate? → EncounterRateCalculator + modificadores
                                             │ 4. ¿qué slot?    → EncounterSlotPicker
                                             │ 5. ¿repelente?   → filtro de nivel
                                             │ 6. generar       → WildPokemonFactory → PokemonInstance
                                             ▼
                               señal WildEncounterTriggered(PokemonInstance, regionId)
                                             ▼
                        ControlJugador.SetLocked("battle") → transición → combate (pendiente)
```

Carpeta sugerida: `Source/World/Encounters/` (servicio, regiones, cálculo) y `Source/Pokemon/Generation/`
(fábrica de Pokémon, reutilizable para huevos, regalos y eventos). Las clases de cálculo serían C# puro (sin
nodos), para poder probarlas con miles de tiradas sin abrir el mapa.

| Clase | Tipo | Qué hace |
|---|---|---|
| `WildEncounterService` | Node (en `World/Systems`) | Escucha los pasos, orquesta los 6 pasos, emite la señal. Guarda contador de pasos y modificadores activos. |
| `EncounterRegion3D` | Area3D (`[Tool]`) | Región de un parche: `RegionId`, `TableId`, `Method` (`grass`, más adelante `dark_grass`, `water`, `cave`), `Priority`. Sus cajas hijas marcan el área. |
| `EncounterTableCatalog` | C# puro | Lee y valida `Resources/Encounters/*.json`. |
| `EncounterRateCalculator` | C# puro | Probabilidad por paso = tasa base × modificadores. |
| `EncounterModifierStack` | C# puro | Lista de modificadores activos (repelente, flautas, habilidad del primero del equipo, depuración). |
| `EncounterSlotPicker` | C# puro | Elige el slot por peso (con sustituciones por hora, clima, historia). |
| `WildPokemonFactory` | C# puro | Especie + nivel → `PokemonInstance` completo. |
| `NatureCatalog` | C# puro | Lee `utils/natures.json`. |

## 3. Detección del paso en hierba

1. `WildEncounterService` se conecta a `GridStepCompleted` del jugador (no a las pisadas de los pies: un paso de
   casilla = una tirada, caminando o corriendo).
2. Comprueba `GrassInteraction3D.IsOnGrass(posición)` en el centro de la casilla de llegada.
3. Solo el jugador tira. El Pokémon seguidor (`IGrassActor`) pisa la hierba pero no provoca encuentros.
4. No se tira si el control está bloqueado (`PlayerControlLocks.IsLocked`), en un paseo de guion
   (`ScriptedWalk`), al girar sin moverse ni cuando el paso fue bloqueado (`StepBlocked`).

Detalle a vigilar: `IsOnGrass` mira mechones a 0,55 m. En el borde de un parche, la casilla puede contar como
hierba con solo un mechón cerca. Si se nota, se puede subir el umbral (p. ej. pedir ≥ 2 mechones a 0,5 m) con
un método nuevo `GrassDensityAt(pos, radio)` en `GrassLookup`, sin tocar las pisadas.

## 4. Regiones por parche de hierba

### 4.1 Propuesta recomendada: `EncounterRegion3D` (cajas a mano)

Igual que las CameraZones: un `Area3D` con capa/máscara 0 y `monitoring` apagado; el servicio comprueba la
posición contra sus `BoxShape3D` hijos (puede tener varias cajas para formas en L).

```
Maps/WorldMaps/route_201.tscn
└── Encounters (Node3D)
    ├── Grass North   (EncounterRegion3D: region_id=route_201_grass_a, table_id=route_201_a)
    │   ├── Box1 (CollisionShape3D, BoxShape3D)
    │   └── Box2
    ├── Grass Lake    (region_id=route_201_grass_b, table_id=route_201_b)
    └── Grass South   (region_id=route_201_grass_c, table_id=route_201_c)
```

- Vive **dentro de la subescena de la zona**, así se carga y descarga con ella. El servicio la encuentra por el
  grupo `encounter_regions` (regla del streaming: nada de NodePath).
- Si dos regiones se solapan, gana la de mayor `Priority` (útil para un rincón especial dentro de un parche).
- Hierba fuera de toda región: no hay encuentro y, en depuración, aviso en consola «hierba sin región en (x, z)».
- Dos parches pueden compartir tabla (`table_id` igual) sin dejar de ser regiones distintas (cada una guarda su
  propio `region_id` en `met.zone_id`… ver duda 6).

### 4.2 Herramienta de apoyo (opcional, recomendada)

`Tools/Encounters/grass_patches.gd`: agrupa los mechones de Terrain3D por cercanía (componentes conectadas a
~1,5 m) y:
- dibuja cada parche con un color en el editor y te dice cuántos hay por zona;
- puede **crear las cajas iniciales** de cada `EncounterRegion3D` ajustadas al parche (tú las retocas);
- lista mechones que no caen en ninguna región (para no olvidar un parche al pintar hierba nueva).

### 4.3 Alternativas descartadas

| Opción | Por qué no como base |
|---|---|
| Regiones automáticas solo por agrupación de mechones | Al pintar o borrar hierba los parches se fusionan o parten y cambian de id: las tablas quedarían apuntando a otro parche. |
| Pintar una textura/capa de Terrain3D por región | Terrain3D tiene un número limitado de texturas y se mezclan entre sí; ensuciaría el control map que ya usan los decales de tierra. |
| Un mesh asset de hierba por región | Multiplicaría los mesh assets y los draw calls, y `GrassInteraction3D` tendría que saber qué id es qué región. |

## 5. Tablas de encuentros y 12 slots

### 5.1 Archivo por zona: `Resources/Encounters/<zone_id>.json`

```json
{
  "format_version": 1,
  "zone_id": "route_201",
  "tables": {
    "route_201_a": {
      "method": "grass",
      "rate": 8.0,
      "slots": [
        { "species": "pm0396", "min_level": 2, "max_level": 3 },
        { "species": "pm0399", "min_level": 2, "max_level": 3 },
        { "species": "pm0396", "min_level": 3, "max_level": 4 },
        { "species": "pm0399", "min_level": 3, "max_level": 4 },
        { "species": "pm0396", "min_level": 2, "max_level": 4 },
        { "species": "pm0399", "min_level": 2, "max_level": 4 },
        { "species": "pm0396", "min_level": 4, "max_level": 4 },
        { "species": "pm0399", "min_level": 4, "max_level": 4 },
        { "species": "pm0396", "min_level": 4, "max_level": 4 },
        { "species": "pm0399", "min_level": 4, "max_level": 4 },
        { "species": "pm0403", "min_level": 3, "max_level": 3 },
        { "species": "pm0403", "min_level": 4, "max_level": 4, "hidden_ability_chance": 0.05 }
      ],
      "overrides": [
        { "when": { "time": "night" }, "replace": { "2": { "species": "pm0163", "min_level": 3, "max_level": 3 },
                                                    "3": { "species": "pm0163", "min_level": 3, "max_level": 3 } } },
        { "when": { "weather": "rain" }, "rate_multiplier": 1.2 },
        { "when": { "flag": "swarm_route_201" }, "replace": { "0": { "species": "pm0447", "min_level": 4, "max_level": 4 } } }
      ]
    }
  }
}
```

- `rate`: probabilidad por paso **en %** (8 % ≈ un encuentro cada 12,5 pasos de media). Más legible que las
  tasas internas de los juegos.
- `slots`: exactamente 12 en orden. Si un slot no trae `weight`, usa el peso por defecto de su posición.
- Pesos por defecto (en `Resources/Encounters/encounter_settings.json`, editables):

  | Slot | 0 | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 | 10 | 11 |
  |---|---|---|---|---|---|---|---|---|---|---|---|---|
  | Peso (%) | 20 | 20 | 10 | 10 | 10 | 10 | 5 | 5 | 4 | 4 | 1 | 1 |

  Con `"weight"` en un slot se puede salir del patrón (p. ej. una tabla de 3 especies). El validador avisa si la
  suma no da 100 (no es obligatorio: se normaliza).
- Campos opcionales por slot: `weight`, `form`, `gender` (forzar), `shiny_rolls`, `hidden_ability_chance`,
  `moves` (lista fija), `held_item`, `when` (el slot solo existe bajo una condición).
- `overrides`: sustituciones por **hora** (`morning`/`day`/`dusk`/`night`, `Docs/clima_estaciones.md` §3), **clima** (de la CameraZone),
  **estación**, **flag de historia** (`story.flags`) o **línea de historia** (Belium / Cynthia / Lucas-Dawn).
  `replace` cambia slots concretos sin rehacer la tabla, como en Diamante/Perla (mañana/día/noche y enjambres
  cambiaban slots fijos).

### 5.2 Ajustes globales: `Resources/Encounters/encounter_settings.json`

```json
{
  "default_slot_weights": [20, 20, 10, 10, 10, 10, 5, 5, 4, 4, 1, 1],
  "shiny_odds": 4096,
  "grace_steps_after_battle": 3,
  "grace_steps_after_zone_enter": 0,
  "max_rate_percent": 40,
  "hidden_ability_chance_default": 0.0,
  "held_item_chances": [0.50, 0.05],
  "synchronize_chance": 0.5,
  "time_ranges": { "morning": [4.5, 10.5], "day": [10.5, 17], "dusk": [17, 20], "night": [20, 4.5] }
}
```

## 6. Algoritmo de frecuencia (cada paso en hierba)

```
al completar una casilla:
  si no hay hierba o no hay región            → salir
  pasos_desde_combate += 1
  si pasos_desde_combate <= grace_steps       → salir           (evita combate nada más terminar otro)
  tabla = región.tabla con overrides de hora/clima/flags aplicados
  p = tabla.rate
  para cada modificador activo de tasa:       → p = aplicar(p)  (multiplicar / fijar / anular)
  p = clamp(p, 0, max_rate_percent)
  si rng(0..100) >= p                         → salir           (sin encuentro)
  slot  = elegir_slot_por_peso(tabla)
  nivel = rng(slot.min_level..slot.max_level)  (habilidades tipo Presión: 50 % al máximo)
  para cada modificador de nivel activo:
    si nivel < nivel_mínimo                   → salir           (repelente: el encuentro se cancela)
    si nivel > nivel_máximo                   → salir
  pokemon = WildPokemonFactory.crear(slot, nivel, contexto)
  pasos_desde_combate = 0
  emitir WildEncounterTriggered(pokemon, región.id)
```

Orden importante: el repelente se aplica **después** de elegir slot y nivel (como en los juegos). Así un
repelente no cambia qué Pokémon salen, solo deja fuera a los de nivel bajo; con todos los slots por debajo del
nivel mínimo, la hierba queda en silencio.

### 6.1 Modificadores

Un modificador es un dato, no código, para que objetos, habilidades e historia usen el mismo mecanismo:

```json
{ "id": "repel", "kind": "min_level", "value": "lead_level", "steps": 100, "source": "item:repelente" }
```

| `kind` | Efecto | Ejemplos |
|---|---|---|
| `multiply` | `p × value` | Flauta Negra ×0,5; Flauta Blanca ×1,5; Incienso/Hedor ×0,5; Arena Trampa ×2; Iluminación ×2; depuración ×10 |
| `set` | `p = value` | Evento de historia que fija la tasa; cuevas especiales |
| `nullify` | `p = 0` | Cinemática, tutorial, «modo sin encuentros» de depuración |
| `min_level` | Cancela si nivel < value | Repelente (`value` = nivel del primer Pokémon no debilitado, o un número fijo) |
| `max_level` | Cancela si nivel > value | Zona de tutorial o reto especial |
| `slot_bias` | Sube el peso de slots de un tipo | Electricidad Estática (eléctrico), Imán (acero) |

- `steps`: dura N pasos (Repelente 100, Superrepelente 200, Máximo Repelente 250) o `null` = hasta quitarlo.
- Al llegar a 0: señal `ModifierExpired(id)` para el mensaje «El efecto del Repelente se ha agotado» (y,
  como mejora, preguntar si usar otro).
- Los modificadores con pasos pendientes se **guardan** en la partida (campo nuevo, ver duda 4).
- Los de habilidad no se guardan: se recalculan del primer Pokémon del equipo al cambiar el equipo.
- Mismo `id` = no se apilan dos repelentes, se renueva la duración.

### 6.2 Cómo elegir el slot

Tirada única 0..suma_de_pesos y se recorre la lista acumulando pesos. Con `slot_bias` (Electricidad Estática)
se hace primero una tirada del 50 %: si sale, se elige solo entre slots del tipo, si los hay.

## 7. Generación del Pokémon salvaje (`WildPokemonFactory`)

Entrada: `species`, `form`, `level`, overrides del slot y contexto (primer Pokémon del equipo, OT del jugador,
día del juego, zona). Salida: `PokemonInstance`.

| Campo | Regla propuesta | De dónde sale |
|---|---|---|
| `uid` | Nuevo (mismo generador que el guardado) | `SaveService` |
| `species`, `form` | Del slot; forma 0 si no dice otra | `Encounters/*.json` |
| `level`, `exp` | Nivel del slot; `exp` = mínima de ese nivel | `species.growth_rate` |
| `gender` | Sin sexo si `gender_ratio_female` es null; si no, tirada con esa proporción. Gran Encanto: 2/3 sexo contrario al primero | `species` |
| `shiny` | 1 / `shiny_odds` (4096 por defecto; Diamante/Perla usaba 8192). `shiny_rolls` repite la tirada (Amuleto Iris, eventos) | `encounter_settings.json` |
| `nature` | 1 de 25 al azar. Sincronía en el primero: 50 % la suya | `utils/natures.json` (nuevo) |
| `ability`, `ability_slot` | 50 % entre `abilities.normal[0]` y `[1]` (si solo hay una, esa). Oculta con `hidden_ability_chance` (0 por defecto, como en Sinnoh) | `species.abilities` |
| `ivs` | 6 × 0-31 al azar (más adelante: 3 IV a 31 para legendarios) | — |
| `evs` | Todos a 0 | — |
| `moves` | Los **4 últimos** movimientos de `learnset.level_up` con nivel ≤ nivel actual, en orden (regla de los juegos). Si el slot trae `moves`, se usan esos. PP desde `moves.json` | `learnset`, `utils/moves.json` |
| `hp`, `status` | PS máximos (`PokemonStatCalculator.MaxHp`), sin estado | — |
| `held_item` | `wild_held_items[0]` 50 %, `[1]` 5 % (Ojo Compuesto los sube) | `species.wild_held_items` |
| `friendship` | `base_friendship` | `species` |
| `met` | Se rellena **al capturar**: `zone_id`, nivel y día | `MapZones3D` / calendario |
| `original_trainer` | Se rellena al capturar con los IDs del jugador | `SaveFile` |

Lo que no se guarda (estadísticas finales) se calcula como con el equipo. Si el Pokémon huye o se debilita, el
`PokemonInstance` se descarta; solo entra al guardado si se captura.

### 7.1 `utils/natures.json` (nuevo)

```json
{
  "fuerte":  { "name": "Fuerte",  "up": null,              "down": null },
  "audaz":   { "name": "Audaz",   "up": "attack",          "down": "speed" },
  "osada":   { "name": "Osada",   "up": "defense",         "down": "attack" },
  "modesta": { "name": "Modesta", "up": "special_attack",  "down": "attack" }
}
```
(las 25; `up` ×1,1 y `down` ×0,9 en `PokemonStatCalculator.Stat`). Puedo generarlo completo cuando lo apruebes.

### 7.2 Aleatoriedad

Un solo `EncounterRandom` (envoltorio de `RandomNumberGenerator`) por servicio, con semilla opcional:
- en pruebas, semilla fija → resultados repetibles (p. ej. «10 000 pasos en Ruta 201 dan ~800 encuentros y el
  slot 0 sale ~20 %»);
- en partida, semilla al azar (no se guarda: recargar no repite el mismo encuentro; ver duda 8).

## 8. Integración con el resto

- **Bloqueo**: al disparar, `ControlJugador.SetLocked("battle", true)` en el mismo frame, para que el jugador no
  dé otro paso durante la transición. El reloj no se para (decisión de diseño ya tomada).
- **Precarga**: al disparar, pedir el glb de la especie a `PokemonModelCache` (como prevé `integración_pokemon.md` §7).
- **Combate**: aún no existe el combate en C#. Esta fase termina en la señal `WildEncounterTriggered`; mientras
  tanto, una escena de prueba puede mostrar el Pokémon generado (especie, nivel, shiny, naturaleza, habilidad,
  movimientos) y volver al mapa.
- **Pokédex**: «visto» al empezar el combate, «capturado» al capturar (campo `pokedex` del guardado).
- **Seguidor**: debería guardarse en su Poké Ball o quedarse quieto durante la transición (a decidir con el combate).
- **Autoguardado**: ya está previsto que espere a que acabe el combate.

## 9. Limitaciones actuales

1. **Solo 16 especies con modelo 3D y json.** Las tablas de Sinnoh piden Starly, Bidoof, Kricketot, Shinx…
   que aún no están. El validador debe avisar de especies sin `species/pmXXXX.json` o sin modelo; para probar,
   las tablas pueden usar temporalmente especies existentes (p. ej. Budew pm0406, Roselia pm0315).
2. **`utils/moves.json` está casi vacío** (solo `triturar` sin datos) y no hay `natures.json`. Sin PP ni datos de
   movimientos la generación funciona, pero el combate no.
3. **`PokemonSpeciesCatalog` solo lee identidad y visual.** Hay que ampliarlo a `species` y `learnset`.
4. **Ids mezclados**: el guardado de ejemplo usa inglés (`"jolly"`, `"sand_veil"`, `"tackle"`) y los json de
   especie usan español (`"cura_natural"`, `"absorber"`). Hay que elegir uno antes de generar Pokémon (duda 1).
5. **No hay combate en C#**: la parte visible del sistema llega hasta la señal y una escena de prueba.
6. **Detección por mechones**: si se borra hierba en el editor, `GrassInteraction3D` la sigue contando hasta
   reiniciar la escena (o llamar a `RebuildGrassLookup`). En el juego no pasa.
7. **Hierba que no es de Terrain3D** (modelos sueltos de hierba alta) no se detecta salvo que se registre con
   `AddGrassTuft` o se añada su id a `GrassMeshIds`.
8. **Streaming**: si una región está en una zona aún no cargada no hay encuentro, pero el jugador nunca pisa una
   zona sin cargar (se fuerza la carga al entrar), así que en la práctica no afecta.

## 10. Dudas para Andi

1. **Idioma de los ids** (naturaleza, habilidad, movimientos): resuelto por Andi (24-12-2026) para habilidades, tipos
   e items: en inglés (`natural_cure`), como en el guardado. Falta decidirlo para los movimientos de `learnset`.
2. **Probabilidad shiny**: ¿1/4096 (juegos modernos), 1/8192 (Diamante/Perla) u otra? ¿Habrá Amuleto Iris o
   cadenas (Pokéradar)?
3. **Habilidad oculta en salvajes**: ¿nunca (como Sinnoh), una probabilidad global pequeña, o solo en slots o
   encuentros especiales que tú marques?
4. **Repelente**: ¿nivel mínimo = nivel del primer Pokémon no debilitado (como los juegos) o un número fijo por
   objeto? ¿Duración en pasos 100/200/250? Hay que añadir al guardado los modificadores activos
   (`encounters.active_modifiers`), ¿de acuerdo?
5. **Nivel del slot**: ¿rango min-max como en el ejemplo o nivel fijo por slot como Diamante/Perla?
6. **`met.zone_id`**: ¿guardar la zona (`route_201`) o la región exacta (`route_201_grass_a`)? Recomiendo
   la zona, más la región en un campo aparte si te interesa.
7. **Correr**: en los juegos no cambia la tasa. ¿Quieres que correr en hierba la suba (y caminar despacio la
   baje) o se queda igual?
8. **Recargar partida**: ¿te importa que guardar justo antes de la hierba permita «reintentar» un shiny? Con la
   semilla al azar no se repite, que es lo normal.
9. **Hora y clima**: las franjas ya están definidas (mañana, día, atardecer y noche, 26-12-2026). Falta la lista final de
   climas. Todo en `Docs/clima_estaciones.md`.
10. **Varias historias**: ¿las tablas cambian según el personaje (Belium / Cynthia / Lucas-Dawn) o la época?
    Lo dejo previsto con `when.story_line`, pero si no lo vas a usar se quita.
11. **Primera prueba**: ¿cuántas regiones y qué especies quieres para la primera versión en Ruta 201?

## 11. Mejoras propuestas (no imprescindibles)

- **Pasos de gracia**: 3 pasos sin encuentros tras un combate y, opcional, al entrar a una zona (evita
  combates encadenados; Sinnoh no lo tenía).
- **Protección contra rachas malas**: si llevas muchos pasos sin encuentro, la tasa sube poco a poco y vuelve a la
  base tras uno (suaviza la sensación de «nunca sale nada» o «sale todo seguido»). Se activa por tabla.
- **Aviso visual**: la hierba del parche se agita justo antes del combate (`GrassShaderGlobals` ya permite
  pisadas: una pisada fantasma en la casilla de delante) y un «!» sobre Cynthia.
- **Hierba oscura / doble combate**: `method: "dark_grass"` con encuentros dobles si llevas 2 Pokémon.
- **Pokéradar y enjambres** usando `overrides` + flags diarios.
- **Herramienta de depuración**: con F1 (`Rendimiento`) mostrar región actual, tasa efectiva, modificadores y
  pasos desde el último combate; tecla para forzar un encuentro.
- **Validador** `Tools/Encounters/validate_encounters.gd`: 12 slots, pesos, niveles válidos, especies con json y
  modelo, regiones sin tabla, tablas sin región, hierba sin región.
- **Simulador**: 10 000 pasos por tabla → % real por slot, pasos medios entre combates, cuántos bloquea el
  repelente con nivel X. Sirve para afinar la tasa sin jugar.
- **Encuentros visibles (a futuro)**: con `PokemonView3D` ya existente, Pokémon que se ven paseando por la hierba
  (estilo Leyendas). La misma tabla y fábrica servirían; solo cambia el disparador.
- **Pesca, surf y cuevas**: mismo sistema con `method` distinto (`old_rod`, `good_rod`, `super_rod`, `surf`,
  `cave`); en cuevas se tira por paso en cualquier casilla, sin hierba.

## 12. Orden de implementación sugerido (cuando lo apruebes)

1. Datos: `encounter_settings.json`, `natures.json`, un `route_201.json` de prueba y ampliar `PokemonSpeciesCatalog`.
2. C# puro: cálculo de tasa, modificadores, elección de slot y `WildPokemonFactory`, con prueba de miles de tiradas.
3. `EncounterRegion3D` + herramienta de parches; tú colocas las 3 regiones de Ruta 201.
4. `WildEncounterService` en `World/Systems`, señal y escena de prueba que muestra el Pokémon generado.
5. Repelente y modificadores en el guardado.
6. Conexión con el combate cuando exista.
