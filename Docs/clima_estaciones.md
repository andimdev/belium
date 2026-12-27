# Clima y estaciones

Última actualización: 26-12-2026.
**Estado: versión 1 implementada.** Diseño definido por Andi. Lo que falta está en §10 y las teclas para probarlo en §11.

Cómo leer este documento:
- **Decidido**: lo definió Andi.
- **Propuesta**: detalle elegido por Claude y ya implementado así, salvo que se diga otra cosa. Los números se ajustan al probar.
- **[POR DEFINIR]**: falta la respuesta de Andi (lista completa en §9).

Relacionados: `sistema_guardado.md` (calendario guardado), `camera_regions.md` (zonas), `zone_streaming.md` (carga de zonas), `wind_system.md`, `cloud_shadows.md`, `encuentros_salvajes.md`, `habilidades_combate.md`, `integración_pokemon.md` §10 (evoluciones).

## 1. Reglas decididas

| Tema | Regla |
|---|---|
| Duración del día | 1 día de juego = 15 minutos reales |
| Pausas | El reloj no se detiene en menús ni batallas |
| Semana | 7 días |
| Mes y estación | Son lo mismo: 4 meses de 28 días (4 semanas = 7 horas reales). Cada uno representa 3 meses de la vida real |
| Año | 4 meses = 112 días = 28 horas reales |
| Orden | Verano, otoño, invierno, primavera |
| Fecha inicial | La define cada historia; no tiene por qué ser verano |
| Temperatura | Cambia de forma dinámica a lo largo del día, entre −45 °C y 50 °C (§5) |
| Climas fuera de estación | Solo dos: granizo en otoño y tormenta eléctrica en primavera. Entre 0,1 % y 5 % de probabilidad cada uno, con un valor que varía cada día (§6.4) |
| Climas de invierno | Nevada, ventisca y niebla solo ocurren en invierno. En invierno no llueve |
| Tormentas | En verano y, como rareza, en primavera |
| Pronóstico | Se fija con 7 días de antelación para todas las zonas y no cambia al entrar y salir de ellas (§6.4) |
| Nieve por zona | Una propiedad de la `CameraZone` define cuánta nieve recibe (§4.3) |
| Clima | Va ligado a las `CameraZone`: hay un único mapa global y cada zona puede tener un clima distinto (§6) |
| Duración de un clima | Mínimo 3 horas de juego. Máximo 48 horas, solo para lluvias. Un evento puede durar muchos días |
| Tramos del día | Mañana 04:30 a 10:29, día 10:30 a 16:59, atardecer 17:00 a 19:59, noche 20:00 a 04:29. Iguales en todas las estaciones |
| Guardado | Se guardan hora, clima y posición |
| Idioma | Ids en inglés en los datos; el jugador ve español |

## 2. Qué existe hoy (versión 1)

El autoload **`Clima`** (`Source/Weather/WeatherService.cs`) coordina todo. Solo trabaja en mapas con `CameraZone` y `Sky/TimeOfDay`.

| Pieza | Dónde | Qué hace |
|---|---|---|
| Calendario y reloj | `Source/Weather/Calendar/` | Única fuente de fecha y hora. Escribe la hora en Sky3D, que ya no avanza por su cuenta. Si otro script cambia `TimeOfDay.current_time`, `Clima` adopta esa hora |
| Pronóstico y reglas | `Source/Weather/Forecast/` | Ids, nombres, condiciones de cada clima, plan de 7 días y noticias |
| Zonas | `Source/Weather/Zones/` | Lee las `CameraZone`, sus metadatos y qué zonas son vecinas |
| Estado | `Source/Weather/State/` | Clima, intensidad y temperatura en la posición del jugador, nieve acumulada, íconos y clima de combate |
| Dibujo y sonido | `Source/Weather/Presentation/`, `Shaders/Weather/` | Lluvia, nieve, granizo, arena, salpicaduras, niebla, rayos, luz, nubes, sonido, hojas de otoño, y estación y nieve de árboles y casas |
| Teclas de prueba | `Source/Weather/Debug/` | Solo en builds de depuración (§11) |
| Sonidos | `Resources/Audio/Weather/` | Lluvia suave y fuerte, viento, granizo y 3 truenos. Los crea `Tools/Weather/make_weather_audio.py`; se pueden cambiar por grabaciones con el mismo nombre |
| Viento | Autoload `Viento` | `Clima` le da la fuerza con `set_level()` (`wind_system.md`) |
| `Ambiente` | `Scripts/Overworld/world_environment_manager.gd` | En los mapas 3D usa la hora de `Clima`. El reloj del PC queda solo para los mapas 2D |

**La hora al empezar.** Sale de la partida guardada, no de la escena. Una partida nueva empieza en primavera, día 1, a las 08:00.

## 3. Calendario

**Funcionamiento**
1. El calendario del juego es la única fuente de fecha y hora. Al pasar la medianoche suma un día; después del día 28 cambia la estación.
2. Los ids son `summer`, `autumn`, `winter`, `spring`, en ese orden (decidido). El año nuevo empieza al pasar de primavera a verano.
3. El menú muestra la hora y debajo la fecha, por ejemplo «Lun, 1 de invierno», con los íconos de estación y clima y la temperatura.
4. Al guardar se escribe `CalendarState`; al cargar se restaura antes de mostrar el mapa.
5. Cada cambio de tramo, día y estación emite una señal que escuchan árboles, clima, encuentros y menú.

