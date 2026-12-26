# Plan de acción: colores shiny de los Pokémon 3D

Fecha: 20-12-2026 · Estado: **plan, sin implementar** (no se ha generado ninguna textura ni color).

Decisión de Andi: **opción B, herramienta que genera la textura shiny** recoloreando la textura original por zonas
de color, con los colores ajustados por Andi.

---

## 1. Situación actual (revisado el 20-12)

### 1.1 Los modelos no traen shiny
- `pm0487.blend` (Giratina, extracción de Escarlata/Púrpura): solo texturas normales empaquetadas (albedo, normal,
  rugosidad, metal y ojos de las dos formas). Los colores de capa del grupo `ScViShaderbyChicoEevee` están en blanco.
- La carpeta original de la extracción (`…\games\switch\ModelExtraction\SVpokemon\data\pm0487`) ya no está en el equipo.

### 1.2 Tres tipos de material entre los 16 Pokémon

| Tipo | Pokémon | Cómo se hace su shiny |
|---|---|---|
| Color pintado en la textura (albedo) | Feebas 0349, Milotic 0350, Metagross 0376, Gible 0443, Gabite 0444, Garchomp 0445, Lucario 0448, Giratina 0487 | Textura de albedo shiny nueva por material |
| Cuerpo con máscara de zonas (`*_lym.png`) | Roselia 0315, Budew 0406, Roserade 0407, Spiritomb 0442, Togekiss 0468 | Probablemente bastan los 4 colores de capa; si el cambio no cae en esas zonas, textura nueva igual que arriba |
| Modelos viejos (`*_col.png`) | Togepi 0175, Togetic 0176, Wailord 0321 | Textura `_col` shiny nueva |

Los **ojos** de casi todos usan máscara `lym` + 4 colores: su shiny (si cambia) es solo de colores, sin textura.

### 1.3 Lo que ya existe en el código
- `palettes/pmXXXX_shiny.tres` en cada carpeta 3D (`PokemonPalette`): por material, `Layer1-4` y `AlbedoOverride`.
  Hoy son plantillas con los colores normales de los ojos.
- `PokemonPaletteApplier`: pone copias de los materiales con esos colores/textura (no toca los originales compartidos).
- `PokemonInstance.Shiny` ya existe en el guardado.
- `PokemonImageLibrary` ya busca `_shiny.png` para el arte 2D.

### 1.4 Lo que falta
- `PokemonView3D` (seguidor, submenú) **no aplica shiny**; solo lo hace el nodo antiguo `Pokemon3D`.
- `PokemonFollower3D` y `PokemonPartyStage` no pasan `instance.Shiny`; `PartySlotData` pide el arte con `shiny = false`.
- No hay forma de crear las texturas shiny ni de guardar «la receta» de colores de cada Pokémon.

### 1.5 Referencias disponibles
Todos los Pokémon del proyecto tienen arte oficial normal y shiny en `Resources/Pokemon/Img/pmXXXX/`
(250×250, por sexo y por forma). **No están en la misma pose** (comprobado con Garchomp, Giratina y Milotic), así que
no se puede copiar color píxel a píxel: sirven como guía visual y para sugerir colores por paleta dominante.

---

## 2. Recursos (archivos) por Pokémon

```
Resources/Pokemon/3D/pmXXXX/
  palettes/
    pmXXXX_shiny.tres          ← paleta que usa el juego (ya existe; se rellena)
    pmXXXX_shiny_recipe.tres   ← NUEVO: receta editable (pares de color por material)
  textures/
    shiny/                     ← NUEVO: texturas generadas
      pmXXXX_VV_00_body_a_alb_shiny.png (+ .import)
```

- **Receta** (`PokemonShinyRecipe`): por material → lista de cambios de color `{origen, destino, tolerancia,
  suavizado, activo}`, colores de capa shiny opcionales (máscara lym y ojos), y bandera **«bloqueada»** para que la
  herramienta no pise una textura retocada a mano.
- **Textura shiny**: mismo tamaño que la original (1024² casi siempre), mismos parámetros de importación que la
  original (VRAM comprimida modo 2, mipmaps, `fix_alpha_border`).
- **Paleta**: la herramienta la escribe a partir de la receta (`AlbedoOverride` + colores de capa).
- Solo cambia el **albedo** (y colores de capa). Normal, rugosidad y metal se comparten con el normal.
  Excepción a revisar: texturas de emisión (`*_emi.png`, p. ej. Milotic): si su brillo cambia de color en el shiny,
  hace falta `EmissionOverride` en la paleta.

