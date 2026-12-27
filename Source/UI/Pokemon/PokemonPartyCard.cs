using Belium.Pokemon.Species;
using System.Collections.Generic;
using Godot;

namespace Belium.UI.Pokemon;

/// <summary>
/// Tarjeta de un hueco del equipo en el submenú Pokémon: arte, Poké Ball, sexo y nivel, nombre, barra de PS,
/// estado e icono shiny (a la derecha de la franja del nivel, donde iba antes el sexo). Un hueco vacío se dibuja como un marco tenue y no se puede elegir. Un Pokémon debilitado sale en gris.
/// </summary>
public partial class PokemonPartyCard : Control
{
	[Signal] public delegate void HoveredEventHandler(int slot);
	[Signal] public delegate void ClickedEventHandler(int slot);
	/// <summary>Clic derecho: abrir el menú flotante de este Pokémon.</summary>
	[Signal] public delegate void MenuRequestedEventHandler(int slot);

	public static readonly Vector2 CardSize = new(285, 104);
	private const float Inset = 6f;
	private const float ArtSize = 150f;
	// Franja del nivel: el sexo va antes del nivel, separado unos píxeles; sexo, nivel e icono shiny centrados en
	// vertical en la franja (de y = Inset a y = 33, centro geométrico 19,5). Se usa 19: el texto solo cae en filas
	// enteras («Nv. 35» ocupa las filas 11–26 de la tarjeta, centro 19), así coinciden al píxel.
	private const float StripCenterY = 19f;
	// Ajuste fino del texto del nivel respecto a StripCenterY (medido en capturas: 0 = cifras centradas).
	private const float LevelTextNudgeY = 0f;
	private const float GenderCenterX = 167f;
	private const float GenderRadius = 10f;
	private const float GenderLevelGap = 7f;
	private const float LevelLeftNoGender = 161f;
	private const float LevelRight = 250f;	// deja sitio al icono shiny
	private const float BallRadius = 17f;	// Poké Ball en la que fue capturado, en la esquina izquierda (PartyTheme.DrawPokeBall)
	// Icono shiny sin fondo donde iba antes el sexo (esquina derecha de la franja). Pedido de Andi: 4 px más grande
	// que la versión con círculo (16 px de estrellas → 20 px).
	private const float ShinyIconX = 263f;	// CardSize.X − 22, donde iba el sexo
	private const float ShinyIconSize = 20f;

	public int Slot { get; private set; }
	public bool Mirrored { get; private set; }
	public PartySlotData Data { get; private set; }
	public bool IsEmpty => Data == null;

	private Control _artClip;
	private TextureRect _art;
	private ColorRect _inner;
	private ShaderMaterial _innerMaterial;
	private ShaderMaterial _greyMaterial;
	private Control _overlay;
	private Label _level;
	private Label _name;
	private Label _hpText;
	private PanelContainer _statusPill;
	private Label _statusLabel;
	private Label _arrow;

	private bool _selected;
	private float _selectT;
	private float _hpShown;
	private Tween _selectTween;
	private Tween _hpTween;

	public void Setup(int slot, bool mirrored)
	{
		Slot = slot;
		Mirrored = mirrored;
	}

	public override void _Ready()
	{
		CustomMinimumSize = CardSize;
		Size = CardSize;
		PivotOffset = CardSize * 0.5f;
		MouseFilter = MouseFilterEnum.Stop;
		Build();
		ApplyData();
		SetProcess(false);
	}

	/// <summary>Pone el Pokémon de este hueco (null = vacío).</summary>
	public void SetData(PartySlotData data)
	{
		Data = data;
		if (IsNodeReady())
			ApplyData();
	}

	public void SetSelected(bool selected, bool instant = false)
	{
		if (_selected == selected && !instant)
			return;
		_selected = selected;
		_selectTween?.Kill();
		float target = selected ? 1f : 0f;
		if (instant)
		{
			SetSelectT(target);
			return;
		}
		_selectTween = CreateTween().SetPauseMode(Tween.TweenPauseMode.Process);
		_selectTween.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
		_selectTween.TweenMethod(Callable.From<float>(SetSelectT), _selectT, target, 0.18f);
	}

