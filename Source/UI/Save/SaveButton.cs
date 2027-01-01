using Belium.UI.Pokemon;
using Godot;

namespace Belium.UI.Save;

/// <summary>Botón alargado de la pantalla de Guardado: blanco y, al elegirlo, oscuro con el borde y la flecha de selección del menú.</summary>
public partial class SaveButton : Control
{
	[Signal] public delegate void HoveredEventHandler();
	[Signal] public delegate void PressedEventHandler();

	[Export] public string Text { get; set; } = "";

	private static readonly Color Dark = new(0.07f, 0.065f, 0.085f);

	private float _selected;
	private float _press;
	private bool _disabled;
	private Tween _tween;

	/// <summary>Apagado mientras se guarda.</summary>
	public bool Disabled
	{
		get => _disabled;
		set
		{
			_disabled = value;
			Modulate = value ? new Color(0.62f, 0.62f, 0.66f) : Colors.White;
			MouseDefaultCursorShape = value ? CursorShape.Arrow : CursorShape.PointingHand;
		}
	}

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Stop;
		MouseDefaultCursorShape = CursorShape.PointingHand;
		Resized += QueueRedraw;
	}

	public void SetSelected(bool selected, bool instant = false)
	{
		_tween?.Kill();
		float target = selected ? 1f : 0f;
		if (instant)
		{
			SetSelected(target);
			return;
		}
		_tween = CreateTween().SetPauseMode(Tween.TweenPauseMode.Process).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
		_tween.TweenMethod(Callable.From<float>(SetSelected), _selected, target, 0.16f);
	}

	/// <summary>Pequeño hundimiento al pulsar (también con el teclado).</summary>
	public void Bump() => CreateTween().SetPauseMode(Tween.TweenPauseMode.Process)
		.TweenMethod(Callable.From<float>(v => { _press = v; QueueRedraw(); }), 1f, 0f, 0.22f)
		.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);

	private void SetSelected(float t)
	{
		_selected = t;
		QueueRedraw();
	}

	public override void _GuiInput(InputEvent e)
	{
		// Solo si el ratón se mueve: uno quieto encima no debe quitarle la selección al teclado.
		if (e is InputEventMouseMotion motion && motion.Relative.LengthSquared() > 0.5f)
			EmitSignal(SignalName.Hovered);
		else if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
		{
			AcceptEvent();
			EmitSignal(SignalName.Pressed);
		}
	}

	public override void _Draw()
	{
		var rect = new Rect2(new Vector2(0, 3f * _press), Size);
		StyleBoxFlat style = PartyTheme.RoundedPanel(PartyTheme.PanelWhite.Lerp(Dark, _selected), Mathf.RoundToInt(Size.Y * 0.5f), 0.5f, 6);
		if (_selected > 0.01f)
		{
			style.SetBorderWidthAll(Mathf.RoundToInt(3f * _selected));
			style.BorderColor = PartyTheme.Accent;
			style.ShadowColor = style.ShadowColor.Lerp(PartyTheme.Accent with { A = 0.45f }, _selected);
		}
		DrawStyleBox(style, rect);
		SaveText.Draw(this, rect.GrowIndividual(-20f, 0, -20f, 0), Text, 30, PartyTheme.TextDark.Lerp(Colors.White, _selected), HorizontalAlignment.Center);
		if (_selected <= 0.01f)
			return;
		float x = -36f - 8f * (1f - _selected);
		var arrow = new Vector2[] { new(x, Size.Y * 0.5f - 13f), new(x + 14f, Size.Y * 0.5f), new(x, Size.Y * 0.5f + 13f) };
		DrawPolyline(arrow, PartyTheme.Outline with { A = _selected }, 13f, true);
		DrawPolyline(arrow, new Color(1, 1, 1, _selected), 6f, true);
	}
}
