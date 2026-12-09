# Source/ — lógica del juego en C#

`Scripts/` sigue siendo GDScript (lo existente). Todo lo nuevo en C# vive aquí, con el espacio de nombres
igual a la ruta: `Source/World/Vegetation/X.cs` → `namespace Belium.World.Vegetation`.
Proyecto: `belium.csproj` (Godot.NET.Sdk 4.7.2, net8.0). Compilar: `dotnet build belium.csproj`
o el botón *Build* del editor mono.

## Estructura

```
Source/
├── Integration/          Adaptadores a código que no es nuestro o que sigue en GDScript.
│   ├── Sky3D/            Sky3DSkyReader → ISkyStateProvider (hora y luz de luna)
│   ├── Terrain3D/        Terrain3DGateway → ITerrainHeightProvider + instancias de hierba
│   └── Wind/             WindAutoloadReader → IWindProvider (autoload Viento)
├── Pokemon/              Pokemon3D (nodo padre de cada Pokémon 3D), datos, formas; Appearance/ = paletas shiny
└── World/                Sistemas del mundo (overworld).
    ├── Actors/           ActorTracker: personajes con colisión (CharacterBody3D + grupo "ambient_actors")
    ├── Environment/      Interfaces que consumen los sistemas: cielo, terreno, viento.
    ├── Vegetation/       GrassInteraction3D (nodo), GrassLookup, GrassShaderGlobals, StepLeafBurst,
    │                     TreeMultiMesh3D (árboles en MultiMesh, sombra solo en el borde) + TreeEdgeClassifier
    └── Fauna/Fireflies/  Fireflies3D (nodo), FireflySwarm (simulación), renderers, NightSchedule
```

Carpetas previstas (se crean cuando haya código, no antes):

| Carpeta | Para qué | Notas |
|---|---|---|
| `Core/` | Utilidades sin dependencias de juego: eventos, RNG con semilla, máquina de estados genérica, servicios. | Solo lo que usen dos o más sistemas. |
| `Battle/` | Reglas de combate: turnos, daño, tipos, estados, IA rival. `Battle/Presentation/` para animaciones de combate. | Reglas en C# puro (testeables sin nodos); la presentación escucha eventos de la batalla. |
| `Save/` | Datos guardables, slots, migraciones de versión. | Hoy existe `SaveManager` en GDScript; migrar con un adaptador, no de golpe. |
| `Weather/` | Estados de clima y transiciones. | La lógica aquí; lo visual en shaders vía uniforms globales (igual que `GrassShaderGlobals`). |
| `Inventory/` | Objetos, bolsa, efectos de uso. | Datos en `Resource` (`.tres`), lógica aquí. |
| `AI/` | Comportamiento de NPC y rivales (FSM / utility / behavior tree). | |

## Reglas (SOLID aplicado a Godot)

1. **Un nodo coordina, las clases hacen.** El script adjunto a un nodo lee los `[Export]`, crea sus piezas y
   las conecta. La simulación y las reglas van en clases C# normales (`FireflySwarm`, `GrassLookup`) que se
   pueden probar sin escena. (Responsabilidad única.)
2. **Depender de interfaces, no de addons.** Los sistemas usan `ISkyStateProvider`, `ITerrainHeightProvider`,
   `IWindProvider`. Solo `Integration/` sabe que existen Sky3D, Terrain3D o el autoload `Viento`. Cambiar de
   cielo o pasar `Viento` a C# = un adaptador nuevo, sin tocar los sistemas. (Inversión de dependencias.)
3. **Extender sin editar.** Un sistema nuevo (otra fauna, otro clima) es una carpeta nueva que implementa o
   consume las interfaces existentes. (Abierto/cerrado.)
4. **Interfaces pequeñas.** Una interfaz por necesidad (altura del suelo ≠ instancias de hierba).
5. **Rendimiento:** nada de `Dictionary`/`Variant` en bucles por frame; structs y arrays. Para muchas
   instancias, un `float[]` y `RenderingServer.MultimeshSetBuffer` (una llamada por frame, no una por
   instancia).
6. **Interop con GDScript:** las llamadas a nodos GDScript van por `Get`/`Call` con `StringName` estáticos.
   Los `[Export]` se guardan en la escena con su nombre C# (`PlayerPath`, no `player_path`).
7. No usar los envoltorios de `addons/terrain_3d/csharp`: le adjuntan un script al nodo Terrain3D.
