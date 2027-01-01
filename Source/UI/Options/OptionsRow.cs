using System.Linq;
using Belium.UI.Pokemon;
using Belium.UI.Save;
using Godot;

namespace Belium.UI.Options;

/// <summary>
/// Una opción: a la izquierda su nombre, cortado en diagonal, y a la derecha todos sus valores con el elegido resaltado. Si es
/// desplegable, solo el valor en uso, en un campo que abre la lista.
/// </summary>
public partial class OptionsRow : OptionsItem
{
	private const float RowHeight = 46f;
	private const int TextSize = 27;
	private const float LabelShare = 0.31f;
	private const float HelpRadius = 13f;
	private static readonly Color Pill = new(0.85f, 0.85f, 0.89f);
	private static readonly Color Other = new(0.58f, 0.58f, 0.63f);

	private bool _helpHovered;
	private bool _fieldHovered;
	private bool _open;

	private OptionsRow() { }

	public OptionsRow(OptionEntry entry) => Entry = entry;

	private bool HasHelp => Entry.Help.Length > 0;
	private float LabelWidth => Mathf.Round(Size.X * LabelShare);
	private Vector2 HelpCenter => new(Size.X - 15f - HelpRadius, Size.Y * 0.5f);

	public override float HeightFor(float width) => RowHeight;

	public Rect2 HelpRect() => HasHelp ? new Rect2(HelpCenter, Vector2.Zero).Grow(HelpRadius + 4f) : new Rect2();

	protected override bool IsHelpAt(Vector2 point) => HasHelp && HelpRect().HasPoint(point);

	/// <summary>La flecha del campo, hacia arriba mientras la lista está desplegada.</summary>
	public void SetOpen(bool open)
	{
		_open = open;
		QueueRedraw();
	}

	/// <summary>El campo de una fila desplegable.</summary>
	public Rect2 FieldRect()
	{
		float from = LabelWidth + Mathf.Abs(Slope) * Size.Y * 0.5f + 8f;
		return new Rect2(from, 0, Size.X - from - 12f, Size.Y);
	}

	protected override void SetHover(Vector2 point)
	{
		bool field = Entry.IsDropdown && FieldRect().HasPoint(point);
		if (field != _fieldHovered)
		{
			_fieldHovered = field;
			QueueRedraw();
		}
		if (IsHelpAt(point) == _helpHovered)
			return;
		_helpHovered = !_helpHovered;
		QueueRedraw();
	}

	/// <summary>Cada valor ocupa según lo que mide su texto: «Definir individualmente» necesita más que «Siempre».</summary>
	public override Rect2 ValueRect(int index)
	{
		if (Entry.IsDropdown)
			return FieldRect();
		const float padding = 34f;
		float[] widths = Entry.Values.Select(v => TextWidth(v.Text) + padding).ToArray();
		float from = LabelWidth + Mathf.Abs(Slope) * Size.Y * 0.5f + 4f;
		float total = Size.X - from - 10f - (HasHelp ? HelpRadius * 2f + 12f : 0f);
		float scale = total / widths.Sum();
		return new Rect2(from + widths.Take(index).Sum() * scale, 0, widths[index] * scale, Size.Y);
	}

	private static float TextWidth(string text) => PartyTheme.Font.GetStringSize(text, HorizontalAlignment.Left, -1, TextSize).X;

	public override void _Draw()
	{
		float t = Selected;
		StyleBoxFlat body = PartyTheme.RoundedPanel(PartyTheme.PanelWhite.Lerp(Dark, t), 9, 0.5f, 6);
		DrawStyleBox(body, new Rect2(Vector2.Zero, Size));

		// Nombre: esquinas redondas a la izquierda y corte en diagonal a la derecha.
		Color labelColor = PartyTheme.PanelDark.Lerp(PartyTheme.Accent, t);
		float half = Mathf.Abs(Slope) * Size.Y * 0.5f;
		var label = new StyleBoxFlat { BgColor = labelColor, CornerRadiusTopLeft = 9, CornerRadiusBottomLeft = 9, CornerDetail = 10 };
		DrawStyleBox(label, new Rect2(0, 0, LabelWidth - half, Size.Y));
		DrawColoredPolygon(new Vector2[] { new(LabelWidth - half - 1f, 0), new(LabelWidth + half, 0), new(LabelWidth - half, Size.Y), new(LabelWidth - half - 1f, Size.Y) }, labelColor);
		SaveText.SoftEdge(this, new Vector2(LabelWidth + half, 0), new Vector2(LabelWidth - half, Size.Y), labelColor);
		SaveText.Draw(this, new Rect2(14f, 0, LabelWidth - 28f, Size.Y), Entry.Title, TextSize, Colors.White, HorizontalAlignment.Center);

		if (Entry.IsDropdown)
			DrawField(t);
		else
			DrawValues(t);

		if (HasHelp)
		{
			Color ink = _helpHovered ? PartyTheme.Accent : PartyTheme.PanelDark.Lerp(Colors.White, t);
			DrawCircle(HelpCenter, HelpRadius, ink, true, -1f, true);
			SaveText.Draw(this, new Rect2(HelpCenter - new Vector2(HelpRadius, HelpRadius), Vector2.One * HelpRadius * 2f), "?", 24,
				_helpHovered ? Colors.White : Colors.White.Lerp(Dark, t), HorizontalAlignment.Center);
		}
		DrawArrow(Size.Y * 0.5f);
	}

	private void DrawValues(float t)
	{
		for (int i = 0; i < Entry.Values.Length; i++)
		{
			Rect2 cell = ValueRect(i);
			string text = Entry.Values[i].Text;
			bool chosen = i == Value && Entry.IsEditable;
			if (chosen)
			{
				float width = Mathf.Min(TextWidth(text) + 30f, cell.Size.X - 4f);
				OptionsSlant.DrawShape(this, new Rect2(cell.GetCenter().X - width * 0.5f, 7f, width, Size.Y - 14f), Slope, Pill.Lerp(PartyTheme.Accent, t));
			}
			Color color = chosen ? PartyTheme.TextDark.Lerp(Colors.White, t) : Other.Lerp(new Color(1, 1, 1, 0.56f), t);
			SaveText.Draw(this, cell.GrowIndividual(-6f, 0, -6f, 0), text, TextSize, color, HorizontalAlignment.Center);
		}
	}

	private void DrawField(float t)
	{
		const float buttonWidth = 46f;
		Rect2 field = FieldRect().GrowIndividual(0, -7f, 0, -7f);
		Color fill = Pill.Lerp(new Color(0.23f, 0.22f, 0.26f), t);
		OptionsSlant.DrawShape(this, field, Slope, _fieldHovered || _open ? fill.Lightened(0.12f) : fill);
		var button = new Rect2(field.End.X - buttonWidth, field.Position.Y, buttonWidth, field.Size.Y);
		OptionsSlant.DrawShape(this, button, Slope, PartyTheme.PanelDark.Lerp(PartyTheme.Accent, t));
		PartyTheme.DrawArrow(this, button.GetCenter(), 8f, _open ? Vector2.Up : Vector2.Down, Colors.White);
		SaveText.Draw(this, field, Entry.Values[Value].Text, TextSize, PartyTheme.TextDark.Lerp(Colors.White, t), HorizontalAlignment.Center);
	}
}
