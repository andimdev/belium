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
| Batalla y pantallas de Pokémon y de cajas | Oculta |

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
