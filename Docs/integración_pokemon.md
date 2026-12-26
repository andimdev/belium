# Integración de Pokémon (equipo, menús, overworld y combate)

> Estado actualizado: la base de Pokémon 3D ya está implementada paso a paso; este documento conserva el plan
> para los menús, seguidores y combate que todavía faltan.
> Relacionado: `Docs/pokemon_3d.md` (modelos y shader), `Docs/sistema_guardado.md` §4 (datos de cada Pokémon),
> `Docs/personajes.md` (el nodo genérico de personaje, que es el modelo a seguir).

## 0. Decisiones de Andi (10-12-2026)

| Tema | Decisión |
|---|---|
| Imágenes `Img/pmXXXX` | Por ahora una imagen grande por Pokémon. Habrá variantes de género, shiny y formas; formato de nombre aún sin cerrar (probablemente sufijos `_f`, `_m`, `_shiny`, `_form…`). |
| Seguidor | Por defecto el primero del equipo, pero debe poder cambiarse: el guardado tendrá un campo `follower` con el Pokémon que sigue (ver 6.1). |
| Pokémon que no siguen | Depende del tamaño. Por ahora solo se excluyen Wailmer (pm0320) y Wailord (pm0321). |
| Pokédex | Lista con PNG; al entrar en el detalle de un Pokémon se muestra su modelo 3D. |
| Animaciones | Andi las define en el `data.json` de cada especie. |
| Seguidor debilitado | Deja de seguirte y nadie lo sustituye. |
| Nombres de imágenes | `pmXXXX[_formN|_id][_f|_m][_shiny].png` (`id` = `forms.list[].id`, p. ej. `pm0487_origin.png`), sufijos siempre en ese orden (p. ej. `pm0350_f_shiny.png`, `pm0445_form1.png`). Si falta una variante se usa la más cercana (sin shiny, sin género, forma 0). Andi renombra los archivos. |
| `data.json` | La estructura de 3.2 le sirve de referencia, pero la arma él. Empieza por Milotic (pm0350) y avisa cuando esté. **La implementación espera a ese `data.json`.** |

## 1. Respuesta corta

