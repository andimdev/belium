using Belium.UI.Pokemon;
using Godot;

namespace Belium.UI.Boxes;

/// <summary>
/// Botones debajo de la caja: tipo de selección (simple o múltiple), Ordenar y Buscar, con el estilo del rótulo EQUIPO:
/// bloque oscuro en diagonal con el icono y panel blanco con el texto. Solo dibuja y avisa; lo que hace cada uno lo
/// decide <see cref="BoxScreen"/>.
/// </summary>
public partial class BoxActionBar : Control
{
	[Signal] public delegate void HoveredEventHandler(int button);
	[Signal] public delegate void PressedEventHandler(int button);

	public const int Select = 0;
	public const int Sort = 1;
	public const int Search = 2;
	public const int Count = 3;
	public const int Radius = 14;

	private const float Gap = 12f;
	private const float Accent = 58f;
	private const float Slant = 20f;
	private const int TextSize = 30;
	private static readonly string[] Texts = { "", "ORDENAR", "BUSCAR" };
	/// <summary>Reparto del ancho: el primero solo lleva icono.</summary>
	private static readonly float[] Weights = { 92f, 200f, 180f };

	private readonly float[] _press = new float[Count];
	private bool _multiple;
	private int _open = -1;

	/// <summary>Selección múltiple activa: cambia el icono y el fondo del primer botón.</summary>
	public bool Multiple
	{
		get => _multiple;
		set
		{
			_multiple = value;
			QueueRedraw();
		}
	}

	/// <summary>Botón cuyo panel está abierto (-1 ninguno): su bloque se ve en el color de selección.</summary>
	public int OpenButton
	{
		set
		{
			_open = value;
			QueueRedraw();
		}
	}

	/// <summary>Apagados: hay Pokémon moviéndose.</summary>
	public bool Disabled
	{
		get => _disabled;
		set
		{
			_disabled = value;
			Modulate = value ? new Color(1, 1, 1, 0.45f) : Colors.White;
		}
	}
	private bool _disabled;

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Stop;
		Resized += QueueRedraw;
	}

	/// <summary>Rectángulo de un botón en coordenadas de este control. Los tres juntos ocupan todo el ancho.</summary>
	public Rect2 GetButtonRect(int button)
	{
		float left = Edge(button);
		return new Rect2(left, 0, Edge(button + 1) - Gap - left, Size.Y);
	}

	private float Edge(int button)
	{
		float total = 0f;
		float before = 0f;
		for (int i = 0; i < Count; i++)
		{
			total += Weights[i];
			if (i < button)
				before += Weights[i];
		}
		return Mathf.Round(before / total * (Size.X - Gap * (Count - 1)) + Gap * button);
	}

	/// <summary>Pequeño hundimiento al pulsar (también con el teclado).</summary>
	public void Bump(int button)
	{
		CreateTween().SetPauseMode(Tween.TweenPauseMode.Process)
			.TweenMethod(Callable.From<float>(v => { _press[button] = v; QueueRedraw(); }), 1f, 0f, 0.22f)
			.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
	}

	public override void _GuiInput(InputEvent e)
	{
		if (e is not InputEventMouse mouse)
			return;
		int button = ButtonAt(mouse.Position);
		MouseDefaultCursorShape = button >= 0 ? CursorShape.PointingHand : CursorShape.Arrow;
		if (button < 0 || _disabled)
			return;
		if (e is InputEventMouseMotion motion && motion.Relative.LengthSquared() > 0.5f)
			EmitSignal(SignalName.Hovered, button);
		else if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
		{
			AcceptEvent();
			EmitSignal(SignalName.Pressed, button);
		}
	}

	private int ButtonAt(Vector2 point)
	{
		for (int i = 0; i < Count; i++)
		{
			if (GetButtonRect(i).HasPoint(point))
				return i;
		}
		return -1;
	}

	public override void _Draw()
	{
		for (int i = 0; i < Count; i++)
		{
			Rect2 rect = GetButtonRect(i);
			rect.Position += new Vector2(0, 3f * _press[i]);
			bool active = i == _open || i == Select && _multiple;
			Color block = (active ? PartyTheme.Accent : PartyTheme.PanelDark).Lerp(PartyTheme.Accent, _press[i]);
			DrawStyleBox(PartyTheme.RoundedPanel(block, Radius), rect);
			if (i == Select)
			{
				if (_multiple)
					BoxIcons.Multiple(this, rect.GetCenter(), Colors.White);
				else
					BoxIcons.Single(this, rect.GetCenter(), Colors.White, block);
				continue;
			}
			DrawWhiteSide(this, rect, Accent, Slant, block);
			var icon = new Vector2(rect.Position.X + Accent * 0.5f + 5f, rect.GetCenter().Y);
			if (i == Sort)
				BoxIcons.Sort(this, icon, Colors.White);
			else
				BoxIcons.Search(this, icon, Colors.White);
			float left = rect.Position.X + Accent + Slant * 0.5f;
			DrawString(PartyTheme.Font, new Vector2(left, rect.GetCenter().Y + 10), Texts[i], HorizontalAlignment.Center,
				rect.End.X - left - 6f, TextSize, PartyTheme.TextDark);
		}
	}

	/// <summary>Parte blanca de un panel oscuro redondeado, cortada en diagonal como en el rótulo EQUIPO.</summary>
	public static void DrawWhiteSide(CanvasItem ci, Rect2 rect, float accent, float slant, Color block)
	{
		var white = new StyleBoxFlat { BgColor = PartyTheme.PanelWhite, CornerDetail = 10, AntiAliasing = true };
		white.CornerRadiusTopRight = white.CornerRadiusBottomRight = Radius;
		ci.DrawStyleBox(white, new Rect2(rect.Position + new Vector2(accent, 0), rect.Size - new Vector2(accent, 0)));
		float x = rect.Position.X + accent;
		ci.DrawColoredPolygon(new[]
		{
			new Vector2(x - 2, rect.Position.Y), new Vector2(x + slant, rect.Position.Y), new Vector2(x, rect.End.Y), new Vector2(x - 2, rect.End.Y),
		}, block);
	}
}
