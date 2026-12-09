# Esquema de datos de Belium

> Transcripción del esquema de Andi (06-12-2026). Describe **qué información existe, en qué capa vive y cómo se
> relaciona**. No describe mecánicas (combate, captura, etc.): eso se diseña aparte usando este esquema como base.
> Sirve de referencia al diseñar las clases C# de `Source/` (combate, historia, inventario, guardado).

## 1. Leyenda de colores

El color de cada capa indica su alcance:

| Color | Significado | Elementos con ese color |
|---|---|---|
| 🟠 Naranja | **Global** | Mundo, Entrenador, Pokédex, Items |
| 🟢 Verde | **Local** | Clima |
| 🟣 Morado | **Historia fija** | Historia |
| 🔴 Rojo | **Ramificaciones** | Eventos |

Las cajas interiores en azul (Personaje, Pokémon, Mochila, Datos, Movimientos, Habilidades, Áreas, Información,
Medicina, Items Clave, Consumibles) no tienen color de leyenda: son los bloques de datos que contiene cada capa y
heredan el alcance de la capa donde están.

## 2. Capas (anidamiento)

```
Mundo                         (Global)
└── Clima                     (Local)
    ├── Entrenador            (Global)
    │   └── Personaje
    │       ├── Pokémon
    │       ├── Mochila
    │       └── Datos
    ├── Pokédex               (Global)
    │   ├── Movimientos
    │   ├── Habilidades
    │   ├── Áreas
    │   └── Información
    ├── Historia              (Historia fija)
    │   └── Eventos           (Ramificaciones)
    └── Items                 (Global)
        ├── Medicina
        ├── Items Clave
        └── Consumibles
```

- **Mundo** es la capa exterior y contiene todo.
- **Clima** está dentro de Mundo y contiene a las otras cuatro capas (Entrenador, Pokédex, Historia, Items).
- Entrenador, Pokédex, Historia e Items son capas hermanas dentro de Clima.

## 3. Contenido de cada capa

### Mundo (Global)
Capa raíz. En el esquema no lista datos propios aparte de las capas que contiene.

### Clima (Local)
Envuelve a todas las capas de juego. En el esquema no lista datos propios.

Confirmado por Andi: el clima es **cambiante y está atado a las CameraZones**. Cada zona (o grupo de zonas) puede
tener su propio clima, y todo lo que ocurre dentro de ella queda bajo ese clima. Ejemplos: una lluvia torrencial
que solo afecta a ciertas CameraZones, o una ventisca que solo afecta al norte del mapa global.

### Entrenador (Global)
- **Personaje**: el entrenador que se controla. De él cuelgan:
  - **Pokémon**: los Pokémon del personaje (su equipo).
  - **Mochila**: lo que lleva el personaje.
  - **Datos**: el progreso actual del jugador con ese personaje.

Confirmado por Andi: **Personaje es genérico** porque el juego se puede jugar desde la perspectiva de
**4 personajes** que comparten **3 historias** completamente distintas pero complementarias:

| Personaje(s) | Historia |
|---|---|
| Belium | Su vida como genio juvenil y el camino que lo lleva a convertirse en Cyrus. |
| Cynthia | Cómo se convierte en una gran historiadora de los mitos de Sinnoh y en Campeona Pokémon. |
| Lucas y Dawn | Sus aventuras clásicas y cómo desmantelan al Equipo Galáctico. |

**Pokémon del equipo.** Cada Pokémon hereda los datos de la Pokédex, así que los datos de especie de los equipos
de los entrenadores son idénticos a los de la Pokédex. Además, cada Pokémon del equipo tiene datos propios que no
están en la Pokédex, por ejemplo: experiencia ganada, nivel, emblemas, habilidad, set de movimientos, etc.

### Pokédex (Global)
- **Movimientos**
- **Habilidades**
- **Áreas**
- **Información**

### Historia (Historia fija)
- **Eventos** (Ramificaciones): la Historia es fija; los Eventos dentro de ella son los puntos donde se ramifica.

Confirmado por Andi: la historia base tiene **principio y final fijos**, que no cambian por nada. Entre ambos hay
eventos que dinamizan la aventura y hacen que la partida de cada jugador sea completamente distinta.