**Tramos (decidido).** Los ids son los que ya usa la clave `time` de `when`:

| Tramo | Id | Horas | Duración real |
|---|---|---|---|
| Mañana | `morning` | 04:30:00 a 10:29:59 | 3 min 45 s |
| Día | `day` | 10:30:00 a 16:59:59 | 4 min 4 s |
| Atardecer | `dusk` | 17:00:00 a 19:59:59 | 1 min 53 s |
| Noche | `night` | 20:00:00 a 04:29:59 | 5 min 19 s |

La noche cruza la medianoche: a las 02:00 ya es el día siguiente, pero sigue siendo la misma noche.

**Cielo.** Sky3D está en modo `SIMPLE`: el sol depende de la hora y no de la fecha. Encaja con tramos iguales todo el año, así que se queda como está.

**Luces y luciérnagas (decidido por Andi, 2026-12-27).** Horario por estación, en `Source/Weather/Calendar/NightHours.cs`. Las luces son las de las casas y los faroles de todas las zonas; tardan 1 segundo en encenderse. No cambian los tramos del día.

| Estación | Luces | Luciérnagas |
|---|---|---|
| Primavera | 20:00 a 9:00 | 21:00 a 6:30 |
| Verano | 19:45 a 8:45 | 20:45 a 5:40 |
| Otoño | 20:30 a 9:30 | 22:00 a 7:50 |
| Invierno | 19:15 a 8:30 | No hay |

## 4. Estaciones

### 4.1 Definición de cada estación (decidido)

| | Verano `summer` | Otoño `autumn` | Invierno `winter` | Primavera `spring` |
|---|---|---|---|---|
| Clima principal | Soleado | Lluvias muy frecuentes, bastante moderadas | Entre el 70 y el 90 % de los días tienen nevada, con pausas | Cambia entre despejado, nublado ligero y chubascos muy sutiles |
| Otros climas | Chubascos y lluvias fuertes, bastante frecuentes | Granizo, raro (§1) | Niebla, casi siempre de noche. Ventisca en zonas `heavy` | Tormenta eléctrica, rara (§1) |
| Nublado | Muy pocos días. Cada uno acaba en tormenta con una probabilidad de entre 70 y 90 %, calculada por separado cada día | Sin definir | Mucho, sobre todo de noche | Ligero |
| Viento | Leve a medio | Muy ligero de noche | Sin definir | Moderado |
| Temperatura | Bastante alta | Noches frescas | Baja considerablemente | Agradable, con sol suave |
| Noche | Riesgo moderado de tormenta eléctrica, con rayos que iluminan el mapa y lluvia torrencial | Mayormente despejada | Extremadamente nublada; es poco probable un cielo despejado | Sin definir |
| Edificios | Texturas normales | Texturas normales | Con su capa de nieve | Texturas normales |

Reglas propias:
- **Invierno:** el día 1 cae una nevada muy sutil. A partir del día 2 las nevadas pueden ser extremas, pero solo en zonas `heavy` (§4.3).
- **Fuera de estación:** granizo en otoño y tormenta eléctrica en primavera, ninguno más.
- **Solo en invierno:** nevada, ventisca y niebla. La niebla es de noche, con muy poca incidencia de día.

### 4.2 Aspecto

| Estación | Árbol (`tree_1.glb`) | Efectos | Qué falta |
|---|---|---|---|
| Verano | `Branches` (`default`) | Ninguno propio | Nada |
| Otoño | `Branches Autumn` | Hojas secas que caen cerca de los árboles | Nada |
| Invierno | El mismo modelo con la capa `Snow` (decidido) | Nevadas y nieve o escarcha acumulada | Texturas de nieve en el suelo |
| Primavera | `Branches Spring` | Ninguno propio | Nada |

**Pendiente para el futuro (decidido):** una textura del terreno más opaca y anaranjada para el otoño.

**Hojas de otoño:** nacen cerca de las copas y siguen a `Viento`, solo alrededor del jugador (`LeafFall`).

**Modelos con capa de nieve:** `tree_1`, `cabin_1` a `cabin_8` y `blue_roof_house`.
**Modelos sin ella:** `poke_mart`, `pokemon_center`, `prof_rowan_lab`, `molino` y `mailbox`.

Cómo funciona:
- **Árboles:** su propia capa `Snow`, con su material de siempre, entera en todas las zonas durante el invierno (Andi, 2026-12-27: nada de texturas añadidas). Usa `tree_wind.gdshader`, así que se mueve con las ramas.
- **Casas:** la capa `Snow` que trae cada modelo, con su propio material (Andi, 2026-12-27: nada de capas añadidas). Se ve todo el invierno, nieve o no, y en las demás estaciones solo mientras cae una nevada o una ventisca forzada en su zona. Entra y sale con un fundido de 3 segundos.
- `TreeSnow` lleva la de los árboles y `HouseSnow` la de las casas.
- `SeasonDresser` aplica la estación y la nieve a cada zona al cargarse y cuando cambian, también a los árboles de `TreeMultiMesh3D`.
- El suelo y la hierba todavía no tienen variantes de estación.

