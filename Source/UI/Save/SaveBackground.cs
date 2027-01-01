using Godot;

namespace Belium.UI.Save;

/// <summary>
/// Fondo de la pantalla de Guardado: dos lados separados por una banda diagonal, con los colores del personaje. Dibujado
/// como el del menú (Scripts/menu_background.gd), con sus velos diagonales y destellos. Es opaco: el mapa no se ve detrás.
/// </summary>
public partial class SaveBackground : Control
{
	private SavePalette _palette = SavePalette.Of("");
	private readonly Vector3[] _sparkles = new Vector3[64];
	private GradientTexture2D _glow;

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Ignore;
		TextureFilter = TextureFilterEnum.Linear;
		var random = new RandomNumberGenerator { Seed = 201202 };
		for (int i = 0; i < _sparkles.Length; i++)
			_sparkles[i] = new Vector3(random.RandfRange(0.42f, 0.99f), random.RandfRange(0.02f, 0.92f), random.Randf());
		Resized += QueueRedraw;
	}

	public void SetPalette(SavePalette palette)
	{
		_palette = palette;
		_glow = new GradientTexture2D
		{
			Width = 256,
			Height = 256,
			Fill = GradientTexture2D.FillEnum.Radial,
			FillFrom = new Vector2(0.5f, 0.5f),
			FillTo = new Vector2(1f, 0.5f),
			Gradient = new Gradient
			{
				InterpolationMode = Gradient.InterpolationModeEnum.Cubic,
				Offsets = new[] { 0f, 1f },
				Colors = new[] { palette.Glow with { A = 0.42f }, palette.Glow with { A = 0f } },
			},
		};
		QueueRedraw();
	}

	public override void _Draw()
	{
		float w = Size.X;
		float h = Size.Y;
		if (w <= 0 || h <= 0)
			return;
		DrawPolygon(new Vector2[] { new(0, 0), new(w, 0), new(w, h), new(0, h) }, _palette.Right);
		if (_glow != null)
			DrawTextureRect(_glow, new Rect2(w * 0.8f - h * 0.7f, h * 0.36f - h * 0.7f, h * 1.4f, h * 1.4f), false);

		// Velos diagonales que dan profundidad al lado derecho.
		Color veil = _palette.Glow with { A = 0.13f };
		DrawColoredPolygon(new Vector2[] { new(w * 0.56f, 0), new(w * 0.7f, 0), new(w * 0.95f, h), new(w * 0.81f, h) }, veil);
		DrawColoredPolygon(new Vector2[] { new(w * 0.84f, 0), new(w, 0), new(w, h * 0.64f) }, _palette.Right[2] with { A = 0.34f });
		foreach (Vector3 s in _sparkles)
			DrawCircle(new Vector2(s.X * w, s.Y * h), 1f + s.Z * 2.2f, new Color(1, 1, 1, 0.1f + s.Z * 0.18f), true, -1f, true);

		DrawColoredPolygon(Slanted(0.4f), _palette.Band);
		DrawPolyline(new Vector2[] { new(w * 0.4f, 0), new(w * 0.65f, h) }, new Color(1, 1, 1, 0.16f), 2f, true);
		SaveText.SoftEdge(this, new Vector2(w * 0.26f, 0), new Vector2(w * 0.51f, h), _palette.LeftBottom.Lerp(_palette.LeftTop, 0.5f));
		DrawPolygon(Slanted(0.26f), new[] { _palette.LeftTop, _palette.LeftTop, _palette.LeftBottom, _palette.LeftBottom });
		DrawColoredPolygon(new Vector2[] { new(0, 0), new(w * 0.13f, 0), new(0, h * 0.52f) }, new Color(1, 1, 1, 0.07f));

		// Lo que cae a la izquierda de la diagonal, desde un punto del borde de arriba.
		Vector2[] Slanted(float top) => new Vector2[] { new(0, 0), new(w * top, 0), new(w * (top + 0.25f), h), new(0, h) };
	}
}
