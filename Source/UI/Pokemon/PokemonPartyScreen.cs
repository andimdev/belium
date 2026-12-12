using System.Collections.Generic;
using Belium.Pokemon;
using Belium.Pokemon.Species;
using Belium.Save;
using Belium.Save.Model;
using Godot;

namespace Belium.UI.Pokemon;

/// <summary>
/// Submenú Pokémon (Scenes/GUI/pokemon_party_screen.tscn). Seis huecos fijos (1-3 a la izquierda con el arte en
/// espejo, 4-6 a la derecha) con el equipo de la partida, el modelo 3D del elegido en el centro, su nombre arriba y
/// sus tipos abajo. Mismo fondo, fuente, pie y título que el menú principal.
///
/// Controles: ↑/↓ o el ratón eligen; ←/→ o arrastrar giran el modelo; clic sobre el modelo = rugido; Z o Esc
/// emiten <see cref="CloseRequested"/> (UIRoot vuelve al menú).
///
/// Memoria: mientras está abierto retiene en <see cref="PokemonModelCache"/> los modelos de todo el equipo (cambiar
/// de hueco no vuelve a leer el disco). UIRoot lo borra al cerrarlo: así se sueltan y su VRAM se libera, salvo la
/// del modelo que siga en uso (el Pokémon seguidor).
/// </summary>
public partial class PokemonPartyScreen : Control
{
	[Signal] public delegate void CloseRequestedEventHandler();

	private const int SlotCount = 6;
	private const float SideMargin = 58f;
	private const float FirstCardY = 122f;
	private const float CardGap = 34f;
	private static readonly StringName UiUp = "ui_up";
	private static readonly StringName UiDown = "ui_down";
	private static readonly StringName UiLeft = "ui_left";
	private static readonly StringName UiRight = "ui_right";

	private readonly PokemonPartyCard[] _cards = new PokemonPartyCard[SlotCount];
	private readonly List<PartySlotData> _party = new();
	private PokemonPartyStage _stage;
	private PartyEmblem _emblem;
	private PartyNameHeader _header;
	private HBoxContainer _types;
	private Label _emptyHint;
	private AudioStreamPlayer _click;
	private int _selected = -1;
	private Tween _intro;
	private readonly List<string> _pinned = new();

	public override void _Ready()
	{
		ProcessMode = ProcessModeEnum.Always;
		SetAnchorsPreset(LayoutPreset.FullRect);
		MouseFilter = MouseFilterEnum.Stop;
		Build();
		Resized += Layout;
		Layout();
	}

	/// <summary>Lee el equipo de la partida y muestra el submenú con su animación de entrada.</summary>
	public void Open()
	{
		Refresh();
		Visible = true;
		Layout();
		GetViewport()?.GuiReleaseFocus();
		PlayIntro();
	}

	public void Close()
	{
		Visible = false;
		_intro?.Kill();
		UnpinModels();
	}

	public override void _ExitTree() => UnpinModels();

	/// <summary>Modelos que retiene ahora (pruebas).</summary>
	public int PinnedModelCount => _pinned.Count;

	/// <summary>Retiene y empieza a cargar los modelos de todo el equipo.</summary>
	private void PinModels()
	{
		UnpinModels();
		foreach (PartySlotData data in _party)
		{
			string path = data.Species?.Visual.ModelPath ?? "";
			if (path.Length == 0 || data.Instance.IsEgg || _pinned.Contains(path))
				continue;
			PokemonModelCache.Acquire(path);
			PokemonModelCache.Request(path);
			_pinned.Add(path);
		}
	}

	private void UnpinModels()
	{
		foreach (string path in _pinned)
			PokemonModelCache.Release(path);
		_pinned.Clear();
	}

