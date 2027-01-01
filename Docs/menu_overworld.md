# Menú del overworld: tarjetas laterales e iconos

## Tarjetas «Cajas» y «Mapa» (2026-12-26)

- Escena `Scenes/GUI/menu_side_card.tscn` con `Scripts/menu_side_card.gd` (`MenuSideCard`). Dos copias en `Scenes/GUI/menu.tscn`: `BoxesCard` (E, celeste)
  y `MapCard` (Q, roja), pegadas al borde izquierdo. Cada una se configura con `option_id`, `title`, `key_text`, `accent_color` e `icon_texture`.
- **E abre el submenú de cajas**, solo con el menú abierto y solo con la tecla: un clic en la tarjeta no hace nada (pedido de Andi). La atiende
  `Scripts/menu.gd`. **Q (Mapa) no hace nada todavía**; las dos pruebas de abajo lo comprueban.
- Pruebas: `Tools/GUI/validate_menu_icons.gd` (textos, teclas, iconos y posición) y `Tools/Overworld/test_menu_lock.gd`.
- Capturas del menú real a 1080×720, 1280×720 y 1920×1080: `GODOT --path . -s res://Tools/GUI/capture_menu.gd` (con ventana). Salen en `Tools/GUI/_shots/`.
- Capturas de la tarjeta de tiempo en cada estado y estación: `res://Tools/GUI/capture_time_card.gd` (con ventana).

## Tarjeta de tiempo (rediseñada por Andi, 2026-12-26)

`Scenes/GUI/time_card.tscn` + `Scripts/time_card.gd` (`TimeCard`), 360×84, en `UIRoot/Interface/TimeCard`. A la izquierda, sobre el color de la
estación: su ícono, su nombre y la temperatura. A la derecha: el clima, la hora y la fecha («Lun, 1 de primavera»). Los colores están en
`SEASON_COLORS` y cambian con un fundido.

| Dónde | Cómo se ve |
|---|---|
| Menú abierto | Entera, a todo color |
| En el mapa | 20 % más pequeña, algo transparente y con menos color, para que no sea el foco |
| En el mapa, con el aviso de zona | Baja para dejarle su sitio y se atenúa más; al irse el aviso, vuelve |
| Batalla y pantallas de Pokémon, de cajas, de Guardado y de Opciones | Oculta |

- Todo cambio es una transición suave de 0,7 s (`move_seconds`, pedido de Andi). Tamaño, transparencia, color y sitio se ajustan en el inspector.
- `Scripts/ui_root.gd` decide cuándo se ve y le pasa `Clima.GetStatus()` cada 0,2 s. El aviso de zona se dibuja por encima.
- Va en un `CanvasGroup` con `Shaders/time_card.gdshader`: se atenúa entera, sin que unas piezas se transparenten sobre otras.
- Letra gruesa: Lilita One (`Resources/Font/`, licencia OFL). Los íconos de estación y clima se importan con mipmaps: sin ellos, a 40 px salen rotos.

## Tarjeta del personaje (pedida por Andi, 2026-12-27)

`Scenes/GUI/character_card.tscn` + `Source/UI/Overworld/CharacterCard.cs` (`CharacterCard`), en `UIRoot/Interface/CharacterCard`. En el mapa, arriba a la
derecha, a la misma altura y a la misma distancia del borde que la tarjeta de tiempo (25 px).

- **Nombre:** con la fuente de los menús (Smooch Sans, pedido de Andi). Es el `display_name` de `characters.json`, según el `player_character` de la partida.
- **Vida:** `character.hp`, de 0 a 100. Verde, amarilla desde el 50 % y roja desde el 10 %. Se cambia con `Partida.SetCharacterHp(hp)`; nada la usa todavía.
- **Poké Balls:** la de cada Pokémon del equipo (campo `ball`), en su orden y de izquierda a derecha. Con menos de seis, los sitios de la derecha quedan
  vacíos. La de un Pokémon debilitado sale en gris. Sin fondo blanco (pedido de Andi).