### 4.3 Nieve por zona

**Decidido:** cada `CameraZone` tiene una propiedad que define cuánta nieve recibe.

| Zona | Nivel | Estado |
|---|---|---|
| Pueblo Hojaverde `leaftown` | `light` | En el mapa |
| Ruta 201 `route_201` | `light` | En el mapa |
| Lago Veraz `lake_verity` | `light` | En el mapa |
| Pueblo Arena `sandgem_town` | `frost` | En el mapa |
| Ruta 202 `route_202` | `frost` | Futura, estará en la demo |
| Ruta 219 `route_219` | `frost` | Futura, estará en la demo |

**Propuesta:** metadato `snow_level` en el `Area3D`, junto a `zone_id`. Limita la nieve del suelo y también la fuerza de la nevada:

| Valor | Nieve en el suelo | Fuerza máxima de la nevada |
|---|---|---|
| `frost` | 0,15 (escarcha) | 25 % |
| `light` | 0,40 | 50 % |
| `moderate` | 0,70 | 75 % |
| `heavy` | 1,00 | 100 % (nevadas extremas) |

Una subzona usa el nivel de su zona principal. **Decidido:** las nevadas extremas y ventiscas se verán en la versión final, sobre todo en el norte de Sinnoh, la parte más fría de la región. El sistema las incluye desde el principio, aunque ninguna zona de la demo sea `heavy`. Se prueban subiendo una zona a `heavy` de forma temporal.

**Nieve acumulada (decidido).** Vale para los árboles y para el suelo cuando tenga texturas. Las casas no la usan (§4.2).

| Momento | Qué pasa |
|---|---|
| La historia empieza en invierno | La nieve está completa desde el primer día |
| Se llega desde otoño | Aparece de forma suave durante el día 1 y queda fija desde el día 2 |
| Resto del invierno | Fija, aunque no esté nevando |
| Llega la primavera | Se derrite poco a poco en los primeros días |

**Propuesta:** el derretido dura 3 días de juego (45 minutos reales). La cantidad se calcula con la fecha y el nivel de la zona, así no hace falta guardarla y sale bien en las zonas que se cargan después.

## 5. Temperatura y climas

### 5.1 Temperatura

**Decidido**
- Cambia de forma dinámica a lo largo del día.
- Con sol intenso puede subir hasta 50 °C. En una ventisca puede bajar hasta −45 °C.
- A partir de 40 °C afecta a los combates: el sol intenso (`harsh_sun`) es el clima por defecto, sin que ningún Pokémon use un movimiento.

**Propuesta de cálculo.** Se calcula para cada zona y no se guarda:

`temperatura = base de la estación y la hora + variación del día + efecto del clima + ajuste de la zona`

- La mínima llega hacia las 05:00 y la máxima hacia las 15:00, con una curva suave.
- La variación del día va de −3 a +3 °C. En verano puede haber olas de calor, con hasta 16 °C más, que son las que permiten pasar de 40 °C y acercarse a 50 °C.
- La lluvia baja hasta 4 °C, la tormenta hasta 7 °C y la ventisca hasta 35 °C, según su intensidad en la zona.
- El resultado nunca sale del rango de −45 a 50 °C.
- El ajuste de la zona es un metadato opcional, `temperature_offset`.

| Estación | Mínima | Máxima |
|---|---|---|
| Verano | 20 °C | 34 °C |
| Otoño | 8 °C | 19 °C |
| Invierno | −10 °C | 3 °C |
| Primavera | 11 °C | 23 °C |

**Sol intenso.** `harsh_sun` se activa al llegar a 40 °C y se quita con 38 °C o menos, el mismo límite que en combate. Solo ocurre si la zona está despejada.

### 5.2 Clima del mapa en combate

**Decidido**
- El clima del mapa puede ser el clima por defecto del combate.
- **Niebla:** baja la precisión de los movimientos un 10, 20 o 30 %, según sea baja, media o alta.
- **Calor:** con 40 °C o más hay sol intenso, y se puede enfriar con movimientos (abajo).
- **Climas de hielo,** al final de cada turno:

| Clima | A quien no es de tipo Hielo | A los de tipo Hielo |
|---|---|---|
| Granizo | Pierde 1/16 de sus PS máximos | Nada |
| Nevada | Pierde 1/16 | Suben sus defensas |
| Ventisca | Pierde 1/8 | Suben sus defensas |

«Defensas» son Defensa y Defensa Especial, un 50 % cada una mientras dure el clima (decidido). El aumento no depende del final del turno.

