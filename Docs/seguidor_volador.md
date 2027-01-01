# Seguidor volador: elegir si el Pokémon te sigue caminando o volando

> Pedido por Andi el 2026-12-29. **Implementado el 2026-12-29, por validar por Andi.**
> Relacionado: `Docs/integración_pokemon.md` §6 (seguidor y grito), `Docs/pokemon_3d.md` (modelos y clips), `Docs/sistema_guardado.md` §3 (partida).

## Reglas de Andi

Valen solo para los Pokémon que tienen **las dos** cosas, animaciones de caminar y de vuelo. A los que solo vuelan o solo caminan no se les aplica
(aclaración de Andi, 2026-12-29): siguen como hasta ahora y no preguntan nada.

1. **Por defecto, todos caminan por tierra.**
2. **Si camina:** Cynthia se voltea hacia él y se pulsa Enter. El Pokémon reproduce su rugido normal y, al terminar, el sistema de diálogos pregunta
   «¿Quieres que X empiece a seguirte volando?», con «Sí» y «No».
   - **Sí:** usa la animación de salto y después se mantiene en el aire, volando.
   - **No:** no pasa nada.
3. **Si vuela:** lo mismo, con «¿Quieres que X empiece a seguirte caminando?».
   - **Sí:** usa la animación de salto cayendo y después se queda en el suelo, en `wait`.
   - **No:** no pasa nada.
4. **Línea evolutiva:** al elegir volar o caminar con un Pokémon, se aplica también a todos los de su línea evolutiva.
5. **Partida:** se guarda en `partida.dat` como un parámetro nuevo que recuerda quién vuela. Solo los que vuelan; los que caminan no hacen falta.

## Quién puede volar

Clips de los `.glb` del proyecto, leídos el 2026-12-29. Los de vuelo empiezan por `20`; los de tierra, por `00`.

| Línea | Tienen los dos juegos: pueden elegir | Sin clips de vuelo: siempre en tierra |
|---|---|---|
| Starly | Starly, Staravia, Staraptor, Mega-Staraptor | |
| Charmander | Charizard, Mega-Charizard X, Mega-Charizard Y | Charmander, Charmeleon |
| Gible | Garchomp, Mega-Garchomp | Gible, Gabite |
| Metagross | Metagross | (Beldum y Metang aún no están en el juego) |
| Giratina | Forma Modificada | |
| Dratini | Dragonite | Dratini, Dragonair |
| Mewtwo | Mewtwo, Mega-Mewtwo X | (Mega-Mewtwo Y flota siempre) |
| Kricketot | Kricketune | Kricketot |

- **Solo tienen clips de vuelo, sin ninguno en tierra:** Togekiss, Darkrai, Mega-Darkrai, Mega-Garchomp Z, Mega-Dragonite, Mega-Mewtwo Y y Giratina Forma Origen. No se les aplica: flotan siempre.
- **Togetic** es de tipo volador, pero su modelo no trae un juego de vuelo aparte.
- Con cada Pokémon nuevo que traiga clips `20xxx`, añadirlo a esta tabla.

## Animaciones

| Momento | Clips |
|---|---|
| Caminando → volando | `00150_jumpup01_start`, `00151_jumpup01_loop` y después el de quieto en el aire (son los del rol `jump_up`) |
| Quieto en el aire | `20000_defaultwait01_loop`; las megas no lo tienen y usan `20001_battlewait01_loop` |
| Volar al paso de Cynthia | `20030_walk01_loop` al caminar ella, `20100_run01_loop` al correr |
| Girar | `20021_turn_r090`, `20024_turn_l090` |
| Rugir volando | `20300_roar01` |
| Volando → caminando | `00152_jumpdown01_start`, `00153_jumpdown01_loop`, `00155_land02` y después `wait` (son los del rol `jump_down`) |

En el json hay que escribir el número delante: `run01_loop` a secas encuentra antes el clip de tierra.

## Cómo funciona

**Ficha de la especie.** `visual.animations_flying`, con los mismos nombres de rol que `visual.animations`. Si la especie tiene también `walk` de tierra, puede
elegir (`PokemonVisualData.CanFly`), sea del tipo que sea. Lo que no trae (saltos, ojos…) lo toma de los clips de tierra, menos dormir y los `idle`.

```json
"animations_flying": {
  "wait": "20000_defaultwait01_loop",
  "idle_1": "20010_defaultidle01",
  "idle_2": "20011_defaultidle02",
  "turn_left": "20024_turn_l090",
  "turn_right": "20021_turn_r090",
  "walk": "20030_walk01_loop",
  "run": "20100_run01_loop",
  "roar": "20300_roar01"
}
```

**Altura.** `visual.overworld.fly_height`: metros que sube el modelo sobre su sitio en tierra. Se puede cambiar a mano en la ficha.

| Pokémon | Altura (m) | | Pokémon | Altura (m) |
|---|---|---|---|---|
| Starly | 0,45 | | Mega-Charizard Y | 1,10 |
| Staravia | 0,50 | | Garchomp | 0,60 |
| Staraptor | 0,90 | | Mega-Garchomp | 0,85 |
| Charizard | 0,25 | | Metagross | 0,50 |
| Mega-Charizard X | 0,50 | | Giratina (Modificada) | 0,45 |
| Mega-Staraptor | 1,45 | | Dragonite | 0,30 |
| Mewtwo | 0,30 | | Kricketune | 0,30 |
| Mega-Mewtwo X | 0,42 | | | |

La de cada uno sale de lo que bajan sus alas, manos y cola en los clips de vuelo. Mucho más alto, desde la cámara del mapa empieza a tapar a Cynthia cuando ella
camina hacia arriba. Giratina ya la tapa en parte, también en tierra, por su tamaño.

