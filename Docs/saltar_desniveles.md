# Saltar los desniveles

Pedido por Andi el 2026-12-28. Cynthia salta los desniveles con cara de tierra y su Pokémon la sigue con otro salto.
Sin sonido todavía: Andi buscará uno (ver *Sonido*).

## Cómo funciona

- **Cynthia:** al caminar o correr hacia abajo de un desnivel salta dos casillas: pasa por encima de la que
  queda pegada a la cara del desnivel y cae en la siguiente. Solo de arriba hacia abajo, como en los juegos: desde abajo
  no se sube.
- **Pokémon, mientras ella salta:** se queda arriba, a su distancia de reposo del borde. Si ella no se mueve, sigue ahí.
- **Pokémon, cuando ella vuelve a andar:** camina hasta el borde y salta las mismas dos casillas. Los grandes esperan en el borde a que ella se
  aleje una casilla más, para no caerle encima (regla de distancia de `Docs/pokemon_3d.md`).
- **Animaciones del Pokémon** (`visual.animations` de su especie):

| Momento | Rol | Fases |
|---|---|---|
| Despega y sube | `jump_up` | `start`, y `loop` hasta el punto más alto |
| Empieza a caer | `jump_down` | `start`, y `loop` hasta tocar el suelo |
| Aterriza | `jump_down` | `end`, y vuelve a andar o a esperar |

Sin esos roles (Togepi, Togetic) salta igual, con la animación de caminar.

## Qué se puede saltar

La misma regla que dibuja la cara de tierra (`Docs/terrain_paths.md`, §Desniveles): escalón **marcado** con Paint Navigable
Area y de 0,25 a 1,5 m de una casilla a la siguiente. Si justo después del primero hay otro escalón, el salto cae antes. Marcar un desnivel nuevo lo hace saltable; no hay que poner nada en
la escena. Si en el trayecto o donde cae hay una pared, un objeto o un personaje, no se salta.

Si se cambian `ledge_min_height` o `ledge_max_height` en el material del terreno, hay que cambiar también
`LedgeMinimumDrop` y `LedgeMaximumDrop` en `Player3D`.

## Ajustes (inspector)

| Nodo | Propiedad | Valor | Qué hace |
|---|---|---|---|
| `Player3D` | `LedgeJumpEnabled` | sí | Apaga los saltos |
| `Player3D` | `LedgeJumpCells` | 2 | Casillas que avanza el salto, el de Cynthia y el del Pokémon |
| `Player3D` | `LedgeJumpApex` | 0,5 m | Altura sobre el borde |
| `Player3D` | `LedgeJumpGravity` | 23,5 | Más alta, salto más rápido (0,5 s con un desnivel de 0,5 m) |
| `PokemonFollower` | `LedgeJumpApex` | 0,45 m | Altura sobre el borde |
| `PokemonFollower` | `LedgeJumpGravity` | 12,3 | 0,27 s subiendo y 0,39 cayendo |
| `PokemonFollower` | `LedgeLandingSeconds` | 0,25 s | Pausa al aterrizar antes de seguir a Cynthia |

Sprite de Cynthia en el aire: usa `jump_down`, `jump_up`, `jump_left` o `jump_right` si su `SpriteFrames` los tiene. Si no,
un fotograma de zancada parado.

## Sonido

`Player3D` y `PokemonFollower` emiten las mismas señales; ahí se conecta el efecto:

```gdscript
player.LedgeJumpStarted.connect(func(_start: Vector3, _landing: Vector3) -> void: jump_sound.play())
player.LedgeJumpLanded.connect(func(_landing: Vector3) -> void: land_sound.play())
```

## Código

- `Source/World/Movement/OverworldPlayer3D.cs`: `IsLedgeDrop` (la regla) y el salto. El cuerpo va en línea recta y solo
  sube el sprite (`VisualLift`), así que la cámara no da un bote.
- `Source/World/Movement/LedgeJumpArc.cs`: la parábola, común a los dos.
- `Source/Pokemon/Overworld/PokemonFollower3D.Ledge.cs`: espera, borde, salto y aterrizaje.
- `Source/Pokemon/Overworld/PokemonTailLift3D.cs`: la cola se apoya en la parte alta (abajo).
- `Source/World/Ground/WalkableGround.cs`: qué colisiones son suelo.
- En el aire no se pisa la hierba (`IGrassActor.GrassAirborne`); al caer, una pisada.

**Altura de los clips.** Los clips de salto levantan también el cuerpo dentro del modelo, y algunos de golpe (el de Charizard,
medio metro en un fotograma). `SmoothPoseLift` limita esa velocidad a 4,5 m/s moviendo el modelo, sin tocar la pose. No se
aplica a los que ya saltan solos más de 1,2 m, como Milotic.

**Colas largas.** Aun cayendo a dos casillas, la cola de Milotic, Giratina o Charizard queda por encima de la parte alta. Tras
el salto, `PokemonTailLift3D` gira el primer hueso de la cola (`tail…`) lo justo para que se apoye encima en vez de atravesar
el terreno, y lo suelta al alejarse. No toca los clips. Un Pokémon nuevo no necesita nada: basta con que su cola se llame así.

**Al pie del desnivel.** El terreno es una rampa entre la casilla de arriba y la de abajo, y en la de abajo el cuerpo de Cynthia
la roza. Ese roce frenaba los pasos a los lados y la dejaba trabada. `IgnoreRampContact` quita el terreno de las colisiones
durante el paso si ya lo está tocando y el suelo es llano; el resto de obstáculos sigue contando.

## Prueba

```
GODOT --headless --fixed-fps 60 --path . -s res://Tools/Overworld/test_ledge_jump.gd -- --uid <uid>
```

Usa el terreno real de la Ruta 201. `--uid all` recorre todo el equipo; `--trace` escribe cada fotograma. No guarda la partida.