- **Cursor:** al pasarlo por una bola sale debajo el nombre de su Pokémon (el mote, si tiene).
- Se oculta en el menú (ahí está el panel de descripción), en la pantalla de Pokémon y en batalla. La actualiza `Scripts/ui_root.gd` cada 0,2 s.
- Capturas: `Tools/GUI/capture_time_card.gd`.

## Submenú de Guardado (primera versión, 2026-12-31)

`Scenes/GUI/sub_menu_save.tscn` + `Source/UI/Save/`. Lo abre la opción «Guardar» del menú, que ya **no guarda por sí sola** (pedido de Andi).

| Pieza | Clase | Qué muestra |
|---|---|---|
| Fondo | `SaveBackground`, `SavePalette` | Dos lados con los colores del personaje |
| Equipo | `SaveTeamRow` | El PNG de cada Pokémon del equipo, todos al mismo tamaño y centrados sobre un círculo igual para todos (Andi); un huevo o uno sin imagen, su Poké Ball |
| Medallas | `SaveMedalPanel` | Las 8 (`character.medals`); las que faltan, en silueta (`medal_silhouette.gdshader`). Detrás gira la Poké Ball del submenú Pokémon |
| Tabla | `SaveInfoTable` | Fecha, hora y temperatura (`Clima.GetStatus()`), CameraZone o subregión, tiempo de juego y especies capturadas. Se actualiza cada 0,25 s |
| Tarjeta | `SaveCharacterCard` | Imagen de `Resources/Img/cards`, nombre y Prestigio (`character.prestige`) con su ícono, `Resources/Materials/util/prestige.png`. Abajo a la izquierda, por delante, la foto del Pokémon seguidor (`character.follower`) |
| Botones | `SaveButton` | «Guardar tu progreso» y «Volver a tu aventura», que cierra también el menú |
| Aviso | `SaveIndicator` | Arriba a la derecha: «Guardando...» y luego «Partida guardada» o «No se pudo guardar» |

- **Colores (Andi):** Lucas azul y rojo, Dawn azul claro y verde, Cynthia azul marino y morado oscuro, Cyrus gris oscuro y azul oscuro. Se cambian en
  `SavePalette.cs`. Cynthia y Cyrus de jóvenes (`cynthia_young`, `belium`) usan la tarjeta de adultos hasta tener la suya.
- **Teclas:** ↑/↓ o W/S eligen, Enter o F confirman, Z o Esc vuelven al menú. También con el ratón. Mientras guarda no se puede salir.
- **Sonido:** `GUI_Save.wav` al terminar de guardar, por el bus `Interface`. Los clics de los menús (`GUI_Click`) también van por ese bus.
- «Guardando...» se ve 0,9 s como mínimo (`MinSavingSeconds`): escribir el archivo tarda mucho menos.
- **Personaje en la tarjeta (Andi):** va corrido a la derecha para dejar sitio al seguidor, sobre todo Cynthia y Cyrus. Se ajusta con `CharacterShift` en
  `SavePalette.cs`.
- La tarjeta no lleva número ni estrellas (Andi quitó el número de la referencia).
- Las medallas se importan a 256 px con mipmaps, y las tarjetas y el ícono de Prestigio con mipmaps: sin ellos, reducidas salen dentadas.
- Prueba: `GODOT --headless --path . -s res://Tools/Save/test_save_screen.gd` (usa una copia de la partida). Con `-- --shots` y con ventana guarda
  capturas de los cuatro personajes en `Tools/Save/_shots`.

## Submenú de Opciones (primera versión, 2026-12-31)

`Scenes/GUI/sub_menu_options.tscn` + `Source/UI/Options/`. Lo abre «Opciones» en el menú. Usa los colores y piezas del menú y del submenú Pokémon, no los de
la imagen de referencia (Andi). Las cuatro categorías van en **una sola lista inclinada** como la franja roja del menú, y lo que no cabe se desplaza por esa
misma diagonal (pedido de Andi). Las pestañas de arriba solo llevan a cada categoría.

