# Pokémon 3D: materiales por capas y nodo base

Hecho el 2026-12-06 (sin animación, pose de reposo).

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

- **Mallas ocultas en Blender**: algunos `.blend` traen mallas alternativas ocultas (p. ej. pm0376 tiene un
  segundo juego de ojos `eye_b`, con otro color). El glTF las exporta visibles y en Godot se dibujaban encima de
  las buenas (un ojo se veía corrido/doble). El extractor anota las mallas ocultas (`hide_render` u ocultas en el
  viewport), el generador las escribe en `pmXXXX/import_hints.json` y `Tools/Pokemon/pokemon_post_import.gd`
  (asignado como `import_script/path` en el `.glb.import`) las oculta al importar. Siguen en la escena, por si
  luego se quieren usar (expresiones). Corregido el 2026-12-06.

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

## Shiny

Los `.blend` no traen colores shiny. `pmXXXX/palettes/pmXXXX_shiny.tres` es una plantilla con los colores
normales de cada material con capas: cambiar los colores ahí y marcar `Shiny` en la escena. Para cuerpos sin
máscara hace falta una textura de albedo shiny en `AlbedoOverride`.

## Herramientas

- Añadir un Pokémon (la escena, el script, los materiales y el `data.json` los crea el generador):
  1. Exportar el `.glb` desde Blender y copiarlo a `Resources/Pokemon/3D/pmXXXX/`.
  2. Abrir Godot (o `Godot --headless --path . --import`) para que cree su `.glb.import`.
  3. `blender -b <ruta>\pmXXXX.blend --python Tools/Pokemon/extract_blender_materials.py -- C:/tmp/pkm/pmXXXX`
  4. `python Tools/Pokemon/build_pokemon_assets.py C:/tmp/pkm` (procesa todo lo que haya en `C:/tmp/pkm`).
  5. Volver a Godot (reimporta el glb) y comprobar `pmXXXX.tscn`, o capturar:
     `Godot --path . -s res://Tools/Pokemon/capture_pokemon.gd -- <carpeta> pmXXXX`.
  Reescribe materiales e `.import`; no toca escenas, paletas ni `data.json` existentes. Si el `.blend` usa un
  grupo de nodos distinto de `ScVi*` o `mirrorTexture`, el material no se genera: hay que añadir ese caso.
- Capturas: `Godot --path . -s res://Tools/Pokemon/capture_pokemon.gd -- <carpeta> [pmXXXX] ["x,y,z;…"]` (ventana, no
  headless; con id hace 8 vistas y primeros planos de los puntos dados).
- Referencia de Blender: `blender -b pmXXXX.blend --python Tools/Pokemon/render_blender_reference.py -- <carpeta>`
  (EEVEE: arriba, 3/4, ojos de frente y primer plano de cada material de ojo; solo mallas visibles).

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
