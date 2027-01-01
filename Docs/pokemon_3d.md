# Pokémon 3D: materiales por capas y nodo base

Hecho el 2026-12-06 (sin animación, pose de reposo).

## Estándar: lista obligatoria para cada Pokémon nuevo

**Regla de Andi (2026-12-26):** todo lo de esta lista se repite siempre, con cada Pokémon y cada mega, sin que haya que pedirlo. Un Pokémon
no está integrado hasta tener todos los puntos hechos o marcados como «no aplica».

1. **Exportar** a 60 fps todas las animaciones, sin renombrar huesos ni guardar el `.blend` (§Reglas para todo Pokémon nuevo). Medir el
   avance del hueso raíz en `walk01_loop` y `run01_loop`.
2. **Ficha `species/pmXXXX.json`:** cada rol de `visual.animations` apunta a un clip que existe (si no existe, `null`); `walk_speed` y `run_speed`
   son las medidas en el paso 1; ids en inglés; los índices de `forms` no se repiten.
   Lleva además `hm` (9 interruptores) y `pokedex.model_differences`, que rellena Andi. **NOTA de Andi: ninguna de las dos va en las fichas de las
   megas** (`pmXXXX_51`, `_52`…). Formato en `Docs/integración_pokemon.md` §29-12-2026.
3. **Materiales:** `.glb` → importar → extractor → generador → importar (§Herramientas), con `animation/fps=60`. Todos los materiales del cuerpo
   y los ojos deben salir como `ShaderMaterial`; ojos y iris como en HOME.
   **Máscaras `*_lym.png`:** `process/fix_alpha_border=false` en su `.import` (con `true`, Godot borra las capas junto a la capa 4 y salen píxeles blancos
   en los bordes) y buscar huecos y motas sueltas; se arreglan con `bleed` en `retouch_normal.py`. Mirar la cara ampliada y una vuelta entera en el submenú.
   **Ojos por textura:** si ningún hueso mueve los párpados y la textura del ojo trae varios cuadros, `eye_frames` (§Ojos por textura).
4. **Partes duplicadas** que el juego original ocultaba con visibilidad (alas cerradas y abiertas): mirar un clip de tierra, el salto y uno de vuelo. Si se
   ven las dos, `hide_folded_wings.py` y `test_wing_swap.gd` (§Partes duplicadas). También en la Mega-Staraptor.
   **Partes a escala 0:** buscar en todos los clips huesos que se quedan a escala 0 (la parte desaparece): `fix_zero_scale.py`. Si es el modelo entero, ese
   rol va a `null`.
5. **Fuego visible:** shader de fuego que crepita, con humo ligero, pegado a su sitio en todas las animaciones (§Fuego).
6. **Luz propia:** `visual.light`, si Andi se la puso (§Luz de los Pokémon). Una sola luz, desde el Pokémon, siempre encendida.
7. **Shiny:** `make_shiny_textures.py` y, si una zona no coincide con HOME, `retouch_shiny.py` (§Shiny). En las megas de Z-A, los
   materiales `_rare` del `.blend`. Comparar **cada zona** con HOME, no solo el color principal.
8. **Color fiel al PNG:** ajuste propio en `color_fit.json`, normal y shiny (§Color fiel al PNG). Va después del shiny: si se cambia
   una textura shiny, hay que repetir el ajuste de ese shiny. **Mirar cada zona junto a HOME:** el medidor solo ve las zonas grandes y da por
   buenas otras que no lo están (en pm0006_51, una barriga cian).
9. **Seguidor:** distancia igual que la línea de Squirtle, sin tocar a Cynthia (§Distancia del seguidor): ejecutar
   `measure_follower_reach.gd` y `test_follower_contact.gd -- --only pmXXXX`. Caja de colisión, patas sin patinar, vuelve a la Poké Ball
   si no cabe. Se aparta si Cynthia queda encima, espera si ella da media vuelta y mira siempre hacia donde se mueve (§Posición y mirada del seguidor):
   `test_follower_position.gd -- --only pmXXXX`. Si trae clips de tierra y de vuelo (`20xxx`), seguir `Docs/seguidor_volador.md` §Añadir un Pokémon: `animations_flying`, `fly_height`, medir también
   volando (fila `_flying`) y `test_follower_flight.gd`.
10. **Pruebas:** la suya (`test_follower_<nombre>.gd`) y las de shiny, fuego, luz, parpadeo, menú, color y seguidor.
11. **Capturas miradas a ojo:** normal y shiny junto a HOME, submenú (`test_party_stage_fit.gd`: sin pies ni cabeza cortados), y mapa a las 12, a las 18:30 y a las 22. **Mirar también la espalda y la
    cola desde la cámara del mapa, buscando líneas o puntos de otro color** (§Líneas de otro color).
12. **Cerrar:** notas de la especie en esta guía y en la memoria del proyecto. La partida solo se cambia con el permiso de Andi.

## Por qué hacía falta

Los `.blend` de origen (`C:\Users\Beltz\Downloads\Animations\GenN\pmXXXX.blend`) usan el grupo de nodos
`ScViShaderbyChicoEevee` (cuerpo) y `ScViEyeShaderbyChicoEevee` (ojos). El color sale de una máscara
`*_lym.png` (R, G, B, A = capas 1–4) y de 4 colores guardados en el grupo (`BaseColorLayer1..4`). El exportador
glTF no entiende el grupo: puso la máscara como baseColor y emisión, por eso se veía rojo/verde lima.

## Cómo está resuelto

- **Shader** `Shaders/Pokemon/pokemon_layered.gdshader`: recrea el grupo. `capa = clamp(2·lym)` (el grupo usa
  Hue/Sat/Value con Value 2) y mezcla en orden R, G, B, A y luego la máscara de brillo del ojo (`*_msk.png`).
  Cuerpo: `multiply_layers = true` (capa = albedo × color). Ojos: `false` (capa = color).
  Sin `layer_mask` el material es solo albedo + normal + rugosidad + metálico.
- **Materiales** `Resources/Pokemon/3D/pmXXXX/materials/<material>.tres` (uno por material del glb, mismo nombre;
  los `.` pasan a `_`). Enlazados como externos en `_subresources.materials` del `.glb.import`
  (respaldo `*.glb.import.before_pokemon_shader.bak`). Los colores se guardan en sRGB (convertidos desde los
  valores lineales de Blender).
- **Texturas originales** (las empaquetadas en el `.blend`, sin recomprimir) en `pmXXXX/textures/`.
  Las PNG combinadas que extrajo el glb (`…lym.png-…alb.png`, etc.) ya no las usa ningún material.
- **pm0321** (Wailord) usa otro grupo, `mirrorTexture`: la textura guarda media criatura y la UV se refleja
  (`u = pingpong(2u)`; ojos con `Eye Adjust` de desplazamiento y extensión Mirror en el derecho). El glTF ignora el
  grupo, así que las aletas y el lomo salían rotos y los ojos no se veían. El mismo shader lo resuelve con
  `uv_scale`, `uv_pingpong_u`, `uv_offset` y `uv_mirror_wrap` (corregido el 2026-12-06; comparado con Blender).

- **Nodos sueltos y oclusión** (pm0001 y pm0002, 24-12-2026): algunos `.blend` traen los mismos nodos del grupo `ScVi*` sin agrupar
  (`Mix (Legacy)`…). El extractor los reconoce (`flat_group`) y los trata igual. Si el color va multiplicado por un
  `*_ao.png`, el material lleva `ao_texture`; en los demás Pokémon es blanco y no cambia nada.

- **Modelos de Leyendas Z-A (megas)** (pm0003_51, 25-12-2026): usan el grupo `PokemonShaderbyChicoEevee`. Mismas 4 capas
  `lym`, pero con las texturas a media anchura y la UV reflejada (el extractor lo anota en `half_mirrored`; el normal usa
  la UV directa), y dos mapas más: `*_ao.png`, que solo oscurece la sombra (`occlusion_texture` → AO), y `*_spe_msk.png`
  (`specular_texture`). No se recrean el tinte de color de la sombra, la luz de borde (`*_rim_msk`) ni el efecto Mega.

- **Mallas ocultas en Blender**: algunos `.blend` traen mallas alternativas ocultas (p. ej. pm0376 tiene un
  segundo juego de ojos `eye_b`, con otro color). El glTF las exporta visibles y en Godot se dibujaban encima de
  las buenas (un ojo se veía corrido/doble). El extractor anota las mallas ocultas (`hide_render` u ocultas en el
  viewport), el generador las escribe en `pmXXXX/import_hints.json` y `Tools/Pokemon/pokemon_post_import.gd`
  (asignado como `import_script/path` en el `.glb.import`) las oculta al importar. Siguen en la escena, por si
  luego se quieren usar (expresiones). Corregido el 2026-12-06.

- **Látigos de pm0001** (24-12-2026): las acciones del `.blend` no traen la escala que recoge los látigos
  (`*_tuta_mesh`, huesos `*_feeler_*`) dentro del bulbo, y salían extendidos en todas las animaciones menos en reposo.
  Se ocultan a mano en `pm0001/import_hints.json`. `build_pokemon_assets.py` reescribe ese archivo: si se vuelve a
  ejecutar para pm0001, hay que añadirlos otra vez (lo detecta `test_follower_bulbasaur.gd`).

Qué Pokémon tienen capas: pm0407 (cuerpo y ojos); pm0350, pm0376, pm0445 y pm0448 solo en los ojos (el cuerpo
es albedo directo).

## Nodo padre (C#)

Escena `pmXXXX/pmXXXX.tscn`: raíz `Node3D` con `Source/Pokemon/Pokemon3D.cs` y el glb como hijo `Model`.
`data.json` vacío (`{}`) al lado.

- `Pokemon3D`: `SpeciesId`, `DataPath`, `FormIndex`, `Shiny`, `ShinyPalette`. Carga `Data` del JSON.
  Extensible: heredar y sobrescribir `OnPokemonReady()` / `OnAppearanceChanged()`.
- `PokemonFormSelector`: cada esqueleto del glb es una forma (`pmXXXX_00_00`, `pmXXXX_01_00`); muestra la del
  índice y oculta las demás (si no, se ven dos modelos superpuestos). Solo en ejecución, no en el editor.
- `Appearance/PokemonPalette` + `PokemonMaterialColors`: colores alternativos por material (y `AlbedoOverride`
  para cuerpos sin máscara). `PokemonPaletteApplier` pone duplicados como `surface_override_material`; los
  materiales compartidos no se tocan.

## Huesos con «Inherit Scale: None» (látigos de Venusaur)

glTF no guarda ese ajuste de Blender: en una cadena que se encoge por escala y además se dobla, cada hueso hereda la
escala del anterior y la cadena sale más larga y deformada (pm0003 `glad01`: 3,2-3,5 m en vez de 1,5 m; `attack02` también).
Se corrige en la copia del proyecto con `Tools/Pokemon/fix_scaled_chain.py`: los huesos pasan a colgar del hueso base con la
pose exacta de Blender (no cambia nombres ni guarda el `.blend`). El glb de `exported/` queda sin corregir, así que **si se
vuelve a copiar pm0003.glb hay que repetirlo** e importar:

```powershell
& "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe" -b pm0003.blend --python Tools/Pokemon/fix_scaled_chain.py -- <exported>/pm0003.glb Resources/Pokemon/3D/pm0003/pm0003.glb feeler_d spine_02
```

`test_follower_venusaur.gd` falla si falta la corrección.

**Huesos a escala 0 (Bidoof, 2026-12-29):** si el `.blend` deja un hueso a escala 0 durante un clip entero, su parte del modelo desaparece (a Bidoof se le
iba el hocico en 24 clips por sexo). `Tools/Pokemon/fix_zero_scale.py` los pone a 1 en memoria y sigue con `fix_scaled_chain.py`, con sus mismos argumentos.

## Partes duplicadas que el juego original ocultaba (alas de Starly, Staravia, Staraptor y Mega-Staraptor, 2026-12-29)

Un modelo que vuela y camina puede traer dos juegos de alas a la vez: cerradas (pegadas al cuerpo) y abiertas. En tierra las abiertas se
esconden solas (sus huesos se encogen a 0,05), pero las cerradas las ocultaba el juego con una pista de visibilidad de la malla que el `.blend` no
trae, y al saltar se veían las dos. `Tools/Pokemon/hide_folded_wings.py` da a los huesos de las cerradas una pista de escala en **todos** los clips:
0,001 mientras las abiertas de ese lado se ven (escala mayor que 0,5) y la suya cuando no, en el mismo fotograma. No cambia nada más del glb.

| | Abiertas | Cerradas | Se veían las dos en |
|---|---|---|---|
| pm0396 | `wing_01`-`04` | `feeler_01`-`02` | salto entero (`00150`-`00155`), `roar01`, `glad01`, todos los `20xxx` y los `28xxx` |
| pm0397 | `wing_01`-`04` | `feeler_01`-`03` | solo `glad01`, `hate01` y los `28xxx`: en el salto y al volar su `.blend` ya las encoge |
| pm0398 | `wing_a_01`-`05` | `wing_b_01`-`03` | salto entero, `hate01`, todos los `20xxx` y los `28xxx` |
| pm0398_51 | `arm_01`-`02`, `hand`, `horn_*`, `claw_*` | `wing_01`-`02` | salto, `roar01`, ataques y todos los `20xxx` |

- **Orden** al volver a copiar un glb de `exported/` (que queda sin corregir): `fix_scaled_chain.py` → `split_material.py` (solo pm0396) →
  `hide_folded_wings.py` → importar. Desde la raíz del proyecto, con la misma ruta de entrada y de salida:

```powershell
python Tools/Pokemon/hide_folded_wings.py Resources/Pokemon/3D/pm0396/pm0396.glb Resources/Pokemon/3D/pm0396/pm0396.glb "(left|right)_wing_0\d" "(left|right)_feeler_01"
```

```powershell
python Tools/Pokemon/hide_folded_wings.py Resources/Pokemon/3D/pm0397/pm0397.glb Resources/Pokemon/3D/pm0397/pm0397.glb "(left|right)_wing_0\d" "(left|right)_feeler_0[123]"
```

```powershell
python Tools/Pokemon/hide_folded_wings.py Resources/Pokemon/3D/pm0398/pm0398.glb Resources/Pokemon/3D/pm0398/pm0398.glb "(left|right)_wing_a_0\d" "(left|right)_wing_b_01"
```

```powershell
python Tools/Pokemon/hide_folded_wings.py Resources/Pokemon/3D/pm0398/pm0398_51/pm0398_51.glb Resources/Pokemon/3D/pm0398/pm0398_51/pm0398_51.glb "(left|right)_(?:arm_0\d|hand|horn_\w+|claw_\w)" "(left|right)_wing_01"
```

- **Importación:** el `.glb.import` de estos cuatro lleva `animation/remove_immutable_tracks=false`. Con `true`, Godot quita las pistas que valen lo mismo
  que el reposo y las alas se quedan como las dejó el clip anterior. `build_pokemon_assets.py` no toca ese valor.
- **Mezcla entre clips:** mientras unas alas crecen las otras encogen; como mucho 3 fotogramas (0,05 s) con las dos a medias o ninguna.
- Prueba: `test_wing_swap.gd` (todos los clips de los dos sexos y las mezclas del salto, la batalla y los gestos).

## Shiny

**Megas de Leyendas Z-A:** el shiny oficial viene en el propio `.blend`, en los materiales `<nombre>_rare` (mismas texturas,
otros colores de capa y de ojos). `build_pokemon_assets.py` lo pasa directamente a `palettes/pmXXXX_51_shiny.tres`: no se
usan `make_shiny_textures.py` ni `retouch_shiny.py`, que además no miran las carpetas de megas. Lo que sigue es para los demás.