### Variantes, sexos y formas
Cada variante del modelo tiene sus propias texturas (`pm0445_00_00` macho, `pm0445_01_00` hembra; Giratina
`pm0487_11_00` Modificada, `pm0487_12_00` Origen). La receta cubre **todos los materiales del glb**, así que una sola
receta por especie sirve para todas sus variantes; en la herramienta se elige qué variante se previsualiza.

### Peso estimado
Unas 2-4 texturas de albedo por Pokémon con color pintado, ~0,5-0,7 MB en disco y ~1,3 MB de VRAM cada una (BC7 con
mipmaps). Solo se cargan si hay un shiny en pantalla.

---

## 3. Colores: cómo se definen

1. La herramienta abre el modelo y saca los **colores dominantes** de cada textura de albedo → rellena la receta
   con pares «origen = destino» (sin cambio todavía).
2. Muestra al lado el **arte oficial normal y shiny** como referencia.
3. Opcional: **sugerencia automática** de destinos emparejando la paleta dominante del arte normal con la del shiny
   (por área y luminosidad). Es solo un punto de partida; Andi confirma o corrige cada color.
4. Andi cambia los destinos (selector de color de Godot, con cuentagotas de pantalla) y ajusta tolerancias.
5. Ojos y cuerpos con máscara: se editan los 4 colores de capa directamente.

Criterio de color: buscar el **shiny oficial más reciente** (el arte de `Img/` es la referencia). Si Andi prefiere
otro tono para su juego, manda la receta.

---

## 4. Pintado de las texturas (cómo recolorea)

- Se trabaja en espacio de color **OKLab** (perceptual): cada píxel se compara con el color origen por tono y croma
  (la luminosidad pesa poco, para que las zonas en sombra pintada también entren).
- Si está dentro de la tolerancia, se gira al color destino **conservando el sombreado y el detalle** de la textura
  (se desplaza tono, se escala croma y se suma la diferencia de luminosidad), con borde suave según el suavizado.
- Píxeles grises/blancos (sin tono fiable) solo cambian con cambios cuyo origen también sea gris.
- Alfa intacto.

### Limitaciones previstas y su solución
| Problema | Solución |
|---|---|
| Dos zonas del mismo color que en el shiny cambian distinto (p. ej. azul del cuerpo y azul de una aleta) | **Máscara de zona opcional** por cambio: pintada a mano (PNG en blanco/negro sobre la UV) o seleccionando islas UV en Blender |
| Degradados o colores mezclados que quedan manchados | Subir el suavizado, añadir un cambio intermedio, o retoque manual |
| Detalles que el shiny añade y el original no tiene | **Retoque manual**: abrir la textura generada en Krita/Photoshop/pintado de Blender, marcar la receta como bloqueada |
| Modelos viejos con espejo de UV (Wailord, Roselia) | La textura es la mitad de la criatura: no cambia nada, se recolorea igual |

---

## 5. Herramienta: «Estudio shiny» en Godot

Escena `Tools/Pokemon/shiny_studio.tscn` (nodo `[Tool]`, se usa desde el editor, no forma parte del juego):
- Campos: especie, forma/variante, sexo. Carga el modelo con `PokemonView3D`, cámara giratoria y luz neutra.
- Inspector con la receta (materiales y pares de color).
- Botones: **Cargar Pokémon**, **Sugerir colores**, **Vista previa** (recolorea en memoria y lo aplica al modelo al
  momento), **Normal / Shiny** (alternar), **Ver zonas** (pinta qué píxeles atrapa cada cambio), **Guardar**
  (escribe PNG, su `.import`, reimporta y guarda paleta + receta).
- Arte oficial normal y shiny visible al lado del modelo.
- Copias de seguridad antes de sobrescribir (`.before_shiny`).

También se podrá llamar desde línea de comandos (`--headless -s`) para regenerar todos los shiny si cambia un modelo.

---

## 6. Juego (cuando el shiny está hecho)

- `PokemonView3D.Shiny`: carga `palettes/pmXXXX_shiny.tres` (caché por ruta) y la aplica al cargar el modelo y al
  cambiar de forma/variante.
