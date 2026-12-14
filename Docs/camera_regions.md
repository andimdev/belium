# Regiones de cámara 3D: Pueblo Arena como ejemplo

## Qué se configura y dónde

Abre `Maps/Map_001_leaftown_201_verity_sandgemtown_202.tscn`. En el árbol de la escena,
despliega `World/CameraZones` y selecciona `SandGem Town`. Los metadatos de la zona
y los parámetros del `Area3D` aparecen en el Inspector.

**Hay dos referencias diferentes**:

- `SandGem Town/RegionShape`: dónde deben estar los pies del personaje para considerar
  que entró al pueblo. Se edita seleccionando el `CollisionShape3D` hijo y su caja en la vista 3D.
- El sistema 3D calcula el encuadre permitido según la zona y el terreno. Puede
  incluir árboles de borde y un poco de la región vecina. No cambia las colisiones
  ni el lugar donde aparece el aviso «Pueblo Arena».

Las zonas son `Area3D` con `collision_layer = 0`, `collision_mask = 0`,
`monitoring = false` y `monitorable = false`: el mapa comprueba la posición
directamente. No copies escalas de modelos o del terreno a las cajas de zona.

## Configuración actual

| Selección / propiedad | Valor | Significado |
| --- | --- | --- |
| SandGem Town / `zone_id` | `sandgem_town` | Identificador estable. |
| SandGem Town / `display_name` | `Pueblo Arena` | Nombre que muestra la interfaz. |
| SandGem Town / `priority` | `10` | Si dos zonas se superponen, gana la de mayor prioridad. Evitar empates. |
| SandGem Town / `camera_offset` | `(-12, 12, 0)` | Posición local de `Camera3D` respecto al rig. Mantiene el mismo eje horizontal; X/Z controlan la distancia y Y la altura. |
| SandGem Town / `camera_fov` | `42` | Campo de visión del perfil. |
| SandGem Town / `camera_transition_seconds` | `1.35` | Duración del cambio suave al entrar a la zona. |
| `RegionShape` / tipo | `BoxShape3D` | Volumen de detección de la zona. |
| SandGem Town / colisiones | capa y máscara `0` | La zona no bloquea ni detecta cuerpos físicos. |

La cámara 3D usa `CameraRig/Camera3D` y el mapa aplica sus límites según la zona
activa y el terreno visible. Se mantiene el seguimiento suave del jugador y el
acercamiento global configurado en el rig.

El perfil se aplica únicamente cuando cambia la `camera_region` principal. Una
`camera_subregion` (por ejemplo `Verity Lakefront` dentro de `Route 201`) puede
cambiar el nombre del lugar, pero conserva la misma perspectiva de la ruta.

Perfiles actuales:

| Zona | `camera_offset` | Intención |
| --- | --- | --- |
| Pueblo Hojaverde | `(-12, 15, 0)` | Un poco más cenital. |
| Ruta 201 | `(-10, 8.5, 0)` | Más cercana y más horizontal. |
| Pueblo Arena | `(-12, 12, 0)` | Encuadre base actual. |
| Lago Veraz | `(-16, 6.5, 0)` | Más alejada y casi horizontal. |

Para ajustar una zona nueva, modifica esos tres metadatos en el `Area3D` de
`World/CameraZones`. No los pongas en una subregión si no quieres que cambie la
cámara al entrar en ella. La cámara interpola posición, orientación y FOV con
smoothstep; su objetivo de mirada sigue siendo el rig (la posición visual de
Cynthia), por lo que cambiar un perfil no la desplaza fuera de la pantalla ni
altera el eje horizontal original. El seguimiento del rig usa suavizado
independiente y estable frente a distintas tasas de fotogramas.

## Cómo configurar otra zona

1. Dentro de `World/CameraZones`, duplica un `Area3D` configurado. Ponle un
   `zone_id` y `display_name` únicos. Si duplicaste el `CollisionShape3D`, usa
   **Hacer único / Make Unique** antes de cambiar su forma.
2. Selecciona el `CollisionShape3D` hijo y ajusta su `BoxShape3D` para cubrir el
   espacio donde deben estar los pies del jugador.
3. Mantén `collision_layer`, `collision_mask`, `monitoring` y `monitorable` en 0/
   desactivado. La detección la realiza `MapZones3D` por posición.
4. Conecta el nombre de la zona con la subescena de `Maps/WorldMaps/` que tenga el
   mismo nombre; `ZoneStreamer3D` la carga y descarga por distancia.
5. Prueba entrando desde cada acceso y acercándote a los extremos. Conserva la
   transición suave configurada en el rig y revisa que el encuadre no muestre el
   exterior del terreno.

La parte que queda fuera de la caja de `RegionShape` sigue fuera de esta región.
Cuando diseñes la siguiente ruta, agrega su propia zona o ajusta la actual según
dónde quieras que cambie el nombre y el encuadre.

## Aviso de escena grande al guardar

Era una advertencia de tamaño, no un fallo del guardado. Se extrajeron ocho
TileSets a recursos binarios comprimidos en `Resources/Tileset/Map001/`.
La escena conserva su nombre, su UID y el formato `.tscn`; sigue siendo editable
normalmente. Las celdas pintadas, colisiones, fuentes y datos `is_tall_grass` de
los recursos convertidos se conservaron y se verificaron tras volver a cargarlos.

El TileSet de `Mapa/Arbol_fondo/arbol_2` sigue incrustado. Su fuente 1 apunta a
`utils_2_.png` (192×112). Tras confirmar que la imagen fue recortada en Aseprite,
se eliminaron únicamente sus 1631 definiciones fuera del tamaño actual. Se
conservaron las 73 definiciones válidas de esa fuente y todas las celdas pintadas
del mapa: ninguna dependía de los tiles eliminados. Las otras dos fuentes que
utilizan esa misma imagen también se verificaron, sin requerir cambios.

La copia previa a esta limpieza está en
`.godot/map_before_utils2_cleanup_20261009.tscn.backup`; es un respaldo local
temporal que se perderá si se borra la carpeta `.godot`.

Editar el dibujo en Aseprite no invalida por sí solo un TileSet. Reducir el lienzo
puede dejar coordenadas fuera de la imagen; mover los dibujos dentro del lienzo
puede cambiar lo que representa cada tile, aunque sus coordenadas sigan siendo
válidas. Para conservar un mapa existente, mantén el tamaño y la posición de los
tiles cuando sea posible. Después de recortar, revisa las fuentes afectadas y
las celdas que las utilizan. Las validaciones antiguas de TileMap y de la escena
2D se retiraron al migrar el overworld a 3D; las comprobaciones actuales se
realizan sobre Terrain3D, las zonas y los sistemas del mapa vigente.

Al seguir ampliando el mapa, los datos de celdas también crecerán y el aviso puede
volver. En ese momento se puede separar el mapa en escenas de sectores, o evaluar
`.scn` para escenas particularmente grandes. No se desactivó la advertencia.