**También se abre desde la pantalla de inicio (pedido de Andi, 2027-01-01):** «Opciones», junto a Continuar y Nueva Partida (`Scripts/load_new_play.gd`), abre
esta misma escena y Z o Esc vuelven a ese menú. Ahí no hay una partida en curso: se pone `SavesGame = false` y, al cambiar el renderizador, «Sí» solo
reinicia. Las opciones de juego quedan en la partida guardada, y «Nueva Partida» también empieza con ellas.

| Opción | Valores (el primero, por defecto) | Qué hace hoy |
|---|---|---|
| Calidad | Alto, Bajo, Medio, Ultra | Lista desplegable. Se ve al momento, al elegir. Tabla de abajo |
| Renderizador | Forward+, Compatibilidad | Pregunta con el panel de diálogo; con «Sí» guarda la partida y reinicia el juego. Abajo |
| Velocidad del texto | Media, Lenta, Rápida | Los diálogos (`Scripts/GUI/dialogue_panel.gd`): ×1, ×0,55 y ×2,2 |
| Estilo de Batalla | Cambio, Mantener | Solo se guarda, hasta que haya batallas |
| Enviar a Cajas | Manual, Automático | Solo se guarda, hasta que haya capturas |
| Motes | Dar, No dar | Solo se guarda, hasta que haya capturas |
| Pokémon voladores | Definir individualmente, Siempre | `Docs/seguidor_volador.md`. Su «?» emite `HelpRequested("flying_pokemon")`: ahí se engancha el tutorial |
| Álbum | Sinnohvation, Diamante Brillante y Perla Reluciente, Platino | Solo se guarda: aún no están todas las canciones |
| Controles | «Próximamente» | Nada (Andi: no se implementa aún) |

- **Clases:** `OptionsScreen` coordina; `OptionsCatalog` tiene categorías, opciones y **todos los textos**; `OptionsList` la lista y su barra; `OptionsRow` y
  `OptionsAlbums` las filas; `OptionsDropdown` la lista que se despliega bajo una fila con `IsDropdown`; `OptionsSlant` la inclinación; `OptionsTabs`, `OptionsHeader` y `OptionsGear` lo demás. Una opción nueva se añade en
  `GameOptionCatalog` (ids y valor por defecto) y en `OptionsCatalog` (textos).
- **Teclas:** ↑/↓ eligen, ←/→ cambian, Enter o F pasan al siguiente valor, Q y E cambian de categoría, R restablece **solo la categoría en la que se está**,
  Z o Esc guardan y vuelven al menú. Con el ratón: clic, rueda y arrastrar la barra.
- **Calidad se despliega (pedido de Andi, 2027-01-01):** recorrer la lista no aplica nada, para no pasar por todos los niveles hasta llegar al deseado. Se abre
  con un clic, ←/→, Enter o F. ↑/↓ o el ratón señalan un nivel y arriba se lee su explicación; un clic, Enter o F lo aplican. Z, Esc o un clic fuera la cierran
  sin cambiar nada.
- **Dónde se guarda:** lo de la partida en `options` de `partida.dat`, sin guardar el resto del progreso (`Partida.SaveOptions()`); el álbum, 0,4 s después de
  elegirlo; lo demás, al salir. Calidad y renderizador son del equipo y van fuera de la partida (`Docs/sistema_guardado.md` §2). Solo el renderizador
  guarda la partida entera, y avisa antes.
- Las carátulas se importan con mipmaps: sin ellos, reducidas salen con ruido. La carpeta `brilliantDiamont&shiningPearl` se llama así, con «t».

### Calidad y renderizador

Autoload `Graficos` (`Source/Graphics/GraphicsService.cs`); los valores, en `GraphicsQuality.cs`. **Alto es el aspecto con que se hizo el juego:** los valores
de `project.godot` y de los mapas.