**Hidrochorro y la temperatura (decidido).** Hidrochorro es Water Sport (`water_sport`), no Hydro Pump, que en español es Hidrobomba. Es un movimiento de estado que no hace daño. Conserva su efecto oficial, debilitar los movimientos de tipo Fuego; bajar la temperatura es un añadido de este juego. Son reglas del movimiento, no del clima:
1. Si la temperatura es de 40 °C o más, Hidrochorro la baja 5 °C. Con menos de 40 °C no la cambia.
2. Si queda en 38 °C o menos, el sol intenso se va del combate.
3. Al final de cada turno sube 1 °C, hasta volver a 40 °C. En ese momento vuelve el sol intenso.
4. No se puede usar de forma consecutiva: hay que esperar 3 turnos. Vale siempre, haga calor o no, y se cuenta para cada Pokémon por separado.

Ejemplo con 40 °C, usándolo en el turno 1:

| Final del turno | Temperatura | Sol intenso |
|---|---|---|
| 1 | 36 °C (baja a 35 y sube 1) | No |
| 2 | 37 °C | No |
| 3 | 38 °C | No |
| 4 | 39 °C | No |
| 5 | 40 °C | Vuelve |

En el turno 5 ya se puede usar otra vez, pero la temperatura es de 39 °C y no la cambia. Con 45 °C queda en 40 °C, así que el sol sigue y hace falta un segundo uso.

**Propuesta**
- El debilitamiento sigue la versión oficial más reciente en la que se podía usar: dura 5 turnos aunque el usuario salga, y deja los movimientos de Fuego en un tercio de su potencia.
- Los datos están en `Resources/Pokemon/utils/moves.json` (`water_sport`) y su formato en `habilidades_combate.md` §1-§3. Otro movimiento parecido puede usar las mismas reglas.
- Si se repite con el debilitamiento activo, no falla ni se acumula: vuelve a empezar los 5 turnos y puede bajar otra vez la temperatura. En los juegos oficiales fallaría.
- La espera de 3 turnos sigue contando aunque el Pokémon salga del combate.
- El cambio de temperatura dura lo que dura el combate; el mapa conserva la suya.
- Al empezar el combate se toma el clima y la temperatura de la zona. El clima de base no cambia hasta que termina.
- Si otro movimiento o habilidad cambia el clima, dura sus turnos y después vuelve el de base.
- La niebla multiplica la precisión por 0,9, 0,8 o 0,7 para los dos bandos. No afecta a los movimientos que nunca fallan.
- Cada clima del mapa equivale a un clima de combate (tabla de §5.3). Las condiciones `when.weather` usan ese valor, así `rain` sirve para todas las lluvias y tormentas.

### 5.3 Climas

**Definidos por Andi.** Los ids y los tamaños marcados con * son propuesta.

| Clima | Id | Intensidades | Zonas | En combate |
|---|---|---|---|---|
| Soleado / noche despejada | `clear` | Baja, media, intensa | Estado base | `harsh_sun` desde 40 °C |
| Nublado | `cloudy` | Media, alta | 3 o más* | Ninguno |
| Chubasco | `showers` | Única | 1 a 2 | `rain`* |
| Lluvia moderada | `rain` | Única | 3 o más | `rain`* |
| Lluvia torrencial | `heavy_rain` | Única | 3 o más* | `rain`* |
| Tormenta | `storm` | Única | 5 a 20 | `rain`* |
| Tormenta eléctrica | `thunderstorm` | Rayos de intensidad variable | La misma tormenta | `rain`* |
| Niebla | `fog` | Baja, media, alta | 1 a 3* | Menos precisión |
| Granizo | `hail` | Única, leve | 1 a 2* | `hail`: daño (§5.2) |
| Nevada | `snow` | Leve, moderada | 3 o más* | `snow`: daño y defensas (§5.2) |
| Ventisca | `blizzard` | Única, extrema | 5 o más* | `blizzard`: daño y defensas (§5.2) |
| Ventoso | `windy` | Única* | 3 o más* | Ninguno |
| Tormenta de arena | `sandstorm` | Única* | Fija de algunas zonas | `sandstorm`: daño y Defensa Especial |

**Soleado**
- Baja al amanecer y al atardecer, media el resto del día e intensa con mucho calor.
- Tiene muy pocas nubes, casuales. Por eso el nublado no tiene intensidad baja.
- De noche su equivalente es la noche despejada.

**Nublado**
- Puede ser la entrada a la lluvia: se acumulan nubes grises.
- Sky3D permite hacerlas sin tocar su código. Se sube `cumulus_coverage`, `cumulus_thickness` y `cumulus_absorption`, y se baja `cumulus_intensity`, que es el brillo de las nubes. Los valores están en `WeatherPresenter`.
- La cámara mira hacia abajo y casi no muestra el cielo. El ambiente gris depende sobre todo de bajar la luz del sol y de `CloudShadows` (propuesta).

**Lluvia**
- Tres variantes: chubasco, moderada y torrencial.
- En la torrencial el viento sube un poco, sin llegar al de una tormenta.

