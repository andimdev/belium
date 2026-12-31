# Habilidades: datos, combate y estadísticas

Aquí se recopila cómo se escribe cada habilidad, cuándo actúa en combate y qué hace con las estadísticas. Al añadir una
habilidad a `Resources/Pokemon/utils/abilities.json`, se añade también a la tabla del §6.

**Estado (25-12-2026):** solo datos. El combate todavía no lee `abilities.json`; este documento es la especificación para
cuando se programe.

## 1. Formato

```json
"solar_power": {
  "name": "Poder Solar",
  "description": "…",
  "effects": [
    { "kind": "stat_boost", "when": { "weather": "harsh_sun" }, "boosts": { "special_attack": 0.5 } },
    { "kind": "hp_change", "method": "turn_end", "when": { "weather": "harsh_sun" }, "amount": "-1/8" }
  ]
}
```

Cada efecto contesta hasta cinco preguntas, siempre con las mismas claves:

| Clave | Pregunta | Si falta |
|---|---|---|
| `kind` | qué hace (§2) | obligatoria |
| `method` | en qué momento ocurre (§3) | `passive`: vale todo el rato |
| `when` | qué debe cumplirse, todo a la vez | sin condiciones |
| `types`, `categories`, `move_flags` | a qué movimientos afecta (solo en `damage_*`) | a todos |
| `target` | a quién se aplica (lista de abajo) | `self` |

- `method` y `when` significan lo mismo que en las evoluciones y las formas (`Docs/integración_pokemon.md`, 24-12-2026).
- El momento nunca va dentro de `when`: `when` solo lleva estados que se pueden mirar (clima, PS, lugar…).
- Los movimientos (`Resources/Pokemon/utils/moves.json`) escriben sus `effects` con este mismo formato. Además llevan `type`, `category`
  (`physical`/`special`/`status`), `power`, `accuracy` (`null` = no falla), `pp`, `priority`, `target`, `flags` y, si hay que esperar para
  repetirlos, `cooldown_turns` (por Pokémon; con 3, usado en el turno 1 se puede repetir en el 5).
- `when.temperature_at_least`: temperatura del combate, en °C (`Docs/clima_estaciones.md` §5.2).
- `target` en habilidades solo admite estos valores. `field` es de los movimientos: es el estado del campo, no un Pokémon.

| `target` | A quién |
|---|---|
| `self` | A quien tiene la habilidad (por defecto) |
| `attacker` | A quien lanzó el movimiento |
| `all_others` | A todos los que están en combate, aliados y rivales, menos a quien tiene la habilidad |

- Condiciones que admite `when`:

| `when` | Se cumple si |
|---|---|
| `weather` | hace ese clima (`harsh_sun`…) |
| `hp_at_most` | a quien tiene la habilidad le queda esa fracción de sus PS máximos o menos (`"1/3"`) |
| `location` | el combate es en ese lugar |
| `form` | quien tiene la habilidad está en esa forma |
| `temperature_at_least` | el combate está a esos °C o más |
| `target_status` | quien recibe el movimiento tiene ese estado (`sleep`…) |

- Con varios filtros de movimiento se cumplen todos; dentro de una lista basta con uno.
- Si una habilidad hace dos cosas, son dos efectos. Cada uno repite su `when`: no se hereda del anterior.
- Los ids van en inglés y `snake_case`; `name` y `description`, en español.

## 2. Qué puede hacer un efecto (`kind`)

| `kind` | Campos | Qué hace |
|---|---|---|
| `damage_dealt` | `multiplier` | Multiplica el daño que **hace** el Pokémon. 1.5 = +50 % |
| `damage_taken` | `multiplier` | Multiplica el daño que **recibe**. 0.5 = la mitad |
| `stat_boost` | `boosts` | **Suma** una fracción a la estadística. 0.5 = +50 %, 1 = el doble, 1.25 = +125 % |
| `hp_change` | `amount` | Cambia los PS en una fracción de los **máximos**: `"-1/8"` pierde, `"1/16"` recupera. Mínimo 1 PS |
| `set_weather` | `weather`, `turns` | Cambia el clima durante esos turnos |
| `stat_stage` | `stages`, `target` | Sube o baja niveles de estadística (§4). Aún no lo usa ninguna |
| `status_apply` | `status`, `turns`, `target` | Aplica ese estado. Sin `turns`, dura lo normal. Respeta las inmunidades y no sustituye un estado que ya se tenga |
| `status_immunity` | `statuses`, `target` | Impide **recibir** esos estados. Sin `statuses`, todos: quemadura, congelación, parálisis, envenenamiento, envenenamiento grave, sueño, confusión y enamoramiento. No cura los que ya se tenían |
| `stat_drop_immunity` | `stats`, `source`, `target` | Impide que **bajen** los niveles (§4) de esas estadísticas. Sin `stats`, todas, con precisión y evasión. `source`: `others` (por defecto) = solo bajadas que causa otro Pokémon; `any` = también las que se causa él mismo |
| `secondary_effect_reflect` | `target` | Los efectos secundarios de un ataque que recibe se aplican a `target` (reglas abajo) |
| `status_reflect` | `statuses`, `target` | Los problemas de estado que le causaría un **movimiento de estado** de otro Pokémon (Onda Trueno, Tóxico…) se aplican a `target`. Sin `statuses`, todos los de `status_immunity` |
| `field_effect` | `id`, `turns`, `if_active`, `effects` | Solo en movimientos. Deja en el campo, para los dos bandos, los `effects` de dentro durante esos turnos, aunque el usuario salga. No se acumula: `"restart"` vuelve a empezar la cuenta |
| `temperature_change` | `amount`, `harsh_sun_ends_at`, `recovery_per_turn`, `recovers_to` | Solo en movimientos. Cambia los °C del combate, no los del mapa. El sol intenso se va al llegar a `harsh_sun_ends_at` o menos; cada final de turno sube `recovery_per_turn` hasta `recovers_to`, y entonces vuelve |