| | Bajo | Medio | Alto | Ultra |
|---|---|---|---|---|
| MSAA | no | no | 2x | 4x |
| Resolución 3D | 75 % | 100 % | 100 % | 100 % |
| Sombra del sol y la luna (tamaño / alcance) | 1024 / 60 % | 2048 / 83 % | 2048 / 100 % | 4096 / 100 % |
| Sombras de faroles | no | 1024 | 2048 | 4096 |
| Sombras de nubes | no | sí | sí | sí |
| Lluvia, nieve, granizo y arena | 40 % | 70 % | 100 % | 100 % |
| Reflejo del Pokémon en el agua | no | 160 px | 320 px | 512 px |
| Luciérnagas | sin luz ni brillo en el suelo | sin luz | todo | todo |
| Alcance de la hierba | 45 m | 45 m | 45 m | 60 m |

- **La hierba no baja de 45 m.** Terrain3D la oculta por cuadros de 32 m según la distancia a su centro: con menos, desaparecen cuadros enteros a pocos metros
  del jugador.
- **Cambiar el renderizador (pedido de Andi, 2027-01-01):** al cambiar el valor (o con R) sale la pregunta en el panel de diálogo del mapa
  (`ui_root.gd`). «No» deja el que había y no guarda nada. «Sí» guarda la partida (`Partida.Save`) y reinicia el juego (`GraphicsService.RestartWith`);
  si no se pudo guardar, no se cambia ni se reinicia.
- **El motor nuevo está a prueba hasta que funciona.** Godot lo decide antes de que arranque el código del juego: el juego reiniciado lo recibe en la línea
  de comandos (`--rendering-method X -- --motor=X`) y solo se escribe en `user://motor_grafico.cfg` tras 5 s en el mapa o al cerrar bien
  (`ConfirmTrial`). Si se cierra al arrancar, al abrir el juego otra vez vuelve el anterior. `project.godot` lee ese archivo con
  `config/project_settings_override`; con Forward+ se borra. Un `--rendering-method` en la línea de comandos manda sobre él.
- **Equipo que no abre con Vulkan** (no puede llegar a las Opciones): un acceso directo o un .bat junto al .exe con
  `belium.exe --rendering-method gl_compatibility -- --motor=gl_compatibility`. Solo hace falta la primera vez.
- **OpenGL, profundidad:** va de −1 a 1 y no existe la textura de normales. Por eso llevan un `#if CURRENT_RENDERER == RENDERER_COMPATIBILITY` las sombras de
  nubes, la bruma, la estrella shiny, el destello de la Poké Ball y el agua (esta, con permiso de Andi del 2027-01-01).
- **OpenGL, color:** guarda el color final de pantalla en vez de la luz, y eso cambia cuatro cosas. Todo lo de abajo está apagado en Forward+.
  - El sol y la luna con sombra se suman sobre el color final y aclaran de más: `OpenGlSkyLight.ScaleOf` los baja (`Source/Graphics/OpenGlOutput.cs`).
    En Bajo la cuenta es otra: con la resolución 3D reducida, OpenGL aplica el tonemap al final.
  - El cielo ilumina mucho menos que en Vulkan: `OpenGlSkyLight` añade lo que falta con las tablas de `sky_ambient.json`, una por motor y cielo
    (despejado y cubierto). Si se cambia el cielo de Sky3D, rehacerlas con `Tools/Graphics/bake_opengl_sky.gd`, después de `bake_sky_ambient.gd`.
  - Un pase de pantalla que multiplica, o que lee `hint_screen_texture`, debe incluir `Shaders/compatibility_output.gdshaderinc` (`multiply_light`,
    `from_display`). Las copas de los árboles tienen su propio `light()`.
  - No dibuja decals: las luciérnagas se quedan solo con sus luces. Cada malla recibe hasta 32 luces (`limits/opengl` en `project.godot`).
- **OpenGL, faroles:** una luz local con sombra se suma encima del color final (rayas y naranja quemado), así que `GraphicsService` les quita la sombra y
  `PaintedLampShadows3D` pinta en el suelo la del poste, la del jugador y la de su Pokémon (`Shaders/painted_shadow.gdshader`; en Bajo, ninguna).
