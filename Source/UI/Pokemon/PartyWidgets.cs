using Godot;

namespace Belium.UI.Pokemon;

/// <summary>
/// Cabecera del submenú: el mismo panel blanco con acento oscuro que la hora del menú principal, con la Poké Ball,
/// el nombre del Pokémon elegido y su sexo.
/// </summary>
public partial class PartyNameHeader : Control
{
	public static readonly Vector2 HeaderSize = new(250, 50);
	private const float AccentWidth = 56f;
	private const int Radius = 14;

	private Label _name;
	private string _gender = "";

	public override void _Ready()
	{
		CustomMinimumSize = HeaderSize;
		Size = HeaderSize;
		MouseFilter = MouseFilterEnum.Ignore;
		_name = new Label
		{
			Position = new Vector2(AccentWidth + 20, 0),
			Size = new Vector2(HeaderSize.X - AccentWidth - 20 - 36, HeaderSize.Y),
			LabelSettings = PartyTheme.Label(32, PartyTheme.TextDark),
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			ClipText = true,
			MouseFilter = MouseFilterEnum.Ignore,
		};
		AddChild(_name);
	}

	public void SetPokemon(string name, string genderKey)
	{
		_name.Text = name.ToUpperInvariant();
		_gender = genderKey;
		QueueRedraw();
	}

	public override void _Draw()
	{
		// El contorno se dibuja una sola vez: panel entero en gris (con la sombra) y encima la parte blanca, que
		// empieza bajo la diagonal. Si el gris va encima del blanco, el borde suavizado del blanco asoma alrededor
		// de las esquinas grises.
		var rect = new Rect2(Vector2.Zero, HeaderSize);
		DrawStyleBox(PartyTheme.RoundedPanel(PartyTheme.PanelDark, Radius), rect);
		var white = new StyleBoxFlat { BgColor = PartyTheme.PanelWhite, CornerDetail = 10, AntiAliasing = true };
		white.CornerRadiusTopRight = white.CornerRadiusBottomRight = Radius;
		DrawStyleBox(white, new Rect2(AccentWidth, 0, HeaderSize.X - AccentWidth, HeaderSize.Y));
		DrawColoredPolygon(new[]
		{
			new Vector2(AccentWidth - 2, 0), new Vector2(AccentWidth + 22, 0), new Vector2(AccentWidth, HeaderSize.Y),
		}, PartyTheme.PanelDark);
		PartyTheme.DrawPokeBall(this, new Vector2(AccentWidth * 0.5f + 3, HeaderSize.Y * 0.5f), 15);
		PartyTheme.DrawGender(this, new Vector2(HeaderSize.X - 24, HeaderSize.Y * 0.5f), 12, _gender);
	}
}

/// <summary>Tarjeta de un tipo bajo el modelo 3D: la imagen de Resources/Materials/types (ya trae el nombre).</summary>
public partial class PartyTypeBadge : Control
{
	/// <summary>85 % de la imagen original (200×44).</summary>
	public static readonly Vector2 BadgeSize = new(170, 37.4f);
	/// <summary>Mismo radio que la cabecera del nombre (<see cref="PartyNameHeader"/>).</summary>
	private const float Radius = 14f;

	private Texture2D _card;
	private TextureRect _image;
	private string _fallbackName = "";
	private Color _color;

	public override void _Ready()
	{
		CustomMinimumSize = BadgeSize;
		Size = BadgeSize;
		MouseFilter = MouseFilterEnum.Ignore;
		var mask = new ShaderMaterial { Shader = ResourceLoader.Load<Shader>("res://Shaders/UI/rounded_texture.gdshader") };
		mask.SetShaderParameter("rect_size", BadgeSize);
		mask.SetShaderParameter("corner_radius", Radius);
		_image = new TextureRect
		{
			Size = BadgeSize,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.Scale,
			TextureFilter = TextureFilterEnum.LinearWithMipmaps,
			Material = mask,
			MouseFilter = MouseFilterEnum.Ignore,
		};
		AddChild(_image);
	}

