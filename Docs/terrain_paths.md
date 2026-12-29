# Caminos y desniveles de tierra en Terrain3D

Sustituyen a los decales de tierra. Se pinta el camino en el terreno y el shader
`Shaders/Terrain/terrain_paths.gdshader` dibuja solo el borde de hierba, el labio
oscuro y la sombra. Aplicado el 2026-12-27; ese mismo día Andi quitó los decales
de la Ruta 201. El mismo shader dibuja la cara de tierra de los desniveles.

## Texturas

| Ranura de Terrain3D | Id | Archivo | `uv_scale` |
|---|---|---|---|
| Dirt Path 256 | 2 | `dirt_path_256.png` | 0.25 |

- Está en `Resources/Materials/3D/Textures/`. `dirt_path_128.png` es una versión de
  128×128 para modelos u otros usos fuera del terreno.
- Terrain3D exige que **todas** las texturas de la lista tengan el mismo tamaño,
  formato y mipmaps (aquí 256×256, BPTC). Añadir una de otro tamaño rompe el terreno.
- Andi quitó la ranura Dirt Path 128 (id 3) el 2026-12-27. Para tener una segunda
  textura de camino, añadirla a la lista y poner su id en `path_texture_extra`.

## Pintar un camino

1. Nodo `Terrain`, herramienta de pintar textura (Paint), y elegir Dirt Path 256.
2. Cada vértice pintado es una casilla de 1×1 m. El borde queda a mitad de camino
   entre un vértice pintado y uno sin pintar.
3. Para borrar, pintar encima con FoliageGrass (id 0).

Con el spray, una casilla
pasa a ser camino cuando la mezcla llega a la mitad. `Dirt Ground` (id 1) conserva
su aspecto anterior: la usan la Ruta 201, Pueblo Arena y los fondos de agua.

## Ajustes

Material del nodo `Terrain`, grupo **path**:

- `path_texture_a`: id que se dibuja como camino (2). `path_texture_extra`: segunda
  textura de camino, o -1 si no hay.
- `path_ground_id`: textura que rodea el camino (0, césped).
- `path_expand`: ensancha o estrecha el camino, en metros.
- `path_corner_radius`: redondeo de las esquinas.
- `path_tooth_size`, `path_tooth_length`: ancho y largo de las hojas del borde.
- `path_lip_length`, `path_lip_color`: línea oscura bajo la hierba.
- `path_shade_width`, `path_shade_color`: sombra sobre la tierra.
- `path_variation`: manchas suaves de claridad.
- `path_tint`: tinte de la tierra.

## Desniveles

La cara de tierra (franjas naranjas, sombra bajo la hierba, flecos y puntas redondeadas)
es procedural, sin texturas. Solo sale en los escalones **marcados** que suben entre
`ledge_min_height` (0.25 m) y `ledge_max_height` (1.5 m) en una casilla.

La marca es el bit de navegación del terreno, que el juego no usa para otra cosa. Es
independiente de la textura: pintar o borrar texturas no la toca.

Poner o quitar un desnivel:

1. Nodo `Terrain`, herramienta **Paint Navigable Area** (tecla N). Lo marcado se ve en
   morado mientras la herramienta está elegida.
2. Pasar el pincel por los vértices de abajo (o de arriba) del escalón.
3. Para quitarlo, lo mismo con Ctrl.

La cara va del primer al último vértice marcado y ahí termina en punta redondeada. Las
marcas en suelo llano no hacen nada. Un desnivel marcado también se puede saltar en el juego
(`Docs/saltar_desniveles.md`). Si algún día se usa una malla de navegación de
Terrain3D, hay que mover la marca a otro sitio.

El 2026-12-27 se marcaron los dos que Andi había pintado con Dirt Path 256: el borde
oeste y noroeste de la meseta de la Ruta 201 (x 45 a 57, z -41 a 30) y el tramo corto
de x 50, z 53 a 60.

Ajustes, grupo **ledge** del material:

- `ledge_light_color`, `ledge_dark_color`: franjas clara y oscura.
- `ledge_columns`: franjas claras cada 2 m. `ledge_irregularity`: 0 = todas iguales.
- `ledge_shadow_color`, `ledge_shadow_width`: sombra bajo la hierba.
- `ledge_fringe_color`, `ledge_fringe_width`: fleco oscuro de arriba (multiplica el césped).
- `ledge_top`, `ledge_bottom`: dónde empieza y termina la cara dentro de la casilla.
- `ledge_end_radius`: redondeo de las puntas.
- `ledge_tooth_size`, `ledge_tooth_length`: hojas de los bordes.
- `ledge_enabled`: lo apaga todo.

Si se cambia `ledge_min_height` o `ledge_max_height`, cambiar también `LedgeMinimumDrop` y
`LedgeMaximumDrop` en `Player3D`: el juego salta con la misma regla.

## Al actualizar Terrain3D

El shader parte del que genera Terrain3D 1.1.0. Si se actualiza el addon, desactivar
`Shader Override`, volver a generar el shader base y trasladar los grupos `path` y
`ledge`, las funciones `path_*` y `ledge_*` y los bloques de `fragment()` que las usan.