Confirmado por Andi: las tres historias son **separadas pero se cruzan**. Cada una tiene un punto de partida
distinto, y en ciertos puntos los personajes interactúan entre sí: batallas, cinemáticas, eventos importantes e
incluso detalles que pueden pasar desapercibidos.

### Items (Global)
- **Medicina**
- **Items Clave**
- **Consumibles**

## 4. Relaciones (flechas)

| Origen | Destino | Lectura |
|---|---|---|
| Personaje | Pokémon, Mochila, Datos | El Personaje se compone de estos tres bloques (línea en árbol). |
| Pokémon | Pokédex | Cada Pokémon del equipo hereda sus datos de especie de la Pokédex y añade los suyos (experiencia, nivel, emblemas, habilidad, set de movimientos…). |
| Mochila | Items | La Mochila guarda objetos definidos en la capa Items. |
| Datos | Historia (Eventos) | Datos guarda el progreso actual del jugador dentro de la Historia y sus Eventos. |

No hay más flechas en el esquema: Pokédex, Items e Historia no apuntan a otras capas.

## 5. Dudas

### Resueltas (06-12-2026)

- **Clima local que contiene capas globales.** El clima es cambiante y va atado a las CameraZones; todo lo que
  ocurre en una zona queda bajo su clima (ver sección 3, Clima).
- **Historia fija con ramificaciones.** Principio y final fijos; los eventos intermedios hacen distinta cada
  partida (ver sección 3, Historia).
- **Pokémon → Pokédex.** Cada Pokémon hereda los datos de la Pokédex y añade datos propios (experiencia, nivel,
  emblemas, habilidad, set de movimientos…). Ver sección 3, Entrenador.
- **Datos → Historia.** Datos guarda el progreso actual del jugador. Personaje es genérico: 4 personajes jugables.
- **Líneas de historia.** Tres historias separadas que se cruzan (batallas, cinemáticas, eventos, detalles).
  Ver sección 3, Historia.

No quedan dudas abiertas.

## 6. Encaje con el código actual (propuesta, sin implementar)

> Propuesta para revisar. Nada de esto existe todavía salvo lo marcado como «existe».

- **Separar definición y estado.** Lo global y fijo (Pokédex, Items, Historia) se leería como datos de solo
  lectura (`Resource`/`.tres` o JSON); lo que cambia en partida (Personaje: Pokémon, Mochila, Datos) es lo que
  se guarda en `user://Saved/save_slot_1.json` (existe, `SaveManager` en GDScript; ver `Docs/save_system.md`).
- **Pokédex ↔ `Resources/Pokemon/3D/pmXXXX/data.json`** (existe, lo lee `Source/Pokemon/PokemonDataFile.cs`).
  Hoy ese archivo cubre la parte visual/animaciones del modelo 3D; la información de especie de la Pokédex
  podría vivir junto a él o en un archivo aparte por especie.
- **Pokémon del equipo = especie + datos propios.** Una clase de especie (Pokédex, solo lectura) y una de
  Pokémon del equipo que la referencia y guarda lo propio (experiencia, nivel, emblemas, habilidad, movimientos).
- **Personaje genérico.** Una sola clase de Personaje con Pokémon, Mochila y Datos, instanciada para los
  4 personajes; cada historia define con cuál(es) se juega.
- **Cruces entre historias.** Los puntos donde las historias se cruzan podrían ser Eventos compartidos que
  varias historias referencian.
- **Carpetas previstas en `Source/README.md`** que corresponden a capas del esquema:
  - Items / Mochila → `Source/Inventory/`
  - Clima → `Source/Weather/`, leyendo la CameraZone actual (`zone_id` de `map_zones_3d.gd`, ver
    `Docs/camera_regions.md`) para saber qué clima aplica.
  - Personaje (Datos) y guardado → `Source/Save/`
  - Historia / Eventos → no tiene carpeta prevista; se podría añadir `Source/Story/`.
  - Pokédex → `Source/Pokemon/` (ya existe).
- Las reglas de `Source/README.md` aplican igual: las capas se consumen mediante interfaces pequeñas, así el
  combate o la historia no dependen del formato en que se guarden los datos.
