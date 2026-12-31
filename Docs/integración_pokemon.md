# Integración de Pokémon (equipo, menús, overworld y combate)

> Estado (26-12-2026): ya funcionan el nodo `PokemonView3D`, el submenú del equipo y el seguidor del jugador.
> Faltan la Pokédex, los entrenadores NPC con seguidor y el combate con el nodo nuevo. Las secciones de lo que falta son plan;
> el formato vigente de los datos está en §10.
> Relacionado: `Docs/pokemon_3d.md` (modelos y shader), `Docs/sistema_guardado.md` §4 (datos de cada Pokémon),
> `Docs/personajes.md` (el nodo genérico de personaje, que es el modelo a seguir).

## 0. Decisiones de Andi (10-12-2026)

| Tema | Decisión |
|---|---|
| Imágenes `Img/pmXXXX` | Por ahora una imagen grande por Pokémon. Habrá variantes de género, shiny y formas; formato de nombre aún sin cerrar (probablemente sufijos `_f`, `_m`, `_shiny`, `_form…`). |
| Seguidor | Por defecto el primero del equipo, pero debe poder cambiarse: el guardado tendrá un campo `follower` con el Pokémon que sigue (ver 6.1). |
| Pokémon que no siguen | Depende del tamaño. Por ahora solo se excluyen Wailmer (pm0320) y Wailord (pm0321). |
| Pokédex | Lista con PNG; al entrar en el detalle de un Pokémon se muestra su modelo 3D. |
| Animaciones | Andi las define en `species/pmXXXX.json`, en `visual.animations` (§10). |
| Seguidor debilitado | Deja de seguirte y nadie lo sustituye. |
| Nombres de imágenes | `pmXXXX[_formN|_id][_f|_m][_shiny].png` (`id` = `forms.list[].id`, p. ej. `pm0487_origin.png`), sufijos siempre en ese orden (p. ej. `pm0350_f_shiny.png`, `pm0445_form1.png`). Si falta una variante se usa la más cercana (sin shiny, sin género, forma 0). Andi renombra los archivos. |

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

| Pieza | Estado | Dónde |
|---|---|---|
| Datos de especie | Funciona | `Resources/Pokemon/species/pmXXXX.json`, leídos por `PokemonSpeciesCatalog` |
| Nodo genérico | Funciona | `Source/Pokemon/PokemonView3D.cs`, con `PokemonModelCache` |
| Imágenes | Funciona | `Source/Pokemon/PokemonImageLibrary.cs` |
| Submenú del equipo | Funciona. «Datos», «Cambiar nombre» y «Objeto» aún no hacen nada | `Scenes/GUI/sub_menu_pokemon.tscn`, `Source/UI/Pokemon/` |
| Seguidor del jugador | Funciona | `Source/Pokemon/Overworld/PokemonFollower3D.cs` |
| Pokédex | Sin empezar | §5 |
| NPC con seguidor | Sin empezar | §6 |
| Combate con `PokemonView3D` | Sin empezar. Sigue el código anterior en GDScript | `Scripts/Battle/`, `Scripts/GUI/battle_screen.gd`, §7 |

Los `data.json` de `3D/pmXXXX/` están vacíos y no se usan para esto: los datos van en `species/`.

## 3. Arquitectura

```
PokemonSpeciesCatalog   (C#, estático)   lee y cachea species/pmXXXX.json
PokemonModelCache       (C#, estático)   carga en segundo plano y cachea el glb por ruta
PokemonImageLibrary     (C#)             PNG de Img/pmXXXX con caché
PokemonView3D           (C#, Node3D)     EL nodo genérico: especie/forma/shiny/sexo → modelo + roles de animación
  ├─ usado por PokemonPartyStage         SubViewport con su propio mundo, cámara y luz (submenú del equipo)
  ├─ usado por PokemonFollower3D         sigue al jugador por el overworld
  └─ lo usará PokemonBattler             combate (§7, sin hacer)
```