**Tormenta**
- Cielo gris, día oscurecido y viento al máximo (`STORM`). Los árboles se tambalean; `tree_wind.gdshader` ya responde a esa fuerza.
- Lleva lluvia torrencial constante en todas sus zonas. No tiene epicentro.
- Cada minuto real tiene un 10 % de probabilidad de volverse eléctrica. Los rayos iluminan las zonas donde está la tormenta.
- Al apaciguarse, tiene un 50 % de probabilidad de pasar de lluvia torrencial a chubasco, en un máximo de 2 minutos reales y con duración aleatoria.
- **Propuesta:** dura entre 12 y 48 horas de juego. Con ese 10 % por minuto, se vuelve eléctrica el 52 % de las que duran 12 horas, el 79 % de las de 24 y el 96 % de las de 48. Una de 3 horas se quedaría en el 10 %.
- **Propuesta:** la transición a chubasco dura entre 30 y 120 segundos reales. En el otro 50 % la lluvia se corta en 20 a 40 segundos y las nubes tardan más en irse. Los rayos paran antes que la lluvia.
- **Destellos (decidido):** son suaves, pero se entiende que es un rayo. Hay que cuidar a las personas fotosensibles, con una opción que los suaviza más.
- **Propuesta:** subida y bajada gradual de la luz, con 4 a 13 segundos entre rayos (nunca menos de 1,6) y sin poner la pantalla entera en blanco. Con la opción activada, el rayo se nota por el trueno y un cambio de luz muy leve.

**Niebla**
- Varias capas. La alta deja borroso todo lo que está a más de 15 m.
- **Decidido:** los 15 m son un área alrededor del jugador, no la distancia a la cámara. La cámara está a unos 17 m de Cynthia en Pueblo Arena, así que medir desde la cámara la dejaría borrosa a ella.
- **Distancias desde el jugador** (empieza a notarse → borroso del todo): alta 5,5 a 15 m, media 8 a 22 m y baja 9 a 30 m, más un velo leve en toda la pantalla. Con los 25 y 40 m pensados al principio, la media y la baja casi no se notaban. Es un efecto de pantalla propio (`HazeLayer`), del mismo tipo que `CloudShadows`.

**Granizo:** caída leve, sin intensidades.

**Nevada:** leve o moderada, con un shader de nieve cambiante. **Propuesta:** en zonas `frost` solo es leve; en `light` o más puede ser moderada.

**Ventisca:** nevada potente, viento muy alto y temperatura negativa extrema, con un mínimo de −45 °C. Solo nace en zonas `heavy`.

**Ventoso** (decidido)
- Viento fuerte sin lluvia, por debajo del de una tormenta. Mueve árboles, hierba, líneas de viento y agua.
- Aparece en primavera y otoño, de mañana y de día. En combate no hace nada.
- Se combina con soleado, noche despejada y nublado.

**Tormenta de arena** (decidido)
- No pertenece a ninguna estación: es un clima casi fijo de algunas zonas que se implementarán en el futuro. Ninguna zona actual lo tiene, así que por ahora no aparece en la demo.
- En combate quita 1/16 de los PS a quien no sea de tipo Roca, Tierra o Acero, y sube un 50 % la Defensa Especial de los de tipo Roca.
- **Propuesta:** la zona lo declara con el metadato `resident_weather = "sandstorm"`. Es su estado base en lugar del despejado, con algunas pausas cortas. No es un frente: no se extiende a las zonas vecinas ni sigue los límites de duración.
- Arena en el aire por todas partes, no rayas que cruzan la pantalla (corrección de Andi, 2026-12-26): miles de granos pequeños y redondos con remolinos (`PrecipitationField`, tipo `Sand`), polvo fino en dos capas de aire (`haze.gdshader`, `grain`), tono ocre, viento fuerte y menos visibilidad a lo lejos. Las líneas de viento se ocultan mientras dura.

**Combinaciones permitidas (decidido)**

| | Nublado | Lluvia |
|---|---|---|
| Soleado | Sí | No |
| Noche despejada | Sí | Sí |
| Nublado | | Sí |

- Soleado con nublado es el cielo parcialmente nublado, y usa ese ícono.
- **Propuesta:** tormenta, granizo, nevada, ventisca, niebla y tormenta de arena traen su propio cielo y no se combinan con nada más.

## 6. Clima por zona: frentes

### 6.1 La idea

Un **frente** es un clima que ocupa varias zonas vecinas, con un epicentro donde es más fuerte. El pronóstico crea los frentes; cada zona consulta cuál la cubre. Una zona sin frente está despejada, salvo que tenga un clima fijo, como la tormenta de arena. El nublado puede coincidir con otro frente de lluvia, según las combinaciones de §5.3.

Datos de un frente:

| Dato | Qué es |
|---|---|
| `weather` | Id del clima |
| `epicenter_zone`, `epicenter` | Zona y punto donde nace |
| `zones` | Zonas afectadas |
| `intensity` | Fuerza en el epicentro, de 0 a 1 |
| `starts_at`, `ends_at` | Momento de inicio y de fin. `ends_at` vacío = evento sin final fijado |
| `source` | `forecast` (azar) o `story` (evento de historia) |

### 6.2 Vecindad y tamaño

**Propuesta**
1. Dos zonas son vecinas si sus cajas se tocan o quedan a menos de 1 m. Se calcula solo. Un metadato opcional permite añadir o quitar vecinas.
2. Las subzonas cuentan como parte de su zona principal. `Orilla Veraz` es Ruta 201 y no suma para el mínimo.
3. El frente nace en una zona y se extiende por las vecinas, de la más cercana a la más lejana, hasta completar su tamaño.
4. Si no hay suficientes zonas conectadas, cubre todas las que haya (decidido para las tormentas).

