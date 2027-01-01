using System.Collections.Generic;
using System.Linq;
using Belium.Graphics;
using Belium.Save;
using Belium.UI.Pokemon;
using Belium.UI.Save;
using Godot;

namespace Belium.UI.Options;

/// <summary>
/// Submenú de Opciones (Scenes/GUI/sub_menu_options.tscn): las categorías Gráficos, Juego, Música y Controles en una sola lista
/// diagonal (<see cref="OptionsList"/>), con la explicación de lo elegido arriba. Fondo, colores y fuente son los del menú.
/// <para>
/// Cada cambio se nota al momento. Se guardan al salir: los de Juego y Música en la partida, sin guardar el resto de ella
/// (<see cref="SaveService.SaveOptions"/>), y la calidad en el equipo (<see cref="GraphicsService"/>). El álbum, además, en cuanto
/// se elige.
/// </para>
/// <para>
/// El renderizador necesita reiniciar el juego: al cambiarlo se pide permiso (<see cref="RendererChangeRequested"/>) y la pantalla
/// espera la respuesta (<see cref="AnswerRendererChange"/>). Con «Sí» guarda la partida entera y reinicia; con «No», o si no se
/// pudo guardar, la fila vuelve al de antes. En el menú de inicio no hay partida en curso: solo reinicia (<see cref="SavesGame"/>).
/// </para>
/// Controles: ↑/↓ (o W/S) eligen la fila; ←/→ (o A/D) cambian su valor, y Enter o F pasan al siguiente; Q y E saltan de categoría;
/// R restablece la categoría; Z o Esc guardan y vuelven al menú (<see cref="CloseRequested"/>). Con el ratón, todo se pulsa.
/// En Calidad todas esas teclas abren su lista (<see cref="OptionsDropdown"/>): ↑/↓ la recorren, Enter o F aplican y Z o Esc la cierran.
/// </summary>
public partial class OptionsScreen : Control
{
	/// <summary>Sale al menú. <paramref name="saved"/>: si se pudieron guardar los ajustes.</summary>
	[Signal] public delegate void CloseRequestedEventHandler(bool saved);
	/// <summary>Se pulsó el «?» de una opción. Aquí se abrirá su tutorial; mientras no lo haya, se explica arriba.</summary>
	[Signal] public delegate void HelpRequestedEventHandler(string id);
	/// <summary>
	/// Se eligió otro renderizador. Hay que preguntar si se guarda la partida y se reinicia, y contestar con
	/// <see cref="AnswerRendererChange"/>; mientras, la pantalla no atiende a nada.
	/// </summary>
	[Signal] public delegate void RendererChangeRequestedEventHandler(string id);

	private const float FooterHeight = 48f;
	private const float AlbumSaveSeconds = 0.4f;	// al pasar de un álbum a otro seguido se escribe una vez
	private const float PreviewCharactersPerSecond = 36f;	// como DialoguePanel.characters_per_second
	private const double SavingSeconds = 0.9;	// lo que se ve «Guardando...», como en el submenú de Guardado
	private const double RestartSeconds = 0.9;	// para leer el resultado antes de que se cierre la ventana

	private static readonly StringName UiUp = "ui_up";
	private static readonly StringName UiDown = "ui_down";
	private static readonly StringName UiLeft = "ui_left";
	private static readonly StringName UiRight = "ui_right";
	private static readonly OptionCategory[] Categories = OptionsCatalog.Categories;
	private static readonly OptionEntry[] Entries = Categories.SelectMany(c => c.Entries).ToArray();

	private readonly Dictionary<string, string> _values = new();
	private Control _content;
	private OptionsGear _gear;
	private OptionsTabs _tabs;
	private OptionsList _list;
	private OptionsDropdown _dropdown;
	private Control _hints;
	private Panel _descriptionPanel;
	private Label _description;
	private SaveIndicator _indicator;
	private AudioStreamPlayer _click;
	private AudioStreamPlayer _saveSound;
	private Tween _intro;
	private int _selected;
	private bool _unsaved;
	private bool _asking;	// esperando la respuesta a RendererChangeRequested
	private bool _restarting;
	private float _albumSaveIn = -1f;
	private float _typed = -1f;	// letras que ya se ven de la muestra de velocidad; -1 = texto entero