	/// <summary>Vuelve a leer el equipo (también sirve sin el autoload Partida: equipo vacío).</summary>
	public void Refresh()
	{
		_party.Clear();
		SaveFile save = GetNodeOrNull<SaveService>("/root/Partida")?.Current;
		if (save != null)
		{
			foreach (PokemonInstance p in save.Character.Party)
			{
				if (p != null && _party.Count < SlotCount)
					_party.Add(new PartySlotData(p));
			}
		}
		for (int i = 0; i < SlotCount; i++)
			_cards[i].SetData(i < _party.Count ? _party[i] : null);
		PinModels();

		_emptyHint.Visible = _party.Count == 0;
		int keep = _selected >= 0 && _selected < _party.Count ? _selected : 0;
		_selected = -1;
		if (_party.Count > 0)
			Select(keep, playSound: false);
		else
		{
			_header.SetPokemon("Sin Pokémon", "");
			SetTypes(null);
			_stage.Clear();
		}
	}

	/// <summary>
	/// Solo pruebas (Tools/Pokemon/test_party_screen.gd): llena los seis huecos con copias del primer Pokémon con
	/// PS en cada tramo de color (100, 75, 50, 30, 10 y 0 %). No toca la partida.
	/// </summary>
	public void PreviewHpStates()
	{
		if (_party.Count == 0)
			return;
		PokemonInstance source = _party[0].Instance;
		int maxHp = _party[0].MaxHp;
		_party.Clear();
		foreach (float ratio in new[] { 1f, 0.75f, 0.5f, 0.3f, 0.1f, 0f })
			_party.Add(new PartySlotData(source, Mathf.RoundToInt(maxHp * ratio)));
		for (int i = 0; i < SlotCount; i++)
			_cards[i].SetData(_party[i]);
		_selected = -1;
		Select(0, playSound: false);
		PlayIntro();
	}

	/// <summary>Solo pruebas: cambia los tipos mostrados en un hueco (p. ej. doble tipo). No toca la partida.</summary>
	public void PreviewTypes(int slot, string[] typeKeys)
	{
		if (slot < 0 || slot >= _party.Count)
			return;
		_party[slot].Types = typeKeys;
		_cards[slot].SetData(_party[slot]);
	}

	/// <summary>Solo pruebas: elige un hueco como si se hubiera pulsado ↑/↓.</summary>
	public void SelectSlot(int slot) => Select(slot, playSound: false);

	/// <summary>Escenario 3D del elegido (pruebas y futuros submenús).</summary>
	public PokemonPartyStage GetStage() => _stage;

	/// <summary>Solo pruebas: número de Pokémon mostrados.</summary>
	public int GetShownCount() => _party.Count;

	/// <summary>Solo pruebas: hueco elegido (-1 si no hay equipo).</summary>
	public int GetSelectedSlot() => _selected;

	public override void _UnhandledInput(InputEvent e)
	{
		if (!Visible || e is not InputEventKey { Pressed: true } key)
			return;
		Key k = key.PhysicalKeycode != Key.None ? key.PhysicalKeycode : key.Keycode;
		if (k is Key.Z or Key.Escape)
		{
			if (!key.Echo)
				EmitSignal(SignalName.CloseRequested);
		}
		else if (e.IsAction(UiDown) || k == Key.S)
			Move(1);
		else if (e.IsAction(UiUp) || k == Key.W)
			Move(-1);
		// ←/→ se leen cada frame en _Process (giro continuo); Enter/F se reservan para el siguiente submenú.
		GetViewport().SetInputAsHandled();
	}

	public override void _Process(double delta)
	{
		if (!Visible)
			return;
		float dir = 0f;
		if (Input.IsActionPressed(UiLeft) || Input.IsPhysicalKeyPressed(Key.A))
			dir -= 1f;
		if (Input.IsActionPressed(UiRight) || Input.IsPhysicalKeyPressed(Key.D))
			dir += 1f;
		if (dir != 0f)
			_stage.RotateInput(dir, delta);
	}

	private void Move(int step)
	{
		if (_party.Count == 0)
			return;
		Select(((_selected + step) % _party.Count + _party.Count) % _party.Count, playSound: true);
	}

