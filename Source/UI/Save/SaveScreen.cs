using Belium.Characters;
using Belium.Save;
using Belium.Save.Model;
using Belium.UI.Pokemon;
using Belium.Weather;
using Godot;

namespace Belium.UI.Save;

/// <summary>
/// Submenú de Guardado (Scenes/GUI/sub_menu_save.tscn): el equipo, las medallas y los datos de la partida a la izquierda; la
/// tarjeta del personaje y los botones a la derecha, con los colores del personaje (<see cref="SavePalette"/>). Abrirlo no
/// guarda: lo hace «Guardar tu progreso», con el aviso «Guardando...» y su sonido por el bus <c>Interface</c>.
///
/// Escena: como en los otros submenús, solo <c>Content</c> aparece con un fundido; el fondo tapa el mapa desde el primer
/// fotograma. La hora, la ubicación y el tiempo de juego siguen corriendo mientras está abierto.
///
/// Controles: ↑/↓ (o W/S) eligen, Enter o F confirman, Z o Esc vuelven al menú (<see cref="CloseRequested"/>). «Volver a tu
/// aventura» cierra también el menú (<see cref="ReturnToMapRequested"/>). Mientras guarda no se puede salir.
/// </summary>
public partial class SaveScreen : Control
{
	[Signal] public delegate void CloseRequestedEventHandler();
	[Signal] public delegate void ReturnToMapRequestedEventHandler();
	/// <summary>Terminó de guardar (o falló).</summary>
	[Signal] public delegate void SaveFinishedEventHandler(bool saved);

	private const float FooterHeight = 48f;
	private const double RefreshSeconds = 0.25;
	/// <summary>Lo mínimo que se ve «Guardando...»: escribir el archivo tarda unos milisegundos.</summary>
	private const double MinSavingSeconds = 0.9;

	private static readonly StringName UiUp = "ui_up";
	private static readonly StringName UiDown = "ui_down";

	private SaveBackground _background;
	private Control _content;
	private Label _title;
	private SaveTeamRow _team;
	private SaveMedalPanel _medals;
	private SaveInfoTable _info;
	private SaveCharacterCard _card;
	private SaveButton[] _buttons;
	private Label _lastSaved;
	private SaveIndicator _indicator;
	private AudioStreamPlayer _click;
	private AudioStreamPlayer _saveSound;

	private Node _map;
	private int _selected;
	private bool _saving;
	private double _refresh;
	private Tween _intro;

	private SaveService Partida => GetNodeOrNull<SaveService>("/root/Partida");

	public override void _Ready()
	{
		ProcessMode = ProcessModeEnum.Always;
		SetAnchorsPreset(LayoutPreset.FullRect);
		MouseFilter = MouseFilterEnum.Stop;
		_background = GetNode<SaveBackground>("Background");
		_content = GetNode<Control>("Content");
		_title = GetNode<Label>("Title");
		_team = GetNode<SaveTeamRow>("Content/Team");
		_medals = GetNode<SaveMedalPanel>("Content/Medals");
		_info = GetNode<SaveInfoTable>("Content/Info");
		_card = GetNode<SaveCharacterCard>("Content/Card");
		_buttons = new[] { GetNode<SaveButton>("Content/SaveButton"), GetNode<SaveButton>("Content/BackButton") };
		_lastSaved = GetNode<Label>("Content/LastSaved");
		_indicator = GetNode<SaveIndicator>("Indicator");
		_click = GetNode<AudioStreamPlayer>("GUI_Click");
		_saveSound = GetNode<AudioStreamPlayer>("GUI_Save");
		for (int i = 0; i < _buttons.Length; i++)
		{
			int index = i;
			_buttons[i].Hovered += () => Select(index);
			_buttons[i].Pressed += () =>
			{
				Select(index, playSound: false);
				Confirm();
			};
		}
		Resized += Layout;
		Layout();
	}