	/// <summary>Hay una partida en curso que guardar antes de reiniciar. El menú de inicio (load_new_play.gd) lo pone en false.</summary>
	public bool SavesGame { get; set; } = true;

	private SaveService Partida => GetNodeOrNull<SaveService>("/root/Partida");
	private GraphicsService Graficos => GetNodeOrNull<GraphicsService>("/root/Graficos");

	public override void _Ready()
	{
		ProcessMode = ProcessModeEnum.Always;
		SetAnchorsPreset(LayoutPreset.FullRect);
		MouseFilter = MouseFilterEnum.Stop;
		_content = GetNode<Control>("Content");
		_gear = GetNode<OptionsGear>("Gear");
		_tabs = GetNode<OptionsTabs>("Content/Tabs");
		_list = GetNode<OptionsList>("Content/List");
		_dropdown = GetNode<OptionsDropdown>("Content/Dropdown");
		_hints = GetNode<Control>("Footer/HintMargin/Hints");
		_descriptionPanel = GetNode<Panel>("Content/Description");
		_description = GetNode<Label>("Content/Description/Text");
		_indicator = GetNode<SaveIndicator>("Indicator");
		_click = GetNode<AudioStreamPlayer>("GUI_Click");
		_saveSound = GetNode<AudioStreamPlayer>("GUI_Save");
		_tabs.CategoryPressed += GoToCategory;
		_list.Hovered += id => Select(IndexOf(id), reveal: false);
		_list.ValuePressed += (id, index) =>
		{
			Select(IndexOf(id), playSound: false);
			if (Entries[_selected].IsDropdown)
				OpenDropdown();
			else
				SetValue(Entries[_selected], index);
		};
		_dropdown.Chosen += ApplyDropdown;
		_dropdown.Hovered += _ => HighlightChanged();
		_dropdown.Dismissed += CloseDropdown;
		_list.HelpPressed += ShowHelp;
		Resized += Layout;
		Layout();
	}

	public void Open()
	{
		foreach (OptionEntry entry in Entries)
		{
			_values[entry.Id] = Load(entry);
			_list.Row(entry.Id).SetValue(entry.IndexOf(_values[entry.Id]));
		}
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
		SaveChanges();
		Visible = false;
		_intro?.Kill();
	}

	private static int IndexOf(string id) => System.Array.FindIndex(Entries, e => e.Id == id);

	private static int CategoryOf(OptionEntry entry) => System.Array.FindIndex(Categories, c => c.Entries.Contains(entry));

	// ---- Valores ----

	private string Load(OptionEntry entry) => entry.Id switch
	{
		OptionsCatalog.Quality => Graficos?.GetQuality() ?? entry.Default,
		OptionsCatalog.Renderer => Graficos?.GetActiveRenderer() ?? entry.Default,
		OptionsCatalog.Controls => entry.Default,
		_ => Partida?.GetOption(entry.Id) ?? entry.Default,
	};

	private void SetValue(OptionEntry entry, int index, bool playSound = true)
	{
		string value = entry.Values[index].Id;
		if (value == _values[entry.Id])
			return;
		_values[entry.Id] = value;
		_list.Row(entry.Id).SetValue(index);
		if (entry.Id == OptionsCatalog.Quality)
			Graficos?.SetQuality(value);
		else if (entry.Id != OptionsCatalog.Renderer)
			Partida?.SetOption(entry.Id, value);
		if (entry.Id == GameOptionCatalog.MusicAlbum)
			_albumSaveIn = AlbumSaveSeconds;
		if (playSound)
			_click.Play();
		if (entry == Entries[_selected])
			ShowDescription();
		if (entry.Id == OptionsCatalog.Renderer)
			AskRendererChange(value);
		else
			_unsaved = true;
	}

