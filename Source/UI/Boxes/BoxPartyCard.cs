using Belium.UI.Pokemon;
using Godot;

namespace Belium.UI.Boxes;

/// <summary>
/// Hueco del equipo en el submenú de cajas: versión compacta de <see cref="PokemonPartyCard"/> con la Poké Ball, el
/// arte, el nombre, el sexo y el nivel. Un hueco vacío queda como un marco tenue y no admite el cursor.
/// </summary>
public partial class BoxPartyCard : Control
{
	[Signal] public delegate void HoveredEventHandler(int slot);
	/// <summary>Clic izquierdo o derecho (después de <c>Hovered</c>).</summary>
	[Signal] public delegate void ClickedEventHandler(int slot);
	[Signal] public delegate void MenuRequestedEventHandler(int slot);

	private const float Inset = 5f;
	private const float ArtSide = 86f;
	private const float TextLeft = 96f;
	private const float TextRight = 14f;
	private const float NameHeight = 34f;
	private const int NameSize = 27;
	private const int MinNameSize = 17;
	private const float BallRadius = 12f;

	public int Slot { get; init; }
	public PartySlotData Data { get; private set; }

	/// <summary>Mientras se mueve un Pokémon, los puestos vacíos también admiten el cursor.</summary>
	public bool AcceptsEmpty { get; set; }

	/// <summary>Un grupo va a ocupar este puesto.</summary>
	public bool Marked
	{
		get => _marked;
		set
		{
			if (_marked == value)
				return;
			_marked = value;
			_mark.Visible = value;
		}
	}

	/// <summary>El cursor lleva a este Pokémon: la tarjeta conserva su PNG, algo oscurecida.</summary>
	public bool Moving
	{
		set => Modulate = value ? new Color(0.66f, 0.66f, 0.7f) : Colors.White;
	}

	/// <summary>Dónde se dibuja el arte, en coordenadas de la tarjeta.</summary>
	public Rect2 GetArtRect() => new(_artClip.Position + _art.Position, _art.Size);