	/// <summary>Muestra la partida en memoria. <paramref name="map"/>: raíz del mapa (MapZones3D), de donde sale la ubicación.</summary>
	public void Open(Node map)
	{
		_map = map;
		SaveFile save = Partida.Current;
		CharacterState character = save.Character;
		SavePalette palette = SavePalette.Of(save.PlayerCharacter);
		_background.SetPalette(palette);
		_title.LabelSettings.FontColor = palette.Title;
		_title.LabelSettings.OutlineColor = palette.TitleOutline;
		_team.SetTeam(character.Party, palette.TeamCircle);
		_medals.SetMedals(character.Medals);
		_card.SetCharacter(CharacterLibrary.DisplayName(save.PlayerCharacter), character.Prestige, palette,
			character.Party.Find(p => p != null && p.Uid == character.Follower));
		Refresh();

		Visible = true;
		Layout();
		GetViewport()?.GuiReleaseFocus();
		Select(0, playSound: false, instant: true);
		_intro?.Kill();
		_content.Modulate = new Color(1, 1, 1, 0);
		_intro = CreateTween().SetPauseMode(Tween.TweenPauseMode.Process);
		_intro.TweenProperty(_content, "modulate:a", 1f, 0.16f);
	}

	public void Close()
	{
		Visible = false;
		_intro?.Kill();
		if (!_saveSound.Playing)
			return;
		// UIRoot borra la pantalla al cerrarla: el sonido se queda fuera hasta terminar para que no se corte.
		_saveSound.Reparent(GetParent());
		_saveSound.Finished += _saveSound.QueueFree;
	}

	public override void _Process(double delta)
	{
		if (!Visible || (_refresh += delta) < RefreshSeconds)
			return;
		Refresh();
	}

	// ---- Consultas para las pruebas (Tools/Save/test_save_screen.gd) ----

	public int GetSelected() => _selected;
	public bool IsSaving() => _saving;
	public string GetIndicatorText() => _indicator.GetText();
	public string GetLastSavedText() => _lastSaved.Text;
	public SaveTeamRow GetTeam() => _team;
	public SaveMedalPanel GetMedals() => _medals;
	public SaveInfoTable GetInfo() => _info;
	public SaveCharacterCard GetCard() => _card;
	public Rect2 GetButtonRect(int index) => _buttons[index].GetGlobalRect();

	// ---- Entrada ----

	public override void _UnhandledInput(InputEvent e)
	{
		if (!Visible || e is not InputEventKey { Pressed: true } key)
			return;
		GetViewport().SetInputAsHandled();
		if (_saving)
			return;
		Key k = key.PhysicalKeycode != Key.None ? key.PhysicalKeycode : key.Keycode;
		if (e.IsAction(UiUp) || k == Key.W)
			Select(0);
		else if (e.IsAction(UiDown) || k == Key.S)
			Select(1);
		else if (key.Echo)
			return;	// mantener pulsado el Enter que abrió la pantalla no debe guardar
		else if (k is Key.Enter or Key.KpEnter or Key.F)
			Confirm();
		else if (k is Key.Z or Key.Escape)
			EmitSignal(SignalName.CloseRequested);
	}

	private void Select(int index, bool playSound = true, bool instant = false)
	{
		if (_saving || index == _selected && !instant)
			return;
		_selected = index;
		for (int i = 0; i < _buttons.Length; i++)
			_buttons[i].SetSelected(i == index, instant);
		if (playSound)
			_click.Play();
	}

	private void Confirm()
	{
		if (_saving)
			return;
		_buttons[_selected].Bump();
		if (_selected == 0)
			SaveGame();
		else
			EmitSignal(SignalName.ReturnToMapRequested);
	}