Sí. Se puede hacer lo mismo que con Cynthia: **un nodo genérico, `PokemonView3D` (C#), que recibe una especie
(o un Pokémon del guardado) y carga su modelo bajo demanda**. Se instancia todas las veces que haga falta y
cada uso (menú, Pokédex, seguidor, combate, NPC) solo cambia su «modo» y lo que lo controla por fuera.

Lo que lo hace rápido y apto para cientos de copias:

- **El modelo se carga una vez por especie y se comparte.** Mallas, texturas y materiales de `pm0350` están en
  memoria una sola vez, aunque haya 200 Milotic. Cada copia solo añade su esqueleto y su animación.
- **Carga en segundo plano** (`ResourceLoader.LoadThreadedRequest`) con una caché por especie: la primera vez
  puede tardar unos frames (se ve un hueco o una silueta), las siguientes es inmediata.
- **Los menús de lista no usan 3D**: usan las PNG de `Resources/Pokemon/Img/pmXXXX/`. El 3D solo aparece en
  la ficha del Pokémon seleccionado. 1.000 modelos 3D en una lista serían inviables.
- **En el mundo solo existen los seguidores de las zonas cargadas** (ZoneStreamer3D ya carga/descarga por
  distancia), con distancia de visibilidad y animación en pausa fuera de cámara.

## 2. Qué hay hoy

| Pieza | Estado | Qué aprovechar |
|---|---|---|
| `Resources/Pokemon/3D/pmXXXX/pmXXXX.tscn` + `Source/Pokemon/Pokemon3D.cs` | 6 especies (pm0321, pm0350, pm0376, pm0407, pm0445, pm0448). Forma visible, shiny por paleta, lee `data.json` | Es la base del modelo; el nodo nuevo lo instancia |
| `data.json` | Vacío (`{}`) en las 6 | Andi lo llenará con la info de la especie |
| Animaciones en el `.glb` | pm0350: 2 formas × 1 animación (`…defaultwait01_loop`, reposo). Sin caminar | El seguidor necesita al menos caminar; el combate, más |
| Tamaño de pm0350 | ~12.000 triángulos, 2 esqueletos, texturas de hasta 1 MB (normal) | Bien para combate y menú; para cientos en el mundo hace falta LOD y distancia |
| `Resources/Pokemon/Img/pm0350/pm0350.png` | Arte de 895×826 | Sirve para fichas; para listas hace falta una versión pequeña |
| Combate: `Scripts/Battle/pokemon_battler_3d.gd` + `pokemon_battle_visual_data.gd` + `Scripts/GUI/battle_screen.gd` | GDScript, de la etapa anterior; instancia un `battler_scene` por `.tres` | La lógica de encuadre (altura en px, posición) pasa a `data.json` |
| `Scripts/NPC/pokemon_walking_npc.gd` | Pokémon NPC del mapa 2D (sprites) | Ideas de paseo y grito; no se reutiliza tal cual |
| `PokemonInstance` (guardado) | species, form, shiny, gender, nickname, level… | Es la entrada del nodo cuando el Pokémon es del jugador |

## 3. Arquitectura propuesta

```
PokemonSpeciesCatalog   (C#, estático)   lee y cachea data.json por especie
PokemonModelCache       (C#, autoload)   carga en segundo plano y cachea pmXXXX.tscn por especie
PokemonImageCache       (C#, estático)   PNG de Img/pmXXXX (icono, arte) con caché
PokemonView3D           (C#, Node3D)     EL nodo genérico: especie/forma/shiny/género → modelo + animación lógica
  ├─ usado por PokemonPreview (UI)       SubViewport con su propio mundo, cámara y luz para menús
  ├─ usado por PokemonFollower3D         sigue al dueño por la cuadrícula del overworld
  └─ usado por PokemonBattler            posición, encuadre y animaciones de combate
```

Carpetas: `Source/Pokemon/` (catálogo, cachés, `PokemonView3D`), `Source/Pokemon/Overworld/` (seguidor),
`Source/Pokemon/Battle/` (combatiente), `Source/UI/Pokemon/` (vista previa y menús), siguiendo
`Source/README.md`.

### 3.1 `PokemonView3D` (el nodo genérico)

Entradas (exportadas, se pueden cambiar en ejecución):

- `SpeciesId` (`pm0350`), `FormIndex`, `Shiny`, `Gender`.
- O bien `SetPokemon(PokemonInstance)`: toma esos cuatro datos de un Pokémon del guardado.
- `Mode`: `Menu`, `Overworld` o `Battle`. Ajusta escala, sombras, distancia de visibilidad y qué animaciones se
  piden por defecto.

Qué hace:

1. Pide el modelo a `PokemonModelCache` (asíncrono). Mientras carga, no muestra nada (o una silueta, a decidir).
2. Instancia `pmXXXX.tscn` como hijo (reutiliza `Pokemon3D`: forma y shiny ya funcionan ahí).
3. Expone **animaciones lógicas**: `Play("idle" | "walk" | "run" | "attack" | "hit" | "faint" | "cry" …)`. El
   mapa de nombre lógico → clip real del `.glb` viene de `data.json` (los clips de origen tienen nombres como
   `pm0350_00_00_00000_defaultwait01_loop.gfbanm`). Si falta un clip, usa `idle` y avisa una vez en el log.
4. Señales: `ModelReady`, `AnimationFinished(logicalName)`.
5. Expone medidas útiles leídas del modelo (altura y caja) para encuadrar en menú y combate.

No sabe nada de menús, combate ni seguimiento: eso lo hacen los nodos que lo usan.

### 3.2 `data.json` (propuesta de las partes que usa la integración)

Andi rellena el resto (tipos, estadísticas, Pokédex…). Para mostrar el Pokémon harían falta estas claves:

```json
{
  "species_id": "pm0350",
  "national_dex": 350,
  "forms": [ { "index": 0, "name": "default" }, { "index": 1, "name": "female" } ],
  "animations": {
    "idle": "pm0350_00_00_00000_defaultwait01_loop",
    "walk": "",
    "run": "",
    "attack": "",
    "hit": "",
    "faint": ""
  },
  "overworld": { "scale": 0.5, "follow": true, "movement": "ground", "ground_offset": 0.0 },
  "battle":    { "scale": 1.0, "enemy_max_height_px": 220, "player_max_height_px": 260, "position": [0, 0, 0] },
  "menu":      { "camera_distance": 3.0, "camera_height": 1.2, "rotation_y": 20 },
  "images":    { "art": "pm0350.png", "icon": "pm0350_icon.png" }
}
```

- `overworld.movement`: `ground`, `float` (levita) o `water` (solo en agua).
- `overworld.follow: false` marca las especies que no pueden seguir (por ahora Wailmer y Wailord). Así la regla
  vive en los datos y no en el código.
- Las claves vacías usan valores por defecto. El catálogo valida el JSON al leerlo y avisa de lo que falte.

## 4. Escenario 1: Submenú Pokémon (equipo de 6)

Objetivo: lista con los 6 Pokémon de `character.party` y, al seleccionar uno, su modelo 3D girando.

Pasos:

1. `SaveService` expone el equipo (`GetParty()`) y una señal `PartyChanged`.
2. Escena `Scenes/GUI/pokemon_party_menu.tscn` con 6 filas. Cada fila: imagen de `Img/pmXXXX` (vía
   `PokemonImageCache`), apodo o nombre, nivel, barra de PS, estado, objeto. Sin 3D en las filas.
3. Panel de detalle con `PokemonPreview`: un `SubViewportContainer` → `SubViewport` con
   `own_world_3d = true`, cámara, luz y un `PokemonView3D` en modo `Menu`. Encuadra con `data.json.menu` o con la
   caja del modelo.
4. Al cambiar de fila solo se cambia el Pokémon del mismo `PokemonView3D` (no se crea otro nodo).
5. Huevos: imagen de huevo y sin modelo 3D.
6. Conectar la entrada del menú de pausa (`ui_root.gd` / `menu.tscn`) a la escena nueva.
7. Prueba headless: con la partida de Andi aparece Milotic con nivel 35 y 122/122 PS; con 6 Pokémon de prueba
   aparecen 6 filas; cambiar de fila no crea nodos nuevos.

## 5. Escenario 2: Submenú Pokédex (Pokédex Nacional)

Objetivo: lista de toda la Pokédex Nacional con su estado (no visto / visto / capturado) y ficha de cada especie.

Pasos:

1. **Índice nacional** independiente de los modelos: `Resources/Pokemon/pokedex_national.json` con número y
   ID de cada especie (`[{ "national_dex": 1, "species_id": "pm0001" }, …]`). Así la lista existe aunque la
   especie no tenga carpeta 3D todavía.
2. Estado por especie desde `character.pokedex` del guardado (`seen` / `caught`).
3. Lista virtualizada: solo se crean las filas visibles (unas 10-15) y se reutilizan al desplazar. Con más de
   1.000 especies es lo que mantiene el menú fluido.
4. Cada fila: número, icono (`Img/pmXXXX`), nombre si fue visto, «???» si no. Las imágenes se cargan al
   aparecer la fila y se descargan las que salen de la caché.
5. Ficha de la especie (decisión de Andi: la lista solo PNG; el 3D aparece al entrar en el detalle): arte
   grande (`Img`) y, si hay modelo 3D y la especie fue vista, el mismo `PokemonPreview` del escenario 1. Formas y shiny se cambian en el mismo `PokemonView3D`.
6. Datos de la ficha (tipo, altura, peso, descripción, áreas) desde `data.json` vía `PokemonSpeciesCatalog`.
7. Prueba: lista completa sin tirones; especie sin carpeta 3D muestra solo el arte o un hueco, sin errores.

## 6. Escenario 3: Pokémon que te sigue en el overworld

Objetivo: el Pokémon elegido como seguidor (por defecto el primero del equipo) camina detrás del jugador por la
cuadrícula.

### 6.1 Campo `follower` en el guardado (propuesta, a confirmar)

`character.follower`: el `uid` del Pokémon que sigue, o `""` para ninguno.

```json
"character": { "follower": "c0350001", "party": [ { "uid": "c0350001", "species": "pm0350" } ] }
```

- Se guarda el `uid` (no la posición en el equipo): si se reordena el equipo, sigue el mismo Pokémon.
- Partida nueva o campo vacío al cargar: se elige el primero del equipo que pueda seguir.
- Si el `uid` ya no está en el equipo (se dejó en una caja, se intercambió), pasa al primero que pueda seguir.
- No puede seguir: un huevo o una especie con `overworld.follow: false` (Wailmer, Wailord). En esos casos se salta
  al siguiente del equipo; si no hay ninguno, no sigue nadie.
- **Debilitado (decisión de Andi):** si el seguidor llega a 0 PS, deja de seguirte y **nadie** ocupa su lugar
  (no se pasa al primero). `follower` conserva su `uid`, así que vuelve a seguirte cuando se cure.
- Cambiarlo: desde el submenú Pokémon («Que te siga») y, en el futuro, desde la historia.
- Posición del seguidor: no se guarda; al cargar aparece detrás del jugador.

Pasos:

1. `PokemonFollower3D` (C#, `CharacterBody3D` o `Node3D`) con un `PokemonView3D` en modo `Overworld`.
2. Movimiento: el jugador (`OverworldPlayer3D`) publica cada casilla que deja; el seguidor guarda esa cola y
   avanza a la casilla anterior del dueño, con la misma velocidad (caminar/correr) y la interpolación visual que ya
   usa el jugador. Así nunca atraviesa paredes ni se queda atrás.
3. Orientación hacia la dirección del paso; animación `walk`/`run`/`idle` según el dueño.
4. Puertas y cambios de mapa: al entrar en una puerta el seguidor desaparece con el jugador y reaparece detrás de
   él al salir (o en la casilla libre más cercana).
5. Interacción: mirar al seguidor y pulsar el botón reproduce el grito y una animación (como Starly en 2D).
   Pulsar otra vez no repite el grito hasta que termina la animación `roar` y pasa un descanso de 0,3 s (`CryCooldownSeconds` en
   `PokemonFollower3D`; `IsCryBlocked` dice si está bloqueado). Mientras tanto la pulsación se consume: no abre el menú. El bloqueo se
   borra al cambiar de seguidor o al volver a la Poké Ball. Prueba: `Tools/Overworld/test_tap_turn.gd`.
6. Agua y levitación según `data.json.overworld.movement`; escala de mundo según `overworld.scale`.
7. El seguidor se crea al cargar el mapa a partir de `character.follower` (6.1) y se actualiza con `PartyChanged` / `FollowerChanged`.
8. Rendimiento por copia: sombra activada solo cerca, `visibility_range_end` (~40 m), animación en pausa
   cuando no está en pantalla (`VisibleOnScreenNotifier3D`), LOD automático del importador (ya activado:
   `meshes/generate_lods=true`).
9. Prueba: guardar con el seguidor al lado, cargar → aparece detrás del jugador; cruzar una puerta; recorrer
   el mapa sin que choque ni se separe.

### Entrenadores NPC con seguidor

10. El mismo `PokemonFollower3D`, con dueño = un NPC (`CharacterVisual3D`) y especie fijada en el NPC
    (no sale del guardado).
11. Los NPC y sus seguidores viven dentro de la zona de ZoneStreamer3D: se crean y destruyen con ella.
12. Para cientos: además del punto 8, un límite de seguidores animados a la vez (por ejemplo, los 20 más
    cercanos) y, más lejos, solo la pose de reposo sin actualizar el esqueleto.

## 7. Escenario 4: Combate (salvajes, NPC, entrenadores, líderes)

Objetivo: el mismo nodo para los dos lados del combate, sea cual sea el rival.

Pasos:

1. `PokemonBattler` (C#) sustituye a `pokemon_battler_3d.gd`: contiene un `PokemonView3D` en modo `Battle`
   y expone `PlayAction("battle_enter" | "attack" | "hit" | "faint")` con la señal de fin.
2. El encuadre que hoy está en `PokemonBattleVisualData` (`enemy_max_height_px`, posición, escala) pasa a
   `data.json.battle`. Se elimina el `.tres` por especie.
3. `battle_screen.gd` recibe datos, no escenas: para el jugador, el `PokemonInstance` activo del equipo; para el
   rival, un `PokemonInstance` generado (salvaje) o definido en el equipo del entrenador.
4. Definición de equipos de NPC/entrenadores/líderes: `Resources/Trainers/<id>.json` con el mismo formato de
   Pokémon que el guardado (especie, nivel, movimientos, shiny…), para reutilizar `PokemonInstance`.
5. Precarga: al empezar la transición de combate se piden los modelos a `PokemonModelCache`, así están listos
   cuando termina el fundido.
6. Prueba: combate de prueba Milotic contra un salvaje pm0407; los dos aparecen encuadrados y en reposo.

## 8. Orden de implementación recomendado

1. `PokemonSpeciesCatalog` + `PokemonModelCache` + `PokemonView3D` y una escena de prueba con varias especies.
2. Seguidor del jugador (el más visible y el que más prueba el nodo).
3. Submenú Pokémon con vista previa.
4. Submenú Pokédex.
5. Combate con el nodo nuevo.
6. NPC entrenadores con seguidor y límites de rendimiento.

## 9. Preguntas abiertas para Andi

Todas respondidas (sección 0).

Ninguna. Se espera el `data.json` de Milotic para empezar por el paso 1 del orden de implementación.

## 10. Estado de implementación

### 11-12-2026: `PokemonView3D` (paso 1, solo el nodo)

Pedido por Andi: «solo crea el nodo y que pueda cargar cualquier glb que se le pase, nada más».

- `Source/Pokemon/PokemonView3D.cs` (`[Tool]`, `[GlobalClass]`, Node3D). Exports: `ModelPath` (`.glb`, `.gltf`,
  `.tscn` o `.scn`), `VariantIndex` (esqueleto visible, ordenado por el nombre del nodo padre `pmXXXX_VV_00_trmdl`),
  `AutoplayClip` (por defecto `defaultwait01_loop`), `AnimationSpeed`, `LoadInBackground`.
  - Métodos: `Load(path)`, `Reload()`, `GetClipNames()`, `FindClip(name)`, `PlayClip(name)`,
    `PlayClipBlended(name, segundos)`, `GetClipLength(name)`.
  - Señales: `ModelLoaded(model)`, `ModelLoadFailed(path)`, `ClipFinished(clip)`.
  - `FindClip` acepta el nombre completo o su final (`walk01_loop`, `10030_walk01_loop`) sin `.gfbanm`, y prefiere los
    clips de la variante visible. Al cambiar de variante sigue el clip equivalente.
  - El modelo se añade como hijo `Model` sin Owner: en el editor se ve, pero no se guarda en la escena.
  - Desde GDScript, usar `PlayClipBlended` para pasar la mezcla: GDScript no ve parámetros opcionales ni
    sobrecargas de C#.
- `Source/Pokemon/PokemonModelCache.cs` (estático): carga en hilo con `ResourceLoader.LoadThreadedRequest`, caché por
  ruta y marca en bucle los clips que terminan en `_loop` (el glTF no guarda ese dato).
- `PokemonFormSelector` ordena ahora por el nombre del padre: todos los esqueletos importados se llaman
  `Skeleton3D`.
- Prueba: `Tools/Pokemon/test_pokemon_view.gd` (headless, 33 comprobaciones, tope de 300 s). Carga los 6 glb en
  segundo plano (Milotic 22 MB con 150 clips: ~350 ms la primera vez, al momento desde la caché) y prueba variantes,
  clips, bucles, `ClipFinished`, el cambio de modelo en caliente, una ruta inválida y un `.tscn`.
- Aún no usa `species/pmXXXX.json` (animaciones lógicas, escala), ni shiny, ni sexo. `Pokemon3D` y las escenas
  `pmXXXX.tscn` siguen como estaban.
- Siguiente: submenú Pokémon y Milotic en el overworld.

### 11-12-2026: datos de especie y roles de animación (start / loop / end)

- `Resources/Pokemon/species/pmXXXX.json` → `visual.animations`: cada rol es un **texto** (un clip) o un **objeto con
  fases** `start`, `main`, `loop`, `end` (todas opcionales). `null` = la especie no lo tiene. Los clips se nombran
  por su final, sin prefijo de variante ni `.gfbanm` (`sleep01_loop`, `10030_walk01_loop`). Opcional:
  `visual.model` con la ruta del glb (si falta: `3D/pmXXXX/pmXXXX.glb`; pm0321 lo necesitará, su glb es
  `pm0321_00.glb`).
- Milotic tiene los 28 roles de su juego `00xxx`: wait, wait_battle, idle_1/2, turn_left/right, walk, run, step_out,
  jump_up, jump_down (end = land02), sleep, eat, roar, refresh, attack_1/2, range_attack, range_charge, damage,
  damage_effective, stun, faint (down01), glad, notice, hate, eye, mouth. Los nombres de rol los decide Andi.
- Código (POO, capas de `Docs/esquema_datos.md`):
  - `Source/Pokemon/Species/`: **Pokédex** (global, solo lectura). `PokemonSpecies` (id, nº nacional, nombre,
    `Visual`), `PokemonVisualData` (modelo, `model_variants`, `VariantFor(sexo)`, roles), `PokemonAnimationRole`
    (fases) y `PokemonSpeciesCatalog` (lee y cachea los json; `Parse` se puede probar sin archivos). Por ahora solo
    lee identidad y `visual`; `species`, `learnset` y `pokedex` se añadirán cuando los use el combate o los menús.
  - `Source/Pokemon/Playback/`: `PokemonActionPlayer` (máquina de fases de un rol, clase sin nodo) y
    `PokemonClipResolver` (nombre corto → clip real de la variante visible).
  - El **Pokémon del equipo** (`Belium.Save.Model.PokemonInstance`, capa Entrenador → Personaje) referencia la
    especie por `Species` y guarda lo suyo (sexo, shiny, forma…). No se hereda la clase: se compone. El nodo recibe
    `SpeciesId` + `Gender` (y más adelante forma y shiny) desde el ejemplar.
- `PokemonView3D` (nuevo): exports `SpeciesId`, `Gender` (elige la variante con `model_variants`), `AutoplayAction`
  (`wait`). Métodos `PlayAction(rol)` / `PlayActionBlended`, `EndAction()` / `EndActionBlended`, `HasAction`,
  `CurrentAction`, `CurrentActionPhase`. Señales `ActionLooping(rol)` (llegó al loop) y `ActionFinished(rol)` (terminó
  su end o un clip suelto sin bucle; luego vuelve a `wait`). Un rol con fases sin `loop` sigue solo hasta `end`.
  Cambiar el sexo a mitad de un rol sigue el mismo clip en la otra variante. `ModelPath` + `PlayClip` siguen
  sirviendo para glb sin datos.


### 19-12-2026: convención de formas (`forms`) y habilidades (`utils/abilities.json`)

Pedido de Andi antes de integrar a Giratina (pm0487). Regla general: **la raíz del json es la forma por defecto**
y cada forma extra solo declara lo que cambia.

- `forms` va en la raíz del json (no dentro de `visual`), porque una forma puede cambiar estadísticas,
  habilidades, movimientos, Pokédex y aspecto. Especie sin formas: `"forms": null` o sin la clave.
- `forms.default`: `id` de la forma que describen `species`, `learnset`, `pokedex` y `visual`.
- `forms.list[]`: una entrada por forma, también la de por defecto.
  - `index`: número de forma. Es el `form` del guardado (`PokemonInstance.form`) y el `_formN` de las imágenes.
  - `id`: clave estable en inglés (`altered`, `origin`); la usan las condiciones (`when.form`).
  - `display_name`: nombre que ve el jugador.
  - `triggers`: qué la activa, cada uno `{ "method", "when" }`; vale cualquiera de la lista. Lista vacía = no se
    activa: es la forma base o viene fijada de nacimiento (ver «evoluciones y formas», 24-12-2026).
  - `overrides`: mismas claves que la raíz (`species`, `learnset`, `pokedex`, `visual`).
- Cómo se aplica `overrides` sobre la base:
  - Objetos: se mezclan clave a clave (p. ej. `visual.animations` solo lista los roles que cambian; un rol a
    `null` significa que esa forma no lo tiene).
  - Números, textos y listas: sustituyen entero al valor de la base (`types`, `learnset.level_up`, `abilities.normal`…).
- `visual.model_variant`: variante del glb que usa la forma (como `model_variants` para el sexo). Si la forma
  tiene otro glb, `visual.model` con su ruta.
- `utils/abilities.json`: un mapa plano `id → { name, description, effects[] }`, como `types.json`. Que una
  habilidad sea oculta depende de la especie (`species.abilities.hidden`), no de la habilidad, así que no hay
  secciones `abilities`/`hidden_abilities`. `effects[]`: `kind` (`damage_dealt`, `damage_taken`, `stats`…),
  multiplicadores (1.5 = +50 %, 0.5 = −50 %) y `when` opcional (`form`, `location`…) para efectos condicionados.
  `stat_boost` usa `boosts` aditivos: los bonus activos se suman y la estadística de combate queda `× (1 + suma)`.
  Aura Distorsión: +1,25 siempre y +1,25 más (y +0,3 de evasión) en el Mundo Distorsión → defensas ×2,25 y ×3,5.
  Formato completo, momentos y orden de cálculo: `Docs/habilidades_combate.md`.
- En C#: `PokemonSpeciesCatalog.GetForm(id, form)` aplica `overrides`; `PokemonView3D.Form` elige la forma y se puede cambiar con
  el modelo ya cargado (roles, variante y pestañeo). Giratina (pm0487) integrada el 19-12-2026: variante 0 = `pm0487_11_00`
  (Modificada), 1 = `pm0487_12_00` (Origen). Pruebas: `Tools/Pokemon/test_giratina_forms.gd` y `test_follower_giratina.gd`.

### 24-12-2026: ids en inglés, evoluciones y formas

**Ids en inglés (regla de Andi).** Habilidades, tipos, items, movimientos y grupos huevo se escriben en inglés y en `snake_case` en todos
los json (`natural_cure`, `water`, `poison_barb`, `fairy`); el jugador ve `display_name`/`name`, en español. El tipo
Lucha es `fight` (como su imagen). Los movimientos de `learnset`
llevan el mismo id que los de la partida (`leech_seed`, `flash_cannon`).

**Evolución y forma son cosas distintas:**

| | Evolución | Forma |
|---|---|---|
| Qué cambia | la especie (`species` del guardado), para siempre | solo la forma (`form`); la especie es la misma |
| Dónde se escribe | `species.evolutions` | `forms.list[].triggers` |
| Ejemplos | Bulbasaur → Ivysaur | Mega-Venusaur, Giratina Origen, Rotom Lavado |

Las megas van en `forms` porque duran un combate y necesitan un sitio para sus estadísticas, tipos, habilidad y
modelo (`overrides`). `index` 51 = `pm0003_51`, el número de la mega en los archivos del juego (52 = segunda mega).

**Archivos de cada mega** (formato de Andi, 25-12-2026): su id completo (`pm0003_51`) nombra todo lo suyo, siempre dentro
de la especie:

| Qué | Dónde |
|---|---|
| Datos | `species/pm0003_51.json` |
| Modelo | `3D/pm0003/pm0003_51/pm0003_51.glb` (con sus `materials/`, `textures/` y `palettes/pm0003_51_shiny.tres`) |
| Imágenes | `Img/pm0003/pm0003_51/pm0003_51[_f\|_m][_shiny].png` |
| Grito | `Audio/pm0003_51.ogg` |

- En `pm0003.json`, la forma 51 solo dice cuál es su archivo:
  `"overrides": { "species": { "species_id": "pm0003_51" } }`. Con eso, `GetForm("pm0003", 51)` lee todos los datos de
  `pm0003_51.json`; lo demás que hubiera en `overrides` no se usa, para no tener los mismos números en dos sitios.
- En `pm0003_51.json`, `species_id` sigue siendo `pm0003` (es el mismo Pokémon) y un `null` dentro de `species` significa
  «igual que la especie» (sexo, ratio de captura, amistad…). En `visual.animations`, `null` = la mega no tiene ese rol.
  `forms.list` va vacía: las formas y sus condiciones se declaran solo en `pm0003.json`.
- En la partida: `"species": "pm0003", "form": 51`. No hay que escribir `visual.model`: la ruta sale del id.
- Si falta una imagen o el grito de la mega, se usa el de la especie.
- Una forma sin archivo propio (Giratina Origen) sigue usando `overrides` como hasta ahora.
- En C#: `PokemonSpecies.ResourceId` (`pm0003_51`), `PokemonSpeciesCatalog.ResourceFolder`, `PokemonCryLibrary` y
  `PokemonView3D.ShowSpecies(especie, forma)`. Prueba: `Tools/Pokemon/test_follower_mega_venusaur.gd`.

**Las dos usan la misma regla: `method` (el momento en que se comprueba) + `when` (lo que debe cumplirse).**

```json
"evolutions": [
  { "species_id": "pm0002", "method": "level", "when": { "level": 16 } }
]
```

- Dentro de `when` se cumple **todo**. Para «una cosa u otra», dos entradas con el mismo `species_id`.
- Si varias entradas se cumplen a la vez, gana la primera de la lista.
- `form` (opcional): forma en la que queda, por su `id`; `"same"` = la que ya tenía. Sin `form` = la de por defecto.
- El objeto usado o equipado se gasta, salvo `"keep_item": true`.
- Una forma con otra evolución (Meowth de Galar → Perrserker) pone su lista en `overrides.species.evolutions`.
- `evolves_from` es la especie anterior (`null` si no hay) y debe coincidir con la lista de esa especie.

`method` en `evolutions`:

| `method` | Cuándo se comprueba | Ejemplo |
|---|---|---|
| `level` | al subir de nivel | `{ "level": 16 }`, `{ "friendship": 220 }`, `{ "friendship": 220, "time": "night" }` |
| `item` | al usar un objeto sobre él | `{ "item": "shiny_stone" }`, `{ "item": "dawn_stone", "gender": "f" }` |
| `trade` | al intercambiarlo | `{}`, `{ "held_item": "metal_coat" }`, `{ "trade_with": "pm0616" }` |
| `battle_end` | al terminar un combate | `{ "counter": { "id": "critical_hits_in_battle", "amount": 3 } }` |
| `interact` | al tocar un sitio del mapa | `{ "location": "…" }`, giro de Milcery |
| `shed` | aparece además del evolucionado | Shedinja: hueco en el equipo y una Poké Ball |

`method` en `forms.list[].triggers`:

| `method` | Qué hace | Hasta cuándo |
|---|---|---|
| `passive` | sola, mientras se cumpla `when` (Giratina, Arceus, Castform, Primigenios) | deja de cumplirse |
| `mega` | la elige el jugador en combate (`held_item`, o `knows_move` en Rayquaza) | fin del combate |
| `gmax` | igual, para Gigamax (solo si algún día existe en el juego) | fin del combate |
| `battle` | por un movimiento o habilidad en combate (Aegislash, Meloetta) | fin del combate o cambio |
| `item` | al usar un objeto (Shaymin, Rotom, Hoopa) | otro objeto u otra regla |
| `fusion` | objeto + otra especie del equipo (Kyurem, Necrozma, Calyrex) | se separan |

Las formas fijadas de nacimiento (regionales, Unown, Vivillon) no tienen `triggers`.

Claves de `when` (las mismas para evoluciones, formas, habilidades y encuentros; se añaden al necesitarlas):
`level`, `friendship`, `time` (`morning`/`day`/`dusk`/`night`), `gender` (`f`/`m`), `item`, `held_item`, `location`, `region`,
`weather`, `season`, `knows_move`, `knows_move_type`, `party_species`, `party_type`, `trade_with`, `nature` (lista), `form`,
`ability`, `stats` (`"attack>defense"`), `hp_at_most` (`"1/3"`: PS actuales ≤ esa fracción de los máximos; se compara con enteros, `hp × 3 ≤ hp_max`), `chance` (0-1; fija por ejemplar, sacada de su `uid`), `counter`
(`{ "id", "amount" }`: pasos juntos, daño recibido, usos de un movimiento…) y `flag` (historia, para lo que no encaje).

Contraste (24-12-2026) con la tabla de evoluciones de PokeAPI (702 reglas, 484 parejas de especies): todas se pueden escribir así. Con un
solo `value` por evolución no cabían 64 parejas (Eevee → Umbreon, Riolu → Lucario, Budew → Roselia, Snorunt → Froslass…).

Pendiente al programarlo: C# todavía no lee `evolutions` ni `triggers`, y los contadores (`counter`) necesitarán un campo
nuevo en el guardado. Sin intercambios reales, cada evolución por `trade` necesita una segunda entrada (p. ej.
`{ "method": "item", "when": { "item": "linking_cord" } }`).

### 25-12-2026: caja de colisión del seguidor y primeros pasos

Pedido de Andi: que el Pokémon no se meta en edificios ni árboles y que los primeros pasos tras cargar la partida se vean
bien. Código en `Source/Pokemon/Overworld/PokemonFollower3D.Placement.cs`.

- **La caja.** `PokemonFollower/BodyBox` tiene el tamaño visible del Pokémon en reposo (se mide de sus mallas al cargarlo,
  de 0,3 a 1,8 m de altura) y recorre el camino de Cynthia por detrás de ella, girada como irá el Pokémon. No empuja ni
  frena a nadie. Para verla: en el editor, *Depurar › Formas de colisión visibles* (verde cabe, roja no).
- **Mientras se camina** la caja se prueba por delante del Pokémon, sobre las casillas que ya pisó Cynthia. Donde no cabe
  no entra: se para antes.
- **Si no cabe**, a los 2 pasos de Cynthia alejándose (`StepsBeforeRecall`) vuelve a su Poké Ball con su animación. La
  caja sigue el camino sin él.
- **Sale solo** cuando la caja está en un sitio libre y tiene libre todo el camino hasta Cynthia, esté quieta, caminando o
  corriendo; sale ya a su paso. No sale con un menú o diálogo abierto.
- **Si Cynthia entra en un callejón y vuelve**, ese rodeo se borra del camino: el Pokémon no tiene que hacerlo.
- Al cargar la partida y al cambiar de seguidor sigue esperando a que Cynthia esté quieta y busca sitio detrás, a los lados
  o más atrás. Ya no se aparta de lado al pararse: nunca llega a meterse donde no cabe.
- **Primeros pasos.** El tramo entre donde sale el Pokémon y Cynthia va siempre por la cuadrícula (con una esquina si está
  en diagonal), y el Pokémon mira siempre hacia donde camina. Antes miraba ya hacia donde iba Cynthia y se deslizaba de lado.
- **Ajuste.** `BodyBoxScale` (nodo `PokemonFollower`): 1 = tamaño visible; más bajo, pasa rozando.
- La caja solo ve las colisiones del mapa: un árbol o un edificio sin colisión no cuenta.
- Pruebas: `Tools/Pokemon/test_follower_narrow.gd` (primeros pasos y pasillo de 1,3 m con todo el equipo),
  `test_follower_collisions.gd` y `test_follower_map.gd` (Pueblo Arena, con capturas).
