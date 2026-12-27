using Belium.UI.Pokemon;
using Godot;

namespace Belium.UI.Boxes;

/// <summary>Panel flotante del botón Ordenar: una fila con icono por cada opción de <see cref="BoxSortOrder"/>.</summary>
public partial class BoxSortMenu : Control
{
	[Signal] public delegate void OptionChosenEventHandler(string id);

	private const float RowHeight = 46f;
	private const float Pad = 8f;
	private const int TextSize = 28;

	private int _cursor;
	private Tween _tween;

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Stop;
		MouseDefaultCursorShape = CursorShape.PointingHand;
		Visible = false;
		Size = new Vector2(180, RowHeight * BoxSortOrder.Options.Length + Pad * 2f);
		PivotOffset = new Vector2(Size.X * 0.5f, Size.Y);
	}

	public void Open()
	{
		_cursor = 0;
		Visible = true;
		QueueRedraw();
		_tween?.Kill();
		Modulate = new Color(1, 1, 1, 0);
		Scale = new Vector2(0.94f, 0.94f);
		_tween = CreateTween().SetPauseMode(Tween.TweenPauseMode.Process).SetParallel();
		_tween.TweenProperty(this, "modulate:a", 1f, 0.12f);
		_tween.TweenProperty(this, "scale", Vector2.One, 0.18f).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
	}

	public void Close()
	{
		_tween?.Kill();
		Visible = false;
	}

	public void Step(int direction)
	{
		_cursor = Mathf.PosMod(_cursor + direction, BoxSortOrder.Options.Length);
		QueueRedraw();
	}

	public void Confirm() => EmitSignal(SignalName.OptionChosen, BoxSortOrder.Options[_cursor].Id);

	public override void _GuiInput(InputEvent e)
	{
		if (e is not InputEventMouse mouse)
			return;
		AcceptEvent();
		int row = Mathf.FloorToInt((mouse.Position.Y - Pad) / RowHeight);
		if (row < 0 || row >= BoxSortOrder.Options.Length)
			return;
		if (e is InputEventMouseMotion && row != _cursor)
		{
			_cursor = row;
			QueueRedraw();
		}
		else if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
		{
			_cursor = row;
			Confirm();
		}
	}

	public override void _Draw()
	{
		DrawStyleBox(PartyTheme.RoundedPanel(PartyTheme.PanelWhite, 16, 0.5f, 10), new Rect2(Vector2.Zero, Size));
		for (int i = 0; i < BoxSortOrder.Options.Length; i++)
		{
			var row = new Rect2(Pad, Pad + i * RowHeight, Size.X - Pad * 2f, RowHeight);
			Color ink = PartyTheme.TextDark;
			if (i == _cursor)
			{
				DrawStyleBox(PartyTheme.RoundedPanel(PartyTheme.Accent, 10, 0f), row);
				ink = Colors.White;
			}
			var icon = new Vector2(row.Position.X + 26, row.GetCenter().Y);
			(string id, string text) = BoxSortOrder.Options[i];
			if (id == BoxSortOrder.ById)
				BoxIcons.Number(this, icon, ink);
			else
				BoxIcons.Tag(this, icon, ink);
			DrawString(PartyTheme.Font, new Vector2(row.Position.X + 52, row.GetCenter().Y + 9), text, HorizontalAlignment.Left, -1, TextSize, ink);
		}
	}
}
