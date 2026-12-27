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
submenú Pokémon. **Diseño preliminar: las casillas salen siempre vacías**, aunque la partida tenga Pokémon guardados.

| Pieza | Clase | Qué hace |
|---|---|---|
| Equipo (izquierda) | `BoxPartyCard` | Poké Ball, arte, nombre, sexo y nivel de cada Pokémon del equipo |
| Caja (centro) | `BoxGrid` | Fondo de la caja y casillas; al cambiar de caja, el fondo se desliza |
| Nombre y flechas | `BoxNameBar` | Franja mini de la caja con su nombre; flechas para pasar entre las cajas abiertas |
| Panel (derecha) | `BoxModelPanel` | Solo abierto con el cursor sobre un Pokémon. Dos tarjetas: modelo 3D (`PokemonPartyStage`) y ficha (Poké Ball, nivel, nombre, sexo y tipos) |
| Pantalla | `BoxScreen` | Cursor, teclas, lectura de la partida y colocación |

- **Cuadrícula:** 6×5 en `BoxLayout.Columns` y `BoxLayout.Rows`; al cambiarlas las casillas se reparten solas. La partida guarda 36 por caja
  (`SaveFile.BoxSlots`) y no depende de esto. `box_01.png` trae dibujada una cuadrícula de 6×5.
- **Alturas (pedido de Andi):** la tarjeta del modelo acaba donde acaba la caja, y la ficha, donde acaba el equipo. En pantallas anchas la caja se
  reduce para dejar sitio a la ficha (`BoxScreen.MinInfoHeight`).
- **Modelos del mismo alto (pedido de Andi):** todos miden lo mismo en pantalla y van centrados; las alas o colas que no quepan se recortan
  (`PokemonPartyStage.FixedHeight`, solo lo usa `BoxModelPanel`; el submenú Pokémon encuadra cada modelo entero). Con cada Pokémon nuevo, ejecutar
  `Tools/Boxes/capture_box_models.gd` y mirar las láminas `modelos_*.png`.
- **Teclas:** flechas, WASD o ratón mueven el cursor. En el nombre de la caja, ←/→ cambian de caja; Q y E, desde cualquier sitio. Z o Esc vuelven.
- **Sin parpadeo del mapa:** al abrir el menú, `PartyModelPreloader` carga en segundo plano los modelos del equipo (y `ui_root.gd` la escena). Al pulsar E,
  el menú se oculta cuando las cajas ya se han dibujado encima. Al cerrar el menú se sueltan los modelos. También sirve al submenú Pokémon.
- UIRoot borra la pantalla al cerrarla, como la de Pokémon.
- Prueba: `Tools/Boxes/test_box_screen.gd`. Con ventana y `-- --shots` revisa cada fotograma en busca del mapa y guarda capturas en `Tools/Boxes/_shots/`.

## Fondos de las cajas (2026-12-27)

En `Resources/Img/box/`: 32 fondos `box_01.png` … `box_32.png` (582×492) y su versión mini `box_01_mini.png` … `box_32_mini.png` (380×50, la franja del
nombre). Numerados de izquierda a derecha y de arriba abajo, en el orden de la imagen de Andi. Esquinas transparentes y sin la sombra gris del original.
Uno por caja: hay 32 cajas.

## Iconos nuevos

40 PNG en `Resources/Materials/Icons/`, de 300×300 y fondo transparente. Créditos en `CREDITS.txt`. Qué ícono usa cada clima: `clima_estaciones.md` §7.

- `map.png` y `boxes.png`: las dos tarjetas.
- `season_<spring|summer|autumn|winter>.png`: estaciones.
- `weather_*.png` (34): clima, temperatura, flechas, `celsius` y `fahrenheit` (este último, guardado para más adelante).
