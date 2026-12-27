using System.Collections.Generic;
using Belium.Inventory;
using Godot;

namespace Belium.UI.Pokemon;

/// <summary>
/// Estética compartida del submenú Pokémon: la misma fuente, colores y piezas que el menú principal
/// (Scenes/GUI/menu.tscn), y los dibujos simples que no tienen imagen (Poké Ball, sexo, flechas, tipos).
/// </summary>
public static class PartyTheme
{
	public const string FontPath = "res://Resources/Font/SmoochSans-Regular.ttf";

	// Colores del menú principal.
	public static readonly Color PanelWhite = new(0.980392f, 0.980392f, 0.992157f);
	public static readonly Color PanelDark = new(0.270588f, 0.270588f, 0.282353f);
	public static readonly Color TextDark = new(0.19f, 0.19f, 0.22f);
	public static readonly Color TextMuted = new(0.36f, 0.36f, 0.4f);
	public static readonly Color Accent = new(0.949f, 0.145f, 0.243f);	// #f2253e, selección del menú
	public static readonly Color FooterBg = new(0.025f, 0.022f, 0.035f, 0.98f);
	public static readonly Color KeyChip = new(0.97f, 0.97f, 0.985f);
	public static readonly Color Outline = new(0.04f, 0.035f, 0.05f);

	// Barra de PS.
	public static readonly Color HpGreen = new(0.27f, 0.86f, 0.42f);
	public static readonly Color HpYellow = new(0.98f, 0.78f, 0.16f);
	public static readonly Color HpRed = new(0.95f, 0.22f, 0.22f);
	public static readonly Color HpTrack = new(0.04f, 0.04f, 0.07f, 0.55f);

	public static readonly Color Male = new(0.23f, 0.48f, 0.96f);
	public static readonly Color Female = new(0.94f, 0.26f, 0.42f);

	private static FontFile _font;

	public static FontFile Font => _font ??= ResourceLoader.Load<FontFile>(FontPath);

	/// <summary>Color de la barra según el % de PS: ≤10 % rojo, ≤50 % amarillo, más verde.</summary>
	public static Color HpColor(float ratio) => ratio > 0.5f ? HpGreen : ratio > 0.1f ? HpYellow : HpRed;

	/// <summary>Color de interfaz de un tipo, por su <c>resource</c> en inglés de types.json.</summary>
	public static Color TypeColor(string resource) => TypeColors.TryGetValue(resource ?? "", out Color c) ? c : new Color(0.55f, 0.55f, 0.6f);

	private static readonly Dictionary<string, Color> TypeColors = new()
	{
		["normal"] = new Color("#9fa19f"),
		["fire"] = new Color("#e62829"),
		["water"] = new Color("#2980ef"),
		["grass"] = new Color("#3fa129"),
		["electric"] = new Color("#fac000"),
		["ice"] = new Color("#3dcef3"),
		["fight"] = new Color("#ff8000"),
		["poison"] = new Color("#9141cb"),
		["ground"] = new Color("#915121"),
		["flying"] = new Color("#81b9ef"),
		["psychic"] = new Color("#ef4179"),
		["bug"] = new Color("#91a119"),
		["rock"] = new Color("#afa981"),
		["ghost"] = new Color("#704170"),
		["dragon"] = new Color("#5060e1"),
		["dark"] = new Color("#624d4e"),
		["steel"] = new Color("#60a1b8"),
		["fairy"] = new Color("#ef70ef"),
	};

	public static LabelSettings Label(int size, Color color, int outline = 0, Color? outlineColor = null, bool shadow = false)
	{
		var s = new LabelSettings { Font = Font, FontSize = size, FontColor = color };
		if (outline > 0)
		{
			s.OutlineSize = outline;
			s.OutlineColor = outlineColor ?? Outline;
		}
		if (shadow)
		{
			s.ShadowColor = new Color(0, 0, 0, 0.34f);
			s.ShadowOffset = new Vector2(1, 2);
			s.ShadowSize = 1;
		}
		return s;
	}

	/// <summary>Mismo estilo que el panel de la hora del menú.</summary>
	public static StyleBoxFlat RoundedPanel(Color bg, int radius, float shadowAlpha = 0.58f, int shadowSize = 7)
	{
		var s = new StyleBoxFlat { BgColor = bg, CornerDetail = 10, AntiAliasing = true };
		s.SetCornerRadiusAll(radius);
		if (shadowAlpha > 0)
		{
			s.ShadowColor = new Color(0.02f, 0.02f, 0.035f, shadowAlpha);
			s.ShadowSize = shadowSize;
			s.ShadowOffset = new Vector2(0, 4);
		}
		return s;
	}