	/// <summary>Llena la barra de PS desde 0 (animación al abrir el submenú).</summary>
	public void AnimateHp(float delay)
	{
		_hpTween?.Kill();
		float target = Data?.HpRatio ?? 0f;
		_hpShown = 0f;
		_overlay?.QueueRedraw();
		_hpTween = CreateTween().SetPauseMode(Tween.TweenPauseMode.Process);
		_hpTween.TweenInterval(delay);
		_hpTween.TweenMethod(Callable.From<float>(v => { _hpShown = v; _overlay.QueueRedraw(); }), 0f, target, 0.55f)
			.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
	}

	public override void _GuiInput(InputEvent e)
	{
		if (IsEmpty)
			return;
		// Elegir al pasar el ratón solo si el ratón se mueve: si las tarjetas se animan (entrada, desplazamiento al
		// elegir) bajo un cursor quieto, no deben quitarle la selección al teclado.
		if (e is InputEventMouseMotion motion && motion.Relative.LengthSquared() > 0.5f)
			EmitSignal(SignalName.Hovered, Slot);
		else if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
		{
			EmitSignal(SignalName.Clicked, Slot);
			AcceptEvent();
		}
		else if (e is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true })
		{
			EmitSignal(SignalName.MenuRequested, Slot);
			AcceptEvent();
		}
	}

	private bool _moving;
	private float _movePulse;

	/// <summary>Tarjeta que se está moviendo (Mover): borde punteado que late, hasta soltarla en otro puesto.</summary>
	public void SetMoving(bool moving)
	{
		_moving = moving;
		_movePulse = 0f;
		SetProcess(moving);
		QueueRedraw();
	}

	public bool IsMoving => _moving;

	public override void _Process(double delta)
	{
		if (!_moving)
			return;
		_movePulse = (_movePulse + (float)delta * 4f) % Mathf.Tau;
		QueueRedraw();
	}

	public override void _Draw()
	{
		var rect = new Rect2(Vector2.Zero, CardSize);
		if (IsEmpty)
		{
			var empty = PartyTheme.RoundedPanel(new Color(1, 1, 1, 0.07f), 16, 0f);
			empty.SetBorderWidthAll(2);
			empty.BorderColor = new Color(1, 1, 1, 0.28f);
			DrawStyleBox(empty, rect);
			Vector2 c = CardSize * 0.5f;
			DrawArc(c, 18, 0, Mathf.Tau, 32, new Color(1, 1, 1, 0.22f), 3, true);
			DrawLine(c + new Vector2(-18, 0), c + new Vector2(18, 0), new Color(1, 1, 1, 0.22f), 3, true);
			DrawCircle(c, 6, new Color(1, 1, 1, 0.22f));
			return;
		}
		// Marco blanco como los paneles del menú; al elegirlo, borde y brillo del color de selección.
		var frame = PartyTheme.RoundedPanel(PartyTheme.PanelWhite, 18, 0.5f + 0.15f * _selectT, 7 + (int)(5 * _selectT));
		if (_selectT > 0.01f)
		{
			frame.SetBorderWidthAll(Mathf.RoundToInt(4 * _selectT));
			frame.BorderColor = PartyTheme.Accent;
			frame.ShadowColor = PartyTheme.Accent with { A = 0.45f * _selectT };
		}
		DrawStyleBox(frame, rect);
		if (_moving)
		{
			// Borde punteado blanco y rojo que late: «esta es la tarjeta que estás moviendo».
			float a = 0.65f + 0.35f * Mathf.Sin(_movePulse);
			Rect2 r = rect.Grow(7);
			var points = new List<Vector2>();
			const float radius = 22f;
			Vector2[] centers =
			{
				new(r.End.X - radius, r.Position.Y + radius), new(r.End.X - radius, r.End.Y - radius),
				new(r.Position.X + radius, r.End.Y - radius), new(r.Position.X + radius, r.Position.Y + radius),
			};
			for (int c = 0; c < 4; c++)
			{
				for (int i = 0; i <= 8; i++)
					points.Add(centers[c] + Vector2.FromAngle(-Mathf.Pi * 0.5f + Mathf.Pi * 0.5f * (c + i / 8f)) * radius);
			}
			points.Add(points[0]);
			DrawDashedPolyline(points, PartyTheme.Accent with { A = a }, 4f, 12f, 8f);
		}
	}

	private void DrawDashedPolyline(List<Vector2> points, Color color, float width, float dash, float gap)
	{
		float phase = _movePulse / Mathf.Tau * (dash + gap) * 2f;
		float carry = -phase;
		for (int i = 0; i < points.Count - 1; i++)
		{
			Vector2 a = points[i];
			Vector2 b = points[i + 1];
			float len = a.DistanceTo(b);
			float t = carry;
			while (t < len)
			{
				float s0 = Mathf.Max(t, 0f);
				float s1 = Mathf.Min(t + dash, len);
				if (s1 > s0)
					DrawLine(a.Lerp(b, s0 / len), a.Lerp(b, s1 / len), color, width, true);
				t += dash + gap;
			}
			carry = t - len;
		}
	}

	private void SetSelectT(float t)
	{
		_selectT = t;
		// La tarjeta elegida avanza un poco hacia el centro de la pantalla.
		float dir = Slot < 3 ? 1f : -1f;
		Position = Position with { X = _baseX + dir * 10f * t };
		_arrow.Modulate = new Color(1, 1, 1, t);
		_arrow.Position = new Vector2(-44 - 8 * (1 - t), 18);
		QueueRedraw();
	}

	private float _baseX;

	/// <summary>Posición de reposo (la selección la desplaza a partir de aquí).</summary>
	public void SetBasePosition(Vector2 position)
	{
		_baseX = position.X;
		Position = position;
		if (IsNodeReady())
			SetSelectT(_selectT);
	}

	private void Build()
	{
		_inner = new ColorRect
		{
			Position = new Vector2(Inset, Inset),
			Size = CardSize - new Vector2(Inset * 2, Inset * 2),
			MouseFilter = MouseFilterEnum.Ignore,
		};
		_innerMaterial = new ShaderMaterial { Shader = ResourceLoader.Load<Shader>("res://Shaders/UI/party_card.gdshader") };
		_innerMaterial.SetShaderParameter("rect_size", _inner.Size);
		_inner.Material = _innerMaterial;
		AddChild(_inner);

		// El arte puede asomar por encima de la tarjeta, como en la referencia.
		_artClip = new Control
		{
			Position = new Vector2(Inset, -30),
			Size = new Vector2(166, CardSize.Y - Inset + 30),
			ClipContents = true,
			MouseFilter = MouseFilterEnum.Ignore,
		};
		AddChild(_artClip);
		_art = new TextureRect
		{
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			Size = new Vector2(ArtSize, ArtSize),
			Position = new Vector2(4, 2),
			MouseFilter = MouseFilterEnum.Ignore,
			TextureFilter = TextureFilterEnum.LinearWithMipmaps,
		};
		_greyMaterial = new ShaderMaterial { Shader = ResourceLoader.Load<Shader>("res://Shaders/UI/grayscale.gdshader") };
		_artClip.AddChild(_art);

		// Con mipmaps: shiny_icon.png es grande (1280 px) y se dibuja a ~40 px.
		_overlay = new Control { Size = CardSize, MouseFilter = MouseFilterEnum.Ignore, TextureFilter = TextureFilterEnum.LinearWithMipmaps };
		_overlay.Draw += DrawOverlay;
		AddChild(_overlay);

		_level = new Label
		{
			Position = new Vector2(161, 7),
			Size = new Vector2(78, 28),
			LabelSettings = PartyTheme.Label(24, PartyTheme.TextDark),
			VerticalAlignment = VerticalAlignment.Center,
			MouseFilter = MouseFilterEnum.Ignore,
		};
		AddChild(_level);

		_name = new Label
		{
			Position = new Vector2(105, 34),
			Size = new Vector2(168, 36),
			LabelSettings = PartyTheme.Label(32, Colors.White, 3, new Color(0.04f, 0.035f, 0.07f, 0.75f), true),
			HorizontalAlignment = HorizontalAlignment.Right,
			VerticalAlignment = VerticalAlignment.Center,
			ClipText = true,
			MouseFilter = MouseFilterEnum.Ignore,
		};
		AddChild(_name);

		_hpText = new Label
		{
			Position = new Vector2(161, 78),
			Size = new Vector2(112, 22),
			LabelSettings = PartyTheme.Label(15, Colors.White, 2, new Color(0.04f, 0.035f, 0.07f, 0.8f)),
			HorizontalAlignment = HorizontalAlignment.Right,
			VerticalAlignment = VerticalAlignment.Center,
			MouseFilter = MouseFilterEnum.Ignore,
		};
		AddChild(_hpText);

		_statusPill = new PanelContainer { Position = new Vector2(-8, 52), MouseFilter = MouseFilterEnum.Ignore };
		_statusLabel = new Label { LabelSettings = PartyTheme.Label(18, Colors.White), MouseFilter = MouseFilterEnum.Ignore };
		_statusPill.AddChild(_statusLabel);
		AddChild(_statusPill);

		_arrow = new Label
		{
			Text = ">",
			Size = new Vector2(41, 67),
			LabelSettings = PartyTheme.Label(54, Colors.White, 6, PartyTheme.Outline),
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			Modulate = new Color(1, 1, 1, 0),
			MouseFilter = MouseFilterEnum.Ignore,
		};
		AddChild(_arrow);
	}

	private void ApplyData()
	{
		bool empty = IsEmpty;
		_inner.Visible = _artClip.Visible = _overlay.Visible = !empty;
		_level.Visible = _name.Visible = _hpText.Visible = !empty;
		_statusPill.Visible = false;
		MouseDefaultCursorShape = empty ? CursorShape.Arrow : CursorShape.PointingHand;
		if (empty)
		{
			QueueRedraw();
			return;
		}

		Color type = Data.PrimaryTypeColor;
		_innerMaterial.SetShaderParameter("color_left", type.Darkened(0.72f));
		_innerMaterial.SetShaderParameter("color_right", type.Darkened(0.12f));
		_innerMaterial.SetShaderParameter("fainted", Data.IsFainted ? 1f : 0f);

		_art.Texture = Data.Art;
		_art.FlipH = Mirrored;
		_art.Material = Data.IsFainted ? _greyMaterial : null;

		_level.Text = $"Nv. {Data.Instance.Level}";
		// Sexo antes del nivel; sin sexo (p. ej. Metagross), el nivel empieza donde iría el símbolo.
		float levelLeft = HasGenderSymbol ? GenderCenterX + GenderRadius + GenderLevelGap : LevelLeftNoGender;
		_level.Position = new Vector2(levelLeft, StripCenterY - 14f + LevelTextNudgeY);
		_level.Size = new Vector2(LevelRight - levelLeft, 28);
		_name.Text = Data.Name;
		FitName();
		_hpText.Text = $"{Data.Hp}/{Data.MaxHp}";

		string status = Data.StatusText;
		if (status.Length > 0)
		{
			var pill = PartyTheme.RoundedPanel(Data.StatusColor, 6, 0.35f, 3);
			pill.ContentMarginLeft = pill.ContentMarginRight = 8;
			pill.ContentMarginTop = 0;
			pill.ContentMarginBottom = 1;
			_statusPill.AddThemeStyleboxOverride("panel", pill);
			_statusLabel.Text = status;
			_statusPill.Visible = true;
		}
		_hpShown = Data.HpRatio;
		_overlay.QueueRedraw();
		QueueRedraw();
	}

	private bool HasGenderSymbol => Data != null && Data.GenderKey is "male" or "female";

	private const float NameLeft = 105f;
	private const float NameRight = 273f;
	private const int NameFontSize = 32;
	private const int NameMinFontSize = 22;

	/// <summary>Si el nombre no cabe, se reduce la letra (mín. 22 px) en vez de cortarlo.</summary>
	private void FitName()
	{
		float left = NameLeft;
		_name.Position = new Vector2(left, 34);
		_name.Size = new Vector2(NameRight - left, 36);
		int size = NameFontSize;
		while (size > NameMinFontSize &&
			PartyTheme.Font.GetStringSize(_name.Text, HorizontalAlignment.Left, -1, size).X > _name.Size.X)
			size--;
		_name.LabelSettings.FontSize = size;
	}

	private void DrawOverlay()
	{
		if (IsEmpty)
			return;
		// Franja clara del nivel (arriba a la derecha), como el panel de la hora del menú.
		// La esquina superior derecha sigue el mismo radio que el fondo de la tarjeta (party_card.gdshader, 12 px),
		// para que no asome el color del tipo entre la franja y el borde.
		const float corner = 12f;
		// 1,5 px de más hacia fuera: el polígono no tiene antialiasing y el borde suavizado del fondo asomaría.
		const float bleed = 1.5f;
		var strip = new List<Vector2> { new(155, Inset - bleed) };
		Vector2 arcCenter = new(CardSize.X - Inset - corner, Inset + corner);
		for (int i = 0; i <= 12; i++)
			strip.Add(arcCenter + Vector2.FromAngle(-Mathf.Pi * 0.5f + Mathf.Pi * 0.5f * i / 12f) * (corner + bleed));
		strip.Add(new Vector2(CardSize.X - Inset + bleed, 33));
		strip.Add(new Vector2(143, 33));
		_overlay.DrawColoredPolygon(strip.ToArray(), new Color(0.96f, 0.96f, 0.975f, 0.92f));
		if (HasGenderSymbol)
			PartyTheme.DrawGender(_overlay, new Vector2(GenderCenterX, StripCenterY), GenderRadius, Data.GenderKey);

		// Barra de PS.
		var track = new Rect2(26, 70, CardSize.X - 26 - 14, 9);
		var trackStyle = PartyTheme.RoundedPanel(PartyTheme.HpTrack, 5, 0f);
		trackStyle.SetBorderWidthAll(1);
		trackStyle.BorderColor = new Color(1, 1, 1, 0.35f);
		_overlay.DrawStyleBox(trackStyle, track.Grow(1));
		if (!Data.IsFainted && _hpShown > 0.001f)
		{
			var fill = new Rect2(track.Position, new Vector2(Mathf.Max(track.Size.X * _hpShown, 8), track.Size.Y));
			var fillStyle = PartyTheme.RoundedPanel(PartyTheme.HpColor(Data.HpRatio), 5, 0f);
			_overlay.DrawStyleBox(fillStyle, fill);
			_overlay.DrawLine(fill.Position + new Vector2(4, 2), fill.Position + new Vector2(fill.Size.X - 4, 2), new Color(1, 1, 1, 0.35f), 2, true);
		}

		PartyTheme.DrawPokeBall(_overlay, new Vector2(12, 12), BallRadius, Data.IsFainted, ballId: Data.Instance.Ball);
		// Shiny: icono sin fondo a la derecha de la franja del nivel.
		if (Data.Instance.Shiny)
			PartyTheme.DrawShinyIcon(_overlay, new Vector2(ShinyIconX, StripCenterY), ShinyIconSize, Data.IsFainted);
	}
}
