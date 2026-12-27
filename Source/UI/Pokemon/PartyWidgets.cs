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
	private const int NameSize = 32;
	private const int MinNameSize = 16;

	private Label _name;
	private string _gender = "";
	private string _ball = PartyTheme.DefaultBall;

	public override void _Ready()
	{
		CustomMinimumSize = HeaderSize;
		Size = HeaderSize;
		MouseFilter = MouseFilterEnum.Ignore;
		_name = new Label
		{
			Position = new Vector2(AccentWidth + 20, 0),
			Size = new Vector2(HeaderSize.X - AccentWidth - 20 - 36, HeaderSize.Y),
			LabelSettings = PartyTheme.Label(NameSize, PartyTheme.TextDark),
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			ClipText = true,
			MouseFilter = MouseFilterEnum.Ignore,
		};
		AddChild(_name);
	}

	public void SetPokemon(string name, string genderKey, string ballId = PartyTheme.DefaultBall)
	{
		_name.Text = name.ToUpperInvariant();
		// Un nombre largo («Mega-Charizard X») baja de tamaño hasta caber entero.
		int size = NameSize;
		Font font = _name.LabelSettings.Font ?? _name.GetThemeFont("font");
		while (size > MinNameSize && font.GetStringSize(_name.Text, HorizontalAlignment.Left, -1, size).X > _name.Size.X)
			size--;
		_name.LabelSettings.FontSize = size;
		_gender = genderKey;
		_ball = ballId;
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
		PartyTheme.DrawPokeBall(this, new Vector2(AccentWidth * 0.5f + 3, HeaderSize.Y * 0.5f), 15, ballId: _ball);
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