	private void Step(int by)
	{
		OptionEntry entry = Entries[_selected];
		if (!entry.IsEditable)
			return;
		if (entry.IsDropdown)
		{
			OpenDropdown();
			return;
		}
		_list.Reveal(entry.Id, false);	// por si la rueda la había dejado fuera
		SetValue(entry, Mathf.PosMod(entry.IndexOf(_values[entry.Id]) + by, entry.Values.Length));
	}

	// ---- Lista desplegable ----

	private static readonly string[] RowHints = { "KeyLeft", "KeyRight", "ChangeLabel", "Space2", "KeyQ", "KeyE", "CategoryLabel", "Space3", "KeyR", "ResetLabel" };
	private static readonly string[] DropdownHints = { "KeyEnter", "ApplyLabel" };

	private void OpenDropdown()
	{
		string id = Entries[_selected].Id;
		_list.Reveal(id, false);
		_dropdown.Open((OptionsRow)_list.Row(id));
		ShowHints(true);
		ShowDescription();
		_click.Play();
	}

	private void HighlightChanged()
	{
		ShowDescription();
		_click.Play();
	}

	private void ApplyDropdown(int index)
	{
		CloseDropdown();
		SetValue(Entries[_selected], index, playSound: false);
	}

	private void CloseDropdown()
	{
		_dropdown.Close();
		ShowHints(false);
		ShowDescription();
		_click.Play();
	}

	private void ShowHints(bool dropdown)
	{
		foreach (string name in RowHints)
			_hints.GetNode<Control>(name).Visible = !dropdown;
		foreach (string name in DropdownHints)
			_hints.GetNode<Control>(name).Visible = dropdown;
		_hints.GetNode<Label>("BackLabel").Text = dropdown ? "CANCELAR" : "GUARDAR Y SALIR";
	}

	private void HandleDropdownKey(InputEventKey key, Key k)
	{
		if (key.IsAction(UiUp) || k == Key.W)
			MoveHighlight(-1);
		else if (key.IsAction(UiDown) || k == Key.S)
			MoveHighlight(1);
		else if (key.Echo)
			return;	// el Enter que la abrió, si se mantiene pulsado, no debe elegir
		else if (k is Key.Enter or Key.KpEnter or Key.F)
			ApplyDropdown(_dropdown.Highlighted);
		else if (k is Key.Z or Key.Escape)
			CloseDropdown();
	}

	private void MoveHighlight(int by)
	{
		if (_dropdown.Move(by))
			HighlightChanged();
	}

	private void ResetCategory()
	{
		OptionCategory category = Categories[CategoryOf(Entries[_selected])];
		foreach (OptionEntry entry in category.Entries)
			SetValue(entry, entry.IndexOf(entry.Default), playSound: false);
		_click.Play();
		if (category.Entries.Any(e => e.IsEditable) && !_asking)
			ShowText($"{category.Title}: todas sus opciones vuelven a estar como al principio.");
	}

	private bool SaveChanges()
	{
		if (!_unsaved)
			return true;
		_unsaved = false;
		_albumSaveIn = -1f;
		bool graphics = Graficos?.SaveQuality() ?? false;
		bool game = Partida?.SaveOptions() ?? false;
		return graphics && game;
	}

	// ---- Renderizador ----

	private void AskRendererChange(string id)
	{
		SetBusy(true);
		EmitSignal(SignalName.RendererChangeRequested, id);
	}

	/// <param name="accepted">«Sí»: guardar la partida y reiniciar con el renderizador elegido.</param>
	/// <param name="map">Raíz del mapa (MapZones3D), de donde sale la posición que se guarda; null en el menú de inicio.</param>
	public void AnswerRendererChange(bool accepted, Node map)
	{
		if (!_asking || _restarting)
			return;
		if (accepted)
			SaveAndRestart(map);
		else
			CancelRendererChange();
	}

