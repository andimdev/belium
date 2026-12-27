# Luciérnagas nocturnas (mapa 3D principal)

Nodo `World/Systems/Fireflies`, script `Source/World/Fauna/Fireflies/Fireflies3D.cs` (clase `Fireflies3D`, C#) y shader `Shaders/fireflies.gdshader`.

## Qué hace
- **Horario**: lee `Sky/TimeOfDay.current_time`. El horario es el de la estación (`clima_estaciones.md` §3; en invierno no hay) y lo pone `Clima` en `StartHour` y `EndHour`. Salen y se van poco a poco (cada una con su propio retraso de hasta `StaggerHours`, y se encienden o apagan en `AppearSeconds`).
- **Luna**: lee la energía real de `Sky/MoonLight` (Sky3D ya la multiplica por la altura y la fase de la luna). Sin luna, la cantidad sube de `BaseCount` (60) a `BaseCount × MoonlessMultiplier` (81) y brillan un 15 % más.
- **Dónde**: en una caja de `AreaSize` (56 m) alrededor de Cynthia. La que sale por un borde entra por el opuesto, así hay luciérnagas en todo el mapa con un número fijo. Se pegan al relieve con Terrain3D y vuelan entre `MinHeight` y `MaxHeight` (0.35 a 2 m). Evitan los edificios y demás obstáculos: el grupo `firefly_obstacles` (`ObstacleGroup`), más los nodos de `ObstacleRoots` y las cajas de `AvoidShapes`.
- **Movimiento** (los tres se suman): deriva suave en x/y/z, piruetas (un bucle completo en un plano inclinado, cada 5-16 s) y tirones (impulso corto con muelle, cada 2.5-9 s). Cada luciérnaga tiene su propia "personalidad", unas hacen más piruetas y otras más tirones. El viento del autoload `Viento` las empuja un poco (`WindInfluence`).
- **Refugio**: con lluvia, nieve, granizo o arena se esconden poco a poco y vuelven al parar (`Sheltered`, lo pone el autoload `Clima`).
- **Huida**: se apartan de los personajes que se acercan (`FleeRadius`, `FleeSpeed`, `FleeKick`).
- **Brillo**: sube y baja suavemente en ciclos aleatorios de 3 a 15 s (`PulseMinSeconds`, `PulseMaxSeconds`), con un reposo tenue y un pico distinto en cada ciclo.

## Rendimiento
- Todas se dibujan en un solo MultiMesh (1 draw call, shader aditivo sin iluminación).
- La luz sobre el suelo de cada una es un **Decal emisivo** en la capa 20 "Ground Decals" (la del camino de tierra): casi gratis y no tiene sombras.
- Solo las `RealLightCount` (5) más cercanas a Cynthia llevan una OmniLight3D **sin sombra**, que ilumina también hierba, paredes y personajes. La luz pasa de una luciérnaga a otra con un fundido, sin saltos.
- Para bajar coste: `RealLightCount` a 2-3, o `GroundGlow` desactivado.

## Ajustes rápidos
| Quiero... | Propiedad |
|---|---|
| Más o menos luciérnagas | `BaseCount`, `MoonlessMultiplier` |
| Que iluminen más el suelo | `GroundGlowEnergy`, `GroundGlowRadius` |
| Puntos más brillantes o grandes | `SpriteEnergy`, `SpriteSize` |
| Más luz real alrededor de Cynthia | `RealLightEnergy`, `RealLightRange`, `RealLightCount` |
| Otro color | `GlowColor` |
| Verlas de día para ajustarlas | `DebugForceNight` (y `PreviewInEditor` para el editor) |
| Probar la cantidad máxima | `DebugForceMoonless` |

En juego, `NightFactor`, `MoonlessFactor` y `ActiveCount` muestran el estado actual.
