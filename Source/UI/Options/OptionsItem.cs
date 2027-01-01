using Belium.UI.Pokemon;
using Godot;

namespace Belium.UI.Options;

/// <summary>
/// Una pieza de la lista de Opciones (<see cref="OptionsList"/>): una fila, las tarjetas de los álbumes o el título de una
/// categoría. La lista la coloca; ella solo se dibuja y avisa del ratón.
/// </summary>
public abstract partial class OptionsItem : Control
{
	/// <summary>El ratón se mueve por encima.</summary>
	[Signal] public delegate void HoveredEventHandler();
	/// <summary>Se ha pulsado un valor.</summary>
	[Signal] public delegate void ValuePressedEventHandler(int index);
	[Signal] public delegate void HelpPressedEventHandler();

	/// <summary>Cuerpo de la fila elegida.</summary>
	protected static readonly Color Dark = new(0.07f, 0.065f, 0.085f);

	private Tween _tween;

	/// <summary>Null en el título de una categoría, que no se puede elegir.</summary>
	public OptionEntry Entry { get; protected init; }
	public int Value { get; private set; }
	/// <summary>Pendiente de los cortes inclinados (<see cref="OptionsSlant"/>).</summary>
	public float Slope { get; private set; }
	/// <summary>De 0 (sin elegir) a 1.</summary>
	protected float Selected { get; private set; }

	/// <summary>Alto que pide con ese ancho.</summary>
	public abstract float HeightFor(float width);

	public override void _Ready()
	{
		// Pass: la rueda del ratón llega a la lista.
		MouseFilter = MouseFilterEnum.Pass;
		MouseExited += () => SetHover(new Vector2(-1, -1));
		Resized += QueueRedraw;
	}

	public void SetSlope(float slope)
	{
		if (Mathf.IsEqualApprox(slope, Slope))
			return;
		Slope = slope;
		QueueRedraw();
	}

	public void SetValue(int value)
	{
		Value = value;
		QueueRedraw();
	}

	public void SetSelected(bool selected, bool instant)
	{
		_tween?.Kill();
		float target = selected ? 1f : 0f;
		if (instant)
		{
			SetSelected(target);
			return;
		}
		_tween = CreateTween().SetPauseMode(Tween.TweenPauseMode.Process).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
		_tween.TweenMethod(Callable.From<float>(SetSelected), Selected, target, 0.16f);
	}

	private void SetSelected(float t)
	{
		Selected = t;
		QueueRedraw();
	}

	/// <summary>Zona de un valor que se puede pulsar.</summary>
	public abstract Rect2 ValueRect(int index);

	protected virtual bool IsHelpAt(Vector2 point) => false;

	protected virtual void SetHover(Vector2 point) { }

	public override void _GuiInput(InputEvent e)
	{
		if (Entry == null)
			return;
		if (e is InputEventMouseMotion motion)
		{
			SetHover(motion.Position);
			bool help = IsHelpAt(motion.Position);
			MouseDefaultCursorShape = help || ValueAt(motion.Position) >= 0 ? CursorShape.PointingHand : CursorShape.Arrow;
			// Solo si el ratón se mueve: uno quieto encima no debe quitarle la selección al teclado.
			if (motion.Relative.LengthSquared() > 0.5f)
				EmitSignal(SignalName.Hovered);
		}
		else if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } click)
		{
			AcceptEvent();
			if (IsHelpAt(click.Position))
				EmitSignal(SignalName.HelpPressed);
			else if (ValueAt(click.Position) is >= 0 and int value)
				EmitSignal(SignalName.ValuePressed, value);
		}
	}

	private int ValueAt(Vector2 point)
	{
		if (Entry.IsEditable)
			for (int i = 0; i < Entry.Values.Length; i++)
				if (ValueRect(i).HasPoint(point))
					return i;
		return -1;
	}

	/// <summary>La flecha de la fila elegida, como la de los botones de Guardado. Sobresale por la izquierda.</summary>
	protected void DrawArrow(float y)
	{
		if (Selected <= 0.01f)
			return;
		float x = -20f - 10f * (1f - Selected);
		var arrow = new Vector2[] { new(x, y - 13f), new(x + 14f, y), new(x, y + 13f) };
		DrawPolyline(arrow, PartyTheme.Outline with { A = Selected }, 13f, true);
		DrawPolyline(arrow, new Color(1, 1, 1, Selected), 6f, true);
	}
}