	private async void SaveAndRestart(Node map)
	{
		_restarting = true;
		SceneTree tree = GetTree();
		_indicator.ShowSaving();
		await ToSignal(tree.CreateTimer(SavingSeconds * 0.5), SceneTreeTimer.SignalName.Timeout);
		bool saved = SaveChanges() && (!SavesGame || Partida?.SaveFromMap(map) == true);
		await ToSignal(tree.CreateTimer(SavingSeconds * 0.5), SceneTreeTimer.SignalName.Timeout);
		_indicator.ShowResult(saved);
		if (!saved)
		{
			_restarting = false;
			CancelRendererChange();
			ShowText($"No se {(SavesGame ? "pudo guardar la partida" : "pudieron guardar las opciones")}, así que el renderizador sigue como estaba.");
			return;
		}
		_saveSound.Play();
		ShowText(SavesGame ? "Partida guardada. Reiniciando el juego..." : "Reiniciando el juego...");
		await ToSignal(tree.CreateTimer(RestartSeconds), SceneTreeTimer.SignalName.Timeout);
		Graficos.RestartWith(_values[OptionsCatalog.Renderer]);
	}

	private void CancelRendererChange()
	{
		OptionEntry entry = OptionsCatalog.Find(OptionsCatalog.Renderer);
		_values[entry.Id] = Load(entry);
		_list.Row(entry.Id).SetValue(entry.IndexOf(_values[entry.Id]));
		SetBusy(false);
		ShowDescription();
	}

	private void SetBusy(bool busy)
	{
		_asking = busy;
		_content.MouseBehaviorRecursive = busy ? MouseBehaviorRecursiveEnum.Disabled : MouseBehaviorRecursiveEnum.Inherited;
	}

	// ---- Selección ----

	private void Select(int index, bool playSound = true, bool instant = false, bool reveal = true)
	{
		index = Mathf.Clamp(index, 0, Entries.Length - 1);
		if (reveal)
			_list.Reveal(Entries[index].Id, instant);
		if (index == _selected && !instant)
			return;
		_selected = index;
		_list.Select(Entries[index].Id, instant);
		_tabs.SetCurrent(CategoryOf(Entries[index]));
		ShowDescription();
		if (playSound)
			_click.Play();
	}

	private void GoToCategory(int index)
	{
		index = Mathf.PosMod(index, Categories.Length);
		Select(IndexOf(Categories[index].Entries[0].Id), reveal: false);
		_list.RevealCategory(Categories[index].Id);
	}

	// ---- Explicación ----

	private void ShowDescription()
	{
		OptionEntry entry = Entries[_selected];
		// Con la lista desplegada se explica el valor señalado, antes de aplicarlo.
		string text = entry.Values[_dropdown.IsOpen ? _dropdown.Highlighted : entry.IndexOf(_values[entry.Id])].Description;
		if (entry.Id == OptionsCatalog.Renderer && Graficos?.IsVulkanMissing() == true)
			text += " Este equipo no pudo arrancar con Vulkan.";
		ShowText(text, entry.Id == GameOptionCatalog.TextSpeed);
	}

	private void ShowHelp(string id)
	{
		Select(IndexOf(id), playSound: false);
		ShowText(OptionsCatalog.Find(id).Help);
		_click.Play();
		EmitSignal(SignalName.HelpRequested, id);
	}

	/// <param name="typed">Se escribe letra a letra a la velocidad elegida, como un diálogo.</param>
	private void ShowText(string text, bool typed = false)
	{
		_description.Text = text;
		_typed = typed ? 0f : -1f;
		_description.VisibleCharacters = typed ? 0 : -1;
		FitDescription();
	}

	/// <summary>Baja la letra si el texto no cabe en el recuadro.</summary>
	private void FitDescription()
	{
		int size = 25;
		while (size > 18 && PartyTheme.Font.GetMultilineStringSize(_description.Text, HorizontalAlignment.Left, _description.Size.X, size).Y > _description.Size.Y)
			size--;
		_description.LabelSettings.FontSize = size;
	}

	public override void _Process(double delta)
	{
		if (!Visible)
			return;
		if (_albumSaveIn > 0f && (_albumSaveIn -= (float)delta) <= 0f)
			Partida?.SaveOptions();
		if (_typed < 0f)
			return;
		_typed += PreviewCharactersPerSecond * (Partida?.GetTextSpeedFactor() ?? 1f) * (float)delta;
		if (_typed >= _description.Text.Length)
			_typed = -1f;
		_description.VisibleCharacters = Mathf.FloorToInt(_typed);
	}

