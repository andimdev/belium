using Godot;

namespace Belium.UI.Boxes;

/// <summary>
/// Caja del submenú de cajas: el fondo de la caja abierta y sus casillas. En esta versión las casillas están siempre
/// vacías. Al cambiar de caja, el fondo nuevo entra deslizándose sobre el anterior.
/// </summary>
public partial class BoxGrid : Control
{
	[Signal] public delegate void SlotHoveredEventHandler(int slot);

	private const float SlideSeconds = 0.22f;

	private Control _clip;
	private TextureRect _current;
	private TextureRect _previous;
	private Control _slots;
	private Tween _slide;

	/// <summary>Escala del fondo respecto a la imagen original.</summary>
	public float PageScale => Size.X / BoxLayout.BackgroundSize.X;

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Stop;
		_clip = new Control { ClipContents = true, MouseFilter = MouseFilterEnum.Ignore };
		_clip.SetAnchorsPreset(LayoutPreset.FullRect);
		AddChild(_clip);
		_previous = NewPage();
		_current = NewPage();
		_slots = new Control { MouseFilter = MouseFilterEnum.Ignore };
		_slots.SetAnchorsPreset(LayoutPreset.FullRect);
		_slots.Draw += DrawSlots;
		_clip.AddChild(_slots);
		Resized += () =>
		{
			FinishSlide();
			_slots.QueueRedraw();
		};
	}

	/// <summary>Muestra el fondo de una caja. <paramref name="direction"/>: 1 siguiente, -1 anterior, 0 sin animación.</summary>
	public void ShowPage(Texture2D background, int direction)
	{
		FinishSlide();
		_previous.Texture = _current.Texture;
		_current.Texture = background;
		if (direction == 0 || _previous.Texture == null)
			return;
		_previous.Visible = true;
		SetSlide(1f, direction);
		_slide = CreateTween().SetPauseMode(Tween.TweenPauseMode.Process);
		_slide.TweenMethod(Callable.From<float>(t => SetSlide(t, direction)), 1f, 0f, SlideSeconds)
			.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
		_slide.TweenCallback(Callable.From(FinishSlide));
	}

	/// <summary>Rectángulo de una casilla en coordenadas de este control.</summary>
	public Rect2 GetSlotRect(int slot)
	{
		Rect2 r = BoxLayout.SlotRect(slot);
		return new Rect2(r.Position * PageScale, r.Size * PageScale);
	}

	public override void _GuiInput(InputEvent e)
	{
		// Solo con movimiento real: un ratón quieto no debe quitarle el cursor al teclado.
		if (e is InputEventMouseMotion motion && motion.Relative.LengthSquared() > 0.5f
			|| e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
		{
			int slot = BoxLayout.SlotAt(((InputEventMouse)e).Position / PageScale);
			if (slot >= 0)
				EmitSignal(SignalName.SlotHovered, slot);
		}
	}

	private TextureRect NewPage()
	{
		var page = new TextureRect
		{
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.Scale,
			MouseFilter = MouseFilterEnum.Ignore,
			TextureFilter = TextureFilterEnum.Linear,
		};
		page.SetAnchorsPreset(LayoutPreset.FullRect);
		_clip.AddChild(page);
		return page;
	}

	private void SetSlide(float t, int direction)
	{
		_current.Position = new Vector2(Size.X * t * direction, 0);
		_previous.Position = new Vector2(Size.X * (t - 1f) * direction, 0);
	}

	private void FinishSlide()
	{
		_slide?.Kill();
		_slide = null;
		_current.Position = _previous.Position = Vector2.Zero;
		_previous.Visible = false;
		_previous.Texture = null;
	}

	private void DrawSlots()
	{
		var cell = new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.26f), CornerDetail = 6, AntiAliasing = true };
		cell.SetCornerRadiusAll(Mathf.RoundToInt(6 * PageScale));
		cell.SetBorderWidthAll(1);
		cell.BorderColor = new Color(1, 1, 1, 0.34f);
		// Las líneas entre casillas, algo más oscuras que el fondo: se distinguen también en las cajas claras.
		var lines = new StyleBoxFlat { BgColor = new Color(0.05f, 0.05f, 0.12f, 0.16f), CornerDetail = 6, AntiAliasing = true };
		lines.SetCornerRadiusAll(Mathf.RoundToInt(8 * PageScale));
		_slots.DrawStyleBox(lines, GetSlotRect(0).Merge(GetSlotRect(BoxLayout.SlotCount - 1)).Grow(3f * PageScale));
		for (int i = 0; i < BoxLayout.SlotCount; i++)
			_slots.DrawStyleBox(cell, GetSlotRect(i));
	}
}
