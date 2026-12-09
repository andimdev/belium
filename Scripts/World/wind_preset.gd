@tool
class_name WindPreset
extends Resource

## Valores de un estado de viento (brisa nocturna, brisa moderada, tormenta).
##
## El autoload `Viento` (Scripts/World/wind_manager.gd) mezcla suavemente los
## valores del estado actual con los del siguiente cuando cambia el estado.
## Los tres presets viven en `Resources/Wind/*.tres`: edítalos en el inspector.

## Nombre que se muestra en depuración y en el futuro sistema de clima.
@export var display_name := ""

@export_group("Vegetación")
## Amplitud del balanceo. 1 = brisa moderada (lo que tenían los árboles antes).
@export_range(0.0, 5.0, 0.01) var strength := 1.0
## Ritmo del balanceo. 1 = brisa moderada.
@export_range(0.0, 5.0, 0.01) var speed := 1.0
## Fuerza de las ráfagas: inclinan la vegetación en el sentido del viento.
@export_range(0.0, 3.0, 0.01) var gust_strength := 0.45
## Cuántas ráfagas por segundo, aproximadamente.
@export_range(0.01, 2.0, 0.01) var gust_frequency := 0.22
## Temblor lateral y caótico. 0 = movimiento limpio; alto = tormenta.
@export_range(0.0, 2.0, 0.01) var turbulence := 0.12

@export_group("Líneas de viento")
## Líneas activas alrededor del jugador (en un área de unos 40×40 m;
## en pantalla se ve aproximadamente un tercio).
@export_range(0.0, 64.0, 0.1) var line_count := 16.0
## Velocidad de avance de las líneas, en m/s.
@export_range(0.0, 40.0, 0.1) var line_speed := 5.0
## Largo de cada línea, en metros.
@export_range(0.5, 20.0, 0.1) var line_length := 5.0
## Grosor de cada línea, en metros.
@export_range(0.005, 0.5, 0.005) var line_width := 0.055
## Opacidad máxima. Mantenla baja para que no tapen el juego.
@export_range(0.0, 1.0, 0.01) var line_opacity := 0.22
## Segundos que vive cada línea (aparece, cruza y se desvanece).
@export_range(0.3, 10.0, 0.05) var line_lifetime := 3.4
## Cuánto se ondula la línea hacia los lados, en metros.
@export_range(0.0, 2.0, 0.01) var line_wave_amplitude := 0.32
## Distancia entre dos crestas de la onda, en metros.
@export_range(0.5, 20.0, 0.1) var line_wave_length := 4.5
## Velocidad con la que la onda recorre la línea.
@export_range(0.0, 10.0, 0.1) var line_wave_speed := 1.4
## Quiebres rápidos y bruscos de la línea (tormenta).
@export_range(0.0, 1.0, 0.01) var line_jitter := 0.06

## Propiedades numéricas que el autoload mezcla entre estados.
const BLEND_PROPERTIES: Array[StringName] = [
	&"strength", &"speed", &"gust_strength", &"gust_frequency", &"turbulence",
	&"line_count", &"line_speed", &"line_length", &"line_width", &"line_opacity",
	&"line_lifetime", &"line_wave_amplitude", &"line_wave_length",
	&"line_wave_speed", &"line_jitter",
]


func to_dictionary() -> Dictionary:
	var values := {}
	for property: StringName in BLEND_PROPERTIES:
		values[property] = float(get(property))
	return values
