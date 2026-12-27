# Escalones de entrada (EntranceSteps3D)

Hace que cualquier personaje que pise los escalones o el zócalo de la entrada de un edificio suba con suavidad y quede a la altura del suelo interior del modelo.

- Código: `Source/World/Ground/EntranceSteps3D.cs` (`[Tool]`, `[GlobalClass]`). No usa física: solo responde alturas.
- Nodos: `EntranceSteps/{StepsProfRowanLab, StepsPokeMart, StepsBlueRoofHouse}` en la escena de la zona, `Maps/WorldMaps/sandgem_town.tscn`. En el editor se ven como una rampa naranja translúcida (`ShowInEditor`).
- Cabañas de Hojaverde y Centro Pokémon: su puerta y su suelo interior están a ras del suelo, así que no llevan zona.

## Forma

Ejes locales del nodo: **+X = hacia la puerta**. El origen es el borde exterior del primer escalón, a la altura del suelo de fuera.

| Export | Qué es |
|---|---|
| `Width` | Ancho en Z, centrado en el origen. |
| `RampLength` | Metros en los que sube (curva suave, smoothstep). |
| `TopHeight` | Altura del suelo interior respecto al origen. |
| `TopLength` | Metros planos arriba; debe pasar la puerta. |

Para un edificio nuevo: crea un `EntranceSteps3D`, ponlo en el borde del escalón, gíralo para que +X apunte a la puerta y mide `TopHeight` con la malla del suelo interior (`Inside Floor`/`Floor`).

## Personajes

- Grupo: `elevated_ground_3d`.
- GDScript: `maxf(suelo, zona.call(&"SurfaceHeightAt", posicion, suelo))` para cada nodo del grupo. (En C#, `OverworldPlayer3D.GroundPosition()` usa `ResolveHeight`).
- C#: `EntranceSteps3D.ResolveHeight(GetTree(), posicion, suelo)`.
- Un NPC nuevo solo tiene que apoyar su altura en esa función (en pasos normales y en caminatas guionizadas).

En `Source/World/Movement/OverworldPlayer3D.cs` (antes `player_character_3d.gd`):
- `GroundPosition(pos, includeSteps = true)` suma las zonas.
- `WalkScripted()` sigue el suelo en cada fotograma (así sube el escalón al entrar por la puerta).
- `CanTraverseStep()` mide la pendiente máxima solo con el terreno: los escalones no bloquean el paso.

## Valores actuales (mundo)

| Zona | Origen (x, z) | Ancho | Rampa | Arriba | Altura |
|---|---|---|---|---|---|
| Laboratorio | (68.5, 71) | 1.4 | 0.35 | 1.8 | 0.31 |
| Poké Mart | (68.3, 95) | 1.9 | 0.25 | 1.2 | 0.15 |
| Casa azul | (52.56, 79) | 1.3 | 0.30 | 1.6 | 0.254 |

Comprobado en headless: la casa azul sube de 10.525 a 10.779 entre x 52.56 y 52.86 mientras Cynthia entra.