`PokemonView3D` no sabe nada de menús, combate ni seguimiento: eso lo hacen los nodos que lo usan. Su API y el formato de los
datos están en §10.

## 4. Submenú Pokémon (equipo de 6): hecho

`Source/UI/Pokemon/PokemonPartyScreen.cs`. Seis tarjetas con PNG y un solo modelo 3D en el centro, el del Pokémon elegido. Permite mover
puestos y elegir seguidor. Los controles y el uso de memoria están en la cabecera del archivo.

La Poké Ball de cada tarjeta es la del campo `ball` del Pokémon en la partida; nombre e imagen salen de
`Resources/Pokemon/utils/items.json` (`Source/Inventory/ItemCatalog.cs`).

**Formato de `items.json`:** los objetos van en grupos (`balls`, `mega_stone`…); un grupo nuevo se lee sin tocar el código, y
también se aceptan objetos sueltos en el primer nivel. Un objeto se reconoce por su `name` o su `source` (imagen dentro de
`Resources/Materials/items`, sin `.png`). El id es único en todo el archivo: si se repite, avisa en consola y vale el primero.
Prueba: `Tools/Inventory/test_item_catalog.gd`.

**Megapiedras en `items.json`** (grupo `mega_stone`): el efecto lleva siempre la especie y la forma,
`{ "kind": "mega_evolution", "species_id": "pm0006", "form": 51 }`. `form` es el `index` de la mega en la ficha del Pokémon:
51 si es la única o la X, 52 si es la Y o la Z. Sin `form` no se distinguen las dos megas de una misma especie. El id de la
piedra es el mismo en `items.json`, en la ficha (`held_item`), en la partida y en la imagen de `mega_stones`, con guion
antes de la variante (`charizardite-x`). Los demás objetos siguen con guion bajo (`ultra_ball`).
Están las 92 (47 clásicas, 26 de Leyendas: Z-A y 19 de Megadimensión), en orden de Pokédex. Falta el `price` de 90: lo pone Andi.

Límite actual: el efecto solo guarda la forma de destino, no la de partida. Las megas que parten de una forma concreta o cambian
según ella (Floette flor eterna, Zygarde completo, Tatsugiri, Meowstic y Magearna) se resolverán en sus fichas cuando existan.

Falta: las opciones «Datos», «Cambiar nombre» y «Objeto» del menú de cada tarjeta.

## 5. Submenú Pokédex (Pokédex Nacional): sin hacer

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
   grande (`Img`) y, si hay modelo 3D y la especie fue vista, la misma vista 3D del submenú del equipo (`PokemonPartyStage`). Formas y shiny se cambian en el mismo `PokemonView3D`.
6. Datos de la ficha (tipo, altura, peso, descripción, áreas) desde `species/pmXXXX.json` (`pokedex`) vía `PokemonSpeciesCatalog`.
7. Prueba: lista completa sin tirones; especie sin carpeta 3D muestra solo el arte o un hueco, sin errores.

## 6. Pokémon que te sigue en el overworld: hecho para el jugador

Objetivo: el Pokémon elegido como seguidor (por defecto el primero del equipo) camina detrás del jugador por la
cuadrícula.

### 6.1 Campo `follower` en el guardado

`character.follower`: el `uid` del Pokémon que sigue, o `""` para ninguno.

```json
"character": { "follower": "c0350001", "party": [ { "uid": "c0350001", "species": "pm0350" } ] }
```

- Se guarda el `uid` (no la posición en el equipo): si se reordena el equipo, sigue el mismo Pokémon.
- Partida nueva o campo vacío al cargar: se elige el primero del equipo que pueda seguir.
- Si el `uid` ya no está en el equipo (se dejó en una caja, se intercambió), pasa al primero que pueda seguir.
- No puede seguir: un huevo o una especie con `visual.overworld.follow: false` (Wailmer, Wailord). En esos casos se salta
  al siguiente del equipo; si no hay ninguno, no sigue nadie.
- **Debilitado (decisión de Andi):** si el seguidor llega a 0 PS, deja de seguirte y **nadie** ocupa su lugar
  (no se pasa al primero). `follower` conserva su `uid`, así que vuelve a seguirte cuando se cure.
