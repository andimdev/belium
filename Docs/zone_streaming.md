# Carga dinámica de zonas

El mapa `Maps/Map_001_leaftown_201_verity_sandgemtown_202.tscn` guarda lo global (Terrain, Sky, CameraZones,
Player3D, Systems, CameraRig, UIRoot, WorldMusic). Cada zona es una subescena en `Maps/WorldMaps/`.

## Cómo funciona

- `World/Systems/ZoneStreamer` (`Source/World/Streaming/ZoneStreamer3D.cs`) mide cada 0.1 s la distancia
  horizontal de Cynthia a las cajas de la CameraZone que tiene el mismo nombre que la zona (las subregiones,
  como Verity Lakefront, cuentan como parte de su zona).
- A **35 m** o menos (`LoadDistance`) la zona se carga en segundo plano (`ResourceLoader.LoadThreadedRequest`).
  Se descarga al pasar de **40 m** (`UnloadDistance`). Los 5 m de margen evitan que entre y salga en el borde.
- Si Cynthia ya está dentro de una zona que no terminó de cargar, se termina en el acto. Al entrar al mapa,
  todo lo que esté a menos de 35 m se carga antes del primer frame.
- La zona entra en dos fotogramas: en uno se crean sus nodos y en el siguiente se ponen en el mapa.
- **En OpenGL no se descarga nada.** Ese motor prepara texturas y shaders mientras dibuja, y volver a cargar una zona daba un tirón cada vez. Las cuatro se
  cargan en la pantalla «Preparando el mapa...» (`Source/Graphics/Preparation/`) y, al alejarse, la zona se esconde y se para (`ProcessMode` en Disabled).
- `LogChanges` escribe en la consola `[Zonas] «Leaftown» cargada (12.3 m)`, etc.

## Qué zonas se transmiten

Las instancias de `World` con **Load As Placeholder** (clic derecho en el nodo). En el editor se ven completas;
al jugar Godot deja un marcador y el streamer decide. Hoy: Leaftown, Route 201, Lake Verity y SandGem Town.

**Outskirts** no tiene CameraZone y no es placeholder: está siempre cargado (es el bosque de fondo que se ve
desde todas las zonas; descargarlo dejaría huecos en el horizonte).

## Añadir una zona nueva

1. Crear su subescena en `Maps/WorldMaps/` (raíz Node3D) e instanciarla bajo `World`.
2. Marcarla **Load As Placeholder**.
3. Crear su CameraZone (Area3D en `World/CameraZones`) con el **mismo nombre** que el nodo de la zona.

Sin CameraZone, la zona se carga al empezar y no se descarga (aviso en la consola).

## Reglas para otros sistemas

- No guardar `NodePath` a nodos de dentro de una zona: al descargarla, la ruta deja de existir.
- Usar grupos. Las luciérnagas leen `firefly_obstacles` (carpetas Collisions), `firefly_water`
  (LeaftownPondWater, LakeVerityWater) y `firefly_glow_receivers` (leaftown_pond, LakeVerityModel), y se
  actualizan solas cuando un nodo de esos grupos entra o sale del árbol.
- O escuchar las señales `ZoneLoaded(zoneName, root)` / `ZoneUnloaded(zoneName)` del streamer. En OpenGL, al esconderse o volver sale
  `ZoneAsleep(zoneName, asleep)`, y los nodos de una zona escondida siguen en sus grupos: comprobar `IsVisibleInTree()` si importa.
- Desde una zona hacia la raíz (Sky/TimeOfDay, Player3D, Terrain) las rutas relativas sí funcionan.
- Las luces nocturnas van por zona: cada carpeta Lights tiene su GlbLayerController (`lucas_dawn_house` en
  Leaftown, `prof_rowan_lab` en SandGem, `Lights/NightLightsController` en Route 201 y Lake Verity).
- `GlbLayerController.set_layer_everywhere` solo llega a las zonas cargadas en ese momento. Si algún día se usa
  para nieve o estaciones globales, la zona que se cargue después tendrá que leer el estado al entrar.

## Prueba

`Tools/World/test_zone_streaming.gd`, sin ventana y una vez por motor (`--rendering-method forward_plus` y `gl_compatibility`).
