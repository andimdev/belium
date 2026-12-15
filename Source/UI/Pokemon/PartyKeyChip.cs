using Godot;

namespace Belium.UI.Pokemon;

/// <summary>
/// Tecla del pie de pantalla del submenú Pokémon, igual que las del menú principal: con texto (<see cref="KeyText"/>)
/// o con una flecha (<see cref="ArrowDirection"/>, si no hay texto). Nodo de la escena
/// <c>Scenes/GUI/sub_menu_pokemon.tscn</c>.
/// </summary>
[Tool]
public partial class PartyKeyChip : Control
{
	private string _text = "";
	private Vector2 _arrow = Vector2.Up;

	[Export]
	public string KeyText
	{
		get => _text;
		set
		{
			_text = value ?? "";
			UpdateSize();
			QueueRedraw();
		}
	}

	[Export]
	public Vector2 ArrowDirection
	{
		get => _arrow;
		set
		{
			_arrow = value;
			QueueRedraw();
		}
	}

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Ignore;
		SizeFlagsVertical = SizeFlags.ShrinkCenter;
		UpdateSize();
	}

	private void UpdateSize()
	{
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
