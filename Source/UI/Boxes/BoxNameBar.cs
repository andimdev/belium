using Belium.UI.Pokemon;
using Godot;

namespace Belium.UI.Boxes;

/// <summary>Parte de arriba de la caja: su tira con el nombre y una flecha a cada lado para cambiar de caja.</summary>
public partial class BoxNameBar : Control
{
	/// <summary>Pulsación en una flecha: -1 anterior, 1 siguiente.</summary>
	[Signal] public delegate void StepRequestedEventHandler(int direction);
	/// <summary>El ratón está sobre la tira.</summary>
	[Signal] public delegate void PlateHoveredEventHandler();

	private const float ArrowWidth = 44f;
	private const float ArrowGap = 8f;
	private const int NameSize = 32;
	private const int MinNameSize = 18;

	private TextureRect _plate;
	private Label _name;
	private Arrow _left;
	private Arrow _right;

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Ignore;
		_plate = new TextureRect
		{
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.Scale,
			MouseFilter = MouseFilterEnum.Stop,
			TextureFilter = TextureFilterEnum.Linear,
		};
		_plate.GuiInput += e =>
		{
			if (e is InputEventMouseMotion motion && motion.Relative.LengthSquared() > 0.5f)
				EmitSignal(SignalName.PlateHovered);
		};
		AddChild(_plate);
		_name = new Label
		{
			LabelSettings = PartyTheme.Label(NameSize, Colors.White, 7, PartyTheme.Outline with { A = 0.8f }, true),
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			ClipText = true,
			MouseFilter = MouseFilterEnum.Ignore,
		};
		AddChild(_name);
		_left = AddArrow(-1);
		_right = AddArrow(1);
		Resized += Layout;
		Layout();
	}

	public void SetBox(string boxName, Texture2D plate)
	{
		_plate.Texture = plate;
		_name.Text = boxName;
		FitName();
	}

	/// <summary>Con una sola caja abierta no hay flechas.</summary>
	public void SetArrowsVisible(bool visible) => _left.Visible = _right.Visible = visible;

	/// <summary>Pequeño empujón de la flecha usada (también con el teclado).</summary>
	public void Bump(int direction) => (direction < 0 ? _left : _right).Bump();

	/// <summary>Rectángulo de la tira en coordenadas de este control.</summary>
	public Rect2 GetPlateRect() => new(_plate.Position, _plate.Size);

	/// <summary>Solo pruebas: rectángulo global de una flecha (-1 izquierda, 1 derecha).</summary>
	public Rect2 GetArrowRect(int direction) => (direction < 0 ? _left : _right).GetGlobalRect();

	private Arrow AddArrow(int direction)
	{
		var arrow = new Arrow { Direction = direction };
		arrow.Pressed += () => EmitSignal(SignalName.StepRequested, direction);
		AddChild(arrow);
		return arrow;
	}

	private void Layout()
	{
		float plateWidth = Mathf.Min(BoxLayout.NamePlateSize.X, Size.X - (ArrowWidth + ArrowGap) * 2f);
		_plate.Size = new Vector2(plateWidth, Size.Y);
		_plate.Position = new Vector2((Size.X - plateWidth) * 0.5f, 0);
		_name.Position = _plate.Position + new Vector2(14, 0);
		_name.Size = new Vector2(plateWidth - 28, Size.Y);
		_left.SetArea(new Rect2(_plate.Position.X - ArrowGap - ArrowWidth, 0, ArrowWidth, Size.Y));
		_right.SetArea(new Rect2(_plate.Position.X + plateWidth + ArrowGap, 0, ArrowWidth, Size.Y));
		FitName();
	}

	private void FitName()
	{
		int size = NameSize;
		while (size > MinNameSize && PartyTheme.Font.GetStringSize(_name.Text, HorizontalAlignment.Left, -1, size).X > _name.Size.X)
			size--;
		_name.LabelSettings.FontSize = size;
	}

	/// <summary>Flecha de navegación: panel oscuro del menú que pasa al color de selección con el ratón encima.</summary>
	private partial class Arrow : Control
	{
		public int Direction { get; init; }
		public event System.Action Pressed;

		private bool _hover;
		private float _bump;
		private Tween _tween;

		public override void _Ready()
		{
			MouseFilter = MouseFilterEnum.Stop;
			MouseDefaultCursorShape = CursorShape.PointingHand;
			MouseEntered += () => SetHover(true);
			MouseExited += () => SetHover(false);
		}

		public void SetArea(Rect2 area)
		{
			Position = area.Position;
			Size = area.Size;
			QueueRedraw();
		}

		public void Bump()
		{
			_tween?.Kill();
			_tween = CreateTween().SetPauseMode(Tween.TweenPauseMode.Process);
			_tween.TweenMethod(Callable.From<float>(v => { _bump = v; QueueRedraw(); }), 1f, 0f, 0.25f)
				.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
		}

		public override void _GuiInput(InputEvent e)
		{
			if (e is not InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
				return;
			AcceptEvent();
			Pressed?.Invoke();
		}

		public override void _Draw()
		{
			Color color = PartyTheme.PanelDark.Lerp(PartyTheme.Accent, _hover ? 1f : _bump);
			DrawStyleBox(PartyTheme.RoundedPanel(color, 14, 0.5f, 6), new Rect2(Vector2.Zero, Size));
			Vector2 center = Size * 0.5f + new Vector2(Direction * (1f + 5f * _bump), 0);
			PartyTheme.DrawArrow(this, center, 13, new Vector2(Direction, 0), Colors.White);
		}

		private void SetHover(bool hover)
		{
			_hover = hover;
			QueueRedraw();
		}
	}
}
