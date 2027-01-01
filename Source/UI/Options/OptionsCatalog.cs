using System;
using System.Linq;
using Belium.Graphics;
using Belium.Save;

namespace Belium.UI.Options;

/// <summary>Un valor que se puede elegir: su id, lo que se lee en la fila y la explicación de arriba.</summary>
public sealed record OptionValue(string Id, string Text, string Description, string ImagePath = "");

/// <summary>Una fila de Opciones. Con un solo valor no se puede cambiar; si los valores tienen imagen, son tarjetas.</summary>
public sealed record OptionEntry(string Id, string Title, string Default, OptionValue[] Values)
{
	/// <summary>Explicación larga del ícono «?»; "" si la fila no lo lleva.</summary>
	public string Help { get; init; } = "";
	/// <summary>La fila enseña solo el valor en uso y despliega los demás (<see cref="OptionsDropdown"/>).</summary>
	public bool IsDropdown { get; init; }
	public bool IsEditable => Values.Length > 1;
	public bool HasImages => Values[0].ImagePath.Length > 0;

	public int IndexOf(string valueId) => Math.Max(Array.FindIndex(Values, v => v.Id == valueId), 0);
}

public sealed record OptionCategory(string Id, string Title, OptionEntry[] Entries);

/// <summary>Lo que se ve en el submenú de Opciones, en orden. Los textos van aquí; los valores posibles, donde se guardan.</summary>
public static class OptionsCatalog
{
	public const string Quality = "quality";
	public const string Renderer = "renderer";
	public const string Controls = "controls";

	private const string Restart = " Al cambiarlo se reinicia el juego.";
	private const string Covers = "res://Resources/Audio/SFX/";

	public static readonly OptionCategory[] Categories =
	{
		new("graphics", "Gráficos", new OptionEntry[]
		{
			new(Quality, "Calidad", GraphicsQuality.Default.Id, new OptionValue[]
			{
				new("low", "Bajo", "Lo mínimo para un equipo modesto: menos resolución 3D, bordes sin suavizar y sin sombras de faroles ni de nubes."),
				new("medium", "Medio", "Equilibrado: bordes sin suavizar, sombras más sencillas y menos lluvia y nieve."),
				new("high", "Alto", "El aspecto con el que se diseñó el juego: bordes suavizados con MSAA 2x."),
				new("ultra", "Ultra", "La mejor imagen: bordes más suaves con MSAA 4x, sombras más nítidas y hierba hasta más lejos. Pide una buena tarjeta gráfica."),
			}) { IsDropdown = true },
			new(Renderer, "Renderizador", GraphicsOptions.ForwardPlus, new OptionValue[]
			{
				new(GraphicsOptions.ForwardPlus, "Forward+", "Usa Vulkan y ofrece el mayor rendimiento, pero puede ser más lento en un equipo modesto." + Restart),
				new(GraphicsOptions.Compatibility, "Compatibilidad", "Usa OpenGL, para equipos donde Vulkan no funciona o va lento. Algunas cosas pueden no verse tan bien." + Restart),
			}),
		}),
		new("game", "Juego", new[]
		{
			Game(GameOptionCatalog.TextSpeed, "Velocidad del texto",
				new("slow", "Lenta", "Los mensajes aparecen despacio, a esta velocidad."),
				new("normal", "Media", "Los mensajes aparecen a la velocidad de siempre, que es esta."),
				new("fast", "Rápida", "Los mensajes aparecen deprisa, a esta velocidad.")),
			Game(GameOptionCatalog.BattleStyle, "Estilo de Batalla",
				new("switch", "Cambio", "Cuando un Pokémon rival se debilita, tienes un turno extra para cambiar de Pokémon antes de que salga el siguiente."),
				new("set", "Mantener", "Cuando un Pokémon rival se debilita, la batalla sigue con el Pokémon que ya tienes en combate.")),
			Game(GameOptionCatalog.SendToBoxes, "Enviar a Cajas",
				new("manual", "Manual", "Si atrapas un Pokémon y ya llevas seis, eliges a qué caja enviarlo."),
				new("automatic", "Automático", "Si atrapas un Pokémon y ya llevas seis, se envía solo a la primera caja con un hueco libre.")),
			Game(GameOptionCatalog.Nicknames, "Motes",
				new("give", "Dar", "Después de atrapar un Pokémon podrás ponerle un mote."),
				new("skip", "No dar", "Los Pokémon que atrapes conservarán su nombre, sin preguntarte por un mote.")),
			Game(GameOptionCatalog.FlyingPokemon, "Pokémon voladores",
				new("always", "Siempre", "Todos los Pokémon que pueden volar o levitar te siguen siempre por el aire."),
				new("individual", "Definir individualmente", "Decides tú, con cada especie, si te sigue volando o caminando.")) with
			{
				Help = "Con «Definir individualmente», mira a tu Pokémon y pulsa Enter: tras su rugido te preguntará si quieres que vuele o camine. Vale para toda su línea evolutiva.",
			},
		}),
		new("music", "Música", new[]
		{
			Game(GameOptionCatalog.MusicAlbum, "Álbum",
				new("brilliant_diamond_shining_pearl", "Diamante Brillante\ny Perla Reluciente",
					"La música de Pokémon Diamante Brillante y Perla Reluciente, de Nintendo Switch.",
					Covers + "brilliantDiamont&shiningPearl/brilliantDiamond&shiningPearl_thumbnail.jpg"),
				new("platinum", "Platino", "La banda sonora original de Pokémon Diamante, Perla y Platino, de Nintendo DS.",
					Covers + "platinum/platinum_thumbnail.jpg"),
				new("sinnohvation", "Sinnohvation", "El álbum de insaneintherainmusic con versiones de la música de Sinnoh.",
					Covers + "sinnohvation/sinnohvation_thumbnail.jpg")),
		}),
		new(Controls, "Controles", new OptionEntry[]
		{
			new(Controls, "Controles", "soon", new OptionValue[] { new("soon", "Próximamente", "Aquí podrás cambiar las teclas y los botones del juego más adelante.") }),
		}),
	};

	public static OptionEntry Find(string id) => Categories.SelectMany(c => c.Entries).First(e => e.Id == id);

	/// <summary>Un ajuste de la partida: el valor por defecto es el de <see cref="GameOptionCatalog"/>.</summary>
	private static OptionEntry Game(string id, string title, params OptionValue[] values) =>
		new(id, title, GameOptionCatalog.Find(id).Default, values);
}