- **OpenGL, tirones:** ese motor prepara texturas, mallas y shaders en el hilo que dibuja, la primera vez que salen. Por eso:
  - Al entrar al mapa sale «Preparando el mapa...» (`Source/Graphics/Preparation/`): carga todas las zonas y el Pokémon seguidor, y dibuja a escondidas
    una muestra de cada material con las ocho combinaciones de luces que cambian el shader (foco, luz redonda, sombra del sol o la luna). La primera vez en
    cada equipo tarda más, porque el controlador compila; después lo lee del disco. Bajo usa otros shaders: se preparan la primera vez que se elige.
  - Las zonas lejanas se esconden en vez de borrarse (`Docs/zone_streaming.md`).
  - El sol hace sombra en un solo tramo, como la luna, y el cielo que da la luz ambiental se renueva por partes (en Automático, Godot lo redibuja entero
    en cada fotograma).
  - **Un material que solo exista mientras se usa** (creado por código, fuera del mapa) hay que añadirlo a `ShaderWarmup.ShadersOnDemand`, o dará un tirón
    la primera vez que salga.
- **Medir tirones:** en las builds de depuración, `Scripts/Debug/slow_frame_log.gd` apunta cada fotograma lento (tiempo, zona, qué hacía el Pokémon) y un
  resumen cada 5 s. Al jugar desde el editor, en `.godot/medidas/`; en una build exportada, en `user://medidas/`. F1 muestra el motor y la tarjeta en uso.
- **Comparar los dos motores:** `Tools/Graphics/capture_renderer.gd` captura los mismos sitios, horas y climas con el motor que se le diga. En OpenGL la
  bruma y el lago quedan con un tono algo distinto.
- Pruebas: `Tools/Options/test_options_screen.gd` (`--headless`; con ventana y `-- --shots`, capturas en `Tools/Options/_shots`) y
  `Tools/Options/test_flight_option.gd` (`--headless --fixed-fps 60`). En la pantalla de inicio: `Tools/Options/test_title_options.gd`. Todas trabajan con una
  copia de la partida.

## Submenú de cajas (primera versión, 2026-12-27)

`Scenes/GUI/sub_menu_boxes.tscn` + `Source/UI/Boxes/`. Inspirado en Diamante Brillante y Perla Reluciente, con los colores y piezas del menú y del
submenú Pokémon. Los Pokémon se ven en 3D y se pueden mover, seleccionar, ordenar y buscar.

| Pieza | Clase | Qué hace |
|---|---|---|
| Equipo (izquierda) | `BoxPartyCard` | Poké Ball, arte, nombre, sexo y nivel de cada Pokémon del equipo |
| Caja (centro) | `BoxGrid` | Fondo de la caja y casillas; al cambiar de caja, el fondo se desliza |
| Pokémon de la caja | `BoxPage`, `BoxIconCache` | PNG de cada Pokémon (`PokemonImageLibrary`: forma, sexo y shiny) centrado en su casilla |
| Nombre y flechas | `BoxNameBar` | Franja mini de la caja con su nombre; flechas para pasar entre las cajas abiertas |
| Panel (derecha) | `BoxModelPanel` | Solo abierto con el cursor sobre un Pokémon. Dos tarjetas: modelo 3D (`PokemonPartyStage`) y ficha (Poké Ball, nivel, nombre, sexo y tipos) |
| Botones (debajo de la caja) | `BoxActionBar` | Tipo de selección, Ordenar (`BoxSortMenu`) y Buscar (`BoxSearchPanel`), con el estilo del rótulo EQUIPO. Iconos: `BoxIcons` |
| Lista (derecha) | `BoxSelectionList` | Pokémon del área seleccionada, con tamaño fijo y desplazamiento |
| Búsqueda (centro) | `BoxSearchPanel`, `BoxResultList` | Campo de texto y resultados, con las cajas desenfocadas (`box_blur.gdshader`) |
| Menú flotante | `PartyActionMenu` | El mismo del submenú Pokémon, con las opciones de las cajas |
| En la mano | `BoxHeldPokemon` | PNG de los Pokémon que se mueven, siguiendo al cursor |
| Pie de teclas | `BoxHints` | Cambia según lo que se esté haciendo |
| Pantalla | `BoxScreen` | Cursor, teclas, lectura de la partida y colocación; el menú y Mover, en `BoxScreen.Moving.cs` |