	private bool _marked;
	private Control _mark;
	private ColorRect _inner;
	private ShaderMaterial _innerMaterial;
	private ShaderMaterial _greyMaterial;
	private Control _artClip;
	private TextureRect _art;
	private Control _overlay;
	private Label _name;
	private Label _level;

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Stop;
		_innerMaterial = new ShaderMaterial { Shader = ResourceLoader.Load<Shader>("res://Shaders/UI/party_card.gdshader") };
		_greyMaterial = new ShaderMaterial { Shader = ResourceLoader.Load<Shader>("res://Shaders/UI/grayscale.gdshader") };
		_inner = new ColorRect { Position = new Vector2(Inset, Inset), Material = _innerMaterial, MouseFilter = MouseFilterEnum.Ignore };
		AddChild(_inner);
		_artClip = new Control { ClipContents = true, MouseFilter = MouseFilterEnum.Ignore };
		AddChild(_artClip);
		_art = new TextureRect
		{
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			Size = new Vector2(ArtSide, ArtSide),
			FlipH = true,	// el arte oficial mira a la izquierda: en espejo mira hacia la caja
			TextureFilter = TextureFilterEnum.LinearWithMipmaps,
			MouseFilter = MouseFilterEnum.Ignore,
		};
		_artClip.AddChild(_art);
		_overlay = new Control { MouseFilter = MouseFilterEnum.Ignore, TextureFilter = TextureFilterEnum.LinearWithMipmaps };
		_overlay.SetAnchorsPreset(LayoutPreset.FullRect);
		_overlay.Draw += DrawOverlay;
		AddChild(_overlay);
		_name = NewLabel(NameSize);
		_level = NewLabel(21);
		_mark = new Control { MouseFilter = MouseFilterEnum.Ignore, Visible = false };
		_mark.SetAnchorsPreset(LayoutPreset.FullRect);
		_mark.Draw += DrawMark;
		AddChild(_mark);
		Resized += Layout;
		Layout();
		ApplyData();
	}

	/// <summary>Pone el Pokémon de este hueco (null = vacío).</summary>
	public void SetData(PartySlotData data)
	{
		Data = data;
		if (IsNodeReady())
			ApplyData();
	}

	public override void _GuiInput(InputEvent e)
	{
		if (Data == null && !AcceptsEmpty)
			return;
		if (e is InputEventMouseMotion motion && motion.Relative.LengthSquared() > 0.5f)
			EmitSignal(SignalName.Hovered, Slot);
		else if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left or MouseButton.Right, Pressed: true } button)
		{
			EmitSignal(SignalName.Hovered, Slot);
			EmitSignal(button.ButtonIndex == MouseButton.Left ? SignalName.Clicked : SignalName.MenuRequested, Slot);
		}
	}

	public override void _Draw()
	{
		var rect = new Rect2(Vector2.Zero, Size);
		if (Data != null)
		{
			DrawStyleBox(PartyTheme.RoundedPanel(PartyTheme.PanelWhite, 16, 0.5f, 6), rect);
			return;
		}
		StyleBoxFlat empty = PartyTheme.RoundedPanel(new Color(1, 1, 1, 0.08f), 16, 0f);
		empty.SetBorderWidthAll(2);
		empty.BorderColor = new Color(1, 1, 1, 0.3f);
		DrawStyleBox(empty, rect);
		Vector2 c = Size * 0.5f;
		var line = new Color(1, 1, 1, 0.26f);
		DrawArc(c, 15, 0, Mathf.Tau, 32, line, 2.5f, true);
		DrawLine(c - new Vector2(15, 0), c - new Vector2(5, 0), line, 2.5f, true);
		DrawLine(c + new Vector2(5, 0), c + new Vector2(15, 0), line, 2.5f, true);
		DrawArc(c, 5, 0, Mathf.Tau, 24, line, 2.5f, true);
	}

	private void DrawMark()
	{
		StyleBoxFlat frame = PartyTheme.RoundedPanel(new Color(PartyTheme.Accent, 0.26f), 16, 0f);
		frame.SetBorderWidthAll(4);
		frame.BorderColor = PartyTheme.Accent;
		_mark.DrawStyleBox(frame, new Rect2(Vector2.Zero, Size));
	}

	private Label NewLabel(int fontSize)
	{
		var label = new Label
		{
			LabelSettings = PartyTheme.Label(fontSize, Colors.White, 3, new Color(0.04f, 0.035f, 0.07f, 0.75f), true),
			VerticalAlignment = VerticalAlignment.Center,
			ClipText = true,
			MouseFilter = MouseFilterEnum.Ignore,
		};
		AddChild(label);
		return label;
	}

	private void Layout()
	{
		_inner.Size = Size - new Vector2(Inset, Inset) * 2f;
		_innerMaterial.SetShaderParameter("rect_size", _inner.Size);
		_artClip.Position = new Vector2(Inset, Inset);
		_artClip.Size = new Vector2(TextLeft - Inset, Size.Y - Inset * 2f);
		_art.Position = new Vector2(2, (_artClip.Size.Y - ArtSide) * 0.5f + 4f);
		float textWidth = Size.X - TextLeft - TextRight;
		float top = (Size.Y - NameHeight - 26f) * 0.5f;
		_name.Position = new Vector2(TextLeft, top);
		_name.Size = new Vector2(textWidth, NameHeight);
		_level.Position = new Vector2(TextLeft, top + NameHeight - 2f);
		_level.Size = new Vector2(textWidth, 26);
		FitName();
		QueueRedraw();
	}

	private void ApplyData()
	{
		bool shown = Data != null;
		_inner.Visible = _artClip.Visible = _overlay.Visible = _name.Visible = _level.Visible = shown;
		MouseDefaultCursorShape = shown ? CursorShape.PointingHand : CursorShape.Arrow;
		if (shown)
		{
			Color type = Data.PrimaryTypeColor;
			_innerMaterial.SetShaderParameter("color_left", type.Darkened(0.72f));
			_innerMaterial.SetShaderParameter("color_right", type.Darkened(0.12f));
			_innerMaterial.SetShaderParameter("fainted", Data.IsFainted ? 1f : 0f);
			_art.Texture = Data.Art;
			_art.Material = Data.IsFainted ? _greyMaterial : null;
			_name.Text = Data.Name;
			_level.Text = $"Nv. {Data.Instance.Level}";
			FitName();
			_overlay.QueueRedraw();
		}
		QueueRedraw();
	}

	private void FitName()
	{
		int size = NameSize;
		while (size > MinNameSize && PartyTheme.Font.GetStringSize(_name.Text, HorizontalAlignment.Left, -1, size).X > _name.Size.X)
			size--;
		_name.LabelSettings.FontSize = size;
	}

	private void DrawOverlay()
	{
		if (Data == null)
			return;
		PartyTheme.DrawPokeBall(_overlay, new Vector2(17, 17), BallRadius, Data.IsFainted, ballId: Data.Instance.Ball, ring: 2.5f);
		float x = _level.Position.X + PartyTheme.Font.GetStringSize(_level.Text, HorizontalAlignment.Left, -1, 21).X + 18f;
		float y = _level.Position.Y + _level.Size.Y * 0.5f + 1f;
		if (Data.GenderKey is "male" or "female")
		{
			PartyTheme.DrawGender(_overlay, new Vector2(x, y), 9, Data.GenderKey);
			x += 24f;
		}
		if (Data.Instance.Shiny)
			PartyTheme.DrawShinyIcon(_overlay, new Vector2(x, y), 18, Data.IsFainted);
	}
}