Multiplicador y suma no se escriben igual: +50 % es `"multiplier": 1.5` en el daño, pero `0.5` en `boosts`.

Reglas de los cinco últimos de habilidad:

- **`status_apply` con `enter_battle`:** actúa una vez al salir, y también si la habilidad aparece por megaevolución en pleno combate. A quien entra
  después no le afecta.
- **`stat_drop_immunity`:** el resto del movimiento funciona igual. Con `any`, A Bocajarro (`close_combat`) hace su daño y no baja las defensas de quien lo
  usa; si un movimiento sube unas y baja otras, las subidas se aplican. Reiniciar o intercambiar niveles no cuenta como bajada.
- **`secondary_effect_reflect`:** actúa cuando un ataque **con daño** alcanza a quien tiene la habilidad, y solo con los efectos secundarios dirigidos a él
  (estado, bajada de niveles, retroceso). La probabilidad se tira una sola vez y es la del movimiento. No desvía el daño, ni los movimientos de estado (para eso está
  `status_reflect`), ni lo que el atacante se aplica a sí mismo. Se respetan las inmunidades del atacante, y un efecto desviado no se vuelve a desviar.
- **`status_reflect`:** mismas reglas de inmunidad y de no volver a desviar. Los estados que llegan como efecto secundario de un ataque ya los devuelve
  `secondary_effect_reflect`: no se aplican dos veces. Solo devuelve estados: una bajada de niveles por un movimiento de estado (Gruñido)
  se aplica con normalidad. No actúa contra habilidades como Tierra de los sueños, porque ahí no hay movimiento ni atacante.

Las fracciones de PS van como texto (`"1/3"`, `"-1/8"`) para calcular con enteros. Con `0.33`, un Pokémon de 99 PS no
activaría Mar Llamas justo en 33.

## 3. Cuándo ocurre (`method`)

| `method` | Momento |
|---|---|
| `passive` | Siempre que se cumpla `when`. Se mira cada vez que se usa el dato, no se guarda |
| `on_use` | Solo en movimientos: al usarlo con éxito |
| `enter_battle` | Al salir al campo: inicio del combate, cambio o relevo tras un debilitado. También al ganar la habilidad en pleno combate |
| `turn_end` | Al final de cada turno, si sigue en el campo y no está debilitado |

Reglas:

- **Entradas simultáneas:** actúa primero el más rápido. Si dos cambian el clima, queda el del más lento.
- **Megaevolución:** la habilidad nueva sustituye a la anterior en ese instante y ejecuta su `enter_battle`. Así
  Mega-Charizard Y pone el sol en el mismo turno en que megaevoluciona, antes de atacar.
- **Final del turno:** primero se descuenta el turno del clima. Si el sol se acaba ahí, Poder Solar ya no quita PS.
- **Clima del mapa:** el combate puede empezar con un clima de base sin límite de turnos (sol intenso desde 40 °C, por ejemplo). Si se
  cambia, vuelve al acabarse los turnos del nuevo. Temperatura, Hidrochorro y niebla: `Docs/clima_estaciones.md` §5.2.
- **Movimientos de varios golpes:** `hp_at_most` se mira en cada golpe.
- **Orden del turno:** la Velocidad se recalcula después de cada acción. Si sale el sol a mitad de turno, Clorofila ya
  cuenta para los que faltan por actuar.
- Un Pokémon debilitado o en su Poké Ball no aplica nada. El clima que puso sí sigue hasta que se acaben sus turnos.

## 4. Habilidades y estadísticas

En combate hay tres capas y no se mezclan:

1. **Estadística calculada:** base, IV, EV, nivel y naturaleza. No cambia durante el combate, salvo al cambiar de forma.
2. **Niveles** (−6 a +6): Danza Dragón, Gruñido, Intimidación…
   - Ataque, defensas y velocidad: `(2 + n) / 2` si suben y `2 / (2 + n)` si bajan. +1 = ×1,5; −1 = ×0,67.
   - Precisión y evasión: igual, con 3 en vez de 2.
3. **`stat_boost` de habilidades:** `× (1 + suma de los bonus activos)`.

```
estadística en combate = calculada × niveles × (1 + suma de stat_boost)      (se redondea hacia abajo)
```

Diferencias entre un nivel y un `stat_boost`:

| | `stat_stage` (nivel) | `stat_boost` |
|---|---|---|
| Límite | −6 a +6 | ninguno |
| Dura | hasta cambiar de Pokémon | mientras se cumpla `when` |
| Lo borra Niebla o lo copia Más Psique | sí | no |
| Golpe crítico | ignora las bajadas del atacante y las subidas del defensor | no lo ignora |
| Aviso en pantalla | «¡Subió su Ataque!» | ninguno |

- Los `boosts` del mismo Pokémon se **suman** entre sí. Aura Distorsión en el Mundo Distorsión: 1 + 1,25 + 1,25 = ×3,5.
- Los PS no admiten `boosts` ni niveles; para eso está `hp_change`.
- `evasion` y `accuracy` no salen de la especie. Valen 1 y actúan sobre la probabilidad de acierto:
  `precisión del movimiento × niveles × (1 + accuracy) / (1 + evasion)`. Con +0,3 de evasión, un movimiento de 100 pasa a 77 %.
- Un `stat_boost` no se guarda en la partida ni cambia la pantalla de datos: solo existe en combate.

Ejemplo: Velocidad 80, un nivel bajado y Clorofila con sol → `80 × 2/3 × 2 = 106`.

## 5. Habilidades y daño

```
base  = ⌊⌊⌊2 × nivel / 5 + 2⌋ × potencia × ataque / defensa⌋ / 50⌋ + 2
daño  = base × clima × crítico × azar × mismo tipo × eficacia × quemadura
        × todos los damage_dealt del atacante × todos los damage_taken del defensor
```

- `ataque` y `defensa` son las estadísticas en combate del §4 (físicas o especiales según el movimiento).
- El sol ya multiplica por 1,5 el Fuego y por 0,5 el Agua en `clima`. Sequía solo pone el sol: no repite ese bonus.
- Los multiplicadores se aplican uno tras otro: no se suman. Mar Llamas (×1,5) contra Sebo (×0,5) da ×0,75.
- El daño mínimo es 1. Si la eficacia es 0, el daño es 0 y ninguna habilidad lo cambia.
- Los movimientos de daño fijo (Sísmico, Furia Dragón) no usan estos multiplicadores.
- `types` mira el tipo del **movimiento**, no el del Pokémon.

Ejemplo, la Charmander de Cynthia (nivel 35, 83 PS): Mar Llamas se activa con 27 PS o menos (27 × 3 ≤ 83). Con sol, Poder
Solar le quitaría ⌊83 / 8⌋ = 10 PS por turno.

**Lo que necesita `moves.json`:** cada movimiento con `type`, `category` (`physical`, `special`, `status`), `power`,
`accuracy` y `flags` (`["contact"]`…). Sin `flags`, Garra Dura no puede saber qué movimientos hacen contacto. Contacto no es
lo mismo que físico: Terremoto es físico y no hace contacto.

## 6. Habilidades escritas