- **Cuadrícula:** 6×5 en `BoxLayout.Columns` y `BoxLayout.Rows`; al cambiarlas las casillas se reparten solas. La partida guarda las mismas
  30 por caja (`SaveFile.BoxSlots`): si cambia una, cambiar la otra. `box_01.png` trae dibujada una cuadrícula de 6×5.
- **Pokémon:** 60 px de lado mayor (`BoxLayout.PokemonIconSize`, pedido de Andi), centrados por lo visible del PNG. `BoxIconCache` los carga en segundo
  plano (la caja abierta y sus vecinas) y los reduce con mipmaps. Un huevo o un Pokémon sin PNG sale como su Poké Ball.
- **Alturas (pedido de Andi):** la tarjeta del modelo acaba donde acaba la caja, y la ficha, donde acaba el equipo. En pantallas anchas la caja se
  reduce para dejar sitio a la ficha (`BoxScreen.MinInfoHeight`).
- **Modelos del mismo alto (pedido de Andi):** todos miden lo mismo en pantalla y van centrados; las alas o colas que no quepan se recortan
  (`PokemonPartyStage.FixedHeight`, solo lo usa `BoxModelPanel`; el submenú Pokémon encuadra cada modelo entero). Con cada Pokémon nuevo, ejecutar
  `Tools/Boxes/capture_box_models.gd` y mirar las láminas `modelos_*.png`.
- **Menú flotante (2026-12-27, pedido de Andi):** Datos, Mover, Quitar objeto, Cambiar nombre y Salir, con clic derecho, Enter o F sobre un Pokémon del
  equipo o de la caja. Solo funcionan Mover y Salir; las otras tres están sin función hasta que Andi las pida (igual que Datos, Cambiar nombre y Objeto
  en el submenú Pokémon). Con dos o más Pokémon, Cambiar nombre no aparece. Al terminar una selección múltiple se abre solo: las flechas lo recorren y la rueda o Re Pág/Av Pág desplazan la lista. Al
  cerrarlo la selección sigue; clic derecho o F sobre ella lo reabre.
- **Mover uno:** `PokemonStorage` intercambia el sitio de origen con el del cursor y `SaveService.MovePokemon` guarda en cada soltado (sin tirones medidos).
  El que lleva el cursor **sigue en la partida en su sitio de origen**; llevarlo es solo un dibujo. En un hueco, termina; sobre otro, ese pasa a la mano y
  se sigue. Enter, F o clic sueltan; Z, Esc o clic derecho cancelan (los intercambios ya hechos se quedan). Q y E cambian de caja con él en la mano.
- **Mover varios:** en las cajas el grupo conserva su forma y no se sale de la cuadrícula; los que ocupaban el destino van a las casillas que deja libres,
  en orden. Al equipo, 6 como mucho: primero los puestos vacíos y luego desde el primero; los reemplazados van a las casillas del grupo.
- **Equipo:** el puesto del que sale un Pokémon queda vacío en su sitio hasta cerrar las cajas; en el archivo el equipo va siempre sin huecos. Nunca se
  queda sin alguien que pueda luchar (ni huevo ni debilitado). Si sale el seguidor, lo sustituye el primero
  del equipo que pueda seguir (ni huevo, ni debilitado, ni `follow: false`); si vuelve al equipo antes de cerrar las cajas, sigue él. Un seguidor
  debilitado que continúa en el equipo no se sustituye.
- **Girar el modelo:** arrastrando con clic izquierdo sobre el panel, 360° sobre el eje vertical, que pasa por el centro del cuerpo; la cámara no se mueve.
  Un clic en un Pokémon lo fija para llevar el ratón al panel: cruzar otras casillas no lo cambia; pararse 0,35 s en otra o usar el teclado, sí.