	private void Select(int slot, bool playSound)
	{
		if (slot < 0 || slot >= _party.Count || slot == _selected)
			return;
		_selected = slot;
		for (int i = 0; i < SlotCount; i++)
			_cards[i].SetSelected(i == slot);
		PartySlotData data = _party[slot];
		_header.SetPokemon(data.Name, data.GenderKey);
		SetTypes(data.Species);
		if (data.Species != null && !data.Instance.IsEgg)
			_stage.ShowPokemon(data.Instance.Species, data.GenderKey, data.Species.Visual.MenuYawDegrees);
		else
			_stage.Clear();
		if (playSound)
			_click.Play();
	}

	private void SetTypes(PokemonSpecies species)
	{
		foreach (Node child in _types.GetChildren())
			child.QueueFree();
		if (species == null)
			return;
		foreach (string key in species.Types)
		{
			PokemonType type = PokemonTypeCatalog.Get(key);
			var badge = new PartyTypeBadge();
			_types.AddChild(badge);
			badge.SetType(type?.DisplayName ?? key, type?.Resource ?? key);
		}
	}

	private void PlayIntro()
	{
		_intro?.Kill();
		_intro = CreateTween().SetPauseMode(Tween.TweenPauseMode.Process).SetParallel();
		Modulate = new Color(1, 1, 1, 0);
		_intro.TweenProperty(this, "modulate:a", 1f, 0.16f);

		_header.Position = _header.Position with { Y = 10 };
		_intro.TweenProperty(_header, "position:y", 26f, 0.28f).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);