| Id | Nombre | Efecto | Lo que hay que recordar |
|---|---|---|---|
| `heavy_body` | Cuerpo Pesado | Movimientos físicos ×1,5 | Propia del juego |
| `distorted_aura` | Aura Distorsión | Defensas ×2,25; Dragón, Hada, Siniestro y Fantasma recibidos ×0,5. En el Mundo Distorsión, defensas ×3,5 y evasión +0,3 | Propia del juego. Falta decidir cómo invoca las estructuras: necesitará un `kind` nuevo |
| `overgrow` | Espesura | Planta ×1,5 con 1/3 de PS o menos | Se apaga si se cura |
| `blaze` | Mar Llamas | Fuego ×1,5 con 1/3 de PS o menos | Igual |
| `torrent` | Torrente | Agua ×1,5 con 1/3 de PS o menos | Igual |
| `chlorophyll` | Clorofila | Velocidad ×2 con sol | Cambia el orden del turno |
| `thick_fat` | Sebo | Fuego y Hielo recibidos ×0,5 | |
| `solar_power` | Poder Solar | Con sol, At. Esp. ×1,5 y pierde 1/8 de PS al final del turno | Sin sol no pierde PS. Puede debilitarse |
| `drought` | Sequía | Pone el sol 5 turnos al salir | No reinicia los turnos si ya hace sol |
| `tough_claws` | Garra Dura | Movimientos de contacto ×1,3 | Depende de `flags` en `moves.json` |
| `dreamland` | Tierra de los sueños | Al salir, duerme a todos los demás, aliados y rivales | Propia del juego. No duerme a quien la tiene ni a quien es inmune (Aura Psíquica, Enfoque Psíquico) |
| `dark_energy` | Energía Maligna | Siniestro ×1,5 si el objetivo está dormido | Propia del juego |
| `psychic_aura` | Aura Psíquica | No recibe estados ni bajadas de niveles causadas por otro | Propia del juego. Solo protege a quien la tiene, no al campo entero (Andi, 30-12-2026). Las bajadas que se causa él mismo sí se aplican; esa es la diferencia con `psychic_impulse` |
| `psychic_pressure` | Presión Psíquica | Devuelve al atacante los efectos secundarios de sus ataques y los problemas de estado de sus movimientos | Propia del juego. Los estados, aclarado por Andi el 30-12-2026 |
| `psychic_impulse` | Impulso Psíquico | No le bajan los niveles, tampoco por sus propios movimientos (A Bocajarro) | Propia del juego. Aclarado por Andi el 30-12-2026 |
| `psychic_focus` | Enfoque Psíquico | No recibe ningún problema de estado | Propia del juego. No cura los que ya tenía |

## 7. Habilidades que usan las especies y aún no están escritas

| Id | Nombre | Cómo se escribiría |
|---|---|---|
| `swift_swim` | Nado Rápido | como Clorofila, con `"weather": "rain"` |
| `marvel_scale` | Escama Especial | `stat_boost` defensa 0.5 con una condición nueva: tiene un problema de estado |
| `technician` | Experto | `damage_dealt` 1.5 con una condición nueva: potencia de 60 o menos |
| `rough_skin` | Piel Tosca | `hp_change` `-1/8` al rival, con un `method` nuevo: recibir contacto |
| `intimidate` | Intimidación | `stat_stage` ataque −1 a los rivales, `enter_battle` |
| `steadfast` | Impasible | `stat_stage` velocidad +1, `method` nuevo: retroceder |
| `justified` | Justiciero | `stat_stage` ataque +1, `method` nuevo: recibir un golpe Siniestro |
| `competitive` | Tenacidad | `stat_stage` At. Esp. +2, `method` nuevo: un rival le baja una estadística |
| `hustle` | Entusiasmo | `stat_boost` ataque 0.5, y precisión ×0,8 solo en los físicos |
| `sand_veil` | Velo Arena | con tormenta de arena, el rival acierta ×0,8; no le daña la arena |
| `natural_cure` | Cura Natural | se cura del estado al retirarse |
| `leaf_guard` | Defensa Hoja | con sol, no sufre problemas de estado |
| `poison_point` | Punto Tóxico | 30 % de envenenar a quien le hace contacto |
| `cute_charm` | Gran Encanto | 30 % de enamorar a quien le hace contacto |
| `clear_body` | Cuerpo Puro | los rivales no pueden bajarle estadísticas |
| `inner_focus` | Fuerza Mental | no retrocede; inmune a Intimidación |
| `oblivious` | Despiste | inmune a enamoramiento, Mofa e Intimidación |
| `serene_grace` | Dicha | duplica la probabilidad de los efectos secundarios |
| `adaptability` | Adaptable | el bonus por mismo tipo es ×2 en vez de ×1,5 |
| `super_luck` | Afortunado | un nivel más de crítico |
| `prankster` | Bromista | +1 de prioridad en movimientos de estado; fallan contra Siniestro |
| `pressure` | Presión | el rival gasta 1 PP más |
| `infiltrator` | Allanamiento | ignora barreras y Sustituto |
| `light_metal` | Metal Liviano | pesa la mitad |
| `bad_dreams` | Mal Sueño | `hp_change` `-1/8` a los rivales dormidos, `turn_end`; necesita un `target` nuevo (solo rivales) y mirar el estado de cada uno |

Cada `method`, `when`, `kind`, `target` o `source` nuevo se añade a las tablas de arriba antes de usarlo en el json.

## 8. Errores que conviene evitar

- Poner el momento o el filtro en una clave propia (`condition: "contact_moves"`): el combate no sabría cuál leer.
- Olvidar el `when` en el segundo efecto: Poder Solar quitaría PS también sin sol.
- Usar `stat_boost` para subir el daño de un tipo: subiría el de todos los movimientos.
- Repetir en la habilidad lo que ya hace el clima.

Los valores de las habilidades oficiales están contrastados con los datos de Pokémon Showdown (25-12-2026).
