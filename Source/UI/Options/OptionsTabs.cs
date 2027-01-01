using System;
using Belium.UI.Pokemon;
using Belium.UI.Save;
using Godot;

namespace Belium.UI.Options;

/// <summary>Las categorías, en pestañas inclinadas: se ve en cuál se está y se salta a otra con Q y E o pulsándola.</summary>
public partial class OptionsTabs : Control
{
	[Signal] public delegate void CategoryPressedEventHandler(int index);

	private const float KeySpace = 46f;
	private const float Gap = 6f;
	private const int TextSize = 26;
	private static readonly OptionCategory[] Categories = OptionsCatalog.Categories;

	private PartyKeyChip _previous;
	private PartyKeyChip _next;
	private float _slope;
	private int _current;
	private int _hovered = -1;

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Stop;
		_previous = GetNode<PartyKeyChip>("KeyQ");
		_next = GetNode<PartyKeyChip>("KeyE");
		MouseExited += () => SetHovered(-1);
	}

	public void Place(Rect2 area, float slope)
	{
		_slope = slope;
		Position = area.Position;
		Size = area.Size;
		_previous.Size = _previous.CustomMinimumSize;
		_next.Size = _next.CustomMinimumSize;
		_previous.Position = new Vector2(0, Mathf.Round((Size.Y - _previous.Size.Y) * 0.5f));
		_next.Position = new Vector2(Size.X - _next.Size.X, _previous.Position.Y);
		QueueRedraw();
	}

	public void SetCurrent(int index)
	{
		if (index == _current)
			return;
		_current = index;
		QueueRedraw();
	}

	public Rect2 TabRect(int index)
	{
		float width = (Size.X - KeySpace * 2f - Gap * (Categories.Length - 1)) / Categories.Length;
		return new Rect2(KeySpace + index * (width + Gap), 0, width, Size.Y);
	}

	private void SetHovered(int index)
	{
		if (index == _hovered)
			return;
		_hovered = index;
		MouseDefaultCursorShape = index >= 0 ? CursorShape.PointingHand : CursorShape.Arrow;
		QueueRedraw();
	}

	private int TabAt(Vector2 point)
	{
		point.X -= _slope * (point.Y - Size.Y * 0.5f);	// los cortes son inclinados
		return Array.FindIndex(Categories, c => TabRect(Array.IndexOf(Categories, c)).HasPoint(point));
	}

	public override void _GuiInput(InputEvent e)
	{
		if (e is InputEventMouseMotion motion)
			SetHovered(TabAt(motion.Position));
		else if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } click && TabAt(click.Position) is >= 0 and int index)
		{
			AcceptEvent();
			EmitSignal(SignalName.CategoryPressed, index);
		}
	}

	public override void _Draw()
	{
		for (int i = 0; i < Categories.Length; i++)
		{
			Rect2 tab = TabRect(i);
			bool current = i == _current;
			OptionsSlant.DrawShape(this, new Rect2(tab.Position + new Vector2(0, 4f), tab.Size), _slope, new Color(0.02f, 0.02f, 0.035f, 0.3f));
			OptionsSlant.DrawShape(this, tab, _slope, current ? PartyTheme.Accent : PartyTheme.PanelDark.Lightened(i == _hovered ? 0.16f : 0f));
			if (current)
				OptionsSlant.DrawShape(this, new Rect2(tab.Position.X + _slope * (tab.Size.Y * 0.5f - 2f), tab.End.Y - 4f, tab.Size.X, 4f), _slope, Colors.White);
			SaveText.Draw(this, tab.GrowIndividual(-16f, 0, -16f, 0), Categories[i].Title, TextSize, new Color(1, 1, 1, current ? 1f : 0.78f), HorizontalAlignment.Center);
		}
	}
}
