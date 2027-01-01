# Source/ — lógica del juego en C#

`Scripts/` sigue siendo GDScript (lo existente). Todo lo nuevo en C# vive aquí, con el espacio de nombres
igual a la ruta: `Source/World/Vegetation/X.cs` → `namespace Belium.World.Vegetation`.
Proyecto: `belium.csproj` (Godot.NET.Sdk 4.7.2, net8.0). Compilar: `dotnet build belium.csproj`
o el botón *Build* del editor mono.

## Estructura

```
Source/
├── Integration/          Adaptadores a código que no es nuestro o que sigue en GDScript.
│   ├── Sky3D/            Sky3DSkyReader → ISkyStateProvider (hora y luz de luna); Sky3DWeatherAdapter (escribe hora,
│   │                     nubes y luz para Clima)
│   ├── Terrain3D/        Terrain3DGateway → ITerrainHeightProvider + instancias de hierba
│   └── Wind/             WindAutoloadReader → IWindProvider (autoload Viento); WindAutoloadDriver (Clima → Viento)
├── Graphics/             GraphicsService (autoload «Graficos»): aplica la calidad; GraphicsQuality (valores de Bajo a Ultra,
│                         los lee quien dibuja), GraphicsOptions (archivos de user://), OpenGlOutput (color de OpenGL), PaintedLampShadows3D (sombras de
│                         faroles en OpenGL). Preparation/ = pantalla de carga de OpenGL. Docs/menu_overworld.md
├── Save/                 Partida: SaveService (autoload «Partida»), SaveCodec (.dat AES-GCM), SaveStore (escritura
│                         atómica), SaveJson, SaveFactory, MapLocationBinder, PlayableCharacters (tabla única
│                         historia ↔ personaje), GymMedals (las 8 medallas), GameOptionCatalog (opciones de juego), TrainerIds (IDs de entrenador); Model/ = clases del archivo
│                         (Docs/sistema_guardado.md §11). Escribe user://Saved/partida.dat y, solo con el binario del
│                         editor (OS.HasFeature("editor")), su espejo legible partida.json; la build, solo el .dat.
│                         Diálogos/NPC entran por la fachada GDScript SaveManager → story.flags/dialogues (memoria
│                         hasta Guardar).
├── Characters/           CharacterCatalog (characters.json: personaje → hoja, validado contra PlayableCharacters),
│                         CharacterLibrary (SpriteFrames por personaje, en caché), CharacterVisual3D (nodo: aspecto
│                         del jugador o de un NPC). Docs/personajes.md
├── Pokemon/              PokemonView3D (nodo genérico: especie o glb → modelo + roles de animación), PokemonModelCache
│   │                     (carga en hilo), Pokemon3D (escenas pmXXXX.tscn), formas; Appearance/ = paletas shiny
│   ├── Species/          Pokédex de solo lectura: PokemonSpeciesCatalog (species/pmXXXX.json), PokemonSpecies,
│   │                     PokemonVisualData, PokemonAnimationRole. Docs/integración_pokemon.md §10
│   └── Playback/         PokemonActionPlayer (roles start/main/loop/end), PokemonClipResolver
├── Inventory/            ItemCatalog: lee utils/items.json, con o sin grupos (nombre e imagen de cada objeto)
├── UI/                   Pokemon/ = pantalla del equipo; Boxes/ = submenú de cajas; Save/ = submenú de Guardado; Options/ = submenú de Opciones; Overworld/ = CharacterCard, tarjeta del personaje
│                         (Docs/menu_overworld.md)
├── Weather/              WeatherService (autoload «Clima»): coordina reloj, pronóstico y dibujo. Docs/clima_estaciones.md
│   ├── Calendar/         GameCalendar, GameClock: fecha, tramos y hora del juego; NightHours: luces y luciérnagas por estación
│   ├── Forecast/         WeatherIds, WeatherCatalog, WeatherRules (condiciones), ForecastGenerator, WeatherPlan, WeatherNews
│   ├── Zones/            WeatherZone, WeatherZoneMap: CameraZone, metadatos y vecindad
│   ├── State/            WeatherResolver, WeatherSimulation, TemperatureModel, SnowCover, WeatherIcons, BattleWeather
│   ├── Presentation/     WeatherPresenter y sus piezas: partículas, niebla, rayos, sonido, estación y nieve de los modelos
│   └── Debug/            WeatherDebugKeys (solo en builds de depuración)
└── World/                Sistemas del mundo (overworld).
    ├── Movement/         OverworldPlayer3D (jugador Player3D: paso por casillas, interpolación visual;
    │                     un toque hacia el lado contrario solo gira; salta los desniveles,
    │                     Docs/saltar_desniveles.md), LedgeJumpArc (parábola del salto), MovementGrid3D,
    │                     OverworldInput (acciones y teclas), IVisualPositionSource
    ├── Camera/           FixedFollowCamera3D (CameraRig: sigue la posición visual en _Process)
    ├── Ground/           WalkableGround (qué colisiones son suelo), EntranceSteps3D (escalones de entrada)
    ├── Actors/           ActorTracker: personajes con colisión (CharacterBody3D + grupo "ambient_actors")
    ├── Environment/      Interfaces que consumen los sistemas: cielo, terreno, viento.
    ├── Streaming/        ZoneStreamer3D (nodo): carga/descarga (en OpenGL, muestra/esconde) las zonas de Maps/WorldMaps por distancia;
    │                     ZoneBounds (distancia a las cajas de una CameraZone), StreamedZone (estado)
    ├── Vegetation/       GrassInteraction3D (nodo), GrassLookup, GrassShaderGlobals, StepLeafBurst,
    │                     TreeMultiMesh3D (árboles en MultiMesh, sombra solo en el borde) + TreeEdgeClassifier
    └── Fauna/Fireflies/  Fireflies3D (nodo), FireflySwarm (simulación), renderers, NightSchedule
```

Carpetas previstas (se crean cuando haya código, no antes):

| Carpeta | Para qué | Notas |
|---|---|---|
| `Core/` | Utilidades sin dependencias de juego: eventos, RNG con semilla, máquina de estados genérica, servicios. | Solo lo que usen dos o más sistemas. |
| `Battle/` | Reglas de combate: turnos, daño, tipos, estados, IA rival. `Battle/Presentation/` para animaciones de combate. | Reglas en C# puro (testeables sin nodos); la presentación escucha eventos de la batalla. |
| `Inventory/` (resto) | Bolsa y efectos de uso de los objetos. | Datos en `Resource` (`.tres`), lógica aquí. |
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
8. **Nada de NodePath a nodos de una zona** (Maps/WorldMaps): las zonas se cargan y descargan. Usar grupos
   (`firefly_obstacles`, `firefly_water`, `firefly_glow_receivers`...) o las señales `ZoneLoaded`/`ZoneUnloaded`
   de `ZoneStreamer3D`. Las rutas desde una zona hacia la raíz del mapa (Sky, Player3D) sí valen.
