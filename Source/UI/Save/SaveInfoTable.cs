using System.Linq;
using Belium.UI.Pokemon;
using Godot;

namespace Belium.UI.Save;

/// <summary>Tabla de la partida: fecha del juego, ubicación, tiempo de juego y Pokédex. Solo se redibuja si algo cambia.</summary>
public partial class SaveInfoTable : Control
{
	private const int Radius = 16;
	private const int TextSize = 26;
	private const float Slant = 14f;
	private static readonly string[] Labels = { "Fecha y hora", "Ubicación actual", "Tiempo de juego", "Pokédex" };

	private string[] _values = { "", "", "", "" };
	private Texture2D _season;

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Ignore;
		TextureFilter = TextureFilterEnum.LinearWithMipmaps;
		Resized += QueueRedraw;
	}

	/// <param name="seasonIcon">Imagen de la estación, al final de la primera fila.</param>
	public void SetValues(string moment, string location, string playTime, string pokedex, Texture2D seasonIcon)
	{
		string[] values = { moment, location, playTime, pokedex };
		if (values.SequenceEqual(_values) && seasonIcon == _season)
			return;
		_values = values;
		_season = seasonIcon;
		QueueRedraw();
	}

	/// <summary>Lo que se ve a la derecha de cada fila (pruebas).</summary>
	public string[] GetValues() => _values;

	public override void _Draw()
	{
		float row = Size.Y / Labels.Length;
		float split = Mathf.Round(Size.X * 0.32f);
		// Todo en oscuro con la sombra y encima la parte blanca, como las cabeceras del menú.
		DrawStyleBox(PartyTheme.RoundedPanel(PartyTheme.PanelDark, Radius), new Rect2(Vector2.Zero, Size));
		var white = new StyleBoxFlat { BgColor = PartyTheme.PanelWhite, CornerDetail = 10 };
		white.CornerRadiusTopRight = white.CornerRadiusBottomRight = Radius;
		DrawStyleBox(white, new Rect2(split, 0, Size.X - split, Size.Y));
		DrawColoredPolygon(new Vector2[] { new(split - 1f, 0), new(split + Slant, 0), new(split - 1f, Size.Y) }, PartyTheme.PanelDark);
		SaveText.SoftEdge(this, new Vector2(split + Slant, 0.5f), new Vector2(split - 1f, Size.Y - 0.5f), PartyTheme.PanelDark);
		for (int i = 0; i < Labels.Length; i++)
		{
			float y = row * i;
			if (i > 0)
			{
				DrawLine(new Vector2(12f, y), new Vector2(split - 8f, y), new Color(1, 1, 1, 0.16f), 1.5f);
				DrawLine(new Vector2(split + 20f, y), new Vector2(Size.X - 12f, y), new Color(0, 0, 0, 0.14f), 1.5f);
			}
			SaveText.Draw(this, new Rect2(10f, y, split - 14f, row), Labels[i], TextSize, Colors.White, HorizontalAlignment.Center);
			float right = i == 0 && _season != null ? row : 12f;
			SaveText.Draw(this, new Rect2(split + 26f, y, Size.X - split - 26f - right - 4f, row), _values[i], TextSize, PartyTheme.TextDark);
		}
		if (_season == null)
			return;
		float side = row - 14f;
		DrawTextureRect(_season, new Rect2(Size.X - side - 12f, (row - side) * 0.5f, side, side), false);
	}
}
