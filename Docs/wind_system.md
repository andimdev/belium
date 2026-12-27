# Viento global

Sistema de viento compartido por todo el juego. Tres estados: **brisa nocturna**, **brisa moderada** y **tormenta**.

## Piezas

| Archivo | Qué hace |
| --- | --- |
| `Scripts/World/wind_manager.gd` | Autoload **`Viento`**. Guarda el estado, mezcla los valores al cambiar (4 s, `transition_time`) y publica el viento en uniforms globales de shader cada fotograma. |
| `Scripts/World/wind_preset.gd` | Recurso `WindPreset`: todos los valores de un estado (vegetación y líneas). |
| `Resources/Wind/wind_night_breeze.tres`, `wind_moderate_breeze.tres`, `wind_storm.tres` | Los tres estados. Se ajustan en el inspector. |
| `Shaders/tree_wind.gdshader` | Todos los árboles: los de `TreeMultiMesh3D` y los sueltos (`tree_1_no_shadow.tscn`, con estos materiales). El árbol se mece y las ramas suben y bajan. |
| `Shaders/grass_wind.gdshader` + `Resources/Materials/3D/Shared/Materials/tall_grass_wind.tres` | Hierba alta de Terrain3D (`tall_grass`). Sustituye al StandardMaterial3D anterior con el mismo aspecto. |
| `Scripts/World/wind_lines_3d.gd` (`WindLines3D`) + `Shaders/wind_lines.gdshader` | Líneas de viento alrededor del jugador. Una MultiMesh y una llamada de dibujo; todo el movimiento ocurre en la GPU. |

En el mapa 3D principal el nodo `World/Systems/WindLines` sigue a `World/Player3D`.

## Uniforms globales (Project Settings → Shader Globals)

| Nombre | Tipo | Significado |
| --- | --- | --- |
| `global_wind_direction` | vec2 | Dirección XZ normalizada (x = X del mundo, y = Z). |
| `global_wind_strength` | float | Amplitud del balanceo (1 = brisa moderada). |
| `global_wind_time` | float | Tiempo del viento; avanza a la velocidad del estado, sin saltos al cambiar. |
| `global_wind_gust` | float | Ráfaga actual (0 = calma). |
| `global_wind_turbulence` | float | Temblor lateral (tormenta). |

Cualquier shader nuevo (banderas, ropa tendida, hojas, humo) puede declararlos con `global uniform` y moverse con el mismo viento.

## API

En los mapas 3D el autoload `Clima` decide la fuerza según el clima y la estación (`clima_estaciones.md`) con `set_level()`. Un `set_state()` llamado desde otro script dura hasta que `Clima` lo actualiza.

```gdscript
Viento.set_state(Viento.State.STORM)            # transición suave
Viento.set_state(Viento.State.NIGHT_BREEZE, true) # instantáneo
Viento.set_level(1.6)                           # 0 nocturna, 1 moderada, 2 tormenta; admite valores intermedios
Viento.set_direction_degrees(135.0)             # 0° = +X (norte del mapa), 90° = +Z
Viento.get_state_name()                         # "Tormenta"
Viento.get_wind_vector()                        # Vector3 dirección × fuerza
Viento.state_changed.connect(func(new_state, old_state): ...)
```

`Viento.transition_time` y `Viento.direction_transition_time` controlan la duración de los cambios. Regla de Andi (2026-12-27): entre 2,5 y 5 s, de a poco y sin acelerones.

**Al añadir algo que se mueva con el viento:** acumular el avance (`line_offset`, `line_cycles`, `line_wave_phase`, `wind_time`). Nunca `tiempo × velocidad` ni `tiempo ÷ duración`: con horas de juego, un cambio pequeño del viento se convierte en un acelerón enorme. Lo comprueba `Tools/Weather/test_weather_v1.gd`.

No tiene teclas de prueba propias. F2, F3 y F4 son ahora del clima (`clima_estaciones.md` §11): 6 pone viento fuerte y F7 tormenta.

## Valores de partida

| | Brisa nocturna | Brisa moderada | Tormenta |
| --- | --- | --- | --- |
| Fuerza vegetación | 0.45 | 1.0 | 2.6 |
| Ritmo | 0.65 | 1.0 | 2.1 |
| Ráfagas | 0.1 | 0.45 | 1.6 |
| Turbulencia | 0 | 0.12 | 0.7 |
| Líneas (en 40×40 m) | 7 | 20 | 64 |
| Velocidad líneas | 2.2 m/s | 5 m/s | 18 m/s |
| Largo | 4 m | 6 m | 12 m |
| Opacidad | 0.30 | 0.36 | 0.42 |
| Quiebres (jitter) | 0 | 0.06 | 0.3 |

En pantalla se ve aproximadamente un tercio de las líneas del área. Para un mapa concreto, `WindLines3D` tiene multiplicadores (`amount_multiplier`, `opacity_multiplier`, `width_multiplier`), `area_size`, `height_range`, `line_color` y `emission_strength` (brillo para que se lean de noche). `Viento.line_visibility` (0-1) las oculta sin cambiar el viento: lo usa la tormenta de arena.

## Notas

- El oleaje del estanque y del Lago Veraz crece y gira con el viento (`Source/World/Water/WaterSurface3D.cs`). `Exposure` regula cuánto le llega a cada agua; en el estanque es 0.7. La velocidad de las olas no depende del viento mientras `WaveSpeedPerWind` sea 0.
- Las líneas atraviesan el mundo con prueba de profundidad: los edificios y árboles las tapan.
- Si falta algún uniform global en `project.godot`, `Viento` lo crea al arrancar y avisa con un warning; los shaders sí necesitan que exista en el proyecto para compilar en el editor.