	private async void SaveGame()
	{
		SetSaving(true);
		_indicator.ShowSaving();
		// El aviso ya se ve cuando se escribe el archivo.
		SceneTree tree = GetTree();
		await ToSignal(tree.CreateTimer(MinSavingSeconds * 0.5), SceneTreeTimer.SignalName.Timeout);
		bool saved = Partida.SaveFromMap(_map);
		await ToSignal(tree.CreateTimer(MinSavingSeconds * 0.5), SceneTreeTimer.SignalName.Timeout);
		SetSaving(false);
		_indicator.ShowResult(saved);
		if (saved)
			_saveSound.Play();
		Refresh();
		EmitSignal(SignalName.SaveFinished, saved);
	}

	private void SetSaving(bool saving)
	{
		_saving = saving;
		foreach (SaveButton button in _buttons)
			button.Disabled = saving;
	}

	// ---- Datos ----

	private void Refresh()
	{
		_refresh = 0;
		if (Partida?.Current is not { } save)
			return;
		var status = GetNodeOrNull<WeatherService>("/root/Clima")?.GetStatus() ?? new();
		string location = _map?.HasMethod("get_active_camera_zone_display_name") == true
			? _map.Call("get_active_camera_zone_display_name").AsString()
			: "";
		_info.SetValues(SaveText.Moment(status), location.Length > 0 ? location : "—", SaveText.PlayTime(Partida.GetPlayTimeSeconds()),
			Partida.GetCaughtSpeciesCount().ToString(), PartyTheme.Texture(status.TryGetValue("season_icon", out Variant icon) ? icon.AsString() : ""));
		_lastSaved.Text = SaveText.LastSaved(save.UpdatedAtUtc);
	}

	// ---- Colocación ----

	private void Layout()
	{
		if (_buttons == null || Size.X <= 0)
			return;
		float w = Size.X;
		float h = Size.Y;
		// Izquierda: equipo, medallas y tabla, por encima del título. Con más alto de pantalla, centrado.
		float left = Mathf.Round(w * 0.044f);
		float width = Mathf.Min(Mathf.Round(w * 0.495f) - left, 660f);
		const float teamHeight = 92f;
		const float medalsHeight = 262f;
		const float infoHeight = 184f;
		float y = Mathf.Max(20f, Mathf.Round((h - FooterHeight - 76f - teamHeight - medalsHeight - infoHeight - 26f) * 0.5f));
		Place(_team, left, y, width, teamHeight);
		y += teamHeight + 10f;
		Place(_medals, left, y, width, medalsHeight);
		y += medalsHeight + 16f;
		Place(_info, left, y, width, infoHeight);

		// Derecha: tarjeta y botones, centrados entre la diagonal y el borde. Arriba queda libre el sitio del aviso.
		float center = Mathf.Round(w * 0.755f);
		float bottom = h - FooterHeight;
		const float buttonHeight = 48f;
		float cardHeight = Mathf.Min(bottom - 84f - 18f - buttonHeight * 2f - 12f - 60f, 480f);
		float cardWidth = Mathf.Round(cardHeight * 0.82f);
		float top = Mathf.Round((bottom + 84f - 60f - cardHeight - 18f - buttonHeight * 2f - 12f) * 0.5f);
		Place(_card, center - cardWidth * 0.5f, top, cardWidth, cardHeight);
		float buttonWidth = Mathf.Min(420f, (w - center) * 2f - 64f);
		float buttonTop = top + cardHeight + 18f;
		for (int i = 0; i < _buttons.Length; i++)
			Place(_buttons[i], center - buttonWidth * 0.5f, buttonTop + (buttonHeight + 12f) * i, buttonWidth, buttonHeight);
		Place(_lastSaved, w - 24f - 420f, bottom - 46f, 420f, 36f);
		_indicator.Position = new Vector2(w - 24f, 10f);
	}

	private static void Place(Control control, float x, float y, float width, float height)
	{
		control.Position = new Vector2(Mathf.Round(x), Mathf.Round(y));
		control.Size = new Vector2(Mathf.Round(width), Mathf.Round(height));
	}
}
