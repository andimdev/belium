# Luciérnagas nocturnas (mapa 3D principal)

Nodo `Fireflies` en la raíz del mapa, script `Scripts/World/fireflies_3d.gd` (clase `Fireflies3D`, @tool) y shader `Shaders/fireflies.gdshader`.

## Qué hace
- **Horario**: lee `Sky/TimeOfDay.current_time`. Salen poco a poco desde las 19:00 y se van antes de las 06:00 (cada una con su propio retraso de hasta `stagger_hours`, y se encienden o apagan en `appear_seconds`).
- **Luna**: lee la energía real de `Sky/MoonLight` (Sky3D ya la multiplica por la altura y la fase de la luna). Sin luna, la cantidad sube de `base_count` (60) a `base_count × moonless_multiplier` (81) y brillan un 15 % más.
- **Dónde**: en una caja de `area_size` (56 m) alrededor de Cynthia. La que sale por un borde entra por el opuesto, así hay luciérnagas en todo el mapa con un número fijo. Se pegan al relieve con Terrain3D y vuelan entre `min_height` y `max_height` (0.35 a 2 m). No aparecen dentro de las 4 casas (`avoid_shapes`).
- **Movimiento** (los tres se suman): deriva suave en x/y/z, piruetas (un bucle completo en un plano inclinado, cada 5-16 s) y tirones (impulso corto con muelle, cada 2.5-9 s). Cada luciérnaga tiene su propia "personalidad", unas hacen más piruetas y otras más tirones. El viento del autoload `Viento` las empuja un poco (`wind_influence`).
- **Brillo**: sube y baja suavemente en ciclos aleatorios de 3 a 15 s (`pulse_min_seconds`, `pulse_max_seconds`), con un reposo tenue y un pico distinto en cada ciclo.

## Rendimiento
- Todas se dibujan en un solo MultiMesh (1 draw call, shader aditivo sin iluminación).
- La luz sobre el suelo de cada una es un **Decal emisivo** en la capa 20 "Ground Decals" (la del camino de tierra): casi gratis y no tiene sombras.
- Solo las `real_light_count` (5) más cercanas a Cynthia llevan una OmniLight3D **sin sombra**, que ilumina también hierba, paredes y personajes. La luz pasa de una luciérnaga a otra con un fundido, sin saltos.
- Para bajar coste: `real_light_count` a 2-3, o `ground_glow` desactivado.

## Ajustes rápidos
| Quiero... | Propiedad |
|---|---|
| Más o menos luciérnagas | `base_count`, `moonless_multiplier` |
| Que iluminen más el suelo | `ground_glow_energy`, `ground_glow_radius` |
| Puntos más brillantes o grandes | `sprite_energy`, `sprite_size` |
| Más luz real alrededor de Cynthia | `real_light_energy`, `real_light_range`, `real_light_count` |
| Otro color | `glow_color` |
| Verlas de día para ajustarlas | `debug_force_night` (y `preview_in_editor` para el editor) |
| Probar la cantidad máxima | `debug_force_moonless` |

En juego, `night_factor`, `moonless_factor` y `active_count` muestran el estado actual.