	// ---- Entrada ----

	public override void _UnhandledInput(InputEvent e)
	{
		if (!Visible || e is not InputEventKey { Pressed: true } key || _asking && !_restarting)
			return;	// mientras se pregunta, las teclas son del diálogo
		GetViewport().SetInputAsHandled();
		if (_restarting)
			return;
		Key k = key.PhysicalKeycode != Key.None ? key.PhysicalKeycode : key.Keycode;
		if (_dropdown.IsOpen)
		{
			HandleDropdownKey(key, k);
			return;
		}
		if (e.IsAction(UiUp) || k == Key.W)
			Select(_selected - 1);
		else if (e.IsAction(UiDown) || k == Key.S)
			Select(_selected + 1);
		else if (e.IsAction(UiLeft) || k == Key.A)
			Step(-1);
		else if (e.IsAction(UiRight) || k == Key.D)
			Step(1);
		else if (key.Echo)
			return;	// mantener pulsado el Enter que abrió la pantalla no debe cambiar nada
		else if (k is Key.Enter or Key.KpEnter or Key.F)
			Step(1);
		else if (k is Key.Q or Key.E)
			GoToCategory(CategoryOf(Entries[_selected]) + (k == Key.Q ? -1 : 1));
		else if (k == Key.R)
			ResetCategory();
		else if (k is Key.Z or Key.Escape)
			EmitSignal(SignalName.CloseRequested, SaveChanges());
	}

	// ---- Colocación ----

	private void Layout()
	{
		if (_list == null || Size.X <= 0)
			return;
		float slope = OptionsSlant.Slope(Size);
		float bottom = Size.Y - FooterHeight;
		float width = Mathf.Min(Mathf.Round(Size.X * 0.593f), 800f);
		const float tabsTop = 20f;
		const float tabsHeight = 38f;
		const float descriptionHeight = 98f;
		_tabs.Place(new Rect2(Left(tabsTop + tabsHeight * 0.5f), tabsTop, width, tabsHeight), slope);
		float y = tabsTop + tabsHeight + 16f;
		_descriptionPanel.Position = new Vector2(Left(y + descriptionHeight * 0.5f), y);
		_descriptionPanel.Size = new Vector2(width, descriptionHeight);
		y += descriptionHeight + 10f;
		// La lista llega a los lados de la pantalla: la flecha y la barra quedan fuera de las filas.
		_list.Place(Size, new Rect2(0, y, Size.X, bottom - 78f - y), width);
		float gear = Size.Y * 0.56f;
		_gear.Size = new Vector2(gear, gear);
		_gear.Position = new Vector2(OptionsSlant.BandEdge(Size, bottom) + width - gear * 0.36f, bottom - gear * 0.94f).Round();
		_indicator.Position = new Vector2(Size.X - 24f, 10f);
		FitDescription();

		float Left(float middle) => Mathf.Round(OptionsSlant.BandEdge(Size, middle) + 30f);
	}

	// ---- Consultas para las pruebas (Tools/Options/test_options_screen.gd) ----

	public string GetSelected() => Entries[_selected].Id;
	public string GetCategory() => Categories[CategoryOf(Entries[_selected])].Id;
	public string GetValue(string id) => _values[id];
	public string GetDescription() => _description.Text;
	public bool IsAsking() => _asking;
	public bool IsRestarting() => _restarting;
	public string GetIndicatorText() => _indicator.GetText();
	public OptionsList GetList() => _list;
	public bool IsDropdownOpen() => _dropdown.IsOpen;
	public int GetHighlighted() => _dropdown.Highlighted;
	public Rect2 GetDropdownItemRect(int index) => new(_dropdown.GlobalPosition + _dropdown.ItemRect(index).Position, _dropdown.ItemRect(index).Size);
	public Rect2 GetTabRect(int index) => new(_tabs.GlobalPosition + _tabs.TabRect(index).Position, _tabs.TabRect(index).Size);
}
