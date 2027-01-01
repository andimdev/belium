using Belium.UI.Pokemon;
using Belium.UI.Save;
using Godot;

namespace Belium.UI.Options;

/// <summary>
/// Lista que se despliega bajo una fila (<see cref="OptionEntry.IsDropdown"/>). Recorrerla no cambia nada: solo se aplica lo que se
/// elige (<see cref="Chosen"/>). Baja por la misma diagonal que las filas. Abierta ocupa toda la pantalla, así que un clic fuera la
/// cierra (<see cref="Dismissed"/>) sin llegar a lo que hay debajo. Las teclas las atiende <see cref="OptionsScreen"/>.
/// </summary>
public partial class OptionsDropdown : Control
{
	[Signal] public delegate void ChosenEventHandler(int index);
	/// <summary>El ratón ha pasado a otro valor.</summary>
	[Signal] public delegate void HoveredEventHandler(int index);
	[Signal] public delegate void DismissedEventHandler();

	private const float ItemHeight = 44f;
	private const float Padding = 7f;
	private const float RowGap = 7f;
	private const float Drop = 12f;	// lo que baja al abrirse
	private const int TextSize = 27;
	private static readonly Color Body = new(0.07f, 0.065f, 0.085f);

	private OptionsRow _row;
	private Vector2 _anchor;
	private float _shown;	// de 0 (cerrada) a 1
	private Tween _tween;

	public bool IsOpen { get; private set; }
	/// <summary>El valor señalado, todavía sin aplicar.</summary>
	public int Highlighted { get; private set; }

	private int Count => _row.Entry.Values.Length;

	public override void _Ready()
	{
		Visible = false;
		MouseFilter = MouseFilterEnum.Ignore;
	}

	public void Open(OptionsRow row)
	{
		_row = row;
		_row.SetOpen(true);
		_anchor = FieldBottom();
		IsOpen = true;
		Highlighted = row.Value;
		Visible = true;
		MouseFilter = MouseFilterEnum.Stop;
		Animate(1f);
	}

	public void Close()
	{
		if (!IsOpen)
			return;
		IsOpen = false;
		_row.SetOpen(false);
		MouseFilter = MouseFilterEnum.Ignore;
		MouseDefaultCursorShape = CursorShape.Arrow;
		Animate(0f);
		_tween.TweenCallback(Callable.From(Hide));
	}

	/// <returns>False si ya estaba en ese extremo.</returns>
	public bool Move(int by) => Highlight(Mathf.Clamp(Highlighted + by, 0, Count - 1));

	private bool Highlight(int index)
	{
		if (index == Highlighted)
			return false;
		Highlighted = index;
		QueueRedraw();
		return true;
	}

	private void Animate(float target)
	{
		_tween?.Kill();
		_tween = CreateTween().SetPauseMode(Tween.TweenPauseMode.Process).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
		_tween.TweenMethod(Callable.From<float>(Show), _shown, target, target > 0f ? 0.14f : 0.09f);
	}

	private void Show(float shown)
	{
		_shown = shown;
		QueueRedraw();
	}

	/// <summary>Sigue a su fila si la lista se desplaza o cambia el tamaño de la ventana.</summary>
	public override void _Process(double delta)
	{
		if (!Visible || FieldBottom() == _anchor)
			return;
		_anchor = FieldBottom();
		QueueRedraw();
	}

	// ---- Medidas ----

	/// <summary>Centro del borde de abajo del campo de la fila.</summary>
	private Vector2 FieldBottom() => _row.GlobalPosition - GlobalPosition + new Vector2(_row.FieldRect().GetCenter().X + _row.Slope * _row.Size.Y * 0.5f, _row.Size.Y);

	private Rect2 RectAt(float y, float height, float inset)
	{
		float width = _row.FieldRect().Size.X - inset * 2f;
		return new Rect2(_anchor.X + _row.Slope * (y + height * 0.5f) - width * 0.5f, _anchor.Y + y, width, height);
	}

	private Rect2 PanelRect() => RectAt(RowGap, Count * ItemHeight + Padding * 2f, 0f);

	/// <summary>Lo que ocupa un valor a media altura: sus lados siguen la diagonal.</summary>
	public Rect2 ItemRect(int index) => RectAt(RowGap + Padding + index * ItemHeight, ItemHeight, Padding);

	private int ItemAt(Vector2 point)
	{
		for (int i = 0; i < Count; i++)
		{
			if (Contains(ItemRect(i), point))
				return i;
		}
		return -1;
	}

	/// <summary>Si el punto cae dentro del rectángulo inclinado por la diagonal.</summary>
	private bool Contains(Rect2 rect, Vector2 point) => rect.HasPoint(point - new Vector2(_row.Slope * (point.Y - rect.GetCenter().Y), 0));

	// ---- Dibujo ----

	public override void _Draw()
	{
		if (_row == null || _shown <= 0.01f)
			return;
		DrawSetTransform(new Vector2(-_row.Slope, -1f) * Drop * (1f - _shown));
		StyleBoxFlat panel = PartyTheme.RoundedPanel(Body with { A = _shown }, 9, 0.6f * _shown, 9);
		panel.Skew = new Vector2(-_row.Slope, 0);
		panel.SetBorderWidthAll(2);
		panel.BorderColor = new Color(1, 1, 1, 0.2f * _shown);
		DrawStyleBox(panel, PanelRect());
		for (int i = 0; i < Count; i++)
		{
			Rect2 item = ItemRect(i);
			bool highlighted = i == Highlighted;
			if (highlighted)
				OptionsSlant.DrawShape(this, item.GrowIndividual(0, -2f, 0, -2f), _row.Slope, PartyTheme.Accent with { A = _shown });
			SaveText.Draw(this, item, _row.Entry.Values[i].Text, TextSize, new Color(1, 1, 1, (highlighted ? 1f : 0.72f) * _shown), HorizontalAlignment.Center);
			if (i == _row.Value)
				DrawCheck(new Vector2(item.End.X - 30f, item.GetCenter().Y), highlighted);
		}
	}

	/// <summary>La marca del valor en uso, como la del álbum elegido.</summary>
	private void DrawCheck(Vector2 center, bool highlighted)
	{
		DrawCircle(center, 12f, (highlighted ? Colors.White : PartyTheme.Accent) with { A = _shown }, true, -1f, true);
		DrawPolyline(new[] { center + new Vector2(-5.5f, 0.5f), center + new Vector2(-1.5f, 4.5f), center + new Vector2(5.5f, -4f) },
			(highlighted ? PartyTheme.Accent : Colors.White) with { A = _shown }, 3f, true);
	}

	// ---- Ratón ----

	public override void _GuiInput(InputEvent e)
	{
		if (!IsOpen)
			return;
		if (e is InputEventMouseMotion motion)
		{
			int index = ItemAt(motion.Position);
			MouseDefaultCursorShape = index >= 0 ? CursorShape.PointingHand : CursorShape.Arrow;
			// Solo si el ratón se mueve: uno quieto encima no debe quitarle la selección al teclado.
			if (index >= 0 && motion.Relative.LengthSquared() > 0.5f && Highlight(index))
				EmitSignal(SignalName.Hovered, index);
		}
		else if (e is InputEventMouseButton { Pressed: true } click)
		{
			AcceptEvent();
			int index = click.ButtonIndex == MouseButton.Left ? ItemAt(click.Position) : -1;
			if (index >= 0)
				EmitSignal(SignalName.Chosen, index);
			else if (click.ButtonIndex is MouseButton.Left or MouseButton.Right && !Contains(PanelRect(), click.Position))
				EmitSignal(SignalName.Dismissed);
		}
	}
}
