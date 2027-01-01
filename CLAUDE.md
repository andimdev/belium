# Belium — contexto para Claude Code

> Generado el 2026-11-26 desde una sesión de Claude Desktop (proyecto de claude.ai «Modelado 3D»). Resume lo hecho hasta hoy, las técnicas usadas y las reglas de trabajo.
> Si algo de aquí contradice lo que ves en disco, manda el disco. Actualiza este archivo al cerrar cada hito.
> Responde siempre en **español** y de forma **concisa**.

## 1. Qué es el proyecto

**Belium** es un fangame narrativo de Pokémon sobre Cyrus (antes «Belium») y Cynthia. El mapa jugable actual es un **overworld 3D** (`Maps/Map_001_leaftown_201_verity_sandgemtown_202.tscn`, pueblo **Leaftown / Hojaverde**, jugador `Player3D`, antes `CynthiaPlayer3D`).

Documentación ya existente en el repo (léela solo cuando la tarea lo pida; no está importada aquí):
- `Docs/Docs_Belium/00_PROJECT_BIBLE.md` … `12_ROADMAP.md`: canon narrativo, personajes, sistemas, audio, producción.
- `Docs/Docs_Belium/07_GODOT_ARCHITECTURE.md` y `08_ASSET_PIPELINE.md`: arquitectura y pipeline de assets, sincronizados con el mapa 3D vigente.
- `Docs/camera_regions.md`, `sistema_guardado.md`, `scene_loader.md`, `clima_estaciones.md` (clima y estaciones; leerlo antes de tocar esa capa).

## 2. Stack y entorno