	public void SetType(string displayName, string resource)
	{
		_card = PartyTheme.TypeCard(resource);
		_image.Texture = _card;
		_image.Visible = _card != null;
		_fallbackName = displayName.ToUpperInvariant();
		_color = PartyTheme.TypeColor(resource);
		QueueRedraw();
	}

	public override void _Draw()
	{
		var rect = new Rect2(Vector2.Zero, BadgeSize);
		// Sombra suave como la de los paneles del menú; la imagen redondeada (hija) va encima.
		var shadow = PartyTheme.RoundedPanel(new Color(0, 0, 0, 0), (int)Radius, 0.45f, 5);
		DrawStyleBox(shadow, rect);
		if (_card != null)
			return;
		// Sin imagen para este tipo: bloque de color y nombre.
		DrawStyleBox(PartyTheme.RoundedPanel(new Color(0.16f, 0.16f, 0.18f, 0.95f), (int)Radius, 0f), rect);
		var icon = PartyTheme.RoundedPanel(_color, (int)Radius, 0f);
		icon.CornerRadiusTopRight = icon.CornerRadiusBottomRight = 0;
		DrawStyleBox(icon, new Rect2(0, 0, 40, BadgeSize.Y));
		float w = PartyTheme.Font.GetStringSize(_fallbackName, HorizontalAlignment.Left, -1, 26).X;
		DrawString(PartyTheme.Font, new Vector2(40 + (BadgeSize.X - 40 - w) * 0.5f, 28), _fallbackName,
			HorizontalAlignment.Left, -1, 26, Colors.White);
	}
}

/// <summary>Tecla del pie de pantalla, igual que las del menú (texto o flecha).</summary>
public partial class PartyKeyChip : Control
{
	private string _text = "";
	private Vector2 _arrow;

	public static PartyKeyChip Text(string text) => new() { _text = text };
	public static PartyKeyChip Arrow(Vector2 dir) => new() { _arrow = dir };

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Ignore;
		SizeFlagsVertical = SizeFlags.ShrinkCenter;
		float width = _text.Length == 0 ? 34 : Mathf.Max(34, 14 + PartyTheme.Font.GetStringSize(_text, HorizontalAlignment.Left, -1, 22).X);
		CustomMinimumSize = new Vector2(width, 30);
	}

	public override void _Draw()
	{
		var style = PartyTheme.RoundedPanel(PartyTheme.KeyChip, 9, 0.45f, 3);
		style.ShadowOffset = new Vector2(0, 2);
		DrawStyleBox(style, new Rect2(Vector2.Zero, Size));
		Color ink = new(0.035f, 0.03f, 0.045f);
		if (_text.Length > 0)
		{
			float w = PartyTheme.Font.GetStringSize(_text, HorizontalAlignment.Left, -1, 22).X;
			DrawString(PartyTheme.Font, new Vector2((Size.X - w) * 0.5f, Size.Y * 0.5f + 7), _text, HorizontalAlignment.Left, -1, 22, ink);
		}
		else
		{
			PartyTheme.DrawArrow(this, Size * 0.5f, 7, _arrow, ink);
		}
	}
}

/// <summary>Emblema de Poké Ball translúcido detrás del modelo (gira muy despacio).</summary>
public partial class PartyEmblem : Control
{
	public float Spin { get; set; }

	public override void _Ready() => MouseFilter = MouseFilterEnum.Ignore;

	public override void _Process(double delta)
	{
		Spin += (float)delta * 0.05f;
		QueueRedraw();
	}

	public override void _Draw()
	{
		Vector2 c = Size * 0.5f;
		float r = Mathf.Min(Size.X, Size.Y) * 0.5f;
		Color line = new(1, 1, 1, 0.16f);
		DrawArc(c, r, 0, Mathf.Tau, 96, line, 10, true);
		Vector2 dir = Vector2.FromAngle(Spin);
		float inner = r * 0.3f;
		DrawLine(c - dir * r, c - dir * inner, line, 10, true);
		DrawLine(c + dir * inner, c + dir * r, line, 10, true);
		DrawArc(c, inner, 0, Mathf.Tau, 64, line, 10, true);
		DrawCircle(c, inner * 0.45f, new Color(1, 1, 1, 0.06f));
	}
}