		for (int i = 0; i < SlotCount; i++)
		{
			PokemonPartyCard card = _cards[i];
			float delay = 0.03f + 0.035f * (i % 3);
			card.Modulate = new Color(1, 1, 1, 0);
			card.Scale = new Vector2(0.94f, 0.94f);
			_intro.TweenProperty(card, "modulate:a", 1f, 0.22f).SetDelay(delay);
			_intro.TweenProperty(card, "scale", Vector2.One, 0.26f).SetDelay(delay)
				.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
			card.AnimateHp(delay + 0.12f);
		}
	}

	// ---- Construcción ----

	private void Build()
	{
		// Mismo fondo que el menú principal (Scripts/menu_background.gd), creado en la escena como «Background».
		_emblem = new PartyEmblem();
		AddChild(_emblem);

		_stage = new PokemonPartyStage();
		AddChild(_stage);

		_types = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = MouseFilterEnum.Ignore };
		_types.AddThemeConstantOverride("separation", 22);
		AddChild(_types);

		_header = new PartyNameHeader();
		AddChild(_header);

		for (int i = 0; i < SlotCount; i++)
		{
			var card = new PokemonPartyCard();
			// El arte oficial (Resources/Pokemon/Img) mira a la izquierda: las tarjetas 1-3 van en espejo (miran a la
			// derecha, hacia el centro) y las 4-6 tal cual (miran a la izquierda, hacia el centro).
			card.Setup(i, mirrored: i < 3);
			card.Hovered += slot => Select(slot, playSound: true);
			card.Clicked += slot => Select(slot, playSound: true);
			AddChild(card);
			_cards[i] = card;
		}

		_emptyHint = new Label
		{
			Text = "No llevas ningún Pokémon contigo.",
			LabelSettings = PartyTheme.Label(30, Colors.White, 3, PartyTheme.Outline),
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			Visible = false,
			MouseFilter = MouseFilterEnum.Ignore,
		};
		AddChild(_emptyHint);

		var title = new Label
		{
			Text = "POKÉMON",
			LabelSettings = new LabelSettings
			{
				Font = PartyTheme.Font,
				FontSize = 60,
				FontColor = new Color(0.035f, 0.025f, 0.045f, 0.92f),
				OutlineSize = 2,
				OutlineColor = new Color(1, 1, 1, 0.12f),
			},
			VerticalAlignment = VerticalAlignment.Center,
			MouseFilter = MouseFilterEnum.Ignore,
		};
		title.SetAnchorsPreset(LayoutPreset.BottomLeft);
		title.OffsetLeft = 90;
		title.OffsetTop = -117;
		title.OffsetRight = 382;
		title.OffsetBottom = -33;
		AddChild(title);

		AddChild(BuildFooter());

		_click = new AudioStreamPlayer
		{
			Stream = ResourceLoader.Load<AudioStream>("res://Resources/Audio/GUI/GUI_Click.wav"),
			Bus = "Map_Sound",
		};
		AddChild(_click);
	}

	private Control BuildFooter()
	{
		var footer = new Panel { MouseFilter = MouseFilterEnum.Ignore };
		footer.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = PartyTheme.FooterBg });
		footer.SetAnchorsPreset(LayoutPreset.BottomWide);
		footer.OffsetTop = -48;

		var margin = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
		margin.SetAnchorsPreset(LayoutPreset.FullRect);
		margin.AddThemeConstantOverride("margin_right", 24);
		footer.AddChild(margin);

		var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End, MouseFilter = MouseFilterEnum.Ignore };
		row.AddThemeConstantOverride("separation", 8);
		margin.AddChild(row);

		void Hint(string text, bool spacer = true)
		{
			row.AddChild(new Label
			{
				Text = text,
				LabelSettings = PartyTheme.Label(23, new Color(0.97f, 0.97f, 0.985f)),
				VerticalAlignment = VerticalAlignment.Center,
				MouseFilter = MouseFilterEnum.Ignore,
			});
			if (spacer)
				row.AddChild(new Control { CustomMinimumSize = new Vector2(18, 0), MouseFilter = MouseFilterEnum.Ignore });
		}

		row.AddChild(PartyKeyChip.Arrow(Vector2.Up));
		row.AddChild(PartyKeyChip.Arrow(Vector2.Down));
		Hint("ELEGIR");
		row.AddChild(PartyKeyChip.Arrow(Vector2.Left));
		row.AddChild(PartyKeyChip.Arrow(Vector2.Right));
		Hint("GIRAR");
		row.AddChild(PartyKeyChip.Text("CLIC"));
		Hint("RUGIDO");
		row.AddChild(PartyKeyChip.Text("Z"));
		Hint("o", spacer: false);
		row.AddChild(PartyKeyChip.Text("ESC"));
		Hint("VOLVER", spacer: false);
		return footer;
	}

	/// <summary>Coloca las piezas según el tamaño de la pantalla (la base es 1080×720 y se ensancha).</summary>
	private void Layout()
	{
		if (_stage == null)
			return;
		Vector2 size = Size;
		float cardW = PokemonPartyCard.CardSize.X;
		float cardH = PokemonPartyCard.CardSize.Y;
		for (int i = 0; i < SlotCount; i++)
		{
			bool left = i < 3;
			float x = left ? SideMargin : size.X - SideMargin - cardW;
			float y = FirstCardY + (i % 3) * (cardH + CardGap);
			_cards[i].SetBasePosition(new Vector2(x, y));
		}

		float centerX = size.X * 0.5f;
		_header.Position = new Vector2(centerX - PartyNameHeader.HeaderSize.X * 0.5f, 26);

		// El escenario llega hasta la mitad de las tarjetas (que se dibujan encima): así un Pokémon largo puede
		// verse grande sin recortarse.
		float stageTop = 84f;
		float stageBottom = size.Y - 48f - 66f;
		float gapLeft = SideMargin + cardW * 0.5f;
		float stageW = Mathf.Clamp(size.X - gapLeft * 2f, 360f, 980f);
		_stage.Position = new Vector2(centerX - stageW * 0.5f, stageTop);
		_stage.Size = new Vector2(stageW, stageBottom - stageTop);

		float emblem = Mathf.Min(size.X - (SideMargin + cardW) * 2f + 60f, _stage.Size.Y + 30f);
		_emblem.Position = new Vector2(centerX - emblem * 0.5f, stageTop + (_stage.Size.Y - emblem) * 0.5f + 10f);
		_emblem.Size = new Vector2(emblem, emblem);

		_types.Position = new Vector2(centerX - 250f, stageBottom + 6f);
		_types.Size = new Vector2(500f, PartyTypeBadge.BadgeSize.Y);

		_emptyHint.Position = new Vector2(centerX - 300f, size.Y * 0.5f - 30f);
		_emptyHint.Size = new Vector2(600f, 60f);
	}
}