- `PokemonFollower3D`: pasa `pokemon.Shiny` (y lo añade a su clave de cambio).
- Submenú (`PokemonPartyStage` / `PartySlotData`): modelo y arte 2D shiny.
- Comprobar que no rompe: aparición/vuelta a la Poké Ball (usa `material_overlay`), reflejo en el agua
  (`WaterReflectionModel3D`), pestañeo y giro.
- **Por decidir con Andi**: efecto de destellos al salir un shiny de la Poké Ball (clásico de la saga).
- Fuera de este plan: probabilidad de shiny y combate (el combate usará el mismo `PokemonView3D`).

---

## 7. Pokémon nuevos (flujo a partir de ahora)

Añadir un paso a `Docs/pokemon_3d.md` tras importar el glb:
1. Abrir el estudio shiny, cargar la especie, **Sugerir colores**, ajustar, **Guardar**.
2. Comprobar en el juego con un ejemplar `shiny: true`.

`build_pokemon_assets.py` ya no toca paletas; habrá que asegurar que tampoco toca `textures/shiny/` ni la receta al
reimportar un Pokémon.

---

## 8. Fases de trabajo (Andi aprueba cada una antes de seguir)

| Fase | Qué | Resultado para revisar |
|---|---|---|
| 1 | Código del juego: `PokemonView3D.Shiny`, seguidor, submenú, arte 2D | Un ejemplar marcado shiny usa la paleta (aunque aún esté vacía) |
| 2 | Receta + algoritmo de recoloreo (C#) con prueba automática | Prueba que recolorea una textura de muestra |
| 3 | Estudio shiny en el editor | Andi lo usa con un Pokémon de prueba elegido por él |
| 4 | Primer Pokémon real de punta a punta (propuesta: **Garchomp**, color pintado y dos sexos) | Capturas normal vs shiny junto al arte oficial |
| 5 | Resto de los 16 (por tandas; colores siempre validados por Andi) | Capturas por tanda |
| 6 | Documentación (`Docs/pokemon_3d.md`) y memoria del proyecto | — |

---

## 9. Preguntas para Andi

1. ¿Te parece bien Garchomp como primer Pokémon real, o prefieres otro?
2. ¿Los colores los fijas tú siempre, o te vale que la sugerencia automática haga una primera pasada y tú corriges?
3. ¿Quieres el efecto de destellos al aparecer un shiny?
4. Si encuentras la carpeta de la extracción original con texturas «rare», ¿la usamos donde exista (y la herramienta
   queda para el resto)?
5. Retoques a mano: ¿con qué programa pintas (Krita, Photoshop, Blender)? Así el flujo de «exportar → retocar →
   bloquear» queda a tu medida.

---

## 10. Actualización 20-12: colores automáticos (meta: 700+ Pokémon sin trabajo manual)

**Hallazgo:** los renders de Pokémon HOME (repositorio público de PokeAPI en GitHub,
`sprites/pokemon/other/home/`, 512×512) tienen normal y shiny **en la misma pose, píxel a píxel** (comprobado con
Garchomp, Giratina y Giratina Origen: silueta idéntica). Incluye hembras (`female/`) y formas (ids 10xxx).

Con eso cada píxel del render normal dice «este color pasa a este otro» en el shiny, y la receta sale sola:
1. Agrupar los colores del render normal (k-means en OKLab, ~20 grupos) y medir el color shiny medio de cada grupo.
2. A cada píxel de la textura de albedo se le suma el cambio de su grupo más parecido (mezcla suave entre grupos),
   conservando sombreado y detalle.
3. Lo mismo para los colores de capa de ojos y cuerpos con máscara lym.

**Prueba (solo en el sandbox, nada escrito en el proyecto):** Garchomp macho, cuerpo a y b, 100 % automático →
`prueba_garchomp_automatica.png`. Azul → gris azulado, rojo → naranja, amarillo → amarillo claro, como el oficial.
Punto a pulir: los rojos oscuros de la textura quedan algo marrones (la textura tiene tonos que el render no muestra).

**Cambios al plan:**
- La generación va en el **flujo de exportación/importación** (`build_pokemon_assets.py` o un `make_shiny.py` que
  este llama), en Python, sin abrir Godot ni tocar el `.blend`.
- Las referencias HOME se descargan solas por especie/sexo/forma a una carpeta de herramientas (no va al juego).
- El estudio shiny de Godot (§5) pasa a ser **solo para corregir** los casos que salgan mal; puede esperar.
- Lo único manual por Pokémon: mirar la captura normal vs shiny y aprobar o pedir corrección.