	// ---- Dibujos ----

	public const string DefaultBall = "poke_ball";
	public const string TypeCardDirectory = "res://Resources/Materials/types";
	/// <summary>En las imágenes de las Poké Balls (item_0001 a 0005) la bola ocupa 132 de los 160 px del lienzo, centrada en (82, 84).</summary>
	private const float PokeBallFill = 132f / 160f;
	private static readonly Vector2 PokeBallCenter = new(82f / 160f, 84f / 160f);
	private static readonly Dictionary<string, Texture2D> Textures = new();

	/// <summary>Textura del proyecto en caché (null si no existe).</summary>
	public static Texture2D Texture(string path)
	{
		if (Textures.TryGetValue(path, out Texture2D cached))
			return cached;
		Texture2D tex = ResourceLoader.Exists(path) ? ResourceLoader.Load<Texture2D>(path) : null;
		Textures[path] = tex;
		return tex;
	}

	/// <summary>Tarjeta del tipo (Resources/Materials/types/&lt;resource&gt;.png, 200×44).</summary>
	public static Texture2D TypeCard(string resource) =>
		string.IsNullOrEmpty(resource) ? null : Texture($"{TypeCardDirectory}/{resource}.png");

	/// <summary>Icono pequeño del tipo (Resources/Materials/types/mini-&lt;resource&gt;.png, 64×64).</summary>
	public static Texture2D TypeMini(string resource) =>
		string.IsNullOrEmpty(resource) ? null : Texture($"{TypeCardDirectory}/mini-{resource}.png");

	/// <summary>
	/// Poké Ball de radio <paramref name="r"/> sobre un círculo blanco, como en la referencia. Gris si el Pokémon está
	/// debilitado. Sin la imagen, se dibuja a mano.
	/// </summary>
	/// <param name="ring">Ancho del borde blanco; con 0 no hay círculo blanco, solo la bola.</param>
	/// <param name="ballId">Clave de items.json (el <c>ball</c> del Pokémon). Una desconocida se ve como la normal.</param>
	public static void DrawPokeBall(CanvasItem ci, Vector2 c, float r, bool grey = false, float alpha = 1f, string ballId = DefaultBall, float ring = 3.5f)
	{
		Texture2D ball = Texture((ItemCatalog.Get(ballId) ?? ItemCatalog.Get(DefaultBall))?.IconPath ?? "");
		if (ball != null)
		{
			if (ring > 0f)
				ci.DrawCircle(c, r + ring, new Color(1, 1, 1, alpha));
			float side = r * 2f / PokeBallFill;
			var rect = new Rect2(c - PokeBallCenter * side, new Vector2(side, side));
			Color tint = grey ? new Color(0.62f, 0.62f, 0.66f, alpha) : new Color(1, 1, 1, alpha);
			ci.DrawTextureRect(ball, rect, false, tint);
			return;
		}

		Color red = grey ? new Color(0.55f, 0.55f, 0.58f) : new Color(0.89f, 0.15f, 0.18f);
		Color white = new(0.96f, 0.96f, 0.97f);
		Color black = new(0.09f, 0.09f, 0.11f);
		red.A = white.A = black.A = alpha;

		if (ring > 0f)
			ci.DrawCircle(c, r + ring, new Color(1, 1, 1, alpha));
		ci.DrawCircle(c, r, white);
		var top = new List<Vector2> { c + new Vector2(-r, 0) };
		for (int i = 0; i <= 24; i++)
			top.Add(c + Vector2.FromAngle(Mathf.Pi + Mathf.Pi * i / 24f) * r);
		ci.DrawColoredPolygon(top.ToArray(), red);
		ci.DrawLine(c + new Vector2(-r, 0), c + new Vector2(r, 0), black, r * 0.2f, true);
		ci.DrawArc(c, r, 0, Mathf.Tau, 40, black, Mathf.Max(1.5f, r * 0.09f), true);
		ci.DrawCircle(c, r * 0.36f, black);
		ci.DrawCircle(c, r * 0.22f, white);
	}

