# Reflejo de personajes en el agua

Cynthia (o cualquier personaje en sprite) se refleja al revés en el agua cuando está en la orilla, y el reflejo se
ondula con las mini olas. Hoy solo en el estanque de Hojaverde; está pensado para reutilizarse con surf y en otras
aguas.

## Piezas

| Pieza | Dónde | Qué hace |
|---|---|---|
| `WaterReflectionCaster3D` | `Source/World/Water/WaterReflectionCaster3D.cs`, nodo `WaterReflection` en `Scenes/Character/player_3d.tscn` | Cada fotograma mira si los pies están cerca de un agua que refleja y publica el sprite en los uniforms globales `global_reflect_actor_*`. |
| `WaterSurface3D.ReflectsActors` | casilla en el nodo de agua (hoy `LeaftownPondWater` en `Maps/WorldMaps/leaftown.tscn`) | Mete el agua en el grupo `reflective_water` y pone a 1 el instance uniform `actor_reflection`. |
| Bloque «reflejo de personajes» | `Shaders/Water/water_core.gdshaderinc` | Rebota el rayo de la cámara en la normal del oleaje y lo cruza con el plano billboard del sprite. |
| Globales | `project.godot` → `[shader_globals]` | `global_reflect_actor_base`, `_quad`, `_region`, `_texture`. |

## Cómo funciona

1. El caster calcula el centro inferior del cuadro que se ve (posición del `AnimatedSprite3D`, `pixel_size`,
   `offset`, `centered`), su tamaño en metros, el rectángulo UV del cuadro dentro de la hoja y `flip_h`.
2. Intensidad: 1 si los pies están a `NearDistance` (2 m) o menos de la caja del agua, y baja a 0 en
   `FadeDistance` (1.5 m) más. Lejos del agua publica 0 y el shader se salta el cálculo.
3. El shader del agua, en cada píxel: rayo cámara → superficie, reflejado en la normal de las olas (Gerstner)
   más un poco de las arrugas finas, y cruzado con el plano del sprite (el mismo billboard en Y que
   `character_sprite_lit.gdshader`). Si cae dentro del cuadro y el píxel es opaco, mezcla ese color.
4. El reflejo va en el albedo del agua, así lo ilumina la misma luz que al resto: de noche se oscurece y bajo un
   farol se aclara.

Como es un reflejo geométrico real, se ve cuando el agua queda **entre la cámara y Cynthia**: en la orilla de
arriba de la pantalla (lado +X, el «norte» del mapa), con el reflejo cayendo hacia abajo desde sus pies. En la orilla
de abajo el reflejo quedaría detrás de ella y no se ve, igual que en un estanque de verdad.

## Ajustes (material del agua, grupo «reflejo_personajes»)

- `actor_reflection_strength` (0.7): opacidad.
- `actor_reflection_wobble` (2.0): cuánto lo ondulan las olas. Más = más ondulado.
- `actor_reflection_ripples` (0.25): peso de las arrugas finas. Más alto rompe el reflejo en trozos.
- `actor_reflection_fade` (0.55): se desvanece de los pies a la cabeza.
- `actor_reflection_tint` (0.2): cuánto lo tiñe el color del agua.

Los valores por defecto viven en `#define W_ACTOR_REFLECTION_*` (igual que el resto del agua v5); cada shader de
agua puede fijar los suyos antes del `#include`.

## Reutilizar (surf, otras aguas)

- Otra agua: marcar `ReflectsActors` en su `WaterSurface3D` (el Lago Veraz ya incluye el código; solo falta la
  casilla). Funciona con streaming porque el caster busca el grupo, no rutas.
- Surf: el personaje está sobre el agua, así que el caster ya la detecta (distancia 0). Solo hay que tener en cuenta
  que el sprite irá más alto (encima del Pokémon); el caster lo lee del propio `AnimatedSprite3D`.
- NPC en sprite: añadir el mismo nodo `WaterReflection`. Hay una sola ranura global para sprites: si varios están
  cerca del agua, se refleja el de más intensidad (`Priority` desempata).
- Apagar en juego: `WaterReflection.Strength = 0`, o `ReflectsActors = false` en el agua.

## Modelos 3D (Pokémon seguidor)

El seguidor no es un sprite, así que usa una **segunda ranura** del shader (`global_reflect_actor2_base`, `_quad`,
`_texture` en `project.godot`) y otro nodo:

| Pieza | Dónde | Qué hace |
|---|---|---|
| `WaterReflectionModel3D` | `Source/World/Water/WaterReflectionModel3D.cs`, hijo `WaterReflection` que crea `PokemonFollower3D` con `Source = PokemonView3D` | Cerca de un agua que refleja, fotografía el modelo «desde debajo del agua» y publica la foto en la ranura 2. |

1. Hay una copia del modelo (misma escena, sin AnimationPlayer ni sombras) en una `SubViewport` con su propio mundo.
   Cada fotograma copia la pose hueso a hueso y la visibilidad, así que vale con cualquier glb, forma o variante.
2. La cámara de la foto se pone en el reflejo de la cámara del juego bajo el plano del agua, mirando con la misma
   orientación que la tarjeta billboard del shader. El encuadre (frustum descentrado) se ajusta a la caja de los
   huesos + `Padding` (siempre hasta el suelo), proyectada por sus esquinas, en una foto cuadrada de `Resolution` px.
3. El shader del agua trata la foto como una tarjeta vertical, igual que el sprite: mismas olas, mismo
   desvanecido y tinte. Si los dos reflejos caen en el mismo píxel, gana el más cercano a la superficie.
4. La copia se dibuja con luz ambiente blanca (colores tal cual); el agua la ilumina con sol, luna y faroles.
5. Lejos del agua (`NearDistance` 2.5 m + `FadeDistance` 1.5 m) la SubViewport se apaga y no cuesta nada. También
   se apaga mientras el seguidor está oculto (dentro de la Poké Ball).

Ajustes en el nodo: `Strength` (1), `Resolution` (320), `Padding` (0.25 m), `NearDistance`, `FadeDistance`,
`MaxHeightAboveWater`. Otro modelo 3D (NPC Pokémon, surf) puede usar el mismo nodo con su `Source`; hoy hay una ranura
para modelos, así que solo uno a la vez.

Prueba con capturas: `Tools/Pokemon/test_follower_reflection_shots.gd` (con ventana) → `Tools/Pokemon/_shots/`
`reflejo_con.png`, `reflejo_sin.png` y `reflejo_foto.png` (la foto de la SubViewport).
