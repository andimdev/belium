using Godot;

namespace Belium.UI.Save;

/// <summary>
/// Colores de la pantalla de Guardado para cada personaje jugable (elegidos por Andi: Lucas azul y rojo, Dawn azul claro y
/// verde, Cynthia azul marino y morado oscuro, Cyrus gris oscuro y azul oscuro) y la imagen de su tarjeta.
/// </summary>
public sealed class SavePalette
{
	private const string CardFolder = "res://Resources/Img/cards";

	public string CardImage { get; private init; }
	/// <summary>Lado izquierdo, de arriba abajo.</summary>
	public Color LeftTop { get; private init; }
	public Color LeftBottom { get; private init; }
	/// <summary>Banda diagonal entre los dos lados.</summary>
	public Color Band { get; private init; }
	/// <summary>Esquinas del lado derecho: arriba a la izquierda, arriba a la derecha, abajo a la derecha y abajo a la izquierda.</summary>
	public Color[] Right { get; private init; }
	/// <summary>Luz difusa del lado derecho.</summary>
	public Color Glow { get; private init; }
	/// <summary>Marco de la tarjeta, sus franjas y el degradado de detrás del personaje.</summary>
	public Color CardFrame { get; private init; }
	public Color CardStripe { get; private init; }
	public Color CardTop { get; private init; }
	public Color CardBottom { get; private init; }
	/// <summary>Cuánto se corre el personaje a la derecha en su tarjeta, en partes del ancho: deja sitio al Pokémon seguidor.</summary>
	public float CharacterShift { get; private init; }
	/// <summary>Título «GUARDAR» y su contorno, según lo claro que sea el lado izquierdo.</summary>
	public Color Title { get; private init; } = new(0.98f, 0.98f, 0.992f, 0.96f);
	public Color TitleOutline { get; private init; } = new(0.02f, 0.02f, 0.05f, 0.35f);
	/// <summary>Círculo detrás de cada Pokémon del equipo.</summary>
	public Color TeamCircle { get; private init; }

	/// <summary>Cynthia y Cyrus de jóvenes usan la tarjeta de adultos: aún no tienen una propia.</summary>
	public static SavePalette Of(string playerCharacter) => playerCharacter switch
	{
		"lucas" => Lucas,
		"dawn" => Dawn,
		"belium" or "cyrus" => Cyrus,
		_ => Cynthia,
	};

	private static readonly SavePalette Cynthia = new()
	{
		CardImage = $"{CardFolder}/cynthia_card.png",
		CharacterShift = 0.15f,
		LeftTop = new Color("#1b2c63"),
		LeftBottom = new Color("#111c45"),
		Band = new Color("#2a3a86"),
		Right = new[] { new Color("#4b2a86"), new Color("#2c1454"), new Color("#1d0d3d"), new Color("#3a1c70") },
		Glow = new Color("#8d4fd6"),
		CardFrame = new Color("#3a2a72"),
		CardStripe = new Color("#241a52"),
		CardTop = new Color("#8a6fd8"),
		CardBottom = new Color("#4a3aa0"),
		TeamCircle = new Color(0.72f, 0.78f, 1f, 0.2f),
	};

	private static readonly SavePalette Lucas = new()
	{
		CardImage = $"{CardFolder}/lucas_card.png",
		CharacterShift = 0.08f,
		LeftTop = new Color("#2f74d0"),
		LeftBottom = new Color("#1c4fa3"),
		Band = new Color("#173c80"),
		Right = new[] { new Color("#e2453f"), new Color("#c21f3a"), new Color("#8f1531"), new Color("#c42a3c") },
		Glow = new Color("#ff8a5c"),
		CardFrame = new Color("#244f9e"),
		CardStripe = new Color("#17366f"),
		CardTop = new Color("#f0625a"),
		CardBottom = new Color("#b3263f"),
		TeamCircle = new Color(0.03f, 0.08f, 0.22f, 0.34f),
	};

	private static readonly SavePalette Dawn = new()
	{
		CardImage = $"{CardFolder}/dawn_card.png",
		CharacterShift = 0.07f,
		LeftTop = new Color("#a5def2"),
		LeftBottom = new Color("#82c9e6"),
		Band = new Color("#58aed2"),
		Right = new[] { new Color("#7fd08a"), new Color("#2fae7c"), new Color("#138a6c"), new Color("#3bb58a") },
		Glow = new Color("#c9f29a"),
		CardFrame = new Color("#3b93b8"),
		CardStripe = new Color("#26708f"),
		CardTop = new Color("#b8ecc6"),
		CardBottom = new Color("#4fbf94"),
		Title = new Color(0.035f, 0.025f, 0.045f, 0.92f),
		TitleOutline = new Color(1, 1, 1, 0.12f),
		TeamCircle = new Color(0.04f, 0.24f, 0.36f, 0.3f),
	};

	private static readonly SavePalette Cyrus = new()
	{
		CardImage = $"{CardFolder}/cyrus_card.png",
		CharacterShift = 0.14f,
		LeftTop = new Color("#43464f"),
		LeftBottom = new Color("#2b2d34"),
		Band = new Color("#1f2128"),
		Right = new[] { new Color("#24467f"), new Color("#132a56"), new Color("#0a1733"), new Color("#18335f") },
		Glow = new Color("#4d8fd1"),
		CardFrame = new Color("#2d3340"),
		CardStripe = new Color("#1a1e28"),
		CardTop = new Color("#5f8fc9"),
		CardBottom = new Color("#213f78"),
		TeamCircle = new Color(0.78f, 0.86f, 1f, 0.17f),
	};
}
