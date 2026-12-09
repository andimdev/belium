# Pokémon 3D: materiales por capas y nodo base

Hecho el 2026-12-06. Capturas de comprobación en `Docs/pokemon_shader/` (sin animación, pose de reposo).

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
  `uv_scale`, `uv_pingpong_u`, `uv_offset` y `uv_mirror_wrap` (corregido el 2026-12-06; comparado con Blender en
  `Docs/pokemon_shader/pm0321/`: `blender_*.png` frente a `pm0321_v*.png` y `pm0321_p*.png`).

- **Mallas ocultas en Blender**: algunos `.blend` traen mallas alternativas ocultas (p. ej. pm0376 tiene un
  segundo juego de ojos `eye_b`, con otro color). El glTF las exporta visibles y en Godot se dibujaban encima de
  las buenas (un ojo se veía corrido/doble). El extractor anota las mallas ocultas (`hide_render` u ocultas en el
  viewport), el generador las escribe en `pmXXXX/import_hints.json` y `Tools/Pokemon/pokemon_post_import.gd`
  (asignado como `import_script/path` en el `.glb.import`) las oculta al importar. Siguen en la escena, por si
  luego se quieren usar (expresiones). Corregido el 2026-12-06; comparación en `Docs/pokemon_shader/pm0376/`.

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