- Cambiarlo: desde el submenú Pokémon («Seguir») y, en el futuro, desde la historia.
- Posición del seguidor: no se guarda; al cargar aparece detrás del jugador.

### 6.2 Cómo funciona

`Source/Pokemon/Overworld/PokemonFollower3D.cs`, nodo `PokemonFollower` de `Scenes/Character/player_3d.tscn`. Recorre el mismo camino que el
jugador, con la distancia que dan `follower_reach.json` y `PokemonFollowerReach`. Sale de su Poké Ball y vuelve a ella si no cabe
(`PokemonFollower3D.Placement.cs`). El detalle está en la cabecera del archivo.

- **Grito:** mirar al seguidor y pulsar el botón reproduce el grito y la animación `roar`. Pulsar otra vez no repite el grito hasta que
  termina la animación y pasa un descanso de 0,3 s (`CryCooldownSeconds`; `IsCryBlocked` dice si está bloqueado). Mientras tanto la
  pulsación se consume: no abre el menú. El bloqueo se borra al cambiar de seguidor o al volver a la Poké Ball.
  Prueba: `Tools/Overworld/test_tap_turn.gd`.

- **Posición y mirada (29-12-2026, por validar por Andi):** se aparta al segundo si Cynthia queda cerca o encima, espera un segundo si ella da media vuelta
  y siempre mira hacia donde se mueve. Código: `PokemonFollower3D.Position.cs`. Detalle: `Docs/pokemon_3d.md`, «Posición y mirada del seguidor».

- **Volar o caminar (29-12-2026, por validar por Andi):** tras el rugido, un Pokémon con animaciones de tierra y de vuelo pregunta si te sigue volando o
  caminando. Se aplica a toda su línea evolutiva y se guarda en la partida. Código: `PokemonFollower3D.Flight.cs`. Detalle: `Docs/seguidor_volador.md`.

### 6.3 Entrenadores NPC con seguidor (sin hacer)

1. El mismo `PokemonFollower3D`, con dueño = un NPC (`CharacterVisual3D`) y especie fijada en el NPC
    (no sale del guardado).
2. Los NPC y sus seguidores viven dentro de la zona de ZoneStreamer3D: se crean y destruyen con ella.
3. Para cientos: distancia de visibilidad (~40 m), animación en pausa fuera de pantalla y un límite de seguidores animados a la vez (por ejemplo, los 20 más
    cercanos) y, más lejos, solo la pose de reposo sin actualizar el esqueleto.

## 7. Combate (salvajes, NPC, entrenadores, líderes): sin hacer

Objetivo: el mismo nodo para los dos lados del combate, sea cual sea el rival.

Pasos:

1. `PokemonBattler` (C#) sustituye a `pokemon_battler_3d.gd`: contiene un `PokemonView3D`
   y expone `PlayAction("battle_enter" | "attack" | "hit" | "faint")` con la señal de fin.
2. El encuadre que hoy está en `PokemonBattleVisualData` (`enemy_max_height_px`, posición, escala) pasa a
   `visual.battle` de `species/pmXXXX.json`. Se elimina el `.tres` por especie.
3. `battle_screen.gd` recibe datos, no escenas: para el jugador, el `PokemonInstance` activo del equipo; para el
   rival, un `PokemonInstance` generado (salvaje) o definido en el equipo del entrenador.
4. Definición de equipos de NPC/entrenadores/líderes: `Resources/Trainers/<id>.json` con el mismo formato de
   Pokémon que el guardado (especie, nivel, movimientos, shiny…), para reutilizar `PokemonInstance`.
5. Precarga: al empezar la transición de combate se piden los modelos a `PokemonModelCache`, así están listos
   cuando termina el fundido.
6. Prueba: combate de prueba Milotic contra un salvaje pm0407; los dos aparecen encuadrados y en reposo.

## 8. Qué falta, en orden recomendado

1. Submenú Pokédex (§5).
2. Combate con `PokemonView3D` (§7).
3. Entrenadores NPC con seguidor y sus límites de rendimiento (§6.3).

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
- En esta primera versión no usaba `species/pmXXXX.json`, shiny ni sexo; se añadió después (entradas siguientes).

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

### 29-12-2026: movimientos fuera de batalla (`hm`) y diferencias entre macho y hembra (`pokedex.model_differences`)

Dos propiedades de Andi para las fichas `species/pmXXXX.json`. **Los valores los pone Andi.**

> **NOTA de Andi: ninguna de las dos se agrega a las fichas de las megas** (`pmXXXX_51.json`, `pmXXXX_52.json`…).

**`hm`**, en la raíz de la ficha, entre `learnset` y `pokedex`: qué máquinas ocultas puede usar ese Pokémon. En este juego son movimientos que se
usan **fuera de batalla sin necesidad de aprender nada**: no ocupan ninguno de los cuatro movimientos ni van en `learnset`. Lleva siempre los nueve
interruptores, `true` o `false`, en este orden (ejemplo real, Bidoof):

```json
"hm": {
  "can_fly": false,
  "can_surf": true,
  "can_break_rock": true,
  "can_cut_bush": true,
  "can_hike": true,
  "can_use_cascade": false,
  "can_use_strength": true,
  "can_clear_fog": false,
  "can_use_flash": false
},
```

| Interruptor | Movimiento | Qué permite en los juegos originales |
|---|---|---|
| `can_fly` | Vuelo | viajar volando a un lugar ya visitado |
| `can_surf` | Surf | moverse sobre el agua |
| `can_break_rock` | Golpe Roca | romper rocas agrietadas |
| `can_cut_bush` | Corte | cortar arbustos que cierran el paso |
| `can_hike` | Treparrocas | subir y bajar paredes de roca |
| `can_use_cascade` | Cascada | subir y bajar cascadas |
| `can_use_strength` | Fuerza | empujar rocas grandes |
| `can_clear_fog` | Despejar | quitar la niebla |
| `can_use_flash` | Destello | iluminar cuevas oscuras |

**`pokedex.model_differences`**, entre `description` y `height_m`: texto en español con las diferencias a la vista entre macho y hembra; `null` si no hay.

```json
"model_differences": "Las hembras cuentan con 3 rizos en su parte trasera, los machos cuentan con 5.",
```

No confundirla con `visual.gender_differences` (`true`/`false`), que es la que lee el juego para elegir el modelo de cada sexo.

**Estado: hoy ningún código lee estas dos propiedades.** Al programar `hm`:

- La mega usará el `hm` de su especie base. `PokemonSpeciesCatalog.ApplyFormFile` todavía no lo hereda: solo completa los `null` de `species`.
- Para que una forma sin ficha propia pueda cambiarlo en `overrides`, hay que añadir `hm` a la lista de bloques de `ApplyForm`.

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
  o más atrás. Al pararse ella, solo se aparta si está demasiado cerca (29-12-2026, `pokemon_3d.md`, «Posición y mirada del seguidor»).
- **Primeros pasos.** El tramo entre donde sale el Pokémon y Cynthia va siempre por la cuadrícula (con una esquina si está
  en diagonal), y el Pokémon mira siempre hacia donde camina. Antes miraba ya hacia donde iba Cynthia y se deslizaba de lado.
- **Distancia a Cynthia** (26-12-2026): el mismo hueco visible para todos, medido en la malla. `pokemon_3d.md`, «Distancia del seguidor».
- **Ajuste.** `BodyBoxScale` (nodo `PokemonFollower`): 1 = tamaño visible; más bajo, pasa rozando.
- La caja solo ve las colisiones del mapa: un árbol o un edificio sin colisión no cuenta.
- Pruebas: `Tools/Pokemon/test_follower_narrow.gd` (primeros pasos y pasillo de 1,3 m con todo el equipo),
  `test_follower_collisions.gd` y `test_follower_map.gd` (Pueblo Arena, con capturas).