- **Selección (2026-12-27, pedido de Andi):** el primer botón alterna entre simple (por defecto) y múltiple. En la múltiple, clic o Enter empieza un
  área (`BoxSelection`), el ratón o las flechas la extienden de casilla en casilla y otro clic o Enter la termina; soltar el botón del ratón no la
  termina. Entonces sale la lista. Con el área a medias el cursor no deja la caja ni se cambia de caja. Cambiar de caja, ordenar o Z/Esc la quitan.
- **Modelo 3D en las cajas:** el modelo espera 120 ms a que pare el cursor (`BoxModelPanel.ModelDelay`) y se carga en segundo plano. `BoxModelKeeper`
  retiene los 4 últimos y suelta los demás; `ReleasedModelSweeper` hace que su VRAM se libere de verdad. Un shiny lleva su icono arriba a la derecha del modelo (también en el equipo).
- **Buscar:** 300 ms después de la última tecla, en las cajas abiertas, por mote y especie, sin mayúsculas ni tildes (`BoxText`). Mientras está abierta
  todas las letras se escriben; solo ↑/↓, Re Pág/Av Pág, Enter y Esc hacen otra cosa.
  ↑/↓ o el ratón eligen un resultado; Enter o un clic (izquierdo o derecho) cierran la búsqueda, van a su caja con el cursor sobre él y abren su menú
  (`BoxScreen.GoToResult`, lo busca por `uid`), en selección simple. F no elige: escribe en el campo. La lista dibuja únicamente las filas visibles.
- **Ordenar (decisión de Andi):** dos opciones (`BoxSortOrder`): ID (número de Pokédex) o Nombre (especie en A-Z español, **sin contar motes**; una mega va
  junto a su especie). Desempates: número, forma y orden que ya tenían. `BoxSorter` ordena **todas las cajas abiertas** como una sola lista, sin huecos; los huevos van al final y las cajas cerradas no
  se tocan. Guarda al momento, como Mover en el equipo; si no coinciden los `uid` o falla el guardado, todo queda como estaba.
- **Teclas:** flechas, WASD o ratón mueven el cursor. Enter o F pulsa los botones o abre el menú del Pokémon; desde la última fila, ↓ baja a ellos, y desde la última columna, →
  entra en la lista si la hay. En el nombre de la caja, ←/→ cambian de caja; Q y E, desde cualquier sitio. Z o Esc vuelven.
- **Sin parpadeo del mapa:** al abrir el menú, `PartyModelPreloader` carga en segundo plano los modelos del equipo (y `ui_root.gd` la escena). Al pulsar E,
  el menú se oculta cuando las cajas ya se han dibujado encima. Al cerrar el menú se sueltan los modelos. También sirve al submenú Pokémon.
- UIRoot borra la pantalla al cerrarla, como la de Pokémon.
- Prueba del menú, Mover y el giro: `Tools/Boxes/test_box_move.gd` (`--only <parte>` para lanzar sus partes a la vez; `--random N` movimientos al azar).
- Prueba: `Tools/Boxes/test_box_screen.gd` (usa una copia de la partida en `user://BoxTest`). Con ventana y `-- --shots` revisa cada fotograma en busca del mapa y guarda capturas en `Tools/Boxes/_shots/`.

## Fondos de las cajas (2026-12-27)

En `Resources/Img/box/`: 32 fondos `box_01.png` … `box_32.png` (582×492) y su versión mini `box_01_mini.png` … `box_32_mini.png` (380×50, la franja del
nombre). Numerados de izquierda a derecha y de arriba abajo, en el orden de la imagen de Andi. Esquinas transparentes y sin la sombra gris del original.
Uno por caja: hay 32 cajas.

## Iconos nuevos

40 PNG en `Resources/Materials/Icons/`, de 300×300 y fondo transparente. Créditos en `CREDITS.txt`. Qué ícono usa cada clima: `clima_estaciones.md` §7.

- `map.png` y `boxes.png`: las dos tarjetas.
- `season_<spring|summer|autumn|winter>.png`: estaciones.
- `weather_*.png` (34): clima, temperatura, flechas, `celsius` y `fahrenheit` (este último, guardado para más adelante).