Con las cajas actuales, Ruta 201 es vecina de Pueblo Hojaverde, Pueblo Arena y Lago Veraz, que no se tocan entre sí. Son 4 zonas, así que por ahora una tormenta cubre todo el mapa. El mínimo de 5 se cumplirá con las rutas 202 y 219. El máximo de una tormenta son 20 zonas (decidido).

El pronóstico usa solo las `CameraZone`, que están siempre en el mapa principal. Funciona también para zonas cuyo contenido no está cargado.

### 6.3 Intensidad

**Decidido:** es máxima en el epicentro, baja al alejarse y se reduce al acercarse a la salida de la última zona afectada, para que el cambio no sea brusco.

**Propuesta:** se calcula de forma continua con la posición del jugador:

`intensidad = fuerza del epicentro × caída por distancia × borde × límite de la zona`

- **Caída por distancia:** 100 % en el epicentro y 40 % en el punto más lejano del frente, con curva suave. **No se aplica a las tormentas (decidido):** su lluvia es igual en todas sus zonas.
- **Borde:** baja de 100 % a 0 % en los últimos 12 m antes de una zona sin ese frente. No se aplica hacia otra zona afectada ni hacia el borde del mapa. En las tormentas es la única reducción.
- **Límite de la zona:** solo para nieve, según `snow_level` (§4.3).
- **Tiempo:** un frente tarda 30 minutos de juego en crecer y otros 30 en apagarse (unos 19 segundos reales cada uno).

Partículas, sonido, nubes, luz y viento usan el mismo valor. El cielo es único para toda la escena y muestra lo que corresponde a la posición del jugador.

### 6.4 Pronóstico

**Decidido**
- El clima no se improvisa. Se define con 7 días de antelación para todas las zonas, y cada día nuevo se añade el siguiente.
- Lo definido no cambia antes de tiempo. Si Lago Veraz tiene chubasco de 17:00 a 20:00, se mantiene aunque el jugador entre y salga muchas veces.
- El clima dura entre 3 y 48 horas de juego, y solo las lluvias llegan a 48.
- En el atardecer no suele llover. Si llueve, la lluvia se extiende a la noche.
- Un evento, como una tormenta eléctrica de varios días, puede superar el máximo.
- El granizo en otoño y la tormenta eléctrica en primavera tienen una probabilidad diaria de entre 0,1 % y 5 %, elegida de nuevo cada día. Son los únicos climas fuera de estación.

**Propuesta**
1. Al crear una partida se generan los 7 primeros días: el actual y los 6 siguientes. A las 00:00 se genera uno más.
2. El plan guarda para cada frente la hora de inicio, la de fin y sus cambios: cuándo se vuelve eléctrica una tormenta y cómo se apaga. El 10 % por minuto se tira al generar el plan, con el mismo resultado que tirarlo en vivo. Así las noticias pueden acertar.
3. Un frente puede cruzar la medianoche. El día nuevo se genera a su alrededor.
4. Los climas que no son lluvia duran como máximo 24 horas.
5. Una lluvia que empieza de día termina antes de las 17:00 si ya cumplió 3 horas. Solo un 10 % entra en el atardecer, y en ese caso sigue por lo menos hasta las 22:00. Las lluvias de más de 12 horas y las tormentas no siguen esta regla.
6. La probabilidad de un clima raro se tira una vez al día para todo el mapa, no por zona. De media saldrá menos de una vez por estación.
7. En invierno se elige un porcentaje entre 70 y 90 al generar su primer día, y con él qué días nieva (20 a 25 de 28). El día 1 siempre nieva muy suave.
8. En verano, un día nublado tira una probabilidad propia de entre 70 y 90 % de acabar en tormenta esa tarde o noche.
9. Puede haber varios frentes a la vez en zonas distintas. Si dos coinciden y no se pueden combinar, gana el evento de historia y después el más severo.
10. La historia puede crear, alargar o terminar frentes. Es lo único que cambia un plan ya hecho.

Reparto buscado, en porcentaje de tramos. El simulador queda cerca de él; se ajusta al probar:

| Estación y tramo | Despejado | Con nubes | Nublado | Chubasco | Moderada | Torrencial | Tormenta |
|---|---|---|---|---|---|---|---|
| Verano, mañana y día | 58 | 14 | 4 | 14 | 0 | 10 | 0 |
| Verano, noche | 50 | 12 | 3 | 5 | 0 | 10 | 20 |
| Otoño, mañana y día | 20 | 20 | 15 | 5 | 40 | 0 | 0 |
| Otoño, noche | 60 | 20 | 5 | 0 | 15 | 0 | 0 |
| Primavera, todo el día | 45 | 35 | 0 | 20 | 0 | 0 | 0 |

«Con nubes» es la combinación de despejado y nublado. En invierno, los tramos sin nevada son sobre todo nublados, con niebla en algunas noches y menos de un 10 % de cielo despejado.

Resultado de simular 60 años con las 4 zonas actuales:

| Dato | Resultado |
|---|---|
| Días con nevada en invierno | 20 a 26 de 28 |
| Tormentas | Entre 7 y 8 por año, de 21 horas de media. El 63 % se vuelve eléctrica |
| Tormentas de primavera | 0,6 por año |
| Granizo de otoño | 0,65 por año |
| Días con sol intenso | 3 o 4 por año, siempre en verano |
| Temperatura | De −14,8 a 50 °C. Con ventisca en una zona `heavy`, hasta −45 °C |
| Duración | Chubasco 3 a 5 h, nevada 4 a 14 h, niebla 3 a 7 h, granizo 3 a 4 h, ventoso 3 a 5 h, tormenta 12 a 47 h, otras lluvias hasta 47,5 h |

### 6.5 Dibujo en pantalla

**Decidido:** las partículas solo se dibujan en lo que se ve en pantalla más 1 m por cada lado.

**Propuesta**
- Un solo emisor en la GPU acompaña a la cámara. Las partículas que salen por un lado vuelven a entrar por el otro, así la cantidad es fija aunque el mapa crezca.
- El área se calcula con la vista real de la cámara, porque cada zona tiene un encuadre distinto. En Lago Veraz la cámara es casi horizontal y vería muy lejos, por lo que hace falta un límite de profundidad de unos 40 m.
- La intensidad regula cuántas partículas se ven, su velocidad y su opacidad.
- La nieve del suelo no son partículas: es un valor del material de cada zona.
- Los rayos iluminan el mapa con un destello de la luz global.

### 6.6 Guardado y código

**Propuesta**
- `world.weather` guarda la semilla, los días ya planificados y los frentes, incluidos los de historia. Sustituye a `weather_by_zone`; las partidas anteriores se siguen cargando y reciben un pronóstico nuevo.
- `world.calendar` guarda la fecha, la hora y `start_day`, el día en que empezó la historia, que decide si el invierno arranca ya nevado.
- Al cargar, el clima se aplica sin transición.
- El código está en `Source/Weather/` (§2). El cálculo está separado del dibujo, así se puede simular sin abrir el mapa.

### 6.7 Noticias del clima

**Decidido**
- El boletín solo habla de las regiones que el jugador ha visitado y de las que están al lado, para que no sea demasiado largo.
- Muestra 5 días, con menos exactitud cuanto más lejos:

| Día | Exactitud |
|---|---|
| 1 y 2 | 100 % |
| 3 | 80 % |
| 4 | 70 % |
| 5 | 50 % |

**Propuesta**
- El día 1 es el día en que se ve el boletín.
- Las zonas visitadas ya se guardan en `story.visited_zones`. Las de al lado salen de la vecindad de §6.2.
- La exactitud se tira por zona y día. Si falla, el boletín anuncia otro clima posible en esa estación. El clima real no cambia.
- El resultado queda fijo durante el día: ver el boletín dos veces da lo mismo. Al día siguiente se calcula de nuevo, ya con más acierto.
- Los eventos de historia que deban ser sorpresa pueden ocultarse.

## 7. Íconos

Están en `Resources/Materials/Icons/`, a 300×300. Los elige `Source/Weather/State/WeatherIcons.cs`.

**Estaciones:** 4 archivos `season_*.png`. El color de cada estación en la tarjeta de tiempo está en `Scripts/time_card.gd`.

**Clima.** La tarjeta de tiempo (`menu_overworld.md`) muestra el de la estación y el del clima de la zona actual junto a la hora y la temperatura. Al pasar el ratón por encima, cada uno dice su nombre.

| Clima | De día | De noche |
|---|---|---|
| Soleado bajo | `weather_sunrise` | |
| Soleado medio / noche despejada | `weather_sunny` | `weather_clear_night` |
| Soleado intenso | `weather_hot` | |
| Despejado con nublado | `weather_partly_cloudy` | `weather_partly_cloudy_night` |
| Nublado | `weather_cloudy` | `weather_cloudy_night` |
| Chubasco | `weather_rain_day` | `weather_rain_night` |
| Lluvia moderada | `weather_rain` | el mismo |
| Lluvia torrencial | `weather_heavy_rain` | el mismo |
| Tormenta | `weather_thunderstorm` | `weather_thunderstorm_night` |
| Tormenta eléctrica | `weather_heavy_thunderstorm` | el mismo |
| Niebla | `weather_fog` | el mismo |
| Granizo | `weather_hail_day` | `weather_sleet` |
| Nevada leve | `weather_snow_day` | `weather_snow_night` |
| Nevada moderada | `weather_snow` | el mismo |
| Ventisca | `weather_snowflake` | el mismo |
| Ventoso | `weather_wind` | el mismo |
| Ventoso con pocas nubes | `weather_windy_day` | `weather_windy_night` |
| Ventoso con nublado | `weather_windy` | el mismo |
| Tormenta de arena | `weather_tornado`, provisional: falta uno propio | el mismo |

**Interfaz:** `weather_temperature_low`, `_medium` y `_high`, `weather_celsius`, y `weather_arrow_up` y `_down` para la máxima y la mínima del boletín.