Los `.blend` de los demás no traen colores shiny: se sacan de los renders oficiales de **Pokémon HOME** (normal y shiny en la
misma pose) del repositorio público [PokeAPI/sprites](https://github.com/PokeAPI/sprites), carpeta
`sprites/pokemon/other/home/` (`<id>.png`, `shiny/<id>.png`, `female/<id>.png`, `shiny/female/<id>.png`).
**No hace falta abrir Blender ni ningún `.blend`**: el script usa solo el Python de Blender (bpy + numpy) y lee
los materiales ya importados en el proyecto.

### Cómo se generan (todos o algunos)

Con Godot cerrado (o tras recargar luego):

```powershell
& "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe" -b --factory-startup -P Tools/Pokemon/make_shiny_textures.py -- --project "C:\Users\Beltz\Documents\demo\belium" --species pm0445,pm0487
```

(sin `--species` procesa todos los `pmXXXX` de `Resources/Pokemon/3D/`). Luego:

1. `Godot_v4.7.2-stable_mono_win64_console.exe --headless --path . --import` (importa los PNG nuevos).
2. `dotnet build`.
3. Prueba: `Godot --headless --path . -s res://Tools/Pokemon/test_pokemon_shiny.gd` (debe terminar en `0 fallos`).
4. Capturas (con ventana): `Godot --path . -s res://Tools/Pokemon/test_pokemon_shiny.gd -- --shots "<carpeta>"`
   → `pmXXXX_vN.png` por variante, normal a la izquierda y shiny a la derecha. Revisarlas a ojo siempre.

### Qué hace el script

1. Por cada variante (esqueleto `pmXXXX_VV_FF`) elige el render de HOME: `_00_` → normal; `_01_` → hembra
   (`female/<id>`) si existe; otras formas van en `VARIANT_HOME` del script o con `--map '{"pm0487_12_00":"10007"}'`
   (ids de formas de PokeAPI, p. ej. Giratina Origen = 10007).
2. Descarga una vez `home/<id>.png` y `home/shiny/<id>.png` a la caché `Tools/Pokemon/_reference/home/`
   (otra con `--cache`). Borrar la caché fuerza la descarga.
3. Agrupa los colores del render normal (k-means en OKLab, 24 grupos) y mide cómo cambia cada grupo en el shiny
   (luminosidad, croma y giro de tono).
4. Recolorea la textura de albedo de cada material (`materials/*.tres`) conservando el sombreado. En materiales
   con máscara `lym` hornea antes las 4 capas de color en la textura («capas lym horneadas» en la consola). Los
   ojos (`ScViEye*`) no se tocan.
5. Escribe `pmXXXX/textures/shiny/<material>_shiny.png` (+ `.import`) y **sobrescribe**
   `pmXXXX/palettes/pmXXXX_shiny.tres` (un `PokemonMaterialColors` por material con `AlbedoOverride` y capas en
   blanco). Si se retocó la paleta a mano, hacer copia antes.

En el juego: `PokemonInstance.Shiny` (campo `shiny` del guardado) → `PokemonView3D.Shiny` (seguidor, reflejo en
el agua, pantalla de equipo) aplica la paleta que está junto al modelo; `Pokemon3D.Shiny` + `ShinyPalette` en
escenas sueltas. La imagen 2D del equipo usa `Resources/Pokemon/Img/pmXXXX/*_shiny.png`.

### Al añadir un Pokémon nuevo (para el hilo de exportar glb)

1. Seguir «Añadir un Pokémon» (§Herramientas) hasta tener `pmXXXX/materials/*.tres`: el script **solo** ve los
   materiales que estén ahí. **Cada material del cuerpo necesita su `.tres`** (enlazado como externo en el
   `.glb.import`) para que el script lo recoloree; uno que quede embebido en el glb (StandardMaterial3D de la
   importación) se queda con el color normal. Comprobarlo con la línea `MAT` de `capture_pokemon.gd`: todos los
   materiales del cuerpo deben salir como `ShaderMaterial`. Si falta alguno (p. ej. modelos viejos cuyo material no
   usa `ScVi*` ni `mirrorTexture`, que el generador salta), crearlo a mano con el shader `pokemon_layered`, la
   textura `textures/*_col.png` y la UV del glb (sin `KHR_texture_transform` → `uv_scale = (1, 1)`, sin
   `uv_pingpong_u` ni `uv_mirror_wrap`; con `scale [2, 1]` → como `pm0176/materials/BodyVco00.tres`), roughness y
   metallic del glb, añadirlo a `_subresources.materials` del `.glb.import`, importar y comparar una captura antes y
   después: debe verse igual.
2. Si el modelo tiene formas además de normal/hembra, añadir su variante → id de HOME en `VARIANT_HOME`.
3. Ejecutar el script con `--species pmXXXX`, importar, compilar, prueba y capturas (arriba).
4. Comparar la captura con el shiny de HOME. Si un color sale mal (zonas pequeñas que el render no distingue),
   corregirlo a mano en `palettes/pmXXXX_shiny.tres` (capas o `AlbedoOverride`) y **no** volver a ejecutar el
   script para esa especie, o se pierde el retoque.
5. Si el Pokémon tiene imagen 2D, añadir también `Resources/Pokemon/Img/pmXXXX/pmXXXX_shiny.png`.

### Estado (2026-12-20)

Generados para los 16 modelos: pm0175, 0176, 0315, 0321, 0349, 0350, 0376, 0406, 0407, 0442, 0443, 0444, 0445,
0448, 0468, 0487 (Modificada y Origen). Prueba: 105 correctas, 0 fallos. Capturas en
`exported/shiny/capturas` del repo de Blender. Togepi (pm0175) se rehízo el 2026-12-20: su cuerpo (`BodyVco`,
`Body`, `BodySpc`) iba embebido en el glb y el script solo recoloreaba la boca; ahora tiene sus tres `.tres`
(UV directa, misma textura `pm0175_00_Body_col.png`; captura antes/después igual salvo el antialias del borde) y su
shiny intercambia rojo y azul. Prueba: 105 correctas, 0 fallos.

**Retoque por zonas (pm0001 y pm0002, 2026-12-24):** en estos dos el script confundía zonas: bulbo de Bulbasaur amarillo
oliva; hojas de Ivysaur oliva, manchas verde oscuro y boca ocre. Después de `make_shiny_textures.py` hay que ejecutar
siempre `python Tools/Pokemon/retouch_shiny.py --species pm0001` (o `pm0002`, o ambas separadas por coma) y luego importar.
Lleva cada zona a su color shiny de HOME por separado y deja lo demás (boca, dientes, uñas, tallo) como en la normal.
En pm0002 añade además los ojos a la paleta (`l_eye`, `r_eye`: iris rojo → ámbar, como en HOME), que el generador no toca.
Para otro Pokémon con el mismo problema, añadir sus colores y una función por material en `SPECIES` de ese script
(sustituye a `retouch_shiny_pm0001.py`; el resultado de pm0001 es idéntico).

**Venusaur (pm0003, 2026-12-24):** mismo problema (hojas oliva, pétalos rosados, ojos rojos): también está en `SPECIES` de
`retouch_shiny.py`, con macho y hembra (materiales `.001`) en la misma pasada. Ejecutarlo siempre después de
`make_shiny_textures.py --species pm0003`.

**Charmander (pm0004, 2026-12-25):** piel amarilla y panza lima, llevadas a los colores de HOME por `retouch_shiny.py --species pm0004`,
siempre después de `make_shiny_textures.py --species pm0004`. La llama no cambia: ese script se salta los materiales `fire`.

**Charmeleon (pm0005, 2026-12-25):** igual, con `--species pm0005`. Cambia también el iris (azul → verde azulado, como en HOME).
El iris es la capa 2 de `l_eye`/`r_eye`: en el `.blend` su azul solo está en la emisión (con fuerza 0), así que el extractor
saca un azul casi negro. El de HOME, `Color(0.250980, 0.352941, 0.784314, 1)`, está puesto a mano en los dos materiales:
hay que reponerlo antes de `retouch_shiny.py` si se vuelve a ejecutar `build_pokemon_assets.py`.

**Charizard (pm0006, 2026-12-25):** piel gris, panza crema, alas granate e iris rojo, como en HOME, con `--species pm0006`. Tiene dos
materiales de cuerpo (`body_a` y `body_b`) y la lengua usa uno de ellos. Su iris normal ya sale bien del `.blend`. El glb trae dos juegos
de clips: `00xxx` en tierra (el que usan los roles) y `20xxx` volando (`Docs/seguidor_volador.md`).

**Diez especies corregidas contra HOME (2026-12-26):** pm0176, 0349, 0350, 0376, 0406, 0407, 0442, 0443, 0448 y 0468, también en
`SPECIES` de `retouch_shiny.py`; se ejecuta siempre después de `make_shiny_textures.py`. Opciones nuevas:
- `"baked"`: para materiales que se pintan con máscara `lym`. Da a cada capa su color shiny y guarda el resultado en la textura.
  No incluye `base_tint`: el shader lo aplica después y saldría dos veces (Spiritomb quedaba casi negro).
- `"over"`: parte del shiny del generador en vez de la textura normal (solo Feebas).

### Brillo al aparecer (2026-12-20)

Un Pokémon shiny que sale de la Poké Ball suelta un brillo al estilo de Escarlata/Púrpura: destello suave en el
centro, cuatro oleadas de estrellas de cuatro puntas de varios tamaños alrededor del cuerpo (blancas con tonos
celeste, dorado y lila) y un polvo de chispitas que sube; dura 1,7 s. Nodo `Source/Pokemon/Overworld/
PokemonShinySparkle3D.cs` (tamaños y tiempos en `Waves`, relativos al tamaño del Pokémon) y shader
`Shaders/Pokemon/shiny_sparkle.gdshader` (quad hacia la cámara; brillo, giro y color por instancia). Lo crea
`PokemonSummonEffect3D` (hijo `ShinySparkle`, propiedad `Sparkle`) y lo dispara a los 0,86 s de la aparición si su
`Shiny` es true; `PokemonFollower3D` copia `Summon.Shiny = View.Shiny`, que viene de `shiny` en la partida. La
vuelta a la Poké Ball no lo dispara. Capturas y comprobación (estrellas con shiny, ninguna sin él):
`Tools/Pokemon/test_follower_shiny_sparkle_shots.gd` (con ventana; `-- noshiny` para el caso normal), guarda en
`exported/shiny/capturas/sparkle` del repo de Blender.

## Fuego (2026-12-25)

**Regla de Andi:** todo Pokémon con fuego visible lleva una llama que crepita, realista y con un ligero humo.

- **Llama:** `Shaders/Pokemon/pokemon_fire.gdshader` sobre la malla del modelo. Los colores salen del `.blend`; el resto usa los
  valores por defecto del shader. Los que más se notan: `exposure` (brillo y halo), `grow` (tamaño), `turbulence` (lenguas
  rotas), `sway` y `lick` (movimiento). Para una llama azul o morada, cambiar también `core_color`.
- **Humo, pavesas, luz y chasquidos:** `Source/Pokemon/Appearance/PokemonFlame3D.cs`. Lo crean solo `PokemonView3D` y
  `Pokemon3D` en todo modelo con ese shader; no se configura por especie. Todo se mide con el alto de la llama. Es hermano del
  modelo, no hijo, así que el reflejo en el agua muestra la llama pero no el humo.
- **UV de la llama:** el shader espera V = 0 en la punta y 1 en la base. pm0006 la trae de -2 a -1 y la llama salía separada de la
  cola; `PokemonFlame3D` mide la fila y la pasa como `flame_uv_row`. Las pruebas de clips no lo veían: mirar siempre las capturas.
- **Llama azul y megas de Z-A (pm0006_51, 2026-12-26):** el grupo `PokemonShaderby` guarda los colores sin brillo (máx. 1).
  `build_pokemon_assets.py` lo detecta: los satura (`SDR_DEPTH`), les da brillo (`SDR_FIRE`) y pone un `core_color` claro del mismo tono. Con
  menos saturación la llama se ve blanca. Las pavesas azules llevan menos energía (`CoolEmberEnergy` en `PokemonFlame3D`).
- **Llama roja de Z-A (pm0006_52, 2026-12-26):** se detecta igual (un canal puede llegar a 1,00002: el umbral es 1,01), pero se satura menos
  (`WARM_SDR_DEPTH` 1,3): con el valor de la azul salía roja plana, sin la base amarilla de HOME.
- **Llama junto a la cara:** `smoke_amount` en su material (0,4 en `fire_a` de pm0006_51; 0,5 en pm0390, pm0391 y pm0392) aclara solo su humo. Se conserva al regenerar.
- **Varias llamas:** un `PokemonFlame3D` por malla. pm0006_51 tiene dos: `fire_a` (las dos de la boca) y `fire_b` (cola). Fuera
  de la Poké Ball alumbra una sola luz, la de `PokemonLight3D`.
- **Humo más o menos denso:** `opacity` en `pokemon_fire_smoke.gdshader`. **Luz:** `LightEnergy` en `PokemonFlame3D`.
- **Pokémon nuevo:** `build_pokemon_assets.py` lo pone en los materiales `fire` (comprobado en los `.blend` de pm0004, pm0005,
  pm0006, pm0390, pm0391 y pm0392). Pendiente: Ponyta (pm0077) usa `FireCore*` y `FireMask*` en varias mallas; hay que añadir ese caso al integrarlo.
- **Pruebas:** `test_pokemon_fire.gd` (headless) y `test_fire_shots.gd` (con ventana, de día y de noche). Mirarlo también en
  el mapa: a esa distancia la llama ocupa unos pocos píxeles.

## Luz de los Pokémon (`visual.light`, 2026-12-25)

**Regla de Andi (2026-12-26, sustituye a la de seguir el horario del mapa):** «Quita la limitación de las luces de los Pokémon que se apagan
con las luces del mundo. Haz que los Pokémon que iluminen su luz esté siempre encendida.» Vale para cualquier Pokémon con esta propiedad, sea
del tipo que sea.

```json
"light": { "emits_light": true, "area_m": 3.5, "strength": "mid-low", "colors": ["yellow", "white"], "is_uniform": false }
```

- `area_m`: radio en el suelo, en metros. Pensado hasta 12.
- **Una sola luz, que sale del Pokémon** (Andi, 2026-12-26: «Debería venir solo del Pokémon seguidor»). Lo más claro es él y se
  apaga poco a poco al alejarse. Si sigue al jugador alcanza más, para alumbrar también por delante: los metros se cuentan desde
  un punto cercano al jugador (`ReachShare`). Descartado: una luz de área junto a Cynthia más un brillo en el Pokémon; se veían
  dos charcos de luz y uno parecía de ella.
- **El jugador no brilla con ella.** Su sprite mira a la cámara: con el Pokémon detrás, el pelo se aclaraba más que el suelo y
  parecía luz propia. `character_sprite_lit.gdshader` reconoce esta luz por su `LightSpecular` (0,23; `SpriteMark` ↔
  `POKEMON_LIGHT_MARK`) y la reduce con `pokemon_light_gain` y `pokemon_light_softness`. Con las demás luces se ve igual que antes
  (`Tools/Characters/test_sprite_light_match.gd`). No usar 0,23 en ninguna otra luz.
- `strength`: `low`, `mid-low`, `medium`, `mid-high` o `high` (también vale `medium-low` y `medium-high`). La energía de cada una está en `Strengths` (`PokemonLight3D.cs`).
- `colors`: el primero es el principal; los demás se mezclan con él. `white`, `yellow`, `orange`, `red`, `pink`, `purple`, `blue`,
  `cyan`, `green` o `"#rrggbb"`. Un nombre desconocido avisa en la consola.
- `is_uniform`: `false` = la luz respira: sube y baja despacio, un 4 % como mucho, y se aviva un poco con los chasquidos (los de su llama
  si tiene). Regla de Andi (2026-12-26): el parpadeo, «muchísimo más leve y sutil», nunca de golpe. La llama sí crepita. `true` = luz fija. Si falta, fija.
- **Código:** `Source/Pokemon/Appearance/PokemonLight3D.cs`, que crea `PokemonView3D`. El foco va encima del
  Pokémon. Sustituye a la luz tenue de `PokemonFlame3D`. No da sombras.
- **Horario:** ninguno. Está encendida siempre que el Pokémon esté fuera de su Poké Ball, también de día y sin luces de mapa; las del
  mapa siguen con su horario. En los menús, `EmitsMapLight = false`. De día, sobre un camino claro, el suelo de debajo se ve más claro (con
  Mega-Charizard Y, de 235, 210, 189 a 255, 232, 207), sin llegar a blanco, y las sombras cercanas se suavizan.
- **Formas y megas:** cada json lleva la suya; una forma con `overrides.visual.light` cambia la de la especie.
- **Calibrar:** `test_light_map.gd` (con ventana) compara las 5 fuerzas en el mapa a las 22, fotografía el parpadeo y las 12:00, 18:30 y 22:00, y
  comprueba que no cambia en los cruces de las 18:00 y las 07:00. Energías actuales: 1,7 / 2,6 / 3,6 / 4,8 / 6,2, con el
  foco a una altura de 0,35 × área (1,5 a 3,2 m) y atenuación 0,8. `test_light_area.gd` (con ventana) compara antes y ahora por metros y con 2, 3,5, 7 y 12 m,
  y mide el pelo del jugador (`--face up` es el peor caso).
- **Pruebas:** `test_pokemon_light.gd` (headless) y `test_follower_map.gd -- --hour 22` (con ventana).

## Distancia del seguidor (2026-12-26)

**Regla de Andi:** «Estoy notando que hay algunos Pokémon que caminan muy por detrás de Cynthia, demasiado alejados. La proporción correcta debería
ser como la línea evolutiva de Squirtle, que está a la distancia correcta y perfecta. ¿Podrías por favor corregir que absolutamente todos los
Pokémon tengan esta proporción sin chocar con Cynthia?»

- **Qué se iguala:** el hueco visible entre el Pokémon y Cynthia, no las casillas. Antes contaba el tamaño entero (alas y cola), y los de cola
  larga iban demasiado lejos. Ahora cuenta solo lo que sobresale por delante, medido en la malla con sus animaciones.
- **Datos:** `Resources/Pokemon/3D/follower_reach.json`, en metros desde el centro: `rest` (en `wait`), `still` (lo más que se estira parado: idle,
  rugido), `move` (caminando o corriendo) y `side` (medio ancho). Lo escribe `measure_follower_reach.gd`. Con clave `_female` si ella es distinta y
  otra acabada en `_flying`, medida con los clips de vuelo, si la especie puede volar (`Docs/seguidor_volador.md`).
- **Cuenta** (`PokemonFollowerReach.cs`): hueco = casillas − medida − 0,35 (Cynthia). En reposo, las menos casillas enteras con hueco ≥ 0,15 y, al
  estirarse, ≥ −0,13. Al andar, las menos medias casillas, una más que en reposo como mínimo, con hueco ≥ 0,85.
- **`walk_min`:** mínimo al andar puesto a mano, para quien tocaría a Cynthia en una esquina. Metagross (3,5: con 3, sus patas la rozaban) y Mega-Staraptor volando (4,5).
- **Al pararse tras una esquina** un Pokémon ancho la tocaba de lado: se queda lo justo más atrás (`ClearOfPlayer`). Y el que llega estirado de
  correr se recoge un poco antes de pararse (`_settlesEarly`).
- **Pokémon nuevo:** `GODOT --headless --path . -s res://Tools/Pokemon/measure_follower_reach.gd` (unos 10 s; `-- --check` solo compara) y
  después `test_follower_contact.gd`. Sin su entrada, se mide por los huesos y avisa en la consola.
- **Casillas (reposo/andar):** línea de Squirtle 1/2, 1/2, 2/3 y 2/3 (sin cambios); Mega-Charizard X y Y, Mega-Garchomp, Mega-Garchomp Z y Mega-Mewtwo X 2/3; Mega-Venusaur y
  Milotic 2/3,5; Metagross 2/3,5; Mega-Staraptor y Mega-Dragonite 3/4; Giratina 4/5.
- **Lo que queda:** al pararse justo en una esquina, Metagross y Spiritomb la rozan 12 y 5 fotogramas. Si Cynthia da la vuelta con la tecla
  mantenida, pasa a través del Pokémon, que la espera quieto (§Posición y mirada del seguidor).

## Posición y mirada del seguidor (2026-12-29)

**Reglas de Andi**, para todos los Pokémon, en tierra y volando:

1. «Si el personaje se acerca, 1 o 2 pasos y queda cerca o encima del Pokémon seguidor, entonces, cuando pase un segundo, el Pokémon debe arreglar su
   posición para alejarse a la distancia adecuada en la que debe estar.»
2. «Cuando el personaje empieza a caminar hacia la dirección opuesta del Pokémon, en vez de que el Pokémon empiece a caminar en la dirección opuesta,
   debería esperar un segundo. Si Cynthia se detiene, debe arreglar su posición, si no se detiene es porque empezó a caminar en esa dirección y debe
   seguirla hacia esa nueva posición.»
3. «El Pokémon siempre debe mirar a la posición en la que va caminando, esos dos comportamientos deben estar en sintonía.»

Código: `Source/Pokemon/Overworld/PokemonFollower3D.Position.cs`. Por validar por Andi.

- **Apartarse.** Cynthia quieta y el Pokémon a menos de su reposo (con 0,35 m de margen): al segundo (`RepositionSeconds`) camina hasta su distancia por
  el lado en el que ya está; si ella está justo encima, hacia su espalda. Al llegar se gira hacia ella. Si ahí no cabe, prueba en diagonal y a los lados,
  sin cruzar por encima de ella. Si no cabe en ninguno y la toca, vuelve a la Poké Ball y sale donde quepa; si no la toca, se queda.
- **La cuenta** empieza de cero con cada paso. Un toque de giro no la cambia. Con el control bloqueado (menú, diálogo, pregunta de volar) o rugiendo, se para.
- **Media vuelta.** Si un paso deshace el camino que aún le queda, espera quieto 1 s (`TurnBackSeconds`) y, si ella sigue viniendo hacia él, hasta que lo
  pase. Entonces olvida el camino viejo y la sigue por el más corto. Vale también si vuelve en U por el carril de al lado. Una esquina normal no cuenta.
- **Revisión** (`ReviewSeconds`, 1 s): si el camino le hace dar un rodeo y hay uno libre más corto, lo cambia.
- **Mirada.** Sale de la curva que recorre: dobla las esquinas en arco (media casilla antes y después). Si el arco no cabe por las colisiones, o si tiene que
  dar media vuelta, gira parado y luego avanza. Nunca se mueve a más de 25° de donde mira. El clip `turn_*` acompaña, pero no decide el giro.
- **Excepciones:** esperando en un desnivel manda `saltar_desniveles.md`. Durante la pregunta de volar, el despegue y el aterrizaje no se mueve; al terminar empieza la
  cuenta de cero y, si está demasiado cerca para su modo nuevo, se aparta al segundo.
- **El fallo que vio Andi:** al doblar dos esquinas seguidas, el segundo giro se daba por hecho si casi miraba ya hacia allí, pero el primero seguía en marcha y
  lo dejaba mirando de lado hasta la esquina siguiente. Además, cada giro duraba 0,45 s con el Pokémon ya avanzando por el tramo nuevo.
- **Prueba:** `GODOT --headless --fixed-fps 60 --path . -s res://Tools/Pokemon/test_follower_position.gd` (`-- --only pm0445_flying`; por partes, `--part 0/8`, que en cuartos roza el tope de 3600 s simulados; `--zones` cruza de Hojaverde a Ruta 201 en el mapa).
  Compara en cada fotograma la mirada con el desplazamiento real. Al darse la vuelta pegado a una pared, su caja puede rozarla lo que dura el giro (0,4 s).

## Descanso y sueño del seguidor (2026-12-28)

Pedido por Andi. Código: `Source/Pokemon/Overworld/PokemonFollower3D.Rest.cs`.

- **Cuenta:** segundos desde que el jugador cambió de casilla (o desde que el Pokémon salió de la Poké Ball). El tiempo con un menú abierto suma.
  Girar en el sitio y hablarle no cuentan como movimiento.
- **Cada 15 s** (`IdleEverySeconds`): `idle_1` o `idle_2`, al azar entre los que tenga.
- **A los 2 min** (`SleepAfterSeconds`): `sleep`, start y luego loop sin fin, en lugar del idle.
- **Al andar el jugador:** el end de `sleep`, acelerado para durar como mucho 0,6 s (`WakeUpSeconds`), sin moverse del sitio; después lo alcanza.
- **Enter o F con él dormido:** se levanta, ruge y la cuenta empieza de cero.
- **Roles en `null`:** se saltan. Las megas no tienen ninguno y se quedan en `wait`; Togetic, Roselia, Budew, Roserade y Togekiss solo duermen.
- **Spiritomb (pm0442):** al despertar, el cuerpo se estiraba hasta 82 m (huesos con «Inherit Scale: None»). Corregido en la copia del proyecto; si
  se vuelve a copiar `pm0442.glb` de `exported/`, repetir `fix_scaled_chain.py … "*" waist` e importar.
- **Fuego:** la llama de Chimchar se apaga dormido, por su propia animación, pero siguen el humo y la luz.
- **Prueba:** `GODOT --headless --fixed-fps 60 --path . -s res://Tools/Pokemon/test_follower_rest.gd` (y con `-- --map`, el menú abierto en el mapa).
  Con un Pokémon nuevo, mirar también en imagen `sleep` entero, sobre todo el end.

## Color fiel al PNG (2026-12-26)

**Regla de Andi:** con cualquier luz o sombra, el modelo conserva el color de su PNG de HOME, sin dejar de reflejar la luz.

**Causa del aspecto lavado:** la luz ambiente del cielo de Sky3D. A las 12 aporta (1,2 · 1,5 · 2,3) desde arriba, más que el sol y con el doble de
azul que de rojo. Además, las texturas de muchas especies son más pálidas que su PNG, y el tonemap ACES del mapa apaga los colores.

- **Shader** (`pokemon_layered.gdshader`, grupo `color_fidelity`): acerca el color de la textura al PNG en OKLab, limita el ambiente
  (`ambient_limit`, `ambient_tint`, `sky_reflection`) y pone un tope suave al total (`light_limit`). `light_tint` = cuánto tiñen sol, faroles y
  llamas. Los blancos, grises y negros no se saturan (`neutral_chroma`). Los metales siguen reflejando el cielo.
- **`Resources/Pokemon/3D/color_fit.json`:** ajuste por especie y variante (`pm0006`, `pm0006_shiny`), hasta 3 tonos: `hue` (tono de la textura,
  grados OKLab), `turn` (giro), `chroma` y `light` (multiplicadores). Sin entrada vale `color_saturation` (1,3).
- **C#:** `PokemonColorFit` (lo crean solos `PokemonView3D` y `Pokemon3D`) pasa al shader ese ajuste y la luz ambiente de su propio mundo, así que
  vale para mapa, submenú y combate. La mide `Source/World/Environment/AmbientLightProbe.cs`; no cambia el entorno.
- **Luz del cielo sin tirones:** leer el cielo para el fotograma hasta que la GPU termina, y con el día del mapa a 15 minutos reales tocaba cada 2 s.
  Por eso sale de una tabla por altura del sol, `Resources/Materials/3D/Shared/sky_ambient.json` (una entrada por escena), y pasa de un valor a otro
  en 1 s. **Si se cambia el cielo de Sky3D (o se añade clima), hay que rehacerla:** `GODOT --path . -s res://Tools/Pokemon/bake_sky_ambient.gd`
  (con `-- --check` solo la compara; las nubes la apartan un 3-4 % de mediana). Un cielo sin tabla se sigue leyendo de la GPU.
  OpenGL tiene sus tablas en el mismo archivo: después de rehacer esta, `Tools/Graphics/bake_opengl_sky.gd` (`Docs/menu_overworld.md`).
  Prueba de tirones: `Tools/Pokemon/test_color_hitches.gd` (60 s caminando; `--jump` salta 6 horas).
- **Pokémon nuevo:** hereda todo. Para su ajuste propio hace falta su PNG en `Tools/Pokemon/_reference/home/`; repetir 3 veces los dos primeros pasos:
  1. `GODOT --path . -s res://Tools/Pokemon/test_pokemon_color.gd -- --out C:/tmp/color --only pmXXXX`
  2. `python Tools/Pokemon/fit_pokemon_color.py C:/tmp/color pmXXXX,pmXXXX_shiny`
  3. `python Tools/Pokemon/measure_pokemon_color.py C:/tmp/color --all` (antes > ahora | HOME). Mirar siempre las fotos.
- **Retocar una especie a mano:** cambiar su entrada y añadir `"manual": true`; el script ya no la toca. También se puede poner un parámetro
  de `color_fidelity` en un `.tres`: `build_pokemon_assets.py` lo conserva.
- **En el mapa:** `--mode map [--lights mediodia,sombra,tarde,farol,noche]`. **Coste:** `--mode cost` (unos 0,05 ms con el modelo llenando la pantalla).
- **Megas:** su PNG de HOME tiene id propio (pm0003_51 = 10033, pm0006_51 = 10034, pm0006_52 = 10035, pm0009_51 = 10036, pm0445_51 = 10058, pm0445_52 = 10309, pm0398_51 = 10308; shiny en `shiny_<id>.png`). Una mega nueva se añade a
  `home_path` de `measure_pokemon_color.py`; sin eso se compara con el PNG de la forma normal.
- **Cuando el ajuste no basta:** los tonos actúan en un margen de unos 20° y no tocan los grises. Si dos zonas tienen el mismo tono, o si un
  negro sale lavado, se corrige el color de la capa en `import_hints.json` (sRGB 0-1; el generador lo aplica y lo conserva):
  `"layer_colors": {"body_a": {"1": [0.235, 0.25, 0.27]}}`. Solo cambia el normal; el shiny va en su paleta. En las megas, cuya paleta se escribe desde
  los `_rare`, el shiny se corrige con `"layer_colors_shiny"`, mismo formato (pm0009_51, iris).
  Usado en pm0006_51 (cuerpo negro) y pm0003_51 (hojas de abajo).
- **Puntos blancos en el borde de un metal, o su filo quemado en blanco:** `pad` y `roughen` de `retouch_normal.py`. Usado en pm0395.
- **Manchas pequeñas o máscara del ojo distintas de HOME:** `retouch_normal.py` (`spots` y `eye_mask`; se añade la especie a `SPECIES`). Usado en pm0008 y pm0009. El cerco del ojo, con `ring` (pm0491).
- **Ojo con otro diseño que el de HOME** (modelos de Z-A): `eye_disc` de la misma herramienta dibuja la máscara de cero. Usado en pm0445_51 y pm0445_52.
- **Blancos teñidos:** la misma herramienta, con `whiten` (los tonos no sirven: no tocan los grises). Usado en pm0009.
- **Pupila gris por el reflejo:** `"roughness": {"l_eye": 1.0, "r_eye": 1.0}` en `import_hints.json` (ojo mate). Usado en pm0009.
- **Cuerpo pálido de tarde y de noche:** los modelos de Z-A con la máscara de brillo casi blanca (`*_spe_msk.png`) reflejan 4 veces lo normal.
  `"specular": {"<material>": 0.5}` en `import_hints.json` lo baja, y `"roughness"` lo abre. Usado en pm0445_52 (alas).
- **Una zona del shiny que sale de la textura y no de una capa:** `"albedo_shiny": {"<material>": "<png>"}` en `import_hints.json` pone otra textura solo
  en la paleta shiny. El PNG lo crea `repaint` de `retouch_normal.py`. Usado en pm0445_51 (encías y lengua).
- **Bordes de color borrosos o con flecos:** importar la máscara `*_lym.png` con `compress/high_quality=true` (BPTC). Usado en pm0445_52.
- **Línea de otro color en el centro del lomo visto de lejos:** era el pliegue de la UV reflejada; el shader deja un píxel de margen (2026-12-26, para todos).
- **Ajustados a mano:** los que llevan `"manual": true` en `color_fit.json`: pm0001, pm0006 (alas), pm0006_51 (alas y barriga), pm0006_52 (barriga; su
  shiny, piel), pm0003_51_shiny
  (cuerpo y hojas), pm0445_51 y su shiny (los tres tonos), pm0445_52 y su shiny (rojo o rosa, y amarillo), pm0350_shiny, pm0376_shiny y pm0407_shiny.
- **Diferencias que quedan:** la cruz de pm0376_shiny es algo más amarilla que en HOME, y las hojas de abajo de pm0003_51_shiny, más claras.

## Líneas de otro color vistas de lejos (2026-12-28)

**Causa:** de lejos se leen los mipmaps de la máscara `*_lym.png`, que son la textura reducida, y ahí se mezclan zonas que en la textura están
juntas aunque en el cuerpo no lo estén. En pm0445_52, el relleno rojo y blanco de los dientes está pegado a la isla UV de la cola. Además, en las caras
casi de canto la máscara se leía sin filtro anisótropo y mezclaba todavía más. De cerca no se ve.

- **Shader, para todos** (`pokemon_layered.gdshader`): máscara con filtro anisótropo y `limit_stretch()`, que limita a 2 el estiramiento de la huella con la
  que se leen albedo y máscara (`textureGrad`). Si un Pokémon nuevo sale con dientes de sierra en los bordes de color, probar 4.0 en vez de 2.0.
- **Relleno de la máscara, por especie:** `trim` en `SPECIES` de `retouch_normal.py`. Dentro de `box` (píxeles) deja solo lo que usan las mallas de
  `mesh`, con 1 px de margen, y pone el resto de `fill`, el color de alrededor. Parte del PNG de la raíz de la especie y escribe en `textures/`;
  `build_pokemon_assets.py` lo repite solo. Usado en pm0445_52 (dientes).
- **Costura en el borde de la textura:** `uv_inside` en `import_hints.json` (§Dragonair).
- **Cómo encontrarlo:** abrir la máscara y buscar manchas grandes de un color pegadas a una isla de otro, sobre todo si la malla que las usa es pequeña
  (dientes, lengua, uñas). Comprobar con la UV del `.glb` que ninguna otra malla usa lo que se recorta, e importar.
- **Comprobarlo:** `GODOT --path . -s res://Tools/Pokemon/test_color_lines.gd -- --out <carpeta> --only pmXXXX` (con ventana): cada foto va con una referencia
  a 4 veces la resolución. `--mode map` lo mira con la cámara del juego y `--mode fps` mide el coste. Para comparar dos carpetas:
  `python Tools/Pokemon/measure_color_lines.py <antes> <después>`.
- **Medido:** píxeles fuera de color por foto en pm0445_52, de 257 a 145 (shiny, de 191 a 88); parpadeo, de 8,2 a 6,4. En los otros 9 Pokémon mirados,
  igual o mejor. En el visor, el color mediano de las 66 variantes cambia 1 nivel de 255 como mucho. Sin coste de GPU apreciable.

## Herramientas

- Añadir un Pokémon (la escena, el script, los materiales y el `data.json` los crea el generador):
  1. Exportar el `.glb` desde Blender y copiarlo a `Resources/Pokemon/3D/pmXXXX/`.
  2. Abrir Godot (o `Godot --headless --path . --import`) para que cree su `.glb.import`.
  3. `blender -b <ruta>\pmXXXX.blend --python Tools/Pokemon/extract_blender_materials.py -- C:/tmp/pkm/pmXXXX`
  4. `python Tools/Pokemon/build_pokemon_assets.py C:/tmp/pkm` (procesa todo lo que haya en `C:/tmp/pkm`).
  5. Volver a Godot (reimporta el glb) y comprobar `pmXXXX.tscn`, o capturar:
     `Godot --path . -s res://Tools/Pokemon/capture_pokemon.gd -- <carpeta> pmXXXX`.
  Una mega se hace igual con su id completo: glb en `3D/pm0003/pm0003_51/` y extracción en `C:/tmp/pkm/pm0003_51`.
  Sus `.blend` traen una pista NLA por acción sin silenciar: silenciarlas al exportar y dejarlas como estaban después.
  Las megas de Z-A no traen reposo normal, idle, dormir, comer ni caricias: `wait` usa `battlewait01_loop` y esos roles van a `null`.
  Reescribe materiales e `.import`; no toca escenas, paletas ni `data.json` existentes. Si el `.blend` usa un
  grupo de nodos distinto de `ScVi*`, `PokemonShaderby*` o `mirrorTexture`, el material no se genera: hay que añadir ese caso.
- Capturas: `Godot --path . -s res://Tools/Pokemon/capture_pokemon.gd -- <carpeta> [pmXXXX] ["x,y,z;…"]` (ventana, no
  headless; con id hace 8 vistas y primeros planos de los puntos dados).
- Referencia de Blender: `blender -b pmXXXX.blend --python Tools/Pokemon/render_blender_reference.py -- <carpeta>`
  (EEVEE: arriba, 3/4, ojos de frente y primer plano de cada material de ojo; solo mallas visibles).

## Mega-Charizard X (pm0006_51, 2026-12-26)

- Forma 51 de `pm0006.json`; carpeta `3D/pm0006/pm0006_51/`. Mallas: cuerpo, ojos, lengua, `fire_a` y `fire_b`. Shiny de los materiales `_rare`.
- 78 clips: 40 en tierra (`00xxx`, los que usan los roles) y 38 volando (`20xxx`, `Docs/seguidor_volador.md`). Sin clips de dormir, comer ni reposo largo.
- Caminar 0,81 m/s y correr 5,0 m/s. A 2 casillas en reposo y 3 caminando; caja 2,20 × 1,32 × 2,59 m. No cabe entre el laboratorio y el Centro
  Pokémon: vuelve a su Poké Ball.
- Pruebas: `test_follower_mega_charizard_x.gd`. Capturas: `Tools/Pokemon/_shots/megax/`.
- `charizardite-x` está en la ficha y en la partida, y también en `utils/items.json`.

## Mega-Charizard Y (pm0006_52, 2026-12-26)

- Forma 52 de `pm0006.json`; carpeta `3D/pm0006/pm0006_52/`. Tres mallas; una sola llama, en la cola. Shiny de los materiales `_rare`.
- 78 clips. Caminar 1,20 m/s y correr 7,20 m/s. A 2 casillas en reposo y 3 caminando; caja 2,73 × 1,50 × 3,8 m. Cabe en el 77 % de los pasos
  del pueblo (Mega-Charizard X, 85 %). No cabe entre el laboratorio y el Centro Pokémon: vuelve a su Poké Ball.
- Color: la barriga comparte tono con la piel y salía beige; lleva un tercer tono a mano, igual que la piel del shiny. Diferencias que quedan:
  barriga algo menos saturada que en HOME; en el shiny, piel algo más clara e iris algo más rosado.
- Pruebas: `test_follower_mega_charizard_y.gd`. Capturas: `Tools/Pokemon/_shots/megay/`.
- `charizardite-y` está en la ficha y en la partida, y también en `utils/items.json`.

## Squirtle (pm0007, 2026-12-26)

- Nodos sueltos con `*_ao.png`, como pm0001. Mallas: cuerpo, ojos y caparazón. Sin fuego ni luz propia.
- 86 clips: 52 en tierra (`00xxx`, los que usan los roles) y 34 nadando (`10xxx`, sin usar: caminar 0,89 m/s y correr 2,96 m/s).
- **No usar `wildbool02_start` ni `wildbool02_loop`:** estiran las piernas. Viene así en el `.blend` (huesos `*_foot_index` desplazados), no es de la exportación.
- Ojos: el `.blend` trae el iris rosa y la pupila gris. Iris rojo y pupila negra de HOME en `layer_colors` de `import_hints.json`.
- Shiny: `retouch_shiny.py --species pm0007` siempre después de `make_shiny_textures.py` (caparazón verde, iris rosa; la boca no cambia).
  Sus dos texturas shiny se importan en BPTC (`compress/high_quality=true`): con S3TC la piel pálida salía a manchas.
- Color: el caparazón lleva un tercer tono a mano, normal y shiny. `test_pokemon_color.gd` lo mira de frente y no lo ve: mirar la espalda.
- Caminar 0,49 m/s y correr 2,90 m/s. A 1 casilla en reposo y 2 caminando; caja 0,31 × 0,30 × 0,43 m; cabe en el 100 % de los pasos del pueblo.
  Al caminar las patas resbalan un poco, como en Charmander: el clip se acelera como mucho ×3 y haría falta ×7. Corriendo, no.
- Pruebas: `test_follower_squirtle.gd`. Capturas: `Tools/Pokemon/_shots/squirtle/`.

## Wartortle (pm0008, 2026-12-26)

- Mismos nodos y materiales que Squirtle (`*_ao.png`; los ojos no traen `*_msk.png`). Mallas: cuerpo, ojos y caparazón. Sin fuego ni luz propia.
- 83 clips: 49 en tierra (`00xxx`, los que usan los roles) y 34 nadando (`10xxx`, sin usar). Ninguno deforma el modelo.
- Ojos: iris castaño y pupila negra de HOME en `layer_colors` de `import_hints.json`. El iris está puesto más apagado que en HOME porque el tono del
  caparazón de `color_fit.json` también lo mueve: si se cambia ese tono, hay que recalcular el iris (y `P8_IRIS` en `retouch_shiny.py`).
- Shiny: `retouch_shiny.py --species pm0008` siempre después de `make_shiny_textures.py` (piel lila, orejas y cola menta, barriga naranja, caparazón
  verde, iris castaño oscuro). Texturas shiny en BPTC y con mipmaps.
- Color: el caparazón lleva un tercer tono a mano, normal y shiny; mirar la espalda.
- Cara como en HOME: `python Tools/Pokemon/retouch_normal.py --species pm0008` y luego importar. Arregla dos cosas que trae mal el `.blend`:
  la máscara del ojo (tapaba de negro la mitad de arriba del iris; vale para normal y shiny) y las mejillas del normal (salían violetas porque
  comparten tono con la piel). `build_pokemon_assets.py` ya lo ejecuta al regenerar. Parte de los PNG que Godot saca del `.glb`, así que se puede
  repetir. **Repetirlo si se cambia `pm0008` en `color_fit.json`:** el color de las mejillas se calcula con ese ajuste. El shiny lee la textura
  original del `.glb`, no la retocada.
- Caminar 0,79 m/s y correr 2,93 m/s. A 1 casilla en reposo y 2 caminando; caja 0,68 × 0,69 × 0,90 m; cabe en el 100 % de los pasos del pueblo.
  Al caminar las patas resbalan un poco, menos que en Squirtle.
- Pruebas: `test_follower_wartortle.gd`. Capturas: `Tools/Pokemon/_shots/wartortle/`.

## Blastoise (pm0009, 2026-12-26)

- Mallas: cuerpo, ojos, caparazón con cañones y `jet`. **`jet` es el chorro de agua de los cañones:** es la única que usa el material `body_c` y está
  oculta en `import_hints.json`. Ningún clip la enseña; servirá para los ataques de agua. Sin fuego ni luz propia.
- 80 clips: 52 en tierra (`00xxx`) y 28 nadando (`10xxx`, sin usar). `10030_walk01_loop` y `10100_run01_loop` estiran las patas (×2,1) ya en el
  `.blend`: mirarlos antes de usarlos en el agua.
- Ojos como en HOME (casi negros, iris castaño abajo; verde en el shiny): `eye_mask` de `retouch_normal.py`. En su máscara el iris es el canal 2 y lo
  oscuro, el 1, al revés que en pm0008. Además, `layer_colors` y ojo mate (`roughness`).
- Borde del caparazón y cañones: el `.blend` los trae lavanda; `whiten` los deja blancos y grises.
- Shiny: `retouch_shiny.py --species pm0009` siempre después de `make_shiny_textures.py`, y luego importar (piel lila, caparazón verde, borde de las
  compuertas castaño claro). Texturas en BPTC.
- Color: tonos de barriga y caparazón a mano, normal y shiny. Quedan la barriga algo menos saturada y los cañones algo más grises que en HOME.
- Caminar 0,81 m/s y correr 2,22 m/s. A 2 casillas en reposo y 3 caminando; caja 1,25 × 1,02 × 1,36 m; cabe en el 95 % de los pasos del pueblo.
  Entra justo en el paso de 1,3 m junto al Centro Pokémon: si da la vuelta en el fondo, las esquinas de su caja rozan la pared unas décimas de segundo
  (`test_follower_map.gd` lo cuenta como «fotogramas dentro de algo») y vuelve a la Poké Ball.
- Pruebas: `test_follower_blastoise.gd`. Capturas: `Tools/Pokemon/_shots/blastoise/`.

## Mega-Blastoise (pm0009_51, 2026-12-26)

- 87 clips: 44 en tierra (`00xxx`) y 43 nadando (`10xxx`, sin usar). Sin fuego ni luz propia. Los cañones no se meten en el caparazón en ningún clip.
- **Mallas ocultas:** `closed`, `left_armclosed` y `right_armclosed`, las tapas del caparazón y los brazos sin cañón. En el `.blend` están visibles a la vez
  que los cañones y tapan la abertura negra que se ve en HOME. `build_pokemon_assets.py` deja `hidden_meshes` vacío en esta mega: si se vuelve a
  ejecutar, hay que ponerlas otra vez en `import_hints.json`.
- **Reimportar tras tocar solo `import_hints.json`:** Godot compara el md5 del `.glb`, así que cambiarle la fecha no basta; hay que borrar
  `.godot/imported/pm0009_51.glb-*.md5` y ejecutar `--import`.
- Color: caparazón a mano (tercer tono); iris y negros con `layer_colors`; iris shiny con `layer_colors_shiny`.
- **Línea clara en medio de la boca:** la textura es media cara reflejada y el filtrado mezclaba el borde opuesto en el pliegue. Corregido en
  `pokemon_layered.gdshader` (`remap_uv`) para todos los que usan `uv_pingpong_u`; en los demás cambian unos pocos píxeles.
- Quedan: la boca del shiny, más roja que en HOME (comparte color con la normal y sus 3 tonos ya están usados); la cinta negra del cañón, algo más
  clara; y el ojo, sin la línea oscura del párpado de abajo.
- Caminar 0,75 m/s y correr 3,13 m/s. A 2 casillas en reposo y 3 caminando; caja 2,01 × 1,50 × 1,82 m; cabe en el 87 % de los pasos del pueblo. No cabe en el
  paso junto al Centro Pokémon: vuelve a la Poké Ball y sale después.
- Pruebas: `test_follower_mega_blastoise.gd`. Capturas: `Tools/Pokemon/_shots/megablastoise/`.

## Mega-Garchomp (pm0445_51, 2026-12-26)

- Forma 51 de `pm0445.json`; carpeta `3D/pm0445/pm0445_51/`. Mallas: cuerpo y ojos, sin ninguna oculta. Shiny de los materiales `_rare`. Sin fuego
  ni luz propia.
- 77 clips: 39 en tierra (`00xxx`, los que usan los roles) y 38 en el aire (`20xxx`, sin usar). Ninguno de los de tierra deforma ni hunde el modelo.
- **Ojos:** el modelo de Z-A los trae amarillos enteros, con la pupila inclinada. En HOME el iris es un disco junto al hocico, sobre fondo oscuro:
  `eye_disc` de `retouch_normal.py` más `layer_colors` y `layer_colors_shiny`. `build_pokemon_assets.py` lo repite al regenerar.
- Color: los tres tonos a mano, normal y shiny (cuerpo, rojo o rosa, y amarillo). Quedan el amarillo del shiny algo más pálido que en HOME y el del
  normal algo más claro. No se recrean la sombra teñida ni la luz de borde.
- Caminar 1,60 m/s y correr 7,00 m/s. A 2 casillas en reposo y 3 caminando; caja 1,59 × 1,50 × 2,09 m; cabe en el 91 % de los pasos del pueblo. No
  cabe en el paso junto al Centro Pokémon: vuelve a la Poké Ball y sale después.
- Encías y lengua del shiny: salían naranjas entre los dientes; ahora son rosas como el resto (`albedo_shiny`, 2026-12-26).
- Pruebas: `test_follower_mega_garchomp.gd`. Capturas: `Tools/Pokemon/_shots/megagarchomp/`.
- `garchompite` está en la ficha y en la partida, y también en `utils/items.json`.

## Mega-Garchomp Z (pm0445_52, 2026-12-26)

- Forma 52 de `pm0445.json`; carpeta `3D/pm0445/pm0445_52/`. 4 mallas y 5 materiales. Shiny de los materiales `_rare`. Sin fuego ni luz propia.
- 39 clips, solo los que flota (`20xxx`): no pisa el suelo nunca. Ninguno deforma el modelo.
- **Altura:** `ground_offset` 0,42 en `species/pm0445_52.json`. Con 0, la punta de la cola se hundía 0,42 m al rugir y el pie 4 cm en reposo.
- Caminar 4,0 m/s y correr 12,15 m/s. Con Cynthia corriendo, el clip de correr va a 0,5× (el mínimo): es un planeo casi quieto y no parece cámara
  lenta.
- **Ojos:** `eye_disc` de `retouch_normal.py` (disco amarillo con la pupila centrada sobre fondo negro), como en HOME.
- **Color:** cuerpo y blancos en `layer_colors`; rojo o rosa y amarillo a mano en `color_fit.json`; brillo a la mitad y cuerpo más mate para que las
  alas no salgan pálidas de tarde y de noche.
- **Diferencias que quedan:** los blancos, algo más oscuros que en HOME; el rojo y el rosa, más vivos a la luz. No se recrean el contorno ni la luz de borde.
- **Líneas rosas en la espalda baja (corregido el 2026-12-28, aviso de Andi):** en la cadera y la cola, de lejos. Causa y arreglo en §Líneas de
  otro color. Queda una raya gris muy tenue en la unión de la cadera con la cola y, según la postura, algún píxel suelto rosado.
- A 2 casillas en reposo y 3 andando; caja 3,75 × 1,50 × 2,42 m; cabe en el 78 % de los pasos del pueblo. En el paso entre el laboratorio y el
  Centro Pokémon vuelve a la Poké Ball y sale después.
- Pruebas: `test_follower_mega_garchomp_z.gd`. Capturas: `Tools/Pokemon/_shots/megagarchompz/`.

## Darkrai (pm0491, 2026-12-27)

- 3 mallas y 3 materiales (`body_a`, `body_b`, `l_eye`), sin ninguna oculta. Sin fuego ni luz propia. 42 clips.
- **Huesos con «Inherit Scale: None»:** el `.glb` exportado deformaba el modelo hasta 1,44 m (`attack02`). `fix_scaled_chain.py` se pasa 4 veces, cada una
  sobre el resultado de la anterior: `hair_ head`, `left_feeler left_shoulder`, `right_feeler right_shoulder` y `tail_ hips`. Después, 39 clips salen
  exactos frente a Blender; quedan `refresh01` (4,7 cm), `defaultidle02` (4,2 cm) y `attack01` (3,1 cm), en unos pocos fotogramas.
- **Altura:** `ground_offset` 0,28 en `species/pm0491.json`: flota y no se hunde en reposo, al andar, al correr ni al rugir. Siguen metiéndose en el suelo
  `sleep` (unos 9 cm) y `damage02` (unos 26 cm).
- **Ojo:** iris azul (verde en el shiny) y pupila blanca con `layer_colors` de `import_hints.json`; el cerco negro lo pinta `ring` de
  `retouch_normal.py` sobre `body_b`. `build_pokemon_assets.py` lo repite al regenerar.
- **Shiny:** `retouch_shiny.py --species pm0491` siempre después de `make_shiny_textures.py`, y luego importar. Pinta por zonas: cuerpo morado, collar rosa y pelo
  blanco cálido, como en HOME. Texturas en BPTC.
- **Color:** un tono a mano en el normal (collar) y dos en el shiny (cuerpo y collar). Las puntas del humo, la falda y la cola venían malvas en la textura;
  `whiten` de `retouch_normal.py` las deja del gris del cuerpo, como en HOME (solo el normal).
- **Diferencias que quedan:** el cuerpo normal, algo más cálido que en HOME; el pelo, algo más blanco; el
  cerco del ojo, menos negro. De noche, bajo una farola, el morado y el rosa del shiny se van hacia el rojo.
- A 1 casilla en reposo y 2 andando; caja 1,99 × 1,42 × 1,27 m; cabe en el 91 % de los pasos del pueblo. En el paso entre el laboratorio y el Centro
  Pokémon vuelve a la Poké Ball y sale después.
- Pruebas: `test_follower_darkrai.gd`. Capturas: `Tools/Pokemon/_shots/darkrai/`.

## Mega-Darkrai (pm0491_51, 2026-12-27)

- Forma 51 de `pm0491`, archivos en `pm0491/pm0491_51/`. 44 clips a 60 fps. Sin fuego ni luz propia. No trae reposo tranquilo, dormir ni comer: en reposo
  usa `battlewait01_loop`.
- **Mallas:** se ven 6 de 9. `foot_b` (cola cerrada), `neck_b` y `neck_c` (interior rojo) están ocultas en `import_hints.json`, porque HOME no las enseña: el rojo
  solo tiene sentido con el cuello cerrado de `rangeattack02_*` y `megaappeal01`. Esos dos ataques salen sin rojo; para verlo habría que cambiar de malla
  por animación, que aún no existe.
- **Huesos con «Inherit Scale: None»:** `fix_scaled_chain.py` se pasa 5 veces, cada una sobre el resultado de la anterior: `hair head`, `arm_0 spine`,
  `horn spine`, `leg_0 tail_02` y `skirt_ root_skirt`. Después, 40 clips salen como en Blender (menos de 2 mm); `rangeattack02_start/loop/end` y `megaappeal01`
  difieren hasta 7,5 cm en un hueso de la falda.
- **Ficha:** `ground_offset` 0,1 y velocidades medidas de los clips, 1,0 m/s andando y 4,0 corriendo. Siguen metiéndose en el suelo `attack01` (unos 43 cm),
  `down01_loop` (unos 6 cm) y `land02` (unos 5 cm).
- **Color:** `layer_colors` y `layer_colors_shiny` de `import_hints.json`, medidos zona a zona con HOME (cuerpo, collar, marcas y melena). Los colores del shiny
  parten de los materiales `_rare`; no lleva texturas shiny. En `color_fit.json` solo está el shiny: el normal es gris y no tiene tono que ajustar.
- A 2 casillas en reposo y 3 andando; caja 3,21 × 1,50 × 3,11 m. En el paso entre el laboratorio y el Centro Pokémon vuelve a la Poké Ball y sale después.
- Pruebas: `test_follower_mega_darkrai.gd`. Capturas: `Tools/Pokemon/_shots/megadarkrai/`.

## Turtwig (pm0387, 2026-12-28)

- Un esqueleto, dos mallas (cuerpo y ojos) y tres materiales (`body_00`, `l_eye`, `r_eye`), todo visible. Sin fuego ni luz propia. 45 clips a 60 fps, todos con
  rol en la ficha. No trae espera de combate: `wait_battle` es `null`.
- **Huesos con «Inherit Scale: None»:** `fix_scaled_chain.py` se pasa 4 veces, cada una sobre el resultado de la anterior: `arm_0 spine_02`, `hand spine_02`,
  `leg_0 hips` y `foot hips`. Sin eso `roar01` se desviaba 14 mm; después, los 45 clips salen como en Blender (menos de 0,5 mm). `exported/pm0387.glb` queda
  sin corregir: si se vuelve a copiar, hay que repetirlo.
- **Nombres de clips:** en los dos `.glb` llevan el sufijo `.gfbanm`. Sin él, Godot quita el `_loop` final y la ficha no los encuentra.
- **Ojos:** pupila negra y ojo mate en `import_hints.json`; el borde oscuro del ojo (`eye_rim`) y el marco negro del caparazón (`blacken`) los pone
  `retouch_normal.py --species pm0387`, que `build_pokemon_assets.py` ya ejecuta al regenerar.
- **Shiny:** `retouch_shiny.py --species pm0387` siempre después de `make_shiny_textures.py`, y luego importar (marco oscuro, tierra dorada, boca rosa). Color, ojo y
  shiny en BPTC.
- **Color:** tres tonos en `color_fit.json`, normal y shiny; el tercero, a mano. Diferencias que quedan con HOME: hojas algo más claras, amarillo algo más
  saturado, marco del caparazón gris muy oscuro bajo la luz en vez de negro puro, y borde del ojo de ancho algo irregular.
- Caminar 0,50 m/s y correr 3,00 m/s, medidos en los clips. A 1 casilla en reposo y 2 caminando; caja 0,20 × 0,30 × 0,37 m; cabe en el 100 % de los pasos del pueblo.
- Ficha: `ev_yield` corregido a 1 de ataque (tenía 1 de ataque especial). Sus movimientos aún no están en `utils/moves.json`.
- Pruebas: `test_follower_turtwig.gd`. Capturas: `Tools/Pokemon/_shots/turtwig/`.

## Grotle (pm0388, 2026-12-28)

- Un esqueleto, tres mallas (cuerpo, ojos y arbustos) y cuatro materiales (`body_a`, `body_b` = arbustos, `l_eye`, `r_eye`), todo visible. Sin fuego ni luz
  propia. 43 clips a 60 fps; no trae descanso, así que `rest` es `null`. Sí trae espera de combate (`battlewait01_loop`).
- **Huesos con «Inherit Scale: None»:** `fix_scaled_chain.py` dos veces, `arm_0 spine_02` y `hand spine_02`. Solo `damage02` se desviaba (3,9 mm en la mano
  derecha); después, los 43 clips quedan a menos de 0,1 mm de Blender. `exported/pm0388.glb` queda sin corregir: si se vuelve a copiar, hay que repetirlo.
- **Color por zonas:** tiene cuatro zonas de color y `color_fit.json` solo admite tres tonos. Por eso el color va en la textura: `pm0388_paint()` de
  `retouch_shiny.py` pinta caparazón, amarillo, tierra, piel, hojas, uñas y lengua con el color de HOME ya corregido por la luz (`P388_NORMAL`, `P388_SHINY`),
  y conserva el sombreado. El normal lo aplica `retouch_normal.py` (`zones`), que `build_pokemon_assets.py` ya ejecuta. Los tonos de `color_fit.json` son
  neutros (`manual`), salvo +25 % de croma en las hojas del normal. Alisa además el corte dentado entre piel y amarillo de las patas y marca las juntas del caparazón.
- **Shiny:** `retouch_shiny.py --species pm0388` siempre después de `make_shiny_textures.py`, y luego importar.
- **Diferencias que quedan con HOME:** todo algo más claro (en torno a 0,04 de claridad) y el corte de las patas con una onda ligera.
- Caminar 0,51 m/s y correr 3,00 m/s, medidos en los clips. A 2 casillas en reposo y 3 caminando; cabe en el 97 % de los pasos del pueblo. Entre el laboratorio
  y el Centro Pokémon puede esperar, guardarse y volver a salir, y roza la pared de 6 a 10 fotogramas.
- **Patas:** al ritmo del clip no resbalan. En el juego el clip se acelera como mucho ×3, o sea 1,5 m/s, y Cynthia anda a 3,4: caminando resbalan. Corriendo, no.
- Ficha: `rest` a `null` y velocidades medidas (tenía 0,49 y 2,88). Sus movimientos de la partida inicial aún no están en `utils/moves.json`.
- Pruebas: `test_follower_grotle.gd`. Capturas: `Tools/Pokemon/_shots/grotle/`.

## Torterra (pm0389, 2026-12-28)

- Un esqueleto, seis mallas (cuerpo, patas, púas de la cabeza, caparazón con árbol, ojos y párpados) y cuatro materiales (`body_a_00`, `body_b` = caparazón y
  árbol, `l_eye`, `r_eye`), todo visible. Sin fuego ni luz propia. 50 clips a 60 fps, con descanso y espera de combate.
- **Huesos con «Inherit Scale: None»:** `fix_scaled_chain.py` cuatro veces: `arm_0 spine_02`, `hand spine_02`, `leg_0 hips` y `foot hips`. Sin eso se desviaban
  varios clips (hasta 16,8 mm en `wildshot02`); después, los 50 quedan a 0,12 mm o menos de Blender. `exported/pm0389.glb` queda sin corregir: si se vuelve a
  copiar, hay que repetirlo.
- **Color por zonas,** como Grotle: `pm0389_paint()` de `retouch_shiny.py` (`P389_NORMAL`, `P389_SHINY`) y `zones` de `retouch_normal.py`. Las islas UV del
  caparazón, la copa y el tronco se separan con dos bordes medidos a mano; si se mueven, sale una franja más clara junto al borde del caparazón. Tonos neutros
  en `color_fit.json`, salvo +25 % de croma en el verde del normal. Iris rojo del normal en `import_hints.json`; el naranja del shiny, en `SPECIES`.
- **Shiny:** `retouch_shiny.py --species pm0389` siempre después de `make_shiny_textures.py`, y luego importar.
- **Junto a HOME:** claridad de cada zona entre 0,01 y 0,02 por encima; croma y tono casi iguales.
- Caminar 0,77 m/s y correr 3,00 m/s, medidos en los pies: sus clips no avanzan, así que el juego usa los valores de la ficha (tenía 0,49 y 2,88). A 2 casillas
  en reposo y 3 caminando. Cabe en el 87 % de los pasos del pueblo; donde no cabe, se guarda y vuelve a salir.
- **Patas:** el clip se acelera como mucho ×3 (2,3 m/s) y Cynthia anda a 3,4: caminando resbalan algo, menos que Grotle. Corriendo, no.
- La copa solo roza los pies de Cynthia cuando él está quieto justo debajo de ella en pantalla.
- Ficha: `speed` pasó de 61 a 56, el valor oficial (Andi, 2026-12-28). Sus movimientos de la partida inicial aún no están en `utils/moves.json`.
- Pruebas: `test_follower_torterra.gd`. Capturas: `Tools/Pokemon/_shots/torterra/`.

## Chimchar (pm0390, 2026-12-28)

- Un esqueleto, cuatro mallas y cinco materiales (`body_a`, `body_b`, `l_eye`, `r_eye`, `fire`), todo visible. 50 clips a 60 fps; `turn_*` dura 0,83 s.
- **Huesos con «Inherit Scale: None»:** `fix_scaled_chain.py` cinco veces: `tail_a_ hips`, `arm_0 spine_02`, `hand spine_02`, `leg_0 hips` y `foot hips`. Antes
  se desviaban 47 clips (hasta 105 mm en la llama, en `sleep01_start`; el cuerpo, 4,2 mm en `roar01`); después, los 50 quedan a 0,01 mm de Blender.
  `exported/pm0390.glb` queda sin corregir: si se vuelve a copiar, hay que repetirlo.
- **Color por zonas:** `pm0390_paint()` de `retouch_shiny.py` (`P390_NORMAL`, `P390_SHINY`: pelo, crema, cerco de los ojos y oreja) y `SPECIES` de
  `retouch_normal.py`, que además dibuja el contorno negro del ojo (tipo `outline`, nuevo). Tonos neutros en `color_fit.json`. Ojos casi negros en
  `import_hints.json`. El círculo rojo bajo la llama lleva el rojo del cerco.
- **Shiny:** `retouch_shiny.py --species pm0390` siempre después de `make_shiny_textures.py`, y luego importar. La llama es la misma.
- **Junto a HOME:** claridad de cada zona a menos de 0,015; croma y tono casi iguales, normal y shiny.
- **Llama:** es la cola (huesos `tail_a_01` a `04`), pegada al trasero en los 50 clips. `smoke_amount` 0,5 en `fire.tres`: el humo sube justo por detrás de
  la cabeza y con 1 le agrisaba el pelo en el mapa. **Dormido la llama se encoge hasta apagarse,** como dice su Pokédex, pero el humo tenue y las pavesas
  siguen: `PokemonFlame3D` no mira la escala de los huesos. Ningún código usa aún el clip de dormir; resolverlo cuando se use.
- **Luz:** 3 m, `low`, amarilla y blanca, con parpadeo suave. Mirada a las 12:00, 18:30 y 22:00.
- Caminar 0,48 m/s y correr 3,00 m/s. A 1 casilla en reposo y 2 caminando; caja 0,51 × 0,30 × 0,31 m; cabe en el 100 % de los pasos del pueblo.
- Ficha: evoluciona al nivel 14, el oficial (Andi, 2026-12-28; antes 18).
- Pruebas: `test_follower_chimchar.gd`. Capturas: `Tools/Pokemon/_shots/chimchar/`.

## Monferno (pm0391, 2026-12-28)

- Un esqueleto, cuatro mallas y cuatro materiales (`body_00`, `l_eye`, `r_eye`, `fire`), todo visible. 44 clips a 60 fps; `turn_*` dura 1,0 s.
- **Huesos con «Inherit Scale: None»:** `fix_scaled_chain.py` seis veces: `tail_a_ tail_05`, `t_feeler_a feeler_b`, `arm_0 spine_02`, `hand spine_02`,
  `leg_0 hips` y `foot hips`. Antes se desviaban 28 clips (hasta 111 mm en las plumas del cuello, en `defaultwait01_loop`; los pies, 62 mm en `damage02`;
  la llama, 21 mm corriendo); después, los 44 quedan a 0,01 mm de Blender. `exported/pm0391.glb` queda sin corregir: si se vuelve a copiar, hay que
  repetirlo.
- **Color por zonas:** `pm0391_paint()` de `retouch_shiny.py` (`P391_NORMAL`, `P391_SHINY`: pelo, crema, azul, rojo, amarillo, blanco, lengua y boca) y
  `SPECIES` de `retouch_normal.py`, con el contorno negro del ojo. Tonos neutros en `color_fit.json`. Ojos casi negros en `import_hints.json`.
- **Shiny:** `retouch_shiny.py --species pm0391` siempre después de `make_shiny_textures.py`, y luego importar. La llama es la misma.
- **Junto a HOME:** claridad de cada zona del cuerpo a 0,012 o menos, normal y shiny; croma y tono casi iguales. Quedan las zonas iluminadas algo menos
  vivas, y falta la línea negra que HOME dibuja entre el párpado y el antifaz. Con el ojo cerrado asoma un punto blanco en el borde del párpado.
- **Llama:** en la punta de la cola. `smoke_amount` 0,5 en `fire.tres`, como Chimchar: con 1 salían motas oscuras en el submenú.
- **Luz:** 5 m, `low`, amarilla y blanca, con parpadeo suave (elegida por Andi). Mirada a las 12:00, 18:30 y 22:00.
- Caminar 0,55 m/s y correr 4,20 m/s. A 1 casilla en reposo y 2 caminando; caja 1,19 × 0,55 × 1,36 m; cabe en el 99 % de los pasos del pueblo. Como
  Blastoise, si da la vuelta en el paso de 1,3 m junto al Centro Pokémon roza la pared unas décimas de segundo y vuelve a la Poké Ball.
- Pruebas: `test_follower_monferno.gd`. Capturas: `Tools/Pokemon/_shots/monferno/`.

## Infernape (pm0392, 2026-12-28)

- Un esqueleto, tres mallas y seis materiales (`body_a`, `body_b`, `body_b_01`, `l_eye`, `r_eye`, `fire`), todo visible. 44 clips a 60 fps; `turn_*` dura 1,0 s.
- **Huesos con «Inherit Scale: None»:** `fix_scaled_chain.py` siete veces, en este orden: `hair_0 head`, `neck spine_01`, `shoulder spine_01`,
  `feeler_f spine_01`, `tail_08 tail_07`, `left_ear head` y `left_feeler_i left_hand`. Antes se desviaban 37 clips (hasta 225 mm en la llama, en `notice01` y
  `hate01`; 41 mm en el cuerpo, en `defaultwait01`); después, los 44 quedan a 0,014 mm o menos de Blender. `exported/pm0392.glb` queda sin
  corregir: si se vuelve a copiar, hay que repetirlo.
- **Color por zonas:** `pm0392_paint()` de `retouch_shiny.py` (`P392_NORMAL`, `P392_SHINY`: pelo, blanco, oro, azul y rojo; también las líneas de las placas)
  y `SPECIES` de `retouch_normal.py`, con el contorno negro del ojo. Tonos neutros en `color_fit.json`. Ojos en `import_hints.json`.
- **Placas doradas:** `"metallic": {"body_b": 0.4}` en `import_hints.json` multiplica el mapa de metal. Con el del modelo (0,79) salían verde oliva.
- **Shiny:** `retouch_shiny.py --species pm0392` siempre después de `make_shiny_textures.py`, y luego importar. La llama es la misma.
- **Junto a HOME:** claridad de cada zona del cuerpo a 0,017 o menos (el pelo, un poco más claro a propósito; las demás, 0,007), normal y shiny. Quedan: la llama, más
  amarilla y luminosa que la de HOME; en el shiny HOME la dibuja con la base más pálida; y las líneas de las placas, más finas.
- **Llama:** en la cabeza, pegada en los 44 clips. `smoke_amount` 0,5 en `fire.tres`, como Chimchar y Monferno.
- **Luz:** 7,5 m, `low`, naranja y blanca, con parpadeo suave (elegida por Andi). Mirada a las 12:00, 18:30 y 22:00; el pelo de Cynthia apenas cambia.
- Caminar 2,10 m/s y correr 5,56 m/s. A 2 casillas en reposo y 3 caminando; caja 2,30 × 1,46 × 1,70 m; cabe en el 91 % de los pasos del pueblo. En el paso
  estrecho junto al Centro Pokémon se para y vuelve a la Poké Ball sin tocar la pared.
- Pruebas: `test_follower_infernape.gd`. Capturas: `Tools/Pokemon/_shots/infernape/`.

## Piplup (pm0393, 2026-12-28)

- 83 clips a 60 fps; materiales `body_a`, `body_b`, `l_eye` y `r_eye`. Sin fuego ni luz propia.
- **Huesos con «Inherit Scale: None»:** `fix_scaled_chain.py` cuatro veces, en este orden: `hips waist`, `crotch hips`, `leg_0 hips` y `foot hips`. Antes se
  desviaban 7 clips más de 0,5 mm (hasta 46,6 mm en `defaultwait01_loop`); después, los 83 quedan a 0,005 mm o menos de Blender. `exported/pm0393.glb` queda
  sin corregir: si se vuelve a copiar, hay que repetirlo.
- **Color por zonas:** `pm0393_paint()` de `retouch_shiny.py` (`P393_NORMAL`, `P393_SHINY`: azul, celeste, blanco y amarillo) y la entrada `pm0393` de
  `retouch_normal.py`. Tonos neutros en `color_fit.json`. Ojos en `import_hints.json` (iris, pupila y `roughness` 1,0).
- **Shiny:** `retouch_shiny.py --species pm0393` siempre después de `make_shiny_textures.py`, y luego importar.
- **Junto a HOME:** claridad de cada zona a 0,003 o menos, normal y shiny.
- A 1 casilla en reposo y 2 caminando; caja 0,32 × 0,30 × 0,27 m; cabe en el 100 % de los pasos del pueblo.
- **Movimientos:** `bubble_beam`, `peck`, `brine` y `water_sport`; solo `water_sport` existe en `utils/moves.json`, los otros tres están pendientes de crear.
- Pruebas: `test_follower_piplup.gd`.

## Prinplup (pm0394, 2026-12-28)

- 71 clips a 60 fps; materiales `body`, `l_eye` y `r_eye`. Sin fuego ni luz propia.
- **Huesos con «Inherit Scale: None»:** `fix_scaled_chain.py` cuatro veces, en este orden: `hips waist`, `shoulder spine_02`, `leg_0 hips` y `foot hips`.
  Antes se desviaban 18 clips más de 0,5 mm (hasta 92,9 mm en `defaultwait01_loop`); después, los 71 quedan a 0,004 mm o menos de Blender.
  `exported/pm0394.glb` queda sin corregir: si se vuelve a copiar, hay que repetirlo.
- **Color por zonas:** `pm0394_paint()` de `retouch_shiny.py` (`P394_NORMAL`, `P394_SHINY`: azul, celeste, blanco y amarillo) y la entrada `pm0394` de
  `retouch_normal.py`. Tonos neutros en `color_fit.json`. Ojos en `import_hints.json` (iris, pupila y `roughness` 1,0).
- **Ojos:** `retouch_normal.py` tiene dos opciones nuevas: `smooth` amplía la máscara del ojo y suaviza el borde del iris, y `cover` en `outline` hace que la
  línea oscura tape el borde del iris.
- **Shiny:** `retouch_shiny.py --species pm0394` siempre después de `make_shiny_textures.py`, y luego importar.
- **Importación de texturas:** las del modelo, con los mismos ajustes que las de Piplup (`compress/mode=2`, alta calidad y mipmaps).
- **Junto a HOME:** claridad de cada zona a 0,004 o menos, normal y shiny. Quedan distintos el borde entre azul y celeste (dentado como plumas; liso en HOME)
  y la línea del ojo (la de HOME va sobre la piel y es más suave).
- A 1 casilla en reposo y 2 caminando; caja 0,73 × 0,46 × 0,46 m en el mapa; cabe en el 100 % de los pasos del pueblo.
- **Movimientos:** `bubble_beam`, `peck`, `brine` y `water_sport`; solo `water_sport` existe en `utils/moves.json`, los otros tres están pendientes de crear.
- Pruebas: `test_follower_prinplup.gd`.

## Empoleon (pm0395, 2026-12-28)

- 71 clips a 60 fps; materiales `body_00` (cuerpo, mate), `body_01` (metal, `metallic` 0,4), `l_eye` y `r_eye`. Sin fuego ni luz propia.
- **Huesos con «Inherit Scale: None»:** `fix_scaled_chain.py` siete veces, en este orden: `hips waist`, `jaw head`, `shoulder spine_02`,
  `left_leg_02 hips`, `left_foot hips`, `right_arm_02 right_shoulder` y `right_hand right_shoulder`. Antes se desviaban 3 clips más de 0,5 mm
  (`defaultwait01_loop` 426,7 mm, `down01_end` 26,5 mm y `roar01` 0,84 mm); después, los 71 quedan a 0,023 mm o menos de Blender.
  `exported/pm0395.glb` queda sin corregir: si se vuelve a copiar, hay que repetirlo.
- **Color por zonas:** `pm0395_paint()` de `retouch_shiny.py` (`P395_NORMAL`, `P395_SHINY`: negro, azul, cara, blanco y oro; usa `fill_zones()`, común con
  Piplup y Prinplup) y la entrada `pm0395` de `retouch_normal.py`. Tonos neutros puestos a mano en `color_fit.json`. Ojos en `import_hints.json`.
- **Shiny:** `retouch_shiny.py --species pm0395` siempre después de `make_shiny_textures.py`, y luego importar.
- **Importación de texturas:** con los mismos ajustes que las de Prinplup (`compress/mode=2`, alta calidad y mipmaps).
- **Metal sin puntos ni filos blancos (28-12-2026):** dos retoques de `retouch_normal.py` solo para `body_01`, que `build_pokemon_assets.py` repite.
  - `pad` (normal): el margen de las islas UV traía un bisel muy inclinado que se filtraba por el borde, y a lo largo de la franja del pecho salía una
    línea de puntos blancos. Ahora el margen repite la superficie de dentro. No era el suavizado: con MSAA 0×, 4× y 8× salía igual.
  - `roughen` (rugosidad): el metal era casi un espejo (mediana 0,29) y quemaba en blanco la franja y el filo del ala. Mínimo 0,6; con 0,5 aún
    quedaba un destello casi blanco en el ala de perfil. El resto del cuerpo no cambia.
  - Al ser más mate se ve más claro: el azul de `retouch_shiny.py` bajó a (96, 131, 183), y el del shiny a (150, 210, 216).
  - En otro Pokémon con puntos blancos en un borde metálico, mirar primero el margen de su normal.
- **Junto a HOME:** claridad de cada zona a 0,014 o menos (normal); el azul del metal, a 0,004 (normal y shiny). El negro del modelo tiene una
  textura de plumas que HOME no muestra.
- A 2 casillas en reposo y 3 caminando; caja 1,38 × 1,18 × 0,69 m en el mapa; cabe en el 96 % de los pasos del pueblo. En el callejón entre la casa azul
  y el Centro Pokémon no puede darse la vuelta: si Cynthia sale de él, vuelve a la Poké Ball y reaparece fuera.
- **Datos a propósito (Andi, 28-12-2026):** PS 90, defensa 90 y velocidad 66 no son los oficiales; no corregirlos.
- **Movimientos:** `aqua_jet`, `metal_claw`, `brine` y `swords_dance`; ninguno existe todavía en `utils/moves.json`.
- Pruebas: `test_follower_empoleon.gd`.

## Starly (pm0396, 2026-12-29)

- 118 clips a 60 fps, 59 por sexo; materiales `body_a_00` (cara del macho), `body_a_01` (cara de la hembra), `body_b`, `body_b.001`, `l_eye` y
  `r_eye`. Sin fuego ni luz propia.
- **Macho y hembra:** el modelo trae dos esqueletos (`pm0396_00_00` macho y `pm0396_01_00` hembra), cada uno con sus clips; `model_variants` elige.
  La mancha blanca de la frente es más pequeña en la hembra, pero el `.blend` usa la misma textura de cara para los dos. `split_material.py` da a la
  hembra su material y `pm0396_female()` de `retouch_shiny.py` pinta su textura (`pm0396_01_00_body_a_alb.png`). La textura del material nuevo se indica
  en `import_hints.json` (`material_copies`). El normal es común: en la frente de la hembra se adivina de cerca el relieve de la mancha del macho.
- **Exportar un `.blend` con dos esqueletos:** el modo ACTIONS solo exporta las acciones de la pista activa. Hay que poner cada acción en una pista NLA
  temporal de su esqueleto, exportar y quitarlas después, sin guardar el `.blend`.
- **Dos juegos de clips:** `00xxx` en tierra y `20xxx`/`28xxx` volando. Los roles del mapa salen en tierra (el nombre corto encuentra antes el `00xxx`);
  ataques, daño, aturdido, caído, `step_out`, `eye` y `mouth` solo existen volando. `wait_battle` es `20000_defaultwait01_loop`; ni el mapa ni los menús lo usan.
- **Huesos con «Inherit Scale: None»:** `fix_scaled_chain.py … wing_ spine --rest-unkeyed` una vez (arregla los dos esqueletos). Antes se desviaban 5 clips
  por sexo más de 0,5 mm (`roar01` 1331 mm, `jumpup01_start` 287 mm, `glad01` 279 mm, `land02` 262 mm y `defaultwait01_loop` 28 mm en el macho y 38 mm en
  la hembra); después, los 118 quedan a 0,008 mm o menos de Blender. `--rest-unkeyed` deja en reposo los huesos sin curvas en la acción: la exportación
  había metido en el reposo de la hembra un parpadeo de otro clip. Después, `split_material.py`. `exported/pm0396.glb` queda sin corregir: si se vuelve a
  copiar, hay que repetir los dos.
- **Color por zonas:** `pm0396_paint()` de `retouch_shiny.py` (`P396_NORMAL`, `P396_SHINY`: oscuro, cuerpo, blanco, pecho y naranja) y la entrada `pm0396`
  de `retouch_normal.py`. Tonos neutros puestos a mano en `color_fit.json`. Ojos (aro negro, pupila blanca, mates) en `import_hints.json`.
- **De lejos:** en reposo y de espaldas, un píxel de la punta de la cresta sale anaranjado (mipmaps pequeños). No es el relleno: oscurecer el que hay entre
  el pico y la cresta no lo quita. Sin arreglar.
- **Shiny:** `retouch_shiny.py --species pm0396` siempre después de `make_shiny_textures.py`, y luego importar.
- **Junto a los PNG de Andi:** claridad de cada zona a 0,018 o menos (normal) y a 0,016 (shiny), salvo el ocre de pico y patas del shiny, a 0,033: los PNG del
  macho y de la hembra no lo traen igual de claro, y está en medio. El modelo enseña un relieve de plumas y un cerco en el pecho que los PNG no muestran.
- Caminar 0,50 m/s y correr 3,90 m/s. A 1 casilla en reposo y 2 caminando; cabe en el 100 % de los pasos del pueblo. Caja 0,21 × 0,30 × 0,43 m; a veces
  se mide con las alas abiertas y sale de 0,87 m de ancho (también cabe en todos).
- **Rugido:** da un salto y en el submenú Pokémon la cabeza se sale por arriba del escenario un momento.
- **Movimientos:** `aerial_ace`, `quick_attack`, `take_down` y `agility`; ninguno existe todavía en `utils/moves.json`.
- **Alas cerradas y abiertas:** al saltar, rugir y alegrarse se veían las dos. Arreglado con `hide_folded_wings.py`, el último paso antes de importar (§Partes duplicadas).
- Pruebas: `test_follower_starly.gd` (y con `-- --female`) y `test_follower_rest.gd -- --only pm0396`.

## Staravia (pm0397, 2026-12-29)

- 118 clips a 60 fps, 59 por sexo; materiales `body_a_00`, `body_b_00`, `l_eye` y `r_eye` en el macho y `body_a_00.002`, `body_a_00.001`, `body_b_00`,
  `l_eye.001` y `r_eye.001` en la hembra, que usa `body_a_00` solo en la boca. Sin fuego ni luz propia.
- **Macho y hembra:** dos esqueletos (`pm0397_00_00` macho y `pm0397_01_00` hembra), cada uno con sus clips; `model_variants` elige. La mancha parda de la
  frente es más pequeña en la hembra, y aquí el `.blend` sí trae su textura (`pm0397_01_00_body_a_alb.png`): no hace falta `split_material.py`. El normal es
  común, pero en la frente de la hembra no se nota el borde de la mancha del macho.
- **Dos juegos de clips:** como Starly, `00xxx` en tierra (los roles del mapa) y `20xxx`/`28xxx` volando. `wait_battle` es `20000_defaultwait01_loop`.
- **Huesos con «Inherit Scale: None»:** `fix_scaled_chain.py`, en este orden: `feeler_0 spine --rest-unkeyed`, `left_foot hips`, `right_foot hips`,
  `left_leg_02 hips` y `right_leg_02 hips` (arreglan los dos esqueletos). Antes se desviaban más de 0,5 mm 3 clips del macho (`walk01_loop` 7,3 mm, `hate01`
  4,8 mm y `glad01` 1,4 mm) y 4 de la hembra (los mismos y `defaultwait01_loop`, 55 mm); después, los 118 quedan a 0,007 mm o menos de Blender.
  `exported/pm0397.glb` queda sin corregir: si se vuelve a copiar, hay que repetirlo.
- **Color por zonas:** `pm0397_paint()` de `retouch_shiny.py` (`P397_NORMAL`, `P397_SHINY`: oscuro, claro, blanco, naranja, punta y boca) y la entrada
  `pm0397` de `retouch_normal.py`. Tonos neutros puestos a mano en `color_fit.json`. Ojos (aro gris oscuro, pupila blanca, mates) en `import_hints.json`.
- **Shiny:** `retouch_shiny.py --species pm0397` siempre después de `make_shiny_textures.py`, y luego importar.
- **Junto a los PNG de Andi:** claridad de cada zona a 0,007 o menos (normal) y a 0,019 (shiny). El claro y la punta del pico del shiny se ajustaron solo con
  el PNG de la hembra: en el del macho salen demasiado pequeños para medirlos. En los PNG una pluma del ala levantada sale gris clara por el brillo del
  contorno; en el modelo es oscura, como en su textura. El modelo enseña un relieve de plumas que los PNG no muestran.
- Caminar 0,60 m/s y correr 3,35 m/s (medido en el punto de apoyo: 0,60 y 3,41). A 1 casilla en reposo y 2 caminando; caja 0,30 × 0,30 × 0,64 m; cabe en
  el 100 % de los pasos del pueblo.
- **Rugido:** en el submenú Pokémon no se corta.
- **Movimientos:** `aerial_ace`, `take_down`, `wing_attack` y `quick_attack`; ninguno existe todavía en `utils/moves.json`.
- **Alas cerradas y abiertas:** en `glad01` y `hate01` se veían las dos; en el salto no. Arreglado con `hide_folded_wings.py`, el último paso antes de importar (§Partes duplicadas).
- Pruebas: `test_follower_staravia.gd` (y con `-- --female`) y `test_follower_rest.gd -- --only pm0397`.

## Staraptor (pm0398, 2026-12-29)

- 118 clips a 60 fps, 59 por sexo; materiales `body_a_00`, `body_b`, `l_eye` y `r_eye` en el macho y `body_a_00.002`, `body_a_00.001`, `body_b.001`,
  `l_eye.001` y `r_eye.001` en la hembra. Sin fuego ni luz propia. La Mega va aparte (`pm0398_51`, abajo).
- **Macho y hembra:** dos esqueletos, cada uno con sus clips; `model_variants` elige. La mancha blanca de la frente es más pequeña en la hembra y su textura
  viene en el `.blend` (`pm0398_01_00_body_a_alb.png`), también con otra boca por dentro.
- **Dos juegos de clips:** `00xxx` en tierra (los roles del mapa) y `20xxx`/`28xxx` volando. `wait_battle` es `20000_defaultwait01_loop`.
- **Huesos con «Inherit Scale: None»:** `fix_scaled_chain.py`, en este orden: `_wing_a spine --rest-unkeyed`, `_leg_02 hips` y `_foot hips`. Antes se
  desviaban más de 0,5 mm 25 de los 59 clips de cada sexo (`hate01` y `land02` 652 mm en el ala, `sleep01_loop` 385 mm en los pies; en la hembra también
  `defaultwait01_loop`, 173 mm en la cola); después, los 118 quedan a 0,009 mm o menos de Blender. `exported/pm0398.glb` queda sin corregir: si se vuelve
  a copiar, hay que repetirlo.
- **Garras:** en cada clip tocan el suelo (−0,001 a 0,001 m en reposo y al comer, −0,007 m al caminar). En la mezcla de 0,2 s del seguidor bajan un
  momento: hasta 2,5 cm de caminar a reposo y 7 cm de correr a reposo; de reposo a comer, nada. Viene de la mezcla, no de los clips: Starly baja 3 cm y
  Staravia 5,5. Colgar los pies de `origin` en vez de `hips` no lo mejora y junta la pierna con el pie.
- **Color por zonas:** `pm0398_paint()` de `retouch_shiny.py` (`P398_NORMAL`, `P398_SHINY`: oscuro, pardo, claro, blanco, naranja, cresta, garra y pluma) y
  la entrada `pm0398` de `retouch_normal.py`. La textura del ala es casi lisa: el borde claro del brazo y las plumas oscuras de debajo se pintan por
  posición (`P398_ARM`, `P398_UNDER`). Tonos neutros puestos a mano en `color_fit.json`. Ojos (blanco, iris rojo o azul, pupila blanca) en `import_hints.json`.
- **Junto a los PNG de Andi:** claridad de cada zona a 0,019 o menos (normal) y a 0,011 (shiny). El **pardo** (vientre, flancos y cola) está puesto a ojo: en
  los PNG el vientre recibe luz desde abajo y en el visor cae en sombra, y la medida automática lo oscurecía de más. No volver a ajustarlo solo.
- **Shiny:** `retouch_shiny.py --species pm0398` siempre después de `make_shiny_textures.py`, y luego importar.
- Caminar 0,73 m/s y correr 3,62 m/s (medido en el punto de apoyo: 0,74 y 3,47). A 2 casillas en reposo y 3 caminando; caja 0,56 × 0,71 × 1,42 m; cabe en
  el 100 % de los pasos del pueblo. Por un pasillo de 1,3 m vuelve a su Poké Ball y sale al otro lado.
- **Rugido:** en el submenú Pokémon no se corta.
- **Movimientos:** `close_combat`, `aerial_ace`, `take_down` y `quick_attack`; ninguno existe todavía en `utils/moves.json`.
- **Alas cerradas y abiertas:** al saltar y en `hate01` se veían las dos. Arreglado con `hide_folded_wings.py`, el último paso antes de importar (§Partes duplicadas).
- Pruebas: `test_follower_staraptor.gd` (y con `-- --female`) y `test_follower_rest.gd -- --only pm0398`.

## Mega-Staraptor (pm0398_51, 2026-12-29)

- 89 clips a 60 fps (45 en tierra, `00xxx`, y 44 volando, `20xxx`), 9 mallas y 6 materiales (`body_a_00`, `body_a_01`, `body_b_00`, `body_b_01`, `l_eye`, `r_eye`).
  Sin fuego ni luz propia. En tierra mide 2,07 m. No trae `sleep`, `eat`, `rest`, `idle` ni gestos: en reposo usa `battlewait01_loop`.
- **Huesos con «Inherit Scale: None»:** `fix_scaled_chain.py`, en este orden: `_arm_0 spine_02 --rest-unkeyed`, `_hand spine_02`, `_horn_ spine_02`,
  `_claw_ spine_02`, `_leg_0 hips`, `_foot hips` y `_feeler_f hips`. Antes, 28 de los 89 clips se desviaban más de 0,5 mm de Blender (hasta 3,09 m en las alas
  abiertas de `land02`); después, ninguno. Este `.blend` tiene además huesos con nombre de malla (`left_foot_mesh`…), que el script se salta.
- **Alas:** abiertas = `arm`, `hand`, `horn` y `claw`; cerradas = `wing_01`. `hide_folded_wings.py` es el último paso (§Partes duplicadas).
  `exported/pm0398_51.glb` queda sin corregir: si se vuelve a copiar, hay que repetir las ocho pasadas.
- **Color:** los colores de capa del `.blend` salían más claros que los PNG de Andi. Están ajustados en `import_hints.json` (`layer_colors` y
  `layer_colors_shiny`) y los tonos son neutros en `color_fit.json`. Cada zona queda a 0,002 o menos de claridad del color de referencia, tomado a mano en
  zonas de los PNG sin brillo ni sombra. El shiny sale de los materiales `_rare`.
- **En tierra:** caminar 0,75 m/s y correr 5,67 m/s (medido en `origin`). A 3 casillas en reposo y 4 caminando: con 2, al rugir abre las alas hacia delante y
  toca a Cynthia (0,27 m). Caja 1,33 × 1,50 × 1,88 m; por un pasillo de 1,3 m vuelve a su Poké Ball y sale al otro lado.
- **Volando:** `fly_height` 1,45. Quieto, las puntas de las alas quedan a 0,70 m del suelo; corriendo bajan hasta 0,10 m por debajo un instante. A 3 casillas en reposo y 4,5
  al andar (`walk_min`: con 4 tocaba a Cynthia en las esquinas).
- **Lo que queda:** al frenar, en la mezcla de 0,2 s hasta reposo, las garras bajan un momento: 8,5 cm desde caminar y 19 cm desde correr (Staraptor, 2,4 y 7).
- **Movimientos:** los de Staraptor; ninguno existe todavía en `utils/moves.json`.
- Pruebas: `test_follower_mega_staraptor.gd`, `test_wing_swap.gd -- pm0398_51` y `test_follower_flight.gd -- --only pm0398_51`.

## Bidoof (pm0399, 2026-12-29)

- 184 clips a 60 fps, 92 por sexo; materiales `body_a`, `body_b`, `l_eye` y `r_eye` (en la hembra, `l_eye.001` y `r_eye.001`: en el `.blend` no traen
  texturas y copian las del macho con `material_copies`). Sin fuego ni luz propia.
- **Macho y hembra:** dos esqueletos (`pm0399_00_00` y `pm0399_01_00`). Él lleva 5 rizos en la cola (la malla `tail_mesh` son los 2 de abajo) y ella 3.
- **Dos juegos de clips:** `00xxx` a cuatro patas (los del mapa) y `10xxx`, 5 cm más alto y sin apoyar las patas, como si nadara; la ficha no los usa.
- **Huesos:** `fix_zero_scale.py` cinco veces, en este orden: `jaw head --rest-unkeyed`, `nose head`, `foot hips`, `left_index spine_02` y
  `right_index spine_02`. El hocico ya no desaparece y lo peor queda a 3,5 mm de Blender (`rushland_end`; casi todos a 0,4 mm o menos).
  `exported/pm0399.glb` queda sin corregir: si se vuelve a copiar, hay que repetirlo.
- **Sin usar:** `fatigue` y `addition_base` van a `null`; sus clips (`03300` y `03301`) traen todo el modelo a escala 0.
- **Color:** todo sale de las capas (la textura es blanca): `layer_colors` y `layer_colors_shiny` de `import_hints.json`, y tonos neutros en `color_fit.json`.
  Para rehacer el shiny: borrar `palettes/pm0399_shiny.tres`, `build_pokemon_assets.py` e importar.
- **Máscaras:** `retouch_normal.py --species pm0399` después de `build_pokemon_assets.py`. `bleed` rellena lo que no tiene capa (dejaba motas blancas) y quita restos
  sueltos: eran los dos puntos claros de la frente que vio Andi. `eye_shade` aclara la mitad de abajo del ojo, como en HOME.
- **Junto a los PNG de Andi:** cuerpo, cara, hocico, patas y nariz a 0,005 de claridad o menos. Dientes: capa 4 de `body_a` (0,86 en `import_hints.json`).
  Vientre: comparte capa con la cara, pero en HOME es más apagado; `tint` lo pinta en el albedo. En los PNG la hembra es un poco más saturada; el modelo usa la
  media de los dos. De cerca, el borde de la cara se ve dentado (máscara de 256 px).
- **`process/fix_alpha_border=false` en sus `*_lym.png.import`:** el alfa de la máscara es la capa 4, no transparencia. Con `true`, Godot borraba las otras capas
  junto a los dientes y dejaba píxeles blancos en el borde de las orejas y del hocico. Mirarlo en todo Pokémon que use la capa 4.
- Caminar 0,40 m/s y correr 2,52 m/s. A 1 casilla en reposo y 2 caminando; caja 0,28 × 0,30 × 0,50 m.
- **Movimientos:** `take_down`, `super_fang`, `crunch` y `headbutt` (por nivel en Diamante Brillante). En `utils/moves.json` solo está `crunch`.
- **Evolución:** Bibarel (`pm0400`), nivel 15.
- Pruebas: `test_follower_bidoof.gd` (y con `-- --female`), `test_follower_rest.gd -- --only pm0399` y `test_follower_position.gd -- --only pm0399`.

## Bibarel (pm0400, 2026-12-29)

- 188 clips a 60 fps, 94 por sexo; materiales `body_a`, `body_b`, `l_eye` y `r_eye`, los mismos para los dos sexos. Sin fuego ni luz propia. El `.glb` coincide
  con Blender (peor vértice, 0,1 mm): no hizo falta corregir huesos.
- **Macho y hembra:** dos esqueletos (`pm0400_00_00` y `pm0400_01_00`). En él la parte clara de la cara baja por los lados de la nariz.
- **Dos juegos de clips:** `00xxx` a cuatro patas (los del mapa) y `10xxx`, como si nadara; la ficha no los usa.
- **Sin usar:** `fatigue` y `addition_base` van a `null`; sus clips (`03300` y `03301`) traen todo el modelo a escala 0.
- **Color:** todo sale de las capas: `layer_colors` y `layer_colors_shiny` de `import_hints.json`, medidas contra los PNG de Andi, y tonos neutros en
  `color_fit.json`. `body_a`: cuerpo, patas de atrás, cara y dientes. `body_b`: cuerpo, hocico con cola y manos, vientre con la franja de la cola, y nariz.
  El interior de la boca no tiene capa a propósito: su rojo está en la textura. Para rehacer el shiny: borrar `palettes/pm0400_shiny.tres`,
  `build_pokemon_assets.py`, `retouch_normal.py --species pm0400` e importar.
- **Ojos por textura:** ver el apartado siguiente.
- Caminar 0,80 m/s y correr 4,20 m/s. A 2 casillas en reposo y 3 caminando; caja 0,59 × 0,40 × 1,53 m.
- **Movimientos:** `take_down`, `crunch`, `aqua_jet` y `yawn` (por nivel en Diamante Brillante). En `utils/moves.json` solo está `crunch`.
- Pruebas: `test_follower_bibarel.gd` (y con `-- --female`), `test_follower_rest.gd -- --only pm0400` y `test_follower_position.gd -- --only pm0400`.

### Ojos por textura (`eye_frames`)

Bibarel no tiene párpados: la textura del ojo trae tres cuadros (abierto, medio y cerrado) y el juego original los cambiaba con datos que el `.blend` no trae,
así que dormía con los ojos abiertos. `eye_frames` de `import_hints.json` dice qué cuadro toca en cada clip y en qué segundo; al importar,
`pokemon_post_import.gd` lo convierte en una pista de cada animación (parámetro `eye_frame` de `pokemon_layered.gdshader`), y el pestañeo automático la usa sin
nada más. Los momentos (pestañeo, dormir y debilitarse) los puse a ojo. Si se cambia, reimportar el `.glb`. Solo mueve los materiales de ojo
(`multiply_layers` en `false`): en Kricketune van en la misma malla que el cuerpo.

## Kricketot (pm0401, 2026-12-30)

- 96 clips a 60 fps, 48 por sexo, todos de tierra: no pregunta si volar. Sin fuego ni luz propia. El `.glb` coincide con Blender (peor vértice, 1 cm en el
  dedo de un pie en `rest01_start`; no se aprecia).
- **Macho y hembra:** dos esqueletos (`pm0401_00_00` y `pm0401_01_00`) con las mismas texturas. Solo cambia la malla del collar: 20 cm de ancho en él y 22 cm en ella.
- **Color:** pintado por zonas en la textura (collar, vientre, cara, cuerpo, nariz con gorro, faja y gris): `P401_NORMAL` y `P401_SHINY` en `retouch_shiny.py`; tonos
  neutros en `color_fit.json`. Cada zona queda a 0,006 o menos de los PNG de Andi. La nariz y el gorro casi comparten tono con la piel: se separan por su sitio en la textura.
  El costado va repartido entre `body_a` y `body_b`: las dos usan la misma luminosidad de referencia para que no se vea la costura.
- **Ojos:** negros con brillo blanco (`eye_msk`), mates (`roughness` 1). Los párpados son huesos; pestañea y duerme con los ojos cerrados. No tiene boca: `mouth` va a `null`.
- Caminar 0,52 m/s y correr 2,80 m/s, medidos en los pies. A 1 casilla en reposo y 2 caminando. Mide 0,30 m: en el mapa se ve muy pequeño, a su tamaño real.
- **Movimientos:** `bug_bite`, `struggle_bug`, `pound` y `growl`, los cuatro únicos que aprende por nivel en Diamante Brillante.
- Pruebas: `test_follower_kricketot.gd` (y con `-- --female`), `test_follower_rest.gd -- --only pm0401` y `test_follower_position.gd -- --only pm0401` (y `pm0401_female`).

## Kricketune (pm0402, 2026-12-30)

- 152 clips a 60 fps, 76 por sexo: 48 de tierra (`00xxx`) y 28 de vuelo (`20xxx`). Coincide con Blender (0,1 mm). Sin fuego ni luz propia. Evoluciona de Kricketot al nivel 10.
- **Macho y hembra:** dos esqueletos con las mismas texturas; solo cambia el bigote: 43 cm de ancho en él y 38 cm en ella.
- **Puede elegir** entre volar y caminar (`Docs/seguidor_volador.md`), `fly_height` 0,30 m. Kricketot no tiene clips de vuelo: va siempre por tierra y no pregunta. En el
  aire solo hay un reposo (`idle_2` a `null`).
- **Alas traseras** (`body_b_01`, claras y con celdillas): van plegadas bajo las tapas oscuras y se abren al volar y al girar. El `.blend` no dice cuándo se ven y son de una sola
  cara. `rear_wings.py` les da dos caras y las esconde plegadas, porque de frente tapaban el reverso oscuro que enseñan los PNG de Andi. Es el último paso antes de importar;
  `exported/pm0402.glb` queda sin él: si se vuelve a copiar, hay que repetirlo. El `.glb.import` lleva `animation/remove_immutable_tracks=false`.

```
python Tools/Pokemon/rear_wings.py C:/Users/Beltz/Desktop/repos/blender/exported/pm0402.glb Resources/Pokemon/3D/pm0402/pm0402.glb "body_b_01" "(left|right)_wing_[ab]" 00000_defaultwait01_loop
```

- **Color:** `pm0402_paint` en `retouch_shiny.py` (cuerpo, nariz, faja, raya del pecho, vientre, manchas, bigote y las dos caras de las tapas). Cada zona queda a 0,011 o menos de los
  PNG de Andi. Las alas traseras quedan como en la textura, también en el shiny: los PNG no las enseñan.
- **Tapas mates:** `body_b` y `body_b_01` llevan `roughness` 2 en `import_hints.json` (más de 1 = más mate que su mapa). Con el mapa solo, brillaban como metal al girar en el submenú.
- **Ojos por textura**, sin párpados: `eye_frames`. Cerrados conservan el brillo blanco, que el modelo trae también en ese cuadro. No tiene boca: `mouth` va a `null`.
- Caminar 0,66 m/s y correr 2,96 m/s, medidos en los pies.
- **Movimientos:** `x_scissor`, `slash`, `sing` y `screech` (por nivel en Diamante Brillante, hasta el 35).
- Pruebas: `test_follower_kricketune.gd` (y con `-- --female`), `test_follower_flight.gd -- --only pm0402,pm0402_female`, `test_follower_rest.gd -- --only pm0402` y
  `test_follower_position.gd` con `pm0402`, `pm0402_female` y `pm0402_flying`.

## Shinx (pm0403, 2026-12-30)

- 100 clips a 60 fps, 50 por sexo. Da luz (`visual.light`, 2,5 m, `low`); sin fuego. El `.glb` coincide con Blender (peor vértice, 3,5 mm en un dedo de
  `sleep01_end`; el resto, menos de 0,001 mm).
- **Macho y hembra:** dos esqueletos (`pm0403_00_00` y `pm0403_01_00`) con sus materiales (`body_a_00`/`body_b_00` y `body_a_01`/`body_b_01`). Ella tiene el
  flequillo más corto y los pies de atrás del color del cuerpo. Su textura iba enchufada en `BaseColor` y no en `Albedo`, y salía blanca:
  `build_pokemon_assets.py` ya mira las dos.
- **Uñas ocultas:** el modelo trae 8 mallas de uñas (4 por sexo) que en HOME no se ven; están en `hidden_meshes` de `import_hints.json`. El `.blend` no dice
  cuándo las sacaba el juego original, así que no salen nunca, tampoco al atacar. `build_pokemon_assets.py` conserva lo que se añada a mano en esa lista.
- **Color:** pintado por zonas en la textura (cuerpo, amarillo, negro y nariz): `P403_NORMAL` y `P403_SHINY` en `retouch_shiny.py`. Los ojos, en `layer_colors` y
  `layer_colors_shiny` de `import_hints.json`; tonos neutros en `color_fit.json`. Cada zona queda a 0,006 o menos de claridad de los PNG de Andi.
  La máscara del ojo se importa sin compresión (`compress/mode=0`): con BPTC quedaban bloques grises alrededor del iris.
- **Ojos:** los párpados son huesos; pestañea y duerme con los ojos cerrados sin `eye_frames`.
- **Cola:** en `rest01_end` una punta de la estrella entra 6 cm en el suelo un momento; viene así de Blender.
- Caminar 0,50 m/s y correr 3,04 m/s. A 1 casilla en reposo y 2 caminando; caja 0,43 × 0,30 × 0,67 m.
- **Movimientos:** `bite`, `spark`, `volt_switch` y `thunder_wave` (por nivel en Diamante Brillante). Ninguno está aún en `utils/moves.json`.
- Pruebas: `test_follower_shinx.gd` (y con `-- --female`), `test_follower_rest.gd -- --only pm0403` y `test_follower_position.gd -- --only pm0403`.

## Luxio (pm0404, 2026-12-30)

- 96 clips a 60 fps, 48 por sexo. Da luz (`visual.light`, 4,5 m, `medium-high`); sin fuego. El `.glb` coincide con Blender (peor vértice, 6 mm en un dedo durante
  un fotograma de `run01_loop`; el resto, 0,001 mm o menos). No trae `battlewait`: `wait_battle` queda en `null` en la ficha.
- **Macho y hembra:** dos esqueletos (`pm0404_00_00` y `pm0404_01_00`) con sus materiales (`body_a_00`/`body_b_00` y `body_a_01`/`body_b_01`). Ella tiene la cresta
  y la melena más cortas y más azul en los pies de atrás.
- **Garras ocultas:** 8 mallas (4 por sexo) que no se ven en ninguna de las 4 imágenes de Andi; están en `hidden_meshes` de `import_hints.json` y no salen
  nunca, tampoco al atacar.
- **Color:** pintado por zonas en la textura (cuerpo, amarillo, negro y nariz): `P404_NORMAL` y `P404_SHINY` en `retouch_shiny.py`. La boca y los colmillos se dejan
  como en la textura: con la pintura del negro, los colmillos salían grises. Los ojos, en `import_hints.json`; tonos neutros en `color_fit.json`. Cada zona
  queda a 0,004 o menos de claridad de los PNG.
- **Ojos:** los párpados son huesos (giran unos 20°); pestañea y duerme con los ojos cerrados sin `eye_frames`.
- **Cola:** en `rest01_end` la estrella entra hasta 9 cm en el suelo un momento; viene así de Blender.
- Caminar 0,60 m/s y correr 3,40 m/s. A 1 casilla en reposo y 2 caminando; caja 0,59 × 0,52 × 1,29 m (macho) y 0,56 × 0,48 × 1,29 m (hembra).
- **Movimientos:** `bite`, `spark`, `volt_switch` y `roar` (por nivel en Diamante Brillante, hasta el 35). Ninguno está aún en `utils/moves.json`.
- Pruebas: `test_follower_luxio.gd` (y con `-- --female`), `test_follower_rest.gd -- --only pm0404` y `test_follower_position.gd -- --only pm0404`.

## Luxray (pm0405, 2026-12-30)

- 98 clips a 60 fps, 49 por sexo, con espera de combate. Da luz (`visual.light`, 6,5 m, `medium-high`, fija); sin fuego.
- **Cola:** en el `.glb` exportado la estrella queda entre 5 y 11 cm fuera de sitio en todos los clips (los huesos `tail_*` no heredan la escala). La copia del
  proyecto está corregida: `fix_scaled_chain.py -- exported/pm0405.glb <salida> tail_ hips`; después coincide con Blender (0,01 mm o menos). El de `exported/` sigue
  sin corregir: si se vuelve a copiar, hay que repetirlo.
- **Macho y hembra:** dos esqueletos (`pm0405_00_00` y `pm0405_01_00`), las mismas texturas y materiales con sufijo `.001` en la hembra, que tiene la melena más
  corta (1,28 m de alto; el macho, 1,39 m).
- **Garras ocultas:** 8 mallas que no se ven en ninguna de las 4 imágenes de Andi (`hidden_meshes`); no salen nunca.
- **Color:** pintado por zonas (`P405_NORMAL` y `P405_SHINY` en `retouch_shiny.py`). Las orejas, su interior y las patas de atrás tienen tono propio: con uno solo
  por color, las orejas salían oscuras y las patas claras. Boca y colmillos, como en la textura. Zonas a 0,005 o menos de claridad de los PNG (la nariz, 0,009). Medir siempre
  con los tonos neutros ya puestos en `color_fit.json`: cambian el resultado.
- **Rugosidad:** la textura de origen trae dos manchas brillantes en un solo lado y un mechón de la muñeca se veía casi blanco; `mirror` en `retouch_normal.py` copia
  el otro lado. Parte de `textures/`, no del PNG que sale del `.glb`, que lleva la rugosidad en el canal verde.
- **Ojos:** los párpados son huesos (`left_eyelid`, unos 12°); en estas capas el aro es la 1, el iris la 2 y el rojo la 3.
- Caminar 0,78 m/s y correr 6,02 m/s.
- **Movimientos:** `bite`, `spark`, `roar` y `volt_switch` (por nivel en Diamante Brillante, hasta el 35).
- Pruebas: `test_follower_luxray.gd` (y con `-- --female`), `test_follower_rest.gd -- --only pm0405` y `test_follower_position.gd -- --only pm0405`.

## Dratini (pm0147, 2026-12-30)

- 74 clips a 60 fps: 46 de tierra (`00xxx`, los que usan los roles) y 28 `10xxx`, de agua, sin usar. No trae clips de vuelo (`20xxx`) ni de reposo
  largo (`rest01_*`): `rest` va a `null`. Un solo modelo para los dos sexos. Sin fuego ni luz.
- **Repta:** en reposo, andando, corriendo y dormido el cuerpo toca el suelo en todo momento (la prueba lo mide). Caminar 0,49 m/s y correr 2,90 m/s, lo que
  avanza su hueso raíz. A 1 casilla en reposo y 2 caminando. En `attack02` el cuello entra 7 cm en el suelo: viene así en Blender.
- `eye01` y `mouth01` solo mueven párpados y mandíbula; sueltos dejan el cuerpo recto en vertical. No es un fallo: se mezclan encima de otro clip.
- **Color:** pintado por zonas (`P147_NORMAL` y `P147_SHINY` en `retouch_shiny.py`). Vientre, hocico, aletas y bola comparten blanco en la textura y tienen
  tono propio. En HOME la luz da en la cabeza y deja el tronco en sombra: la piel lleva el tono medio de ambos. En la garganta el blanco tira a lila; con un
  umbral de croma más bajo (0,02) el borde salía dentado.
- **Ojos:** los párpados son huesos (`left_upper_eyelid_01`); en estas capas la 1 y la 3 son la pupila y la 2 el iris. Mate (`roughness` 1), si no la pupila se ve gris.
- **Panel de cajas:** la punta de la cola se recorta por la izquierda, por la regla de altura común.
- **Movimientos:** `agility`, `slam`, `aqua_tail` y `dragon_rush` (por nivel en Diamante Brillante, hasta el 35).
- Pruebas: `test_follower_dratini.gd`, `test_follower_rest.gd -- --only pm0147`, `test_follower_position.gd -- --only pm0147` y
  `test_follower_grass.gd -- --only pm0147`.

## Dragonair (pm0148, 2026-12-30)

- 74 clips a 60 fps, como Dratini: 46 de tierra y 28 `10xxx`, que parecen de agua, sin usar. Sin clips de vuelo ni de reposo largo (`rest` a `null`). Un solo
  modelo para los dos sexos.
- **Repta** con el cuerpo siempre apoyado. Caminar 0,79 m/s y correr 2,96 m/s. Mide 1,9 m de alto en reposo; andando se estira 1,3 m por delante de su nodo y
  2,3 m por detrás.
- **Luz** (`visual.light`): blanca, 3 m, `medium-low`, no uniforme. Su cabeza llega a la altura mínima de la luz (1,5 m) y de noche la cara salía negra: ahora la luz va
  siempre 0,65 m o más por encima del hueso de la cabeza (`AboveHead` en `PokemonLight3D.cs`). En reposo, las demás especies con luz ya cumplían.
- **Línea clara en la cintura vista de lejos:** la costura cae en el borde de la textura y, como se repite, los mipmaps cogían el blanco del borde contrario.
  `uv_inside` en `import_hints.json` lo evita (opción del shader, apagada por defecto; solo vale si toda la UV está entre 0 y 1). También en Dratini.
- **Color:** `pm0148_paint` en `retouch_shiny.py`: cuerpo, vientre, alas de la cabeza y cuerno en `body_a`; las tres esferas en `body_b`, con un solo tono y más
  brillo (`roughness` 0,3). Como en Dratini, la piel lleva el tono medio entre la cabeza iluminada y el tronco en sombra de HOME.
- **Panel de cajas:** cabe entero en reposo.
- **Movimientos:** `dragon_tail`, `agility`, `slam` y `aqua_tail` (por nivel en Diamante Brillante, hasta el 35).
- Pruebas: `test_follower_dragonair.gd`, `test_follower_rest.gd -- --only pm0148` y `test_follower_position.gd -- --only pm0148`, esta última con `--fixed-fps 60`.

## Dragonite (pm0149, 2026-12-30)

- 62 clips a 60 fps: 28 de tierra (`00xxx`) y 34 de vuelo (`20xxx` y `28xxx`). Los de combate y el segundo reposo solo existen volando, así que `idle_2` de tierra va a
  `null`. Un solo modelo para los dos sexos y un solo par de alas.
- **Puede elegir** entre volar y caminar (`Docs/seguidor_volador.md`); `fly_height` 0,30 m. Dratini y Dragonair no tienen clips de vuelo: van siempre por tierra y no
  preguntan, aunque la línea esté apuntada como voladora; al evolucionar, Dragonite ya sale volando.
- Caminar 1,19 m/s y correr 3,9 m/s, medido en los clips. Sentado (descanso y sueño) la cola baja 10 cm del suelo, igual que en Blender.
- **Color:** `pm0149_paint` en `retouch_shiny.py`: cuerpo, vientre, interior de las alas, garras y antenas. El cuerpo lleva el tono medio entre la cabeza iluminada y el
  tronco en sombra de HOME. Sin luz propia.
- **Submenú Pokémon:** el pie adelantado salía cortado por abajo. `FitVertically` (`PokemonPartyStage.cs`) aleja la cámara lo justo; también arregla Charmander, Charmeleon,
  Staravia, Mega-Garchomp y Lucario. Prueba para cada Pokémon nuevo: `test_party_stage_fit.gd` (con ventana).
- **Panel de cajas:** cabe entero en reposo.
- **Movimientos:** `dragon_tail`, `agility`, `slam` y `aqua_tail` (por nivel en Diamante Brillante, hasta el 35).
- Pruebas: `test_follower_dragonite.gd`, `test_follower_flight.gd`, `test_flying_lines.gd`, `test_follower_rest.gd` y `test_follower_position.gd` con `--only pm0149`.

## Mega-Dragonite (pm0149_51, 2026-12-30)

- 43 clips a 60 fps, todos de vuelo (`20xxx`, más `28000_eye01`), 4 mallas y 6 materiales (`body_a_00`, `body_a_01`, `body_b`, `body_c`, `l_eye`, `r_eye`). Sin fuego
  ni luz propia. No trae `sleep`, `eat`, `rest` ni `idle`: en reposo usa `battlewait01_loop`.
- **Va siempre por el aire y no pregunta** (`Docs/seguidor_volador.md`), como Mega-Garchomp Z: flota con `ground_offset` 0,42 m, que compensa lo que baja al rugir (0,40 m).
- **Huesos con «Inherit Scale: None»** en las alas de la cabeza: `fix_scaled_chain.py`, en este orden: `_wing_ head --rest-unkeyed`, `_cloth_ head` y `_skirt_ head`.
  Antes se desviaban hasta 48 cm de Blender; después, menos de 0,01 mm en los 43 clips. Un solo par de alas en la cabeza y otro en la espalda, sin duplicados.
  `exported/pm0149_51.glb` queda sin corregir: si se vuelve a copiar, hay que repetir las tres pasadas.
- **Color:** todo sale de las capas: `layer_colors` y `layer_colors_shiny` de `import_hints.json`, medidas contra los PNG de Andi, y tonos neutros en `color_fit.json`.
  Cada zona queda a 0,012 o menos de claridad, salvo el interior de las alas de la espalda del shiny (0,045 más oscuro: por detrás, a pleno sol, se ponía rosa claro).
- **Esfera de la cola:** cian arriba y morada abajo, con `rim_color` en `import_hints.json` (opción nueva de `pokemon_layered.gdshader`, apagada por defecto): `[r, g, b, cuánto]`
  por material. El brillo nacarado del borde del cuerpo es la luz de HOME y no se reproduce.
- **Seguidor:** caminar 4,0 m/s y correr 8,5 m/s, medido en los clips. A 3 casillas en reposo y 4 al andar.
- **Movimientos:** los de Dragonite. La piedra `dragoninite` ya está en `items.json`, igual que las demás megapiedras.
- Pruebas: `test_follower_mega_dragonite.gd` y, con `--only pm0149_51`, `test_follower_flight.gd`, `test_follower_position.gd`, `test_follower_contact.gd`, `test_follower_rest.gd`
  y `test_party_stage_fit.gd`.

## Mewtwo (pm0150, 2026-12-30)

- 71 clips a 60 fps: 43 de tierra (`00xxx`, más `08000_eye01` y `08100_mouth01`) y 28 de vuelo (`20xxx`). No trae `eat02` ni `rest01`: `eat_2` y `rest` van a
  `null`. Un solo modelo, sin sexo, sin fuego ni luz propia. Exportado, coincide con Blender (0,2 mm como mucho).
- **Puede elegir** entre volar y caminar (`Docs/seguidor_volador.md`); `fly_height` 0,30 m. Su línea es solo él.
- Caminar 1,24 m/s y correr 10,24 m/s, lo que avanza su hueso raíz: corre a saltos largos. **Duerme flotando**, encogido y con la cola en alto, a 20-27 cm del suelo.
  Al empezar a caer, la punta de la cola baja 18 cm bajo el suelo, igual que en Blender. Al despegar, el impulso va más lento para que no dé un tirón
  (`Docs/seguidor_volador.md`); al saltar un desnivel conserva el suyo, como Giratina y Mega-Charizard Y.
- **Color:** `pm0150_paint` en `retouch_shiny.py`: blanco en `body_a`; blanco, vientre y cola en `body_b`; la boca queda como venía. Ajustado el 30-12-2026 a los PNG
  nuevos de Andi (`Resources/Pokemon/Img/pm0150/`, de las 19:05). El blanco va un paso más claro que el medido con luz de estudio, porque de día la cámara del mapa ve el
  lado en sombra y salía gris. Vientre y cola llevan el mismo tono, repartido: la cola, a plena luz, queda algo más clara que el PNG y el vientre algo más oscuro.
- **Ojos:** iris violeta (verde en el shiny), pupila negra y blanco limpio. Los párpados son huesos (`left_upper_eyelid_c`…); en estas capas la 1 es el iris, la 2 la pupila,
  la 3 el borde y la 4 el blanco. Mate (`roughness` 1).
- **Seguidor:** a 1 casilla en reposo y 2 al andar, también volando. La cola mide unos 2,5 m y puede atravesar un muro si se para pegado a él, de espaldas.
- **Movimientos:** `ancient_power`, `psycho_cut`, `safeguard` y `amnesia` (por nivel en Diamante Brillante, hasta el 35).
- Pruebas: `test_follower_mewtwo.gd` y, con `--only pm0150` (y `pm0150_flying` en las dos últimas), `test_follower_flight.gd`, `test_follower_rest.gd`,
  `test_follower_position.gd` y `test_follower_contact.gd`.

## Mega-Mewtwo X (pm0150_51, 2026-12-30)

- 77 clips a 60 fps: 38 de tierra (`00xxx`), `08000_eye01` y 38 de vuelo (`20xxx`); 2 mallas y 4 materiales (`body_a`, `body_b`, `l_eye`, `r_eye`). No trae `sleep`,
  `eat`, `rest` ni `idle`: en reposo usa `battlewait01_loop`. Sin fuego ni luz propia.
- **Puede elegir** entre volar y caminar y comparte la elección con Mewtwo, que es la misma especie (`Docs/seguidor_volador.md`); `fly_height` 0,42 m. Al despegar la cintura
  sube 9 cm por fotograma como mucho.
- **Huesos con «Inherit Scale: None»:** exportado tal cual se desviaba hasta 33 cm de Blender (la mano en `attack01`, los pies al correr). Corregido con
  `blender -b pm0150_51_00.blend --python Tools/Pokemon/fix_scaled_chain.py -- <exportado>.glb <proyecto>/pm0150_51.glb "*" waist`: queda a menos de 0,01 mm en los 77 clips.
  `exported/pm0150_51.glb` está **sin corregir**: si se vuelve a copiar, hay que repetirlo. El brazo enorme de `attack01` y `attack03` es del propio movimiento.
- **Color:** de las capas, con `layer_colors` y `layer_colors_shiny` de `import_hints.json`, medidas contra los PNG de Andi. Cada zona queda a 0,011 o menos de claridad.
- **Ojos:** los párpados son huesos (`left_upper_eyelid_a_01`…; el `c_01` no gira). Debilitado en tierra solo los entorna; volando los cierra, igual que en Blender.
- **Seguidor:** caminar 1,55 m/s y correr 13,5 m/s, lo que avanza su hueso raíz. A 2 casillas en reposo y 3 al andar.
- **Movimientos:** los de Mewtwo. Su piedra es `mewtwonite-x`, con guion, como todas las piedras con variante (igual que su imagen en `mega_stones`). Ya está en `items.json`.
- Pruebas: `test_follower_mega_mewtwo_x.gd` y, con `--only pm0150_51` (y `pm0150_51_flying` en posición y contacto), `test_follower_flight.gd`, `test_follower_position.gd`,
  `test_follower_contact.gd` y `test_follower_rest.gd`.

## Mega-Mewtwo Y (pm0150_52, 2026-12-30)

- 40 clips a 60 fps, todos de vuelo (`20xxx`, más `28000_eye01`); 2 mallas y los mismos 4 materiales. No trae `sleep`, `eat`, `rest` ni `idle`. Sin fuego ni luz propia.
  Exportado, coincide con Blender (0,008 mm como mucho), sin corregir nada.
- **Va siempre por el aire y no pregunta** (`Docs/seguidor_volador.md`), aunque se haya elegido caminar con Mewtwo: flota con `ground_offset` 0,42 m.
- **Color:** como Mega-Mewtwo X; en `body_a` y `body_b` la capa 1 es el blanco y la 2 el lila. Cada zona queda a 0,006 o menos de claridad, y el iris del shiny a 0,022.
- **Seguidor:** caminar 1,5 m/s y correr 4,2 m/s, medido en los clips. A 1 casilla en reposo y 2 al andar.
- **Movimientos:** los de Mewtwo. Su piedra es `mewtwonite-y`, con guion. Trae `attack02`, pero `attack_2` usa `attack03`, como en las demás megas.
- Pruebas: `test_follower_mega_mewtwo_y.gd` y las mismas que Mega-Mewtwo X con `--only pm0150_52`.

## Reglas para todo Pokémon nuevo (Andi, 15-12-2026)

1. **Las animaciones nunca desplazan el modelo.** Muchos clips mueven el hueso raíz (walk/run avanzan, turn_* gira 90°):
   pm0350, pm0376 y pm0176 lo hacen. La posición y el giro los pone el código (seguidor, combate), así que esa pista
   se usa como `RootMotionTrack` del AnimationPlayer y no se aplica al hueso; si no, el Pokémon se adelanta y rebasa
   al jugador. El hueso raíz se llama `origin` (Legends/Escarlata) u `Origin` (modelos de otras generaciones, p. ej.
   pm0176): `PokemonFollower3D.DisableRootMotion` lo busca sin distinguir mayúsculas. Un modelo con otro nombre de
   hueso raíz hay que añadirlo ahí. **Al exportar no se renombra nunca el hueso raíz** (ni los demás): se exporta con
   el mismo nombre que trae el `.blend`, siempre, para que el código y las pruebas lo sigan encontrando. La velocidad de ese hueso sirve para ajustar la velocidad del clip al jugador;
   sin root motion se usa `visual.overworld.walk_speed`/`run_speed` del json de la especie (0 si flota).
2. **Animaciones a 60 fps, en el glb y en Godot.**
   - Exportar con la escena a 60 fps. Los .blend antiguos (`*.trmdl`, p. ej. Milotic y Metagross) tienen la escena a
     24 fps pero las acciones son de 60: exportados a 24 iban 2,5 veces más lentos (turn_l090 2,54 s en vez de 1,02).
   - Si las acciones son de 30 fps (modelos de otras generaciones), exportar a 60 con Time Stretching 30→60 para
     muestrear 60 claves por segundo sin cambiar la duración.
   - En el `.glb.import`: `animation/fps=60`. El optimizador de Godot quita claves interpolables en clips lentos
     (normal: el reposo de Milotic queda en ~33 claves/s), no cuesta GPU (las animaciones van en RAM).
   - Hecho (15-12-2026): Milotic (pm0350) y Togetic (pm0176, acciones de 30 → 60 claves/s, walk01 1,77 s igual que
     antes; respaldo a 30 fps en `belium_backups/pm0176_30fps_20261215/`).
   - Hecho (15-12-2026): Togepi (pm0175), integrado ya a 60 fps con el mismo método que Togetic.
   - Hecho (28-12-2026): pm0376, pm0388, pm0389, pm0407, pm0442, pm0445, pm0448 y pm0468. Su glb ya tenía 60 claves/s; solo faltaba
     `animation/fps=60`. Mismas duraciones; entre 0,4 y 3,2 MB más de RAM cada uno. Respaldo en `belium_backups/fps60_20261228/`.
   - `build_pokemon_assets.py` (`patch_import`) pone `animation/fps=60` siempre. El único que sigue a 30 es pm0321 (Wailord), pendiente
     de su `.json`.
   - Cómo se hace el Time Stretching en la práctica (Blender 5.2, por script): multiplicar ×2 la X de cada clave y
     de sus dos manejadores en todas las curvas de cada acción (`action.layers → strips → channelbags → fcurves`),
     poner la escena a 60, exportar y deshacer (×0,5 y la escena a su valor). El .blend no se guarda.
   - Comprobación: `turn_l090` debe durar ~1 s. Prueba de referencia: `Tools/Pokemon/test_milotic_60fps.gd`.
3. Paso a paso de la exportación: Claude Doc «Guía: exportar un Pokémon a glb con todas sus animaciones».

## Modelos de otras generaciones (acciones ba/kw/fi/cm, p. ej. pm0175 Togepi y pm0176 Togetic)

Los `.blend` de `Gen2\pm0XXX_00.blend` traen otro formato: armature `pm0XXX_00`, hueso raíz `Origin`, escena a 25 fps,
acciones de 30 fps con nombres `pm0XXX_00_<código>.gfbanm`. Para que el juego los trate como al resto, **al exportar
se renombran temporalmente solo la armature y las acciones** (nunca los huesos) y se deshace al terminar:

- Armature `pm0XXX_00` → `pm0XXX_00_00` (prefijo de los clips).
- Acciones → `pm0XXX_00_00_<código Legends>_<nombre>.gfbanm`:

| Original | Exportado | Rol |
|---|---|---|
| kw01_wait01 (o ba10_waitA01 si no hay kw01) | 00000_defaultwait01_loop | wait |
| ba10_waitA01 / ba10_waitB01 | 00001_battlewait01_loop | wait_battle |
| cm10_bawait_kwwait01 / cm10_kwwait_bawait01 | 00002_battlewait_to_wait01 / 00003_wait_to_battlewait01 | — |
| ba01_landA/B/C01 | 00010/00011/00012_land01_start/loop/end | — (entrada al combate) |
| fi20_walk01 / fi21_run01 | 00030_walk01_loop / 00100_run01_loop | walk / run |
| kw20_drowseA/B/C01 | 00280/00281/00282_sleep01_start/loop/end | sleep |
| kw21_sleepA01 / B01 | 00283_deepsleep01_loop / 00284_deepsleep02_loop | — |
| kw50_eatA/B/C01 | 00290/00291/00292_eat01_start/loop/end | eat |
| ba02_roar01 | 00300_roar01 | roar |
| ba20_buturi01 / ba21_tokusyu01 | 00400_attack01 / 00450_rangeattack01 | attack_1 / range_attack |
| ba30_damageS01 / ba41_down01 | 00500_damage01 / 00520_down01 | damage / faint |
| kw32_happyA/B/C01 | 00550/00551/00552_glad01/02/03 (Togetic: happyB → glad01) | glad |
| kw30_hate01 / kw36_mad01 | 00563_hate01 / 00564_mad01 | hate |
| kw33_moveA01 / moveC01 | 00600_move01 / 00601_move02 | — |
| kw34_lonely01 / kw35_playA01 / kw60_touch01 | 00610_lonely01 / 00620_play01 / 00630_touch01 | idle_2 / idle_1 (Togepi) |
| eye01 / mouth01 / gloop01 | 08000_eye01 / 08100_mouth01 / 09000_gloop01 | eye / mouth |

Además: claves ×2 y escena a 60 (regla 2), material `mirrorTexture` (como Wailord) y el hueso raíz `Origin` mueve
el modelo en walk/run (Togepi: 0,28 m por ciclo de caminar), así que va como root motion (regla 1). Si no existe
carpeta `pmXXXX/`, seguir «Herramientas» (glb → import → extractor → generador → import).