**Partida.** `character.flying_lines`: la primera especie de cada línea que vuela (`Docs/sistema_guardado.md` §3). `Partida.IsSpeciesFlying(id)` y
`SetSpeciesFlying(id, volar)`; como `follower`, queda en memoria hasta Guardar. La línea la da `PokemonEvolutionLine.FirstOf`, por `evolves_from`.

- Las megas y formas entran solas: en la partida son su especie base más un número de forma.
- Al cargar se recalcula la primera de cada línea. Metagross se guarda hoy como `pm0375` (Metang, sin ficha); al añadir Metang y Beldum pasará solo a `pm0374`.

**Opción «Pokémon voladores»** (submenú de Opciones, pedido de Andi, 2026-12-31). «Definir individualmente», la de por defecto, es todo lo de esta guía. Con
«Siempre», los que pueden elegir van volando sin preguntar; `flying_lines` no se toca, así que al volver a «Definir individualmente» cada línea queda como
estaba. El seguidor despega o baja al cerrar el menú. Es `options.flying_pokemon` en la partida; la resuelve `Partida.IsSpeciesFlying(id)`. Prueba:
`Tools/Options/test_flight_option.gd`.

**Pregunta.** `PokemonFollower3D.TryInteract()` → rugido → señal `FlightQuestionRequested(nombre, aVolar)` → `ui_root.gd` crea la conversación y la abre con
`DialogueRunner` → `AnswerFlightQuestion(sí)`. X es el mote o, si no tiene, el nombre de la especie.

- No pregunta si Cynthia echa a andar antes de que acabe el rugido o si ya se abrió otra cosa. Dormido, se levanta, ruge y pregunta.
- Cerrar el diálogo con Esc o Z cuenta como «No». Si el seguidor ya es otro, la respuesta no hace nada.
- Cynthia no se mueve durante la pregunta (motivo `dialogue`) ni mientras despega o baja (motivo `follower_flight`).

**En el aire** (`Source/Pokemon/Overworld/PokemonFollower3D.Flight.cs`). El nodo sigue en el suelo y va por el mismo camino y con las mismas reglas; solo sube el
modelo, y con él su sombra, luz, llama, humo y reflejo.

- Al despegar y al bajar no cambia de casilla. Si al terminar está demasiado cerca para su modo nuevo, se aparta al segundo. Tiempos: `TakeOffSeconds` (0,9 s) y `DescentSeconds` (0,8 s, más el aterrizaje).
- **Despegue sin tirón:** si el impulso (`start` de `jump_up`) sube el cuerpo de golpe y la suavización no puede retrasarlo sin enterrar la cola, ese clip va más
  despacio. Se mide solo al cargar (`MeasureTakeOffSpeed`). Hoy solo le pasa a Mewtwo: va a 0,3 y sube 9 cm por fotograma como mucho, en vez de 35.
- Tiene su propia caja de colisión, que cuenta el aleteo entero, y su propia distancia: filas `pmXXXX_flying` de `follower_reach.json`. Si no cabe, vuelve a la Poké Ball.
- Se aparta, espera la media vuelta y mira hacia donde va igual que en tierra: `Docs/pokemon_3d.md`, «Posición y mirada del seguidor».
- Pasa los desniveles por encima, sin saltar, y sigue las alturas del suelo con suavidad.
- No pisa la hierba alta ni se duerme; solo hace sus `idle` de vuelo.
- Al cargar la partida o cambiar de seguidor, si su línea vuela sale de la Poké Ball ya volando.

## Añadir un Pokémon que pueda elegir

1. Escribir `animations_flying` y `fly_height` en su ficha. Un clip que no existe es `null`. Con el número delante. En las formas, `"animations_flying": null` si no lo heredan.
2. `measure_follower_reach.gd -- --only pmXXXX`: añade la fila `_flying` sin tocar las demás.
3. Añadirlo a `FLYERS` en `Tools/Pokemon/flight_party.gd` y pasar las pruebas de abajo.
4. Mirarlo en el mapa: que no se hunda, no tape a Cynthia y no enseñe alas dobles.

## Pruebas

| Prueba | Qué mira |
|---|---|
| `Tools/Pokemon/test_follower_flight.gd` (`--headless --fixed-fps 60`, `-- --part 0/6`) | Los 20, macho y hembra si difieren: pregunta, «No», «Sí», despegar, andar, girar, correr, parar, rugir, desnivel, dormir, bajar. Y los que no deben preguntar, también con su línea apuntada como voladora (Dratini, Dragonair, Kricketot) |
| `Tools/Pokemon/test_follower_contact.gd -- --only pmXXXX_flying` (`--fixed-fps 60`) | Volando no toca a Cynthia |
| `Tools/Pokemon/test_follower_position.gd -- --only pmXXXX_flying` (`--fixed-fps 60`) | Se aparta, espera la media vuelta y mira hacia donde va |
| `Tools/Pokemon/test_flight_ui.gd` | En el mapa, con Enter y F: textos, opciones, mote, menú |
| `Tools/Save/test_flying_lines.gd` | Partida antigua, línea entera, guardar y cargar |

## Elegido por Claude, por validar por Andi

- Las alturas de la tabla y los tiempos de despegue y bajada.
- En el aire no se duerme: ninguno de los que pueden elegir tiene ese clip.
- Los desniveles los pasa sin saltar, y al salir de la Poké Ball ya va volando.
- Al despegar, las puntas de las alas de Staraptor atraviesan el suelo unas centésimas de segundo.
- Metagross puede rozar a Cynthia un instante si ella se para justo después de una esquina; en tierra también le pasa.
