using Belium.Pokemon;
using Belium.Save.Model;
using Belium.UI.Boxes;
using Belium.UI.Pokemon;
using Godot;

namespace Belium.UI.Save;

/// <summary>
/// Tarjeta de entrenador: el personaje tras una ventana inclinada, su nombre, el Pokémon que lo sigue y, en la esquina,
/// sus Puntos de Prestigio. Los nodos están en la escena, de atrás adelante: <c>Window</c> (recorta con las esquinas
/// redondeadas), <c>Character</c>, <c>Front</c> (franja y nombre) y <c>Follower</c> (por delante, para que nada lo tape).
/// </summary>
public partial class SaveCharacterCard : Control
{
	private const int Radius = 20;
	private const float FrameWidth = 6f;
	private const float PillHeight = 40f;
	private const float IconSize = 36f;
	private const int NameSize = 46;
	private const float NameMargin = 20f;
	/// <summary>Resolución de la foto del seguidor: de sobra con el juego ampliado a 1080p.</summary>
	private const int FollowerPixels = 270;
	private const string PrestigeIcon = "res://Resources/Materials/util/prestige.png";

	private Panel _window;
	private Control _back;
	private TextureRect _character;
	private Control _front;
	private Control _follower;
	private Control _pill;
	private SavePalette _palette = SavePalette.Of("");
	private string _name = "";
	private int _prestige;
	private PokemonInstance _followerPokemon;
	private string _followerPath = "";
	private Texture2D _followerArt;
	/// <summary>Lo que apoya en el suelo, en partes del ancho de la foto: inicio y ancho. Ahí va la sombra.</summary>
	private Vector2 _followerFeet;

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Ignore;
		_window = GetNode<Panel>("Window");
		_back = GetNode<Control>("Window/Back");
		_character = GetNode<TextureRect>("Window/Character");
		_front = GetNode<Control>("Window/Front");
		_follower = GetNode<Control>("Window/Follower");
		_pill = GetNode<Control>("Prestige");
		_window.AddThemeStyleboxOverride("panel", PartyTheme.RoundedPanel(Colors.White, Radius - 5, 0f));
		_back.Draw += DrawBack;
		_front.Draw += DrawFront;
		_follower.Draw += DrawFollower;
		_pill.Draw += DrawPill;
		Resized += Layout;
		Layout();
	}

	/// <param name="follower">Pokémon que sigue al personaje, o null si no lo sigue ninguno.</param>
	public void SetCharacter(string name, int prestige, SavePalette palette, PokemonInstance follower)
	{
		_name = name;
		_prestige = prestige;
		_palette = palette;
		_character.Texture = PartyTheme.Texture(palette.CardImage);
		_followerPokemon = follower;
		_followerPath = follower == null ? "" : PokemonImageLibrary.FindPath(follower.Species, follower.Form, follower.Gender, follower.Shiny);
		_followerArt = _followerPath.Length == 0 ? null : BoxIconCache.Fit(ResourceLoader.Load<Texture2D>(_followerPath), FollowerPixels);
		_followerFeet = Feet(_followerArt);
		Layout();
	}

	/// <summary>Pruebas.</summary>
	public string GetCharacterName() => _name;
	public int GetPrestige() => _prestige;
	public string GetImagePath() => _character.Texture?.ResourcePath ?? "";
	public string GetFollowerImagePath() => _followerPath;

	private void Layout()
	{
		_window.Position = new Vector2(FrameWidth, FrameWidth);
		_window.Size = Size - _window.Position * 2f;
		foreach (Control layer in new[] { _back, _front, _follower })
		{
			layer.Position = Vector2.Zero;
			layer.Size = _window.Size;
			layer.QueueRedraw();
		}
		if (_character.Texture is { } texture)
		{
			// Baja un poco para dejar libre el Prestigio; el final de la imagen queda tras la franja de abajo.
			_character.Size = texture.GetSize() * (_window.Size.Y / texture.GetHeight());
			_character.Position = new Vector2((_window.Size.X - _character.Size.X) * 0.5f + _window.Size.X * _palette.CharacterShift, 16f);
		}
		_pill.Size = new Vector2(PillWidth(), PillHeight);
		_pill.Position = new Vector2(Size.X - _pill.Size.X + 26f, -PillHeight * 0.5f);
		_pill.QueueRedraw();
		QueueRedraw();
	}

	public override void _Draw() =>
		DrawStyleBox(PartyTheme.RoundedPanel(PartyTheme.PanelWhite, Radius, 0.6f, 10), new Rect2(Vector2.Zero, Size));

	/// <summary>Marco del color del personaje y, dentro, la ventana inclinada con su degradado.</summary>
	private void DrawBack()
	{
		Vector2 s = _back.Size;
		_back.DrawRect(new Rect2(Vector2.Zero, s), _palette.CardFrame);
		_back.DrawColoredPolygon(Stripe(s, 0.27f, 0.1f, 0.06f), _palette.CardStripe);
		_back.DrawPolygon(new Vector2[] { new(0, s.Y * 0.33f), new(s.X, s.Y * 0.16f), new(s.X, s.Y), new(0, s.Y) },
			new[] { _palette.CardTop, _palette.CardTop, _palette.CardBottom, _palette.CardBottom });
		SaveText.SoftEdge(_back, new Vector2(0, s.Y * 0.33f), new Vector2(s.X, s.Y * 0.16f), _palette.CardStripe);
		SaveText.SoftEdge(_back, new Vector2(0, s.Y * 0.27f), new Vector2(s.X, s.Y * 0.1f), _palette.CardStripe);
		// Reflejo diagonal, como el de las tarjetas del equipo.
		_back.DrawColoredPolygon(new Vector2[]
		{
			new(s.X * 0.62f, s.Y * 0.225f), new(s.X * 0.86f, s.Y * 0.184f), new(s.X * 0.5f, s.Y), new(s.X * 0.2f, s.Y),
		}, new Color(1, 1, 1, 0.12f));
	}

	/// <summary>Franja de abajo, por delante del personaje, con su nombre.</summary>
	private void DrawFront()
	{
		Vector2 s = _front.Size;
		_front.DrawColoredPolygon(Stripe(s, 0.86f, 0.69f, 0.06f), _palette.CardStripe);
		_front.DrawColoredPolygon(new Vector2[] { new(0, s.Y * 0.92f), new(s.X, s.Y * 0.75f), new(s.X, s.Y), new(0, s.Y) }, _palette.CardFrame);
		SaveText.SoftEdge(_front, new Vector2(0, s.Y * 0.86f), new Vector2(s.X, s.Y * 0.69f), _palette.CardStripe);
		SaveText.SoftEdge(_front, new Vector2(0, s.Y * 0.92f), new Vector2(s.X, s.Y * 0.75f), _palette.CardFrame);
		SaveText.Draw(_front, new Rect2(0, s.Y - 66f, s.X - NameMargin, 56f), _name, NameSize, Colors.White, HorizontalAlignment.Right, 5,
			_palette.CardStripe with { A = 0.85f });
	}

	/// <summary>
	/// El seguidor, de pie abajo a la izquierda y más pequeño que el personaje. Ocupa lo que deja libre el nombre. Sin imagen,
	/// su Poké Ball.
	/// </summary>
	private void DrawFollower()
	{
		if (_followerPokemon == null)
			return;
		Vector2 s = _follower.Size;
		float left = s.X * 0.025f;
		float width = Mathf.Min(s.X * 0.56f, s.X - left - NameMargin - 8f - PartyTheme.Font.GetStringSize(_name, HorizontalAlignment.Left, -1, NameSize).X);
		var ground = new Vector2(left + width * 0.5f, s.Y - 16f);
		if (_followerArt == null)
		{
			DrawFollowerShadow(ground, 40f);
			PartyTheme.DrawPokeBall(_follower, ground - new Vector2(0, 38f), 34f, ballId: _followerPokemon.Ball, ring: 0f);
			return;
		}
		Vector2 size = _followerArt.GetSize();
		size *= Mathf.Min(width / size.X, s.Y * 0.47f / size.Y);
		var rect = new Rect2(ground.X - size.X * 0.5f, ground.Y + 5f - size.Y, size);
		float feet = _followerFeet.Y * size.X;
		DrawFollowerShadow(new Vector2(rect.Position.X + _followerFeet.X * size.X + feet * 0.5f, ground.Y), Mathf.Max(feet * 0.68f, width * 0.22f));
		_follower.DrawTextureRect(_followerArt, rect, false);
	}

	private void DrawFollowerShadow(Vector2 center, float radius)
	{
		_follower.DrawSetTransform(center, 0f, new Vector2(1f, 0.2f));
		_follower.DrawCircle(Vector2.Zero, radius, new Color(0, 0, 0, 0.3f), true, -1f, true);
		_follower.DrawSetTransform(Vector2.Zero);
	}

	private static Vector2 Feet(Texture2D art)
	{
		using Image image = art?.GetImage();
		if (image == null)
			return new Vector2(0f, 1f);
		int height = Mathf.Max(1, image.GetHeight() / 8);
		using Image bottom = image.GetRegion(new Rect2I(0, image.GetHeight() - height, image.GetWidth(), height));
		Rect2I used = bottom.GetUsedRect();
		return new Vector2(used.Position.X, used.Size.X) / image.GetWidth();
	}

	/// <summary>Franja inclinada: alturas del borde superior a izquierda y derecha y grosor, en partes del alto.</summary>
	private static Vector2[] Stripe(Vector2 s, float left, float right, float thickness) => new Vector2[]
	{
		new(0, s.Y * left), new(s.X, s.Y * right), new(s.X, s.Y * (right + thickness)), new(0, s.Y * (left + thickness)),
	};

	private string PillText => $"Prestigio {_prestige}";

	private float PillWidth() => 62f + PartyTheme.Font.GetStringSize(PillText, HorizontalAlignment.Left, -1, 27).X;

	private void DrawPill()
	{
		var rect = new Rect2(Vector2.Zero, _pill.Size);
		StyleBoxFlat style = PartyTheme.RoundedPanel(_palette.CardStripe, 20, 0.5f, 5);
		style.SetBorderWidthAll(3);
		style.BorderColor = PartyTheme.PanelWhite;
		_pill.DrawStyleBox(style, rect);
		_pill.DrawTextureRect(PartyTheme.Texture(PrestigeIcon), new Rect2(9f, (PillHeight - IconSize) * 0.5f, IconSize, IconSize), false);
		SaveText.Draw(_pill, new Rect2(47f, 0, _pill.Size.X - 60f, PillHeight), PillText, 27, Colors.White);
	}
}
