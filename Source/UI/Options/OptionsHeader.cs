using Belium.UI.Pokemon;
using Belium.UI.Save;
using Godot;

namespace Belium.UI.Options;

/// <summary>Título de una categoría dentro de la lista.</summary>
public partial class OptionsHeader : OptionsItem
{
	private const int TextSize = 28;

	private readonly string _title = "";

	private OptionsHeader() { }

	public OptionsHeader(string title) => _title = title.ToUpperInvariant();

	public override float HeightFor(float width) => 32f;

	public override Rect2 ValueRect(int index) => new();

	public override void _Draw()
	{
		OptionsSlant.DrawShape(this, new Rect2(6f, 6f, 7f, Size.Y - 12f), Slope, Colors.White);
		OptionsSlant.DrawShape(this, new Rect2(17f, 6f, 4f, Size.Y - 12f), Slope, new Color(1, 1, 1, 0.7f));
		float width = PartyTheme.Font.GetStringSize(_title, HorizontalAlignment.Left, -1, TextSize).X;
		SaveText.Draw(this, new Rect2(32f, 0, width + 4f, Size.Y), _title, TextSize, Colors.White, outline: 5, outlineColor: PartyTheme.Outline with { A = 0.45f });
		float y = Size.Y * 0.5f + 1f;
		DrawPolygon(new Vector2[] { new(46f + width, y - 1f), new(Size.X, y - 1f), new(Size.X, y + 1f), new(46f + width, y + 1f) },
			new[] { new Color(1, 1, 1, 0.6f), new Color(1, 1, 1, 0f), new Color(1, 1, 1, 0f), new Color(1, 1, 1, 0.6f) });
	}
}