- **Godot 4.7.2**, Forward Plus, **Jolt Physics**, Vulkan en Windows. Ajustes de VRAM (2026-12-27, pedido de Andi): MSAA 3D 2x (`msaa_3d=1`), atlas de sombras 2048 (sol/luna y focos) y `sky_reflections/texture_array_reflections=false`. No bajar `radiance_size` del `Sky` a 128: cambia el tono de la luz ambiental. Viewport 1080×720, stretch `canvas_items`/`expand`. Escena principal: `res://Scenes/bootstrap.tscn`. GDScript coordina escenas/UI y C# implementa los sistemas 3D y de guardado.
- **Autoloads**: `Graficos` (`Source/Graphics/GraphicsService.cs`, calidad y renderizador; el primero de la lista), `Partida` (`Source/Save/SaveService.cs`, guardado), `SceneLoader` (`Scripts/SceneLoader/scene_loader.gd`), `SaveManager` (`Scripts/Save/save_manager.gd`, fachada de diálogos/NPC sobre `Partida`, sin disco), `Ambiente` (`Scenes/Overworld/world_environment.tscn`), `Viento` (`Scripts/World/wind_manager.gd`, viento global; ver §4.8), `Clima` (`Source/Weather/WeatherService.cs`, calendario, estaciones, clima y temperatura; ver §4.11).
- **Guardado** (v1, 2026-12-09): autoload C# `Partida` (`Source/Save/`) con `user://Saved/partida.dat` (AES-GCM), y, **solo en desarrollo** (binario del editor, `OS.HasFeature("editor")`), su espejo legible `partida.json` en cada escritura; una build exportada escribe solo el `.dat` (2026-12-09, pedido de Andi; ningún otro archivo de guardado; el juego solo lee el `.dat`; `json2dat` ya no borra el `.json`), semilla `Resources/Save/partida_inicial.json` (`cynthia_grown` + Milotic pm0350 en el equipo y los demás Pokémon del juego en las Cajas 1 y 2; añadir ahí cada Pokémon nuevo). La build exportada lleva `Resources/Save/partida_incluida.dat` (copia de la partida de Andi, 27-12-2026): quien no tiene `.dat` empieza con ella; se actualiza copiando encima el `partida.dat` antes de exportar. Paso 1 (2026-12-09): `story_id` fijo (`cynthia`, `belium`, `lucas_dawn`) y 6 `player_character` validados contra su historia (`Source/Save/PlayableCharacters.cs`; `SetPlayerCharacter` para time lapses); `trainer_id` de 8 dígitos y `secret_trainer_id` de 64 hex generados al crear la partida (`TrainerIds.cs`), también en `original_trainer` (sin `character`); `map_id` del mapa principal = `map_001_leaftown_201_verity_sandgem_town_202` (clave de `SceneLoader`; el `.tscn` no se renombró). Coloca al jugador al entrar cualquier mapa (también F6); Guardar del menú y Continuar ya lo usan. Conversor y prueba en `Tools/Save/`. Diseño y estado: `Docs/sistema_guardado.md` §11. Diálogos/NPC: `SaveManager` es una fachada que escribe en `story.flags`/`story.dialogues`/`story.visited_zones` de la partida en memoria (el «pre-save» ya no tiene archivo); llegan al `.dat` al Guardar. Los guardados viejos (`save_slot_1.json`, `pre_save_slot_1.json`, `player_identity.json`) se borraron (copia en `belium_backups/save_only_dat_20261209/`).
- **Addons habilitados** (`project.godot`): `belium_dialogue_compiler`, `road-generator`, `sky_3d`, `terrain_3d` (**Terrain3D 1.1.0**). Presente pero **no habilitado**: `godot_ai` (ver §8).
- Capa de render 20 = «Ground Decals».
- **Personajes** (paso 2, 2026-12-09): sprites en `Resources/Character/<player_character>/` (antes `Resources/Trainer`) y catálogo `Resources/Character/characters.json` (hoja, cuadro, pies, `pixel_size`, colisión, animaciones extra; sin hoja → respaldo `cynthia_grown` con aviso). Nodo `Source/Characters/CharacterVisual3D.cs` (jugador y NPC) construye el `SpriteFrames` y el material al ejecutar. El jugador del mapa es `World/Player3D` (`Scenes/Character/player_3d.tscn`, toma `player_character` de `Partida` y sigue su señal `PlayerCharacterChanged`); `cynthia_player_3d.tscn` ya no existe (copia en `belium_backups/save_step2_character_20261209/`). Guía: `Docs/personajes.md`; prueba `Tools/Characters/test_character_visual.gd`.
- **Movimiento y cámara en C#** (2026-12-09): `Source/World/Movement/` (`OverworldPlayer3D` = Cynthia, `MovementGrid3D`, `OverworldInput`, `IVisualPositionSource`) y `Source/World/Camera/FixedFollowCamera3D.cs` (CameraRig). Sustituyen a `player_character_3d.gd`, `fixed_follow_camera_3d.gd` y `movement_grid_3d.gd` (borrados; copia en project-files `belium_csharp_movement/bak`). Desde GDScript se usan nombres C#: señales `GridStepStarted`/`GridStepCompleted`/`StepBlocked`/`ScriptedWalkFinished`; `call(&"SetControlEnabled")`, `call(&"WalkScripted")` + `await Signal(p, &"ScriptedWalkFinished")`, `call(&"SetSpriteVisible")`, `call(&"ResetVisualInterpolation")`, `rig.call(&"SnapNow")`; exports `CameraPath`, `TerrainPath`, `TargetPath`, `WalkSpeed`… Interpolación visual manual intacta. Los scripts 2D antiguos (`player_character.gd`, NPC, cámara 2D) siguen en GDScript.
- **C#** (desde 2026-12-06): `belium.csproj` (Godot.NET.Sdk 4.7.2, net8.0) y código en `Source/` (estructura y reglas SOLID en `Source/README.md`). Migrados: pisadas en hierba (`Source/World/Vegetation/GrassInteraction3D.cs`) y luciérnagas (`Source/World/Fauna/Fireflies/Fireflies3D.cs`); los `.gd` originales en `Scripts/World/` quedan sin uso. Exports C# en PascalCase en las escenas. Validador: `Tools/Overworld/validate_csharp_world_fx.gd`. Las luciérnagas no atraviesan colisiones sólidas (solo árboles, prefijo `Trees`) y huyen de los personajes (`Source/World/Actors/ActorTracker.cs`: todos los `CharacterBody3D` + grupo `ambient_actors`). Hojas de pisadas al doble de tamaño (0.10×0.28) y mínimo 1 por lado.
- **Zonas en subescenas y carga dinámica** (2026-12-09): cada zona del mapa principal es una subescena en `Maps/WorldMaps/` (leaftown, route_201, lake_verity, sandgem_town, outskirts). Leaftown, Route 201, Lake Verity y SandGem Town están marcadas *Load As Placeholder* y las carga `World/Systems/ZoneStreamer` (`Source/World/Streaming/ZoneStreamer3D.cs`): a 35 m de su CameraZone (mismo nombre) se cargan en segundo plano y a más de 40 m se descargan (en OpenGL se cargan todas al entrar y solo se esconden); Outskirts siempre cargado. Nada fuera de una zona debe tener NodePath a nodos de dentro: usar grupos (`firefly_obstacles`, `firefly_water`, `firefly_glow_receivers`) o las señales del streamer. Guía: `Docs/zone_streaming.md`.
- Máquina del usuario: Windows x64. **Blender 5.2.2**.
- Rutas:
  - Proyecto Godot: `C:\Users\Beltz\Documents\demo\belium` (esta carpeta).
  - Repo de Blender: `C:\Users\Beltz\Desktop\repos\blender` (exports en `exported\`).
  - Skills de gamedev: `C:\Users\Beltz\.agents` (ver §7).
- Convenciones de recursos: `Resources/Materials/3D/{Map,Models,Shared,Textures}`.
  - `Models/` guarda los `.glb` (y los PNG que Godot extrae, con prefijo `<glb>_<nombre>.png`).
  - `Textures/` guarda las texturas canónicas (`Grass Ground.png`, `Dirt Ground.png`…). No duplicar texturas con prefijo.
  - `Shared/Materials/*.tres` son materiales externos enlazados por el nombre exacto del material dentro del GLB (`_subresources.materials` del `.glb.import`).
  - Las cabañas usan `gltf/embedded_image_handling=0`. `tree_1.glb.import` tiene `generate_lods=true` por defecto.
- Herramientas headless existentes: validadores 3D en `Tools/Overworld/` y `Tools/Characters/` (patrón `extends SceneTree`), `Tools/fill_tree_gap.gd` (edita regiones de Terrain3D y guarda con `ResourceSaver.save`) y `Tools/inspect_terrain_instances.gd`.
- Shaders propios: `Shaders/water_pond.gdshader` (3D); viento: `tree_wind`, `grass_wind`, `wind_lines` (§4.8). El resto son shaders 2D de UI (`eye_shadows`, `menu_icon_silhouette`, `screen_glows`).

## 3. Reglas de trabajo (no negociables)

1. **Exportación desde Blender**: todo lo trabajado se exporta en **`.glb`** dentro de `exported/` (repo de Blender). **Antes de exportar algo, el usuario debe haberte dado el nombre del archivo y la autorización.** Los PNG/JSON de apoyo también se piden con nombre.
2. Los assets de las colecciones de Blender son gratuitos y el usuario tiene licencia de uso.
3. **El editor de Godot pisa el disco.** Mantiene escenas y regiones de Terrain3D en memoria y las sobrescribe al guardar o ejecutar. Antes de tocar un `.tscn` o un `.res` con el editor abierto, avisa al usuario de que cierre la pestaña **sin guardar** o use *Escena → Recargar escena guardada*, y hazlo antes de cualquier Ctrl+S o de ejecutar. (Ya costó dos incidentes: puertas y hierba.)
4. No borres archivos del usuario sin pedirlo. Los `.bak` y sobrantes de §10 los borra él.
5. Antes de sobrescribir un archivo: haz respaldo `.bak` si es una escena o región, y verifica releyendo (md5 o diff).
6. **Ningún shader se ha compilado fuera del editor.** Al escribir uno, compílalo con `godot --headless` (ver skill `godot-shaders`) y revisa que no haya `SHADER ERROR`.
7. Decisiones ya tomadas por el usuario, no las reabras:
   - El estanque se resuelve con la herramienta **Height de Terrain3D**; **no** crear una cuenca/estanque aparte.
   - El agua está en y local **−0.5**. No volver a proponer subirla.
   - La **hierba procedural en Godot fue descartada** el 2026-11-24 («No me gustó»). No retomar salvo que lo pida.

## 4. Estado del trabajo por área

### 4.1 Estanque de Hojaverde (mapa 3D principal) — hecho, agua por validar
- La meseta del mundo está a **y = 10** y el estanque es un hueco de 3 m (fondo a **y = 7**), hecho solo con alturas de Terrain3D (sin mallas ni huecos/`holes`).
- Datos: `Maps/map_001_3d_data/terrain3d-01_00.res` (región x=−1, z=0; tamaño 256, espaciado 1 m).
  - Boca: x −18…−8, z 3…13 (10×10 m). Fondo plano: x −17…−9, z 4…12 (8×8 m). Centro (−13, 8).
  - Valores exactos: meseta `10.000007629394531`, fondo `7.000007629394531`.
  - El fondo tiene textura Dirt Ground pintada (control map `0x08400000`, 81 vértices).
- **Límite geométrico explicado al usuario**: un heightmap no tiene paredes verticales (una pared ocupa ≥ 1 celda), así que con boca de 10 m el fondo plano es de 8 m. Con triangulación de diagonal uniforme, dos esquinas opuestas de la boca quedan achaflanadas (~1 m) si el agua está por debajo del borde. Los *holes* tampoco lo arreglan: Terrain3D solo quita los triángulos que tocan un vértice-hueco y sobrevive el de la meseta que no toca ninguno.
- **Agua**: nodo `LeaftownPond` (MeshInstance3D, PlaneMesh 10×10) en `World/Leaftown/Props/Leaftown`, posición local (−13, −0.5, 8) (`Props` está en y = 10, así que el agua está en y = 9.5 del mundo). Material: `Resources/Materials/3D/Shared/Materials/water_pond.tres`, que contiene **solo la referencia al shader**.
- **Shader** `Shaders/water_pond.gdshader` (v4, propio): no usa texturas ni parámetros externos; todos los valores por defecto están dentro. Ver técnicas en §5.4.
  - `uniform int rows : hint_range(0, 8) = 0` controla las filas de espuma (0 = ninguna). Dinámica a propósito, para usar distintos valores en distintos sitios con agua; si hace falta un valor por nodo con el mismo material, convertirla en `instance uniform`.
  - Estado: **la v4 nunca se ha compilado en Godot**. Falta que el usuario valide cómo se ve y que compila.
- El `water_shader.gdshader` del usuario (copia del CC0 «Simple Water with Mesh form» de DASTER) quedó sin tocar y sin uso.
- Pendiente: decidir si el jugador puede entrar al agua (las paredes de ~71° probablemente lo impiden) y si se añade rampa.

### 4.2 Textura FoliageGrass en Terrain3D — hecho
- Ranura nueva «Foliage Grass» (id 2, `uv_scale = 0.25`) en el mapa 3D principal.
- Archivos en `Resources/Materials/3D/Textures/`: `FoliageGrass_albedo_height.png`, `FoliageGrass_normal_roughness.png` y `flat_normal_256.png` (las ranuras 0 y 1 ahora usan ese normal plano de 256 px; el antiguo `flat_normal.png` era de 16×16 y rompía el array). Todo a 256×256, BPTC, con `.import` propios.
- Procedimiento completo y script de empaquetado en §5.2.

### 4.3 Texturas exportadas desde Blender — hecho
- 195 PNG (~520 MB, 52 materiales de `Material-LIB.blend`) en `exported/New Textures` del repo de Blender, con nombre `<Material>_<Mapa>.png` (`BaseColor`, `Metallic`, `Roughness`, `Normal`, `Alpha`). Son los PNG originales empaquetados en el `.blend`, sin recomprimir. `Dots Stroke` no tiene texturas.

### 4.4 Menú del overworld con hora y fecha del juego — implementado
- Tarjeta de tiempo (`Scenes/GUI/time_card.tscn`, `Scripts/time_card.gd`): estación, temperatura, clima, hora y fecha («Lun, 1 de primavera»). Entera en el menú (Enter o F); en el mapa sigue visible, más pequeña y atenuada, y cede el sitio al aviso de zona. Guía: `Docs/menu_overworld.md`.
- Tarjeta del personaje (`Scenes/GUI/character_card.tscn`, `Source/UI/Overworld/CharacterCard.cs`): nombre, vida (0-100) y Poké Balls del equipo, arriba a la derecha del mapa. Guía: `Docs/menu_overworld.md`.
- `Scripts/ui_root.gd` (`OverworldUIRoot`): `_refresh_time_card()` lee `Clima.GetStatus()` cada 0,2 s y elige el modo; en un mapa sin `Clima` usa Sky3D o el reloj del sistema, solo en el menú.
- **Tarjetas laterales e iconos (2026-12-26):** «Cajas» (E) y «Mapa» (Q) en el borde izquierdo. E abre el submenú de cajas (`Source/UI/Boxes/`, los Pokémon de cada caja se ven en su casilla con su PNG, y abren su modelo 3D, que gira con el ratón; menú flotante con Mover entre equipo y cajas, uno o varios; Datos, Quitar objeto y Cambiar nombre aún sin función; debajo, selección simple/múltiple, Ordenar y Buscar, 2026-12-27); Q aún no hace nada. 40 iconos nuevos en `Resources/Materials/Icons`. Guía: `Docs/menu_overworld.md`.
- **Submenú de Guardado (2026-12-31):** «Guardar» abre `Scenes/GUI/sub_menu_save.tscn` (`Source/UI/Save/`) y no guarda por sí sola: equipo, medallas, datos de la partida y tarjeta del personaje con sus colores. Los sonidos de los menús van por el bus `Interface`. Guía: `Docs/menu_overworld.md`.
- **Submenú de Opciones (2026-12-31):** «Opciones», en el menú del mapa y en la pantalla de inicio (`load_new_play.gd`), abre `Scenes/GUI/sub_menu_options.tscn` (`Source/UI/Options/`): Gráficos, Juego, Música y Controles (sin función) en una lista diagonal. Las de juego van en `options` de la partida; calidad y renderizador, en `user://opciones.cfg` y `user://motor_grafico.cfg`. Cambiar el renderizador pregunta, guarda la partida y reinicia el juego (2027-01-01). Un efecto nuevo que pese debe leer `GraphicsQuality.Current`, y un shader que use la profundidad, lea la pantalla o multiplique sobre ella necesita el caso de OpenGL (`Shaders/compatibility_output.gdshaderinc`). En OpenGL el mapa se prepara entero al entrar (`Source/Graphics/Preparation/`); un material creado por código que no esté en el mapa va en `ShaderWarmup.ShadersOnDemand`. Tirones medidos en `.godot/medidas/` al jugar desde el editor. Guía: `Docs/menu_overworld.md`.
- La hora de Sky3D la escribe `Clima`; no usar `system_sync` ni reanudar su reloj.
- Observación sin verificar: el UIRoot busca `get_player()` en la raíz del mapa y esta no lo publica, así que el menú no bloquea el movimiento de Cynthia.

### 4.5 Puertas de las cabañas — implementado (v2), **sin probar en Godot**
- Cada puerta es un `DoorEntrance` (`Scripts/Overworld/door_entrance.gd`, `Area3D`) con un hijo `Trigger` (caja 1×1.5×1 m) sobre la baldosa frente a la puerta. El Area3D no usa física; solo se lee la forma.
- Secuencia: Cynthia empuja hacia la puerta (+X) → el edificio bloquea y el jugador emite `StepBlocked` → `DoorEntrance` comprueba dirección y que el centro del jugador esté en la caja → desactiva control, `Door_Open`, `WalkScripted()` (espera la señal `ScriptedWalkFinished`) hasta el centro de la hoja, oculta el sprite, `Door_Close`, `_finish_entry()`.
- `Source/World/Movement/OverworldPlayer3D.cs` (C# desde 09-12-2026): señal `StepBlocked`, `_scriptedMotion`, `WalkScripted(destino, duración)` (tween en física, sin colisión) + señal `ScriptedWalkFinished`.
- Nodos en el mapa 3D principal: `World/Leaftown/Doors/{DoorLucasDawnHouse, DoorBarryHouse, DoorHouse1, DoorHouse2}`. Centros de caja (x, z): (−1, 18), (14, −5), (−1, −5), (14, 18).
- Las colisiones de los edificios son `CollisionShape3D` de un único `StaticBody3D` (`World/Leaftown/Collisions/LeafTown`); no se tocaron.
- **Variante TEMPORAL a retirar**: `DoorEntrance._temporary_fade_and_quit()` (fundido + `get_tree().quit()`), usada mientras `interior_scene_id` esté vacío. Para sustituirla: registrar el mapa del interior en `SceneLoader` como `MAP`, asignar `interior_scene_id` e `interior_spawn` en cada puerta, y borrar la función y su llamada en `_finish_entry()`.
- Por verificar: que cada caja esté sobre el camino, que la caminata deje a Cynthia en el centro de la puerta y que exista `walk_up` (hoy la crea el catálogo de personajes, §2). Falta la secuencia de **salida** del interior.

### 4.5b Pueblo Arena (SandGem Town) — puertas, colisiones y luz del techo (2026-12-05), **sin probar en Godot**
- Mapa `Maps/Map_001_leaftown_201_verity_sandgemtown_202.tscn`. Backup: `.before_sandgem_doors.bak` (y `door_entrance.gd.before_sandgem_doors.bak`).
- Colisiones: cajas en `World/Leaftown/Collisions/Sandgem Town` (lab, centro, mart + letrero + pantalla de piso, casa de techo azul). Todas las puertas miran a −X; se entra hacia +X.
- Puertas: `World/Leaftown/Doors/SandGem Town/{DoorProfRowanLab (68,71), DoorPokemonCenter (68,79), DoorPokeMart (68,94), DoorBlueRoofHouse (52,79)}`.
- `door_entrance.gd` busca animaciones por sufijo (`*Door_Open`/`*Door_Close`), elige la variante visible (BRH/BRHO) y mide la distancia con las mallas que mueve la animación.
- `poke_mart` se movió de la raíz a `Buildings/SandGem Town` (misma posición en el mundo).
- Humo del lab: nodo `ChimneySmokeLoop` (`Scripts/World/glb_loop_animation.gd`) con AnimationPlayer propio en bucle, para que las puertas no lo corten.
- Luz lineal del techo del centro: Glow en el Environment (umbral HDR 2.5) + 14 OmniLight3D en `World/Leaftown/Lights/SandGem Town/PokemonCenterRoofLine` (se encienden de noche con el resto de Lights). El controlador del lab añade `PC Night Light` y `Night Light` (mart) a su capa nocturna.

### 4.5c Casa azul a escala 1 y escalones de entrada (2026-12-08), **por validar por Andi**
- `Blue Roof House.blend` (BRH y BRHO) escalado ×0.635 en los datos de malla: 4.89 m de alto (cabin_1 = 4.45 m), planta 6.07×4.88 m. Fachada reestructurada (2026-12-08, pedido de Andi): puerta 1.2×1.64 m hasta lo alto del muro, con el mismo hueco (0.43 sin escalar) hasta el poste de la esquina que hasta la viga; pomo esférico de 0.31 m como el del lab, viga de atado subida bien por encima del dintel (z 3.55–3.80 sin escalar, a pedido de Andi, extremos cortados paralelos al tejado), postes hasta la viga, escalón 2.2 m; cambios en el texto `brh_build.py` del .blend (regenera y luego se escala ×0.635). Respaldos extra `*.before_door.*`. Respaldos: `Blue Roof House.before_scale.blend`, `exported/blue_roof_house.before_scale.glb`, `blue_roof_house.glb.before_scale.bak` en el proyecto.
- Mapa: nodo `blue_roof_house` a escala 1 en (55, 0.5, 80.49225), con el hijo `Blue Roof House Old` oculto (override `visible = false` en el mapa, pedido de Andi; respaldo `.before_brh_hide_old.bak`); puerta centrada en z 79 frente a la caja de `DoorBlueRoofHouse` (52, 79). Colisión `CollisionBlueRoofHouse` (54.88, 3.125, 80.49225), caja 4.56×5.25×5.35 (empieza en el borde del escalón, x 52.6). Respaldo: `.before_entrance_steps.bak`.
- Escalones: `EntranceSteps3D` (C#, `Source/World/Ground/`), grupo `elevated_ground_3d`; zonas para lab, mart y casa azul. El jugador suma su altura en `GroundPosition()` y en `WalkScripted()`. Guía: `Docs/entrance_steps.md`.
- Imágenes compartidas (2026-12-27): `blue_roof_house.glb` del proyecto usa 13 imágenes en vez de 26 (BRHO y BRH compartían copias idénticas; ~11 MB de VRAM). El `.blend` y la copia de `exported\` no se tocaron: si se vuelve a exportar la casa, los duplicados regresan y hay que repetir la limpieza (`dedup_glb_images.py`, en los archivos del proyecto de Claude, `belium_vram/`). Texturas del Centro Pokémon y del cielo de Sky3D reducidas con `process/size_limit` en su `.import`.

### 4.6 Caminos de tierra
- **Hojaverde (2026-12-27): sin decal.** El camino está pintado en Terrain3D (id 2) y el borde lo dibuja `Shaders/Terrain/terrain_paths.gdshader` (`shader_override` del material del terreno). Ranura nueva: Dirt Path 256 (id 2). Todas las texturas de la lista deben medir lo mismo (256×256). Leer `Docs/terrain_paths.md` antes de tocar caminos o la lista de texturas. El mismo shader dibuja la cara de tierra de los desniveles (grupo `ledge`), solo en los escalones marcados con el bit de navegación de Terrain3D (herramienta Paint Navigable Area); no borrar esas marcas ni usar ese bit para otra cosa. Andi quitó también los decales de la Ruta 201. **Desniveles por validar por Andi.**
- Historial del decal `DirtRoad` (ya quitado de `leaftown.tscn`; el PNG se conserva):
- 156 decales planos del usuario (bajo `World/Leaftown/Roads/Leaftown`) → **un solo `Decal` `DirtRoad`** con borde oscuro horneado en la textura (un `Decal` no admite shaders).
- Textura nueva `Resources/Materials/3D/Textures/dirt_road_leaftown.png` (1391×1766, ≈56 px/m). Nodo: centro (6.4898257, 0, 7.9204874), size (24.845583, 1, 31.53736), `cull_mask = 524288` (capa 20), `normal_fade = 0.5`, distance fade 80/20.
- No se tocó `dirt_road.png` (el usuario lo necesita para futuros caminos) ni los nodos ocultos `DirtRoad2/3/4`.
- El respaldo de trabajo de ese cambio se conserva fuera de la escena activa.
- Técnica y script en §5.3.

### 4.6b Saltar los desniveles — implementado 2026-12-28, **por validar por Andi**
- Cynthia salta hacia abajo los desniveles marcados (misma regla que la cara de tierra), dos casillas (pedido por Andi), y el Pokémon espera arriba; cuando ella vuelve a andar, va al borde y salta con `jump_up` y `jump_down`. Desde abajo no se sube.
- Pendiente: el sonido, que buscará Andi. Señales listas en `Player3D` y `PokemonFollower`: `LedgeJumpStarted` y `LedgeJumpLanded`.
- Guía, ajustes y prueba: `Docs/saltar_desniveles.md`.

### 4.7 Hierba procedural y tulipanes — Blender hecho, Godot **descartado**
- Blender: `hierba_mechon.glb`, `tulipan.glb`, `hierba_degradado.png`, `tulipan_paleta.png` y `hierba_plano_instancias.json` en `exported/` (repo de Blender). La escena de trabajo es `animegrass.blend` (originalmente en `C:\Users\Beltz\Downloads`).
- La integración en Godot (shader de viento, populador de instancias en Terrain3D) se hizo el 2026-11-24 y el usuario pidió **revertirla**. El `.tscn` ya está revertido; quedan archivos sobrantes (§10) y ≈57 instancias inofensivas del id 1 en las regiones de Terrain3D (se borran con clic central sobre su tile en el dock).
- Otros `.glb` en `exported/` que no son de esta tarea: `breakable_rock`, `cabin_1..8`, `mailbox`, `molino`, `prof_rowan_lab`, `tall_grass`, `tree_1`.

### 4.8 Viento global y líneas de viento — implementado 2026-11-28, **por validar en Godot**
- Autoload `Viento` con 3 estados (`State.NIGHT_BREEZE`, `MODERATE_BREEZE`, `STORM`), valores en `Resources/Wind/*.tres` (`WindPreset`), transición suave de 4 s. Publica uniforms globales `global_wind_direction/strength/time/gust/turbulence` (declarados en `[shader_globals]` de `project.godot`).
- Vegetación: `tree_wind.gdshader` usa el viento global; la hierba alta de Terrain3D usa `tall_grass_wind.tres` (`grass_wind.gdshader`) en lugar del StandardMaterial3D.
- Líneas: nodo `World/Systems/WindLines` (`WindLines3D`) en el mapa 3D principal, sigue a Cynthia; shader `wind_lines.gdshader`.
- La fuerza la decide `Clima` con `Viento.set_level()`. F2/F3/F4 ya no son del viento (§4.11). Detalle en `Docs/wind_system.md`.
- Shaders compilados sin errores con Godot 4.7.2 (Vulkan/Forward+) en una escena de prueba fuera del proyecto.

### 4.9 Agua v5 (estanque y Lago Veraz) — rehecha 2026-12-06, **validada por Andi** («se ve hermoso»)
- Núcleo común `Shaders/Water/water_core.gdshaderinc`; `water_pond.gdshader` y `water_lake_verity.gdshader` solo fijan valores con `#define W_*` (los defaults viven en el shader; los `.tres` solo referencian el shader).
- Claridad real por profundidad (`DEPTH_TEXTURE` + absorción por canal, `clarity`), refracción, cáusticas, 8 ondas de Gerstner con dispersión (no lineales), `chaos` 0–3 (pensado para subirlo mucho en el mar), arrugas que reaccionan al instante a las ráfagas, destellos en `light()`, espuma de orilla por profundidad real + crestas blancas con viento fuerte.
- C#: `Source/World/Water/{SeaState,WaterSurface3D}.cs` en `LeaftownPondWater` y `LakeVerityWater` (inercia del oleaje, `Exposure`); publican los instance uniforms `sea_wind`/`sea_direction`. Sin el nodo, el shader lee los globales del Viento.
- Velocidad del oleaje: instance uniform `sea_clock` que avanza `WaterSurface3D` a `CalmWaveSpeed + WaveSpeedPerWind × viento` (lago 0.4 + 0.28; estanque 1 + 0 = sin cambio). 2026-12-06: Andi pidió el lago más lento y tranquilo con viento suave y más espuma en los bordes (respaldos `*.before_water_v5_calm.bak`).
- Mallas subdivididas (estanque 30×40, lago 84×152). No usar `depth_draw_always` en el agua: mete la superficie en el depth prepass y el agua deja de ver el fondo.
- Coste medido: ~2.4 ms GPU con el lago llenando la pantalla, ~1 ms el estanque (portátil del usuario, 1080×720).
- Validador: `Tools/Overworld/validate_water_v5.gd`; capturas: `Tools/Overworld/capture_water_v5.gd` (ventana, no headless). Respaldos `*.before_water_v5.bak` (shaders, `water_lake_verity.tres`, mapa).

### 4.10 Pokémon 3D: shader por capas y nodo base — hecho 2026-12-06, **por validar por Andi**
- Modelos en `Resources/Pokemon/3D/pmXXXX/` (pm0321, 0350, 0376, 0407, 0445, 0448). El color de los modelos con el grupo de Blender `ScVi(Eye)ShaderbyChicoEevee` sale de una máscara `*_lym.png` + 4 colores del grupo; el glTF lo perdía.
- Shader `Shaders/Pokemon/pokemon_layered.gdshader`; materiales `pmXXXX/materials/*.tres` enlazados como externos en el `.glb.import` (respaldo `.before_pokemon_shader.bak`); texturas originales en `pmXXXX/textures/`. pm0321 (grupo `mirrorTexture`, UV reflejada) usa el mismo shader con los parámetros `uv_*`.
- Escena `pmXXXX/pmXXXX.tscn` con `Source/Pokemon/Pokemon3D.cs` (forma visible, shiny por `PokemonPalette`, `data.json` vacío). Sin animación, movimiento ni colisión (pedido de Andi).
- Mallas ocultas en el `.blend` (p. ej. ojos `eye_b` de pm0376) se ocultan al importar: `pmXXXX/import_hints.json` + `Tools/Pokemon/pokemon_post_import.gd` (`import_script/path`).
- **Fuego (regla de Andi, 2026-12-25):** todo Pokémon con fuego visible lleva `Shaders/Pokemon/pokemon_fire.gdshader` (llama que crepita); `Source/Pokemon/Appearance/PokemonFlame3D.cs` le añade solo humo ligero, pavesas y luz. Guía: `Docs/pokemon_3d.md` §Fuego.
- **Luz siempre encendida (regla de Andi, 2026-12-26):** un Pokémon con `visual.light` da luz a cualquier hora (`PokemonLight3D`), sin seguir a las luces del mapa; `is_uniform: false` parpadea. Guía: `Docs/pokemon_3d.md` §Luz de los Pokémon.
- **Distancia del seguidor (regla de Andi, 2026-12-26):** todos van con el mismo hueco que la línea de Squirtle, sin tocar a Cynthia. `follower_reach.json` + `PokemonFollowerReach`; con cada Pokémon nuevo, ejecutar `measure_follower_reach.gd` y `test_follower_contact.gd`. Guía: `Docs/pokemon_3d.md` §Distancia del seguidor.
- **Posición y mirada del seguidor (reglas de Andi, 2026-12-29, por validar):** se aparta al segundo si Cynthia queda cerca o encima, espera un segundo si ella da media vuelta y siempre mira hacia donde se mueve. Con cada Pokémon nuevo, `test_follower_position.gd`. Guía: `Docs/pokemon_3d.md` §Posición y mirada del seguidor.
- **Descanso del seguidor (2026-12-28, por validar por Andi):** idle al azar cada 15 s sin moverse el jugador, dormir a los 2 min y despertar al andar; el menú abierto cuenta. Guía: `Docs/pokemon_3d.md` §Descanso y sueño del seguidor.
- **Seguidor volador (2026-12-29, por validar por Andi):** los Pokémon con clips de tierra y de vuelo preguntan tras el rugido si te siguen volando o caminando; vale para toda su línea evolutiva (`character.flying_lines`). Altura en `visual.overworld.fly_height`. Guía y pruebas: `Docs/seguidor_volador.md`.
- **Color fiel al PNG (regla de Andi, 2026-12-26):** con cualquier luz el modelo conserva el color de su PNG de HOME. `PokemonColorFit` + `color_fit.json`; un Pokémon nuevo necesita su entrada (`fit_pokemon_color.py`). Guía: `Docs/pokemon_3d.md` §Color fiel al PNG.
- **Estándar (regla de Andi, 2026-12-26):** con cada Pokémon o mega nuevo se recorre entera la lista de `Docs/pokemon_3d.md` §Estándar, sin que lo pida.
- **Habilidades:** formato, momentos y cálculo en combate en `Docs/habilidades_combate.md`; añadir allí cada habilidad nueva. El combate aún no lee `abilities.json`.
- Shiny: los `.blend` no los traen; plantillas en `pmXXXX/palettes/pmXXXX_shiny.tres`. Detalle y cómo añadir Pokémon: `Docs/pokemon_3d.md`.

### 4.11 Clima y estaciones, versión 1 — implementado 2026-12-26, **por validar por Andi**
- Autoload C# `Clima` (`Source/Weather/`): única fuente de fecha y hora (la escribe en Sky3D; la hora inicial sale de la partida), 4 estaciones de 28 días, pronóstico guardado de 7 días, frentes por `CameraZone`, temperatura y 13 climas con partículas, luz, nubes, viento y sonido.
- Teclas de prueba en debug: F2 a F7 y 1 a 7 climas, I/J/K/L estaciones, 9 siguiente tramo, 0 pronóstico, Mayús para ignorar condiciones. **F8 no**: el editor cierra el juego con ella.
- Pendiente: texturas de nieve y otoño del suelo, noticias, combate y el interruptor de destellos suaves en Opciones.
- Guía, API y pruebas: `Docs/clima_estaciones.md`.

## 5. Técnicas usadas (receta de cada una)

### 5.1 Leer y parchear una región de Terrain3D desde fuera de Godot
- El archivo `terrain3d-*.res` es un contenedor **RSCC**: cabecera de 16 bytes (magic, modo = 2 zstd, tamaño de bloque = 4096, tamaño total sin comprimir), tabla de tamaños de bloque (uint32 por bloque), bloques zstd y pie `RSCC`.
- **Alturas**: 65 536 floats (256×256) desde el byte **680** de los datos descomprimidos. Celda (px, pz) en `680 + 4*(pz*256 + px)`, con `px = x − 256*rx`.
- **Control map**: 65 536 uint32 desde el byte **262978** (el marcador 262144 está en 262974). Bits: base `<<27`, overlay `<<22`, blend `<<14`, ángulo UV `<<10`, escala UV `<<7`, hueco `<<2`, navegación `<<1`, autoshader `<<0`. Valores vistos: `0x00000001` (autoshader), `0x08400000` (Dirt Ground pintado).
- Node 22+ trae `zlib.zstdDecompressSync/zstdCompressSync`. Recomprime solo los bloques afectados, guarda un `.bak`, escribe con guarda de mtime y verifica releyendo.
- Regla de oro: tras parchear, el usuario debe recargar la escena antes de cualquier Ctrl+S.

### 5.2 Material de Blender → textura de Terrain3D
1. **Exportar** los PNG originales del `.blend` (script en Blender con el MCP): para cada nodo de imagen, seguir sus enlaces hasta el Principled BSDF (pasando por `NORMAL_MAP` y nodos intermedios) y guardar `image.packed_file.data` tal cual; verificar la firma PNG. Una imagen que alimenta varias entradas se guarda una sola vez como `_BaseColor`. El normal de la librería es **OpenGL (+Y)**, que es lo que espera Terrain3D.
2. **Copiar** BaseColor, Normal y Roughness a `Resources/Materials/3D/Textures/`.
3. **Mirar qué usa el terreno**: todos los albedo del array deben tener el mismo tamaño y formato, y todos los normal también. Aquí: 256×256, `compress/mode=2`, `compress/high_quality=true` (BPTC).
4. **Empaquetar** (Python con numpy y Pillow):
   - `<prefijo>_albedo_height.png`: RGB = albedo, **A = altura** (no es transparencia).
   - `<prefijo>_normal_roughness.png`: RGB = normal OpenGL, **A = roughness**.
   - Reducir al tamaño del terreno por **promedio de bloques** (2048 → 256 = bloques 8×8; exacto y respeta el tileo). Albedo promediado en luz lineal; normal promediado y renormalizado.
   - La librería no trae mapa de altura: se **reconstruye desde el normal** (Frankot-Chellappa por FFT, periódico) y se normaliza con percentiles 1–99 al rango 0.15–1.0, para que el alfa nunca sea 0 (de ahí venía el albedo «transparente»).
   - También se genera `flat_normal_<tamaño>.png` (127, 127, 255, 255).
5. **`.import`** junto a cada PNG, sin `uid` ni `path` (Godot los completa): `importer="texture"`, `compress/mode=2`, `compress/high_quality=true`, `compress/normal_map=2` (**Disabled**, también para el normal empaquetado), `mipmaps/generate=true`, `process/fix_alpha_border=false`.
6. **Ranura en Terrain3D**: en el editor (nodo `Terrain` → Textures → Add New) o en el recurso de datos del mapa: `ext_resource` nuevos más un `Terrain3DTextureAsset` (`name`, `id`, `albedo_texture`, `normal_texture`, `uv_scale`).
7. **Verificar**: los `.import` reescritos con `uid`/`path.bptc`, y los `.bptc.ctex` en `.godot/imported/` (un 256×256 BPTC con mipmaps pesa 87 460 bytes).
- Errores que ya ocurrieron: albedo 2048 en DXT5 frente a ranuras 256 BPTC; alfa en 0 sin mapa de altura; normal plano de 16×16 junto a uno de 256; importar el normal con «Normal Map = Enable».
- Para subir la resolución hay que subir **todas** las texturas del terreno al mismo tamaño y reimportarlas igual.
- El script completo (`pack_terrain3d.py <origen> <salida> <tamaño> <prefijo>`) está en el doc del Project `claude/terrain3d_foliagegrass.md`; si hace falta, pídele al usuario que lo copie al repo.

### 5.3 Combinar decales en uno con borde oscuro horneado
- Un `Decal` no admite shaders propios (solo albedo/normal/ORM/emisión y modulate), así que el efecto va en la textura.
- Mapeo asumido de Godot para un decal sin rotación: **u = +X, v = +Z**, textura estirada al tamaño del nodo.
- Algoritmo (Python con numpy, scipy, opencv, Pillow; entrada: JSON con `origin` y `size` por decal, **en orden de nodos**):
  1. Componer con mezcla alfa «over» en premultiplicado, usando `cv2.warpAffine` por decal a ≈56 px/m.
  2. Rellenar huecos **interiores** de la silueta con un cierre morfológico (radio 0.35 m); una zona añadida se rellena si toca poco el exterior «grueso» (disco de 0.6 m) respecto a su largo (ratio ≤ 0.40). Los entrantes del borde exterior se conservan. El color del relleno copia tierra vecina desplazada.
  3. Borde oscuro: distancia al exterior dentro de la máscara, degradado de 0.30 m con ancho irregular por ruido, tinte multiplicativo ≈ (0.66, 0.56, 0.48), fuerza 0.85.
  4. Rellenar el color bajo la transparencia con el píxel opaco más cercano (evita halos por mipmaps).
- El script (`bake_leaftown.py`) está en los docs del Project `claude/dirt_road_leaftown_bake.md` y `claude/dirt_road_bake.md`.

### 5.4 Shader de agua (`water_pond.gdshader`)
- **Ruido simplex 2D** (Ashima Arts / Ian McEwan, MIT) dentro del propio shader: el ruido de valor dejaba una rejilla cuadrada y líneas planas. La línea `x12.xy -= i1;` se escribió como `x12 = vec4(x12.xy - i1, x12.zw);` por precaución con el swizzle.
- Arrugas: 3 octavas (`ripple_cell` 0.25 m y mitad y cuarto, `ripple_height` 0.009, `ripple_speed`); las octavas más finas que un píxel se apagan con `fwidth` para que no centelleen. La normal sale por diferencias finitas (e = 0.02) y va a `NORMAL_MAP`.
- Filas de espuma: bucle con `MAX_ROWS = 8` y `break` según `rows`. Cada fila avanza hacia la orilla con su velocidad y fase, se deforma con su propio ruido (`row_wobble`, `row_drift`), deja estela (`row_trail`), se rompe en burbujas (`lace_cell`, `lace_cut`, `lace_fill`), y pasa de redondeada al centro a cuadrada cerca de la orilla (`row_round`, distancia al rectángulo redondeado).
- Franja de espuma de orilla siempre activa (`shore_width`, `shore_pulse`). Color turquesa → azul profundo (`shallow_color`, `deep_color`, `depth_falloff`). `plane_size` = lado del PlaneMesh (10).
- Es **lit** (reacciona a Sky3D) con `base_glow` y `foam_glow`; reflejo moderado (`gloss_roughness` 0.30, `gloss_specular` 0.35). `cull_disabled`.
- **Lección**: Godot reescribió `water_pond.tres` y descartó parámetros y `NoiseTexture2D` al cambiar el shader con el editor abierto. El juego lee el disco; el editor, la memoria. Por eso los valores por defecto viven en el shader y el `.tres` solo referencia el shader.
- Los valores se calibraron con una simulación aproximada en CPU (sin luz): son punto de partida.

### 5.5 Edición de escenas y recursos desde fuera del editor
- Los `.tscn` son texto: se editan con cambios mínimos (bloques de nodo y `ext_resource`), con respaldo y comprobación de que solo cambió lo esperado.
- El `.tres`/`.import` mínimo (sin `uid`) es válido: Godot lo completa al enfocar el editor.
- Escribe con guarda de mtime y vuelve a leer el archivo para comprobarlo.

### 5.6 Terrain3D 1.1.0 — datos útiles
- `Terrain3DMeshAsset`: `scene_file`, `material_override` (**uno solo**), `lod0_range…lod9_range` (0 = sin culling), `last_lod`, `last_shadow_lod`, `fade_margin`, `cast_shadows`, `height_offset`, `density`. Se usa la primera malla y se ignoran las transformaciones del nodo. LODs de artista: nodos hermanos con sufijo `LOD0`, `LOD1`… y `generate_lods=false` en el import.
- Instancias en celdas de **32×32 m**, sin colisión ni culling individual. API: `Terrain3DInstancer.add_transforms(mesh_id, transforms, colors, update)`, `clear_by_mesh/location/region`, `update_mmis()`. Datos: `region.instances[mesh_id][Vector2i celda]`.
- El color de instancia del MultiMesh se multiplica por el `COLOR` del vértice.
- Viento/interacción no vienen incluidos: van en un `ShaderMaterial` como `material_override`.
- Viento 2D existente (UI, no 3D): `Scripts/Overworld/overworld_wind_effect.gd` y `Scripts/wind_particles.gd` (`wind_direction = Vector2(1.0, −0.055)`, ráfaga `0.91 + sin(t*0.34)*0.07 + sin(t*0.13 + 1.7)*0.035`). Sky3D tiene `wind_direction = 2.356` rad (135°).
- Cámara del mapa: `CameraRig/Camera3D` fov base 42°, far 256 y seguimiento visual suavizado. El perfil cambia por `CameraZone` principal mediante `camera_offset`, `camera_fov` y `camera_transition_seconds`; `SandGem Town` conserva (−12, 12, 0), y la referencia de los demás perfiles está en `Docs/camera_regions.md`. Jugador `Player3D` (antes `CynthiaPlayer3D`) en (−1.965, 0, 14.485).

### 5.7 Trampas de Blender ya resueltas
- Instancias por partículas: escala = `particle_size × hair_length × (1 − random)`, con `hair_length = normal_factor*4` (fijar `normal_factor` DESPUÉS de `hair_length`).
- El eje X de la partícula es «arriba»: para mallas Z-up hace falta un proxy rotado Y+90° y `use_rotation_instance=True`.
- Las fuentes de instancias deben tener `hide_viewport=False` (ocultar con `hide_set(True)`) y `hide_render=True`.
- Blender 5.2: poner `image_settings.media_type='IMAGE'` antes de `file_format='PNG'`. Las imágenes generadas en memoria salían negras al empaquetar: guardar PNG temporal, recargar y entonces `pack()`.
- `child_nbr` no existe (usar `child_percent` / `rendered_child_count`). `get_screenshot_of_area_as_image` requiere `area_ui_type="VIEW_3D"`.
- glTF: `export_vertex_color='ACTIVE'` exporta `COLOR_0`; doble cara = `use_backface_culling=False`; Z-up → Y-up (Godot x, z, −y).

## 6. Plugin de Blender (MCP): instalación y uso

**Qué es.** Un add-on dentro de Blender que abre un servidor local (por defecto `localhost:9876`) y un servidor MCP que lo conecta con Claude. Permite inspeccionar la escena, ejecutar Python en Blender, tomar capturas y renderizar. En esta máquina está instalado como conector **«Blender»** de Claude Desktop (estado: activo). Por los nombres de las herramientas parece el **add-on oficial de Blender Lab** (requiere Blender 5.1 o superior; aquí es 5.2.2). Esa identificación es una deducción, no está verificada.

**Herramientas disponibles** (en Claude Desktop con prefijo `mcp__remote-devices__Blender__`; en Claude Code aparecerán como `mcp__blender__<herramienta>`):
- Escena y objetos: `get_objects_summary`, `get_object_detail_summary`.
- Archivo `.blend`: `get_blendfile_summary_datablocks`, `…_missing_files`, `…_of_linked_libraries`, `…_path_info`, `…_usage_guess` (y variantes `_for_cli`).
- Código: `execute_blender_code` (y `_for_cli`).
- Documentación: `get_python_api_docs`, `search_api_docs`, `search_manual_docs`.
- Capturas y vistas: `get_screenshot_of_area_as_image`, `get_screenshot_of_window_as_image`, `get_screenshot_of_window_as_json`, `render_viewport_to_path`, `render_thumbnail_to_path`.
- Navegación: `jump_to_tab_by_name`, `jump_to_tab_by_space_type`, `jump_to_view3d_object_by_name`, `jump_to_view3d_object_data_by_name`.

**Instalación en Claude Desktop** (según un artículo que probó el add-on oficial v1.0.0 en Desktop y en Code):
1. Settings → Connectors → buscar «blender» → instalar el conector.
2. En Blender 5.1 o superior: arrastrar a la ventana de Blender los enlaces de instalación de la página del servidor Blender Lab MCP. El primero añade el repositorio; el segundo instala el add-on.
3. Edit → Preferences → Add-ons → **MCP**: Host `localhost`, Port `9876`, Auto Start activado. Debe decir «Server is running».
4. Probar pidiendo `get_objects_summary`.

**Instalación en Claude Code.**
- `claude mcp add-from-claude-desktop` **no** lista los conectores instalados como extensión, porque solo lee `claude_desktop_config.json`. Hay que registrar el ejecutable que Claude Desktop extrajo.
- En macOS el artículo lo encontró en `…/Claude/Claude Extensions/ant.dir.gh.blender.blender-mcp/.venv/bin/blender-mcp`. **En Windows no está verificado**: la carpeta probable es `%APPDATA%\Claude\Claude Extensions\ant.dir.gh.blender.blender-mcp\` con el ejecutable bajo `.venv\Scripts\`. Para localizarlo:
  `Get-ChildItem "$env:APPDATA\Claude\Claude Extensions" -Recurse -Filter "blender-mcp*" | Select FullName`
- Registrar (usa `--scope user` para que la ruta absoluta no quede en el repo; el artículo usó `--scope project`, que escribe `.mcp.json`):
  `claude mcp add --scope user blender -- "<ruta al ejecutable blender-mcp>"`
- **Reiniciar la sesión de Claude Code**, comprobar con `claude mcp list` (o `/mcp`) que `blender` aparece conectado y probar `get_objects_summary`.
- Alternativa comunitaria (otro servidor y otro add-on, con herramientas distintas; no mezclar con el oficial): `claude mcp add blender uvx blender-mcp` (proyecto `ahujasid/blender-mcp`; requiere `uv`).

**Precauciones.**
- Blender debe estar abierto con el add-on activo; si no, las llamadas fallan.
- El código que genera el modelo se ejecuta en Blender **sin protecciones reales**. Trabaja sobre copias del `.blend` y guarda antes de scripts destructivos.
- No está documentado si dos clientes (Desktop y Code) pueden conectarse a la vez al mismo Blender. Usa uno por vez.

**Cómo se usa en este proyecto.**
- Flujo típico: `get_objects_summary` → inspeccionar con `get_object_detail_summary` → `execute_blender_code` para cambios → `get_screenshot_of_area_as_image` (con `area_ui_type="VIEW_3D"`) para comprobar.
- Aislar modelos dentro de las colecciones de Blender ya creadas y exportarlos a `.glb` en `exported/`, **solo con nombre y autorización previos** (regla §3.1).
- Las trampas de §5.7 aplican a cualquier script.

## 7. Skills de gamedev (carpeta `.agents`)

- En `C:\Users\Beltz\.agents\skills` hay **37 skills** en formato Agent Skills (`SKILL.md` con `name` y `description`): 36 de `gamedev-skills/awesome-gamedev-agent-skills` (16 de Godot, 15 de disciplinas, 4 de flujos de trabajo, 1 de géneros) y `find-skills` de `vercel-labs/skills`. Las instaló el CLI `npx skills` para otros agentes (Cursor, Codex, Gemini CLI, etc.), **no para Claude Code**.
- **Claude Code no lee `.agents/skills`.** Lee `~/.claude/skills/`, `.claude/skills/` del proyecto y plugins. Para activarlas:
  - `npx skills add gamedev-skills/awesome-gamedev-agent-skills -a claude-code -g` (el CLI requiere Node.js 22.20 o superior; `--list` muestra qué instalaría), **o**
  - plugin: `/plugin marketplace add gamedev-skills/awesome-gamedev-agent-skills` y luego `/plugin install godot@awesome-gamedev-agent-skills`, **o**
  - copiar a mano las carpetas de `.agents\skills` a `~/.claude/skills/`.
- En Claude Desktop no se cargan solas: se suben como ZIP en Customize → Skills, con descripción de máx. 200 caracteres y solo 6 campos de frontmatter; las que revisé tienen 300–400 caracteres.
- Más útiles aquí (apuntan a Godot 4.7): `godot-shaders` (incluye compilación headless), `godot-3d-essentials`, `godot-nodes-scenes` (revisa rutas `res://` y uids rotos con `scripts/check_godot_project.py`), `godot-resources`, `godot-gdscript-headless-testing`, `shader-programming`, `level-design`, `camera-systems`, `create-game-assets`, `game-docs`.

## 8. Plugin Godot AI (opcional)

- `addons/godot_ai` (v4.3.1, MIT) conecta clientes MCP, incluido Claude Code, con el editor de Godot en vivo: inspeccionar escenas, crear nodos, cambiar propiedades, ejecutar pruebas y buscar archivos.
- Está en el repo pero **no habilitado** en `project.godot`. Para usarlo: Project → Project Settings → Plugins → activar «Godot AI»; elegir el cliente (Claude Code) en el dock **Godot AI** y pulsar **Configure**. Arranca el servidor MCP solo y conecta por WebSocket. Requiere Godot 4.7+ y [uv](https://docs.astral.sh/uv/).
- No se ha probado en este proyecto. Es un addon de terceros que modifica el editor abierto: revisa qué permisos pide antes de habilitarlo. La regla de §3.3 sigue vigente para cualquier cambio que se escriba directamente en el `.tscn` o el `.res`.

## 9. Pendientes

**Por validar con el usuario:**
- Shader de agua v4 (compila y se ve bien) y el uniform `rows`.
- Menú con hora y fecha.
- Secuencia de puertas en las otras tres casas (`DoorBarryHouse`, `DoorHouse1`, `DoorHouse2`).
- Camino de Hojaverde pintado en Terrain3D (§4.6).
- Elección de la corrección del parpadeo del suelo (*floor-flicker*): el detalle no está en este archivo; pregúntale.

**Sin empezar (necesitan su visto bueno):**
- Sustituir `_temporary_fade_and_quit()` por el interior real, y la secuencia de salida.
- Hierba alta (`tall_grass.glb`): shader opcional, autoload y `Shared/Materials/tall_grass.tres`.
- Física/colisión del agua y rampa del estanque.

## 10. Archivos sobrantes (los borra el usuario a mano)

- Estanque: `Scenes/World/pond_basin.tscn` y respaldos históricos de la región de Terrain3D.
- Camino: respaldos históricos del proceso de horneado (se conservan fuera de la escena activa).
- Hierba descartada: `Scripts/Overworld/grass_field_populator.gd`, `Shaders/vegetation_wind.gdshader`, `Resources/Materials/3D/Shared/Materials/hierba.tres` y `tulipan.tres`, `Resources/Materials/3D/Models/hierba_mechon.glb` y `tulipan.glb` (con sus PNG duplicados `hierba_mechon_hierba_degradado.png` y `tulipan_tulipan_paleta.png`), `Resources/Materials/3D/Textures/hierba_degradado.png` y `tulipan_paleta.png`, `Resources/Vegetation/hierba_plano_instancias.json`.
- Antes de borrar nada, confirma con `git status` y con el usuario que no los usa.

## 11. Dónde está el detalle largo

Los docs del Project de claude.ai «Modelado 3D» (`claude/*.md`) guardan los scripts completos y el historial: `estanque_hojaverde`, `terrain3d_foliagegrass`, `menu_reloj_juego`, `puertas_cabanas`, `dirt_road_bake`, `dirt_road_leaftown_bake`, `hierba_procedural_contexto`. Claude Code no los ve salvo que se copien al repo (por ejemplo a `Docs/claude/`).