**Sin uso, guardado para más adelante:** `weather_fahrenheit`. Los otros 14 que sobraban se borraron el 26-12-2026 a pedido de Andi.

## 8. Relación con otros sistemas

| Sistema | Qué usa | Estado |
|---|---|---|
| Menú | `Clima.GetStatus()` | Funciona |
| Guardado | `world.calendar` y `world.weather` (§6.6) | Funciona |
| Agua | Sigue a `Viento`: más viento, más oleaje | Funciona |
| Luciérnagas | Horario de la estación (§3); se esconden con lluvia, nieve, granizo y arena | Funciona |
| Luces de casas y faroles | Horario de la estación (§3) | Funciona |
| Encuentros salvajes | `weather`, `season` y `time` en `when` | Diseñado, sin implementar |
| Evoluciones y formas | Las mismas claves en `when` | Datos definidos; C# aún no los lee |
| Combate | `Clima.GetBattleWeather()` da el clima, la temperatura y la precisión al empezar (§5.2) | El dato está listo; el combate aún no lo usa |

## 9. Definiciones pendientes

1. ¿En qué año, estación, día y hora empieza cada historia? Hoy la partida inicial usa primavera, día 1, 08:00.

Resuelto el 26-12-2026: otoño usa la flor y primavera la hoja verde, por el color de cada ícono (Andi).

## 10. Qué queda para después

1. Texturas de nieve y de otoño para el suelo y la hierba.
2. Capa de nieve en los edificios que no la tienen (§4.2).
3. Pantalla de noticias del clima. Los datos ya salen de `Clima.GetForecastNews()`.
4. Clima, temperatura e Hidrochorro en combate, cuando el combate use el código nuevo.
5. Un interruptor en Opciones para los destellos suaves. La opción ya funciona y se guarda (`Clima.SetSoftFlashes()`).
6. Ícono propio para la tormenta de arena.

## 11. Teclas de prueba

Solo en builds de depuración. El clima puesto a mano no se guarda. Un mensaje en pantalla dice qué se puso.

| Tecla | Clima | Tecla | Clima |
|---|---|---|---|
| F2 | Soleado / noche despejada | 1 | Tormenta eléctrica |
| F3 | Nublado: parcial, medio, alto | 2 | Niebla: baja, media, alta |
| F4 | Chubasco | 3 | Granizo |
| F5 | Lluvia moderada | 4 | Nevada: leve, moderada |
| F6 | Lluvia torrencial | 5 | Ventisca |
| F7 | Tormenta | 6 | Ventoso |
| | | 7 | Tormenta de arena |

| Tecla | Estación | Tecla | Otras |
|---|---|---|---|
| I | Verano | 9 | Saltar al siguiente tramo del día |
| J | Otoño | 0 | Volver al pronóstico |
| K | Invierno | Mayús + clima | Ponerlo aunque no cumpla sus condiciones |
| L | Primavera | | |

- Los climas con varias intensidades cambian a la siguiente al repetir la tecla.
- Si un clima no puede darse en esa estación, tramo o zona, no se pone y el mensaje explica por qué. Con Mayús también se ignora el límite de nieve de la zona, así que sirve para ver una ventisca en el mapa actual.
- Ventoso se suma al soleado o al nublado que haya.
- Cambiar de estación conserva el día y la hora, y crea un pronóstico nuevo. Cuenta como si la historia empezara en ella, así que el invierno aparece ya nevado.
- **F8 no se usa:** el editor de Godot cierra el juego al pulsarla.

## 12. Uso desde el código

`Clima` es C#; desde GDScript se llama con el nombre de C#: `Clima.call(&"GetStatus")`.

| Método | Para qué |
|---|---|
| `GetStatus()` | Fecha, tramo, clima, temperatura e íconos de donde está el jugador |
| `GetHour()` | Hora con decimales, de 0 a 24 |
| `GetBattleWeather()` | `weather`, `temperature` y `accuracy` para empezar un combate |
| `GetForecastNews()` | Boletín de 5 días |
| `GetSnowCover(zone_id)` | Nieve acumulada de una zona, de 0 a 1 |
| `StartStoryWeather(weather, zones, hours, level)` | Clima de historia. Zonas vacías = todo el mapa; 0 horas = hasta terminarlo. Devuelve un id |
| `EndStoryWeather(id)` | Lo termina poco a poco |
| `GetSoftFlashes()`, `SetSoftFlashes(bool)` | Opción para personas fotosensibles, en `user://opciones.cfg` |

Señales: `SlotChanged`, `DayChanged`, `SeasonChanged`, `WeatherChanged`.

**Metadatos opcionales de una `CameraZone`:** `snow_level`, `temperature_offset`, `resident_weather` y `weather_neighbors` (`camera_regions.md`).

**Pruebas**

| Archivo | Qué comprueba |
|---|---|
| `Tools/Weather/test_weather_v1.gd` | Reloj, estaciones, teclas y condiciones, guardado, nieve, menú (con `--headless --fixed-fps 30`) |
| `Tools/Weather/capture_weather.gd` | Captura cada clima y estación y mide los FPS (con ventana; la carpeta de salida va después de `--`) |