	public const string ShinyIconPath = "res://Resources/Materials/util/shiny_icon.png";
	/// <summary>En shiny_icon.png las estrellas ocupan unos 1038 de los 1280 px del lienzo, centradas.</summary>
	private const float ShinyIconFill = 1038f / 1280f;

	/// <summary>
	/// Icono de Pokémon shiny (shiny_icon.png, sin fondo), centrado en <paramref name="c"/>. <paramref name="size"/>:
	/// lado (px) que ocupan las estrellas, sin el margen transparente del PNG.
	/// </summary>
	public static void DrawShinyIcon(CanvasItem ci, Vector2 c, float size, bool grey = false, float alpha = 1f)
	{
		Texture2D icon = Texture(ShinyIconPath);
		if (icon == null)
			return;
		float side = size / ShinyIconFill;
		var rect = new Rect2(c - new Vector2(side, side) * 0.5f, new Vector2(side, side));
		Color tint = grey ? new Color(0.62f, 0.62f, 0.66f, alpha) : new Color(1, 1, 1, alpha);
		ci.DrawTextureRect(icon, rect, false, tint);
	}

	/// <summary>Círculo de color con el símbolo ♂/♀ en blanco. Sexo desconocido: nada.</summary>
	public static void DrawGender(CanvasItem ci, Vector2 c, float r, string genderKey)
	{
		bool female = genderKey == "female";
		if (!female && genderKey != "male")
			return;
		ci.DrawCircle(c, r, female ? Female : Male);
		ci.DrawArc(c, r, 0, Mathf.Tau, 32, new Color(1, 1, 1, 0.85f), 1.5f, true);
		float w = Mathf.Max(1.6f, r * 0.17f);
		Color ink = Colors.White;
		if (female)
		{
			Vector2 ring = c + new Vector2(0, -r * 0.18f);
			float rr = r * 0.34f;
			ci.DrawArc(ring, rr, 0, Mathf.Tau, 24, ink, w, true);
			Vector2 a = ring + new Vector2(0, rr);
			Vector2 b = a + new Vector2(0, r * 0.42f);
			ci.DrawLine(a, b, ink, w, true);
			ci.DrawLine(b + new Vector2(-r * 0.2f, -r * 0.18f), b + new Vector2(r * 0.2f, -r * 0.18f), ink, w, true);
		}
		else
		{
			Vector2 ring = c + new Vector2(-r * 0.12f, r * 0.12f);
			float rr = r * 0.32f;
			ci.DrawArc(ring, rr, 0, Mathf.Tau, 24, ink, w, true);
			Vector2 dir = new Vector2(1, -1).Normalized();
			Vector2 a = ring + dir * rr;
			Vector2 tip = ring + dir * r * 0.78f;
			ci.DrawLine(a, tip, ink, w, true);
			ci.DrawLine(tip, tip + new Vector2(-r * 0.3f, 0), ink, w, true);
			ci.DrawLine(tip, tip + new Vector2(0, r * 0.3f), ink, w, true);
		}
	}

	/// <summary>Triángulo de flecha dentro de una tecla (↑ ↓ ← →).</summary>
	public static void DrawArrow(CanvasItem ci, Vector2 c, float s, Vector2 dir, Color color)
	{
		Vector2 side = new(-dir.Y, dir.X);
		ci.DrawColoredPolygon(new[] { c + dir * s, c - dir * s * 0.6f + side * s * 0.8f, c - dir * s * 0.6f - side * s * 0.8f }, color);
	}

	/// <summary>Símbolo simple de un tipo (gota para agua; anillo para los demás hasta tener iconos propios).</summary>
	public static void DrawTypeGlyph(CanvasItem ci, Vector2 c, float s, string resource)
	{
		Color ink = Colors.White;
		if (resource == "water")
		{
			var pts = new List<Vector2> { c + new Vector2(0, -s) };
			for (int i = 0; i <= 20; i++)
			{
				float a = Mathf.Lerp(-0.15f * Mathf.Pi, 1.15f * Mathf.Pi, i / 20f);
				pts.Add(c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * s * 0.62f + new Vector2(0, s * 0.3f));
			}
			ci.DrawColoredPolygon(pts.ToArray(), ink);
			return;
		}
		ci.DrawArc(c, s * 0.62f, 0, Mathf.Tau, 6, ink, s * 0.3f, true);
	}
}
