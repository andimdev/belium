using System.Collections.Generic;
using System.Linq;
using Belium.Pokemon;
using Belium.Save;
using Belium.Save.Model;
using Belium.UI.Pokemon;
using Godot;

namespace Belium.UI.Boxes;

/// <summary>
/// Submenú de cajas (Scenes/GUI/sub_menu_boxes.tscn): el equipo a la izquierda, la caja abierta en el centro con su
/// nombre y flechas arriba, y a la derecha un panel con el modelo 3D que solo se abre con el cursor sobre un Pokémon.
/// Enter, F o clic derecho sobre un Pokémon abren su menú: Datos, Mover, Quitar objeto, Cambiar nombre y Salir
/// (BoxScreen.Moving.cs). El modelo gira arrastrándolo con el ratón; un clic en un Pokémon lo deja fijado para poder
/// llevar el ratón hasta el panel. Debajo de la caja, tres botones (<see cref="BoxActionBar"/>): tipo de
/// selección, Ordenar (<see cref="BoxSortMenu"/>) y Buscar (<see cref="BoxSearchPanel"/>).
///
/// Selección múltiple: Enter o clic empieza un área en la casilla del cursor, las flechas o el ratón la extienden de
/// casilla en casilla y otro Enter o clic la termina; entonces sus Pokémon salen en una lista a la derecha
/// y se abre su menú.
///
/// Escena: como en el submenú Pokémon, las piezas fijas (Background, Title, Footer, GUI_Click) están en la escena y se
/// ven desde el primer fotograma; lo que depende de la partida se crea aquí dentro de <c>Content</c>, que es lo único
/// que aparece con un fundido. Así nunca se trasluce el mapa.
///
/// Controles: flechas, WASD o el ratón mueven el cursor. En el nombre de la caja (encima de la primera fila) ←/→
/// cambian de caja; Q y E lo hacen desde cualquier sitio. Enter (o F) pulsa los botones. Z o Esc deshacen lo último abierto
/// (menú de ordenar, área, lista) y, si no hay nada, emiten <see cref="CloseRequested"/>.
///
/// Memoria: retiene los modelos del equipo mientras está abierto; las imágenes de las cajas son suyas y se liberan con
/// él (UIRoot lo borra al cerrarlo).
/// </summary>
public partial class BoxScreen : Control
{
	[Signal] public delegate void CloseRequestedEventHandler();

	private enum Area { Party, Name, Box, Buttons, List }

	private const int PartySize = PokemonStorage.PartySize;
	/// <summary>Con un Pokémon fijado, lo que debe parar el ratón sobre otro para cambiar.</summary>
	private const double UnlockSeconds = 0.35;
	private const float FooterHeight = 48f;
	private const float SideMargin = 28f;
	private const float ColumnGap = 26f;
	private const float TopMargin = 28f;
	private const float HeaderHeight = 50f;
	private const float HeaderGap = 18f;
	private const float CardGap = 9f;
	/// <summary>Alto mínimo de la ficha del Pokémon, que va por debajo de la caja.</summary>
	private const float MinInfoHeight = 84f;
	private const float MaxButtonHeight = 66f;
	private const float MaxSideWidth = 330f;
	private const float MinSideWidth = 250f;

	private static readonly StringName UiUp = "ui_up";
	private static readonly StringName UiDown = "ui_down";
	private static readonly StringName UiLeft = "ui_left";
	private static readonly StringName UiRight = "ui_right";

	private readonly BoxPartyCard[] _cards = new BoxPartyCard[PartySize];
	/// <summary>Los seis puestos tal como se ven (null = vacío). Al sacar a uno su hueco se queda en su sitio hasta cerrar.</summary>
	private readonly PartySlotData[] _party = new PartySlotData[PartySize];
	private readonly List<string> _pinned = new();
	private readonly Dictionary<string, Texture2D> _images = new();
	private readonly List<string> _boxNames = new();
	private readonly List<BoxPage.Entry[]> _boxPokemon = new();
	private readonly BoxSelection _selection = new();

	private Control _content;
	private Control _partyTitle;
	private BoxNameBar _nameBar;
	private BoxGrid _grid;
	private BoxModelPanel _panel;
	private BoxActionBar _buttons;
	private BoxSelectionList _list;
	private Control _sortShade;
	private BoxSortMenu _sortMenu;
	private BoxSearchPanel _search;
	private BoxHints _hints;
	private Label _tip;
	private BoxCursor _cursor;
	private AudioStreamPlayer _click;
	private Tween _intro;

	private Area _area = Area.Box;
	private int _index;
	private int _box;
	private int _lastSlot;
	private bool _multiple;
	private bool _locked;
	private double _hoverWait = -1;
	private (Area Area, int Index) _hovered;
	private Tween _tipTween;

	public override void _Ready()
	{
		ProcessMode = ProcessModeEnum.Always;
		SetAnchorsPreset(LayoutPreset.FullRect);
		MouseFilter = MouseFilterEnum.Stop;
		Build();
		Resized += Layout;
		Layout();
	}

	/// <summary>Lee la partida y muestra el submenú con el cursor en el primer Pokémon del equipo.</summary>
	public void Open()
	{
		ReadSave();
		Visible = true;
		Layout();
		GetViewport()?.GuiReleaseFocus();
		ShowBox(0, 0);
		int first = NearestPartySlot(0);
		if (first >= 0)
			MoveCursor(Area.Party, first, playSound: false, instant: true);
		else
			MoveCursor(Area.Box, 0, playSound: false, instant: true);
		_intro?.Kill();
		_content.Modulate = new Color(1, 1, 1, 0);
		_intro = CreateTween().SetPauseMode(Tween.TweenPauseMode.Process);
		_intro.TweenProperty(_content, "modulate:a", 1f, 0.16f);
	}

	public void Close()
	{
		CloseMenu();
		EndMove();	// los que llevaba el cursor nunca salieron de su sitio
		Visible = false;
		_intro?.Kill();
		_panel.ReleaseModels();
		UnpinModels();
	}

	public override void _Process(double delta)
	{
		if (!Visible)
			return;
		if (_hoverWait >= 0 && (_hoverWait -= delta) < 0)
		{
			_locked = false;
			MoveCursor(_hovered.Area, _hovered.Index);
		}
		if (!BoxIconCache.Pump())
			return;
		_grid.RefreshPokemon();
		_list.RefreshIcons();
		_search.RefreshIcons();
	}

	public override void _ExitTree()
	{
		UnpinModels();
		// Las imágenes pedidas y no usadas se recogen: si no, Godot las guardaría en memoria.
		foreach ((string path, Texture2D image) in _images)
		{
			if (image == null)
				ResourceLoader.LoadThreadedGet(path);
		}
		_images.Clear();
	}

	// ---- Consultas para las pruebas (Tools/Boxes/test_box_screen.gd) ----

	public int GetShownCount() => _party.Count(p => p != null);
	public int GetBoxIndex() => _box;
	public int GetBoxCount() => _boxNames.Count;
	public string GetBoxName() => _boxNames[_box];
	/// <summary>Dónde está el cursor: «Party», «Name», «Box», «Buttons» o «List».</summary>
	public string GetCursorArea() => _area.ToString();
	public int GetCursorIndex() => _index;
	public bool IsPanelOpen() => _panel.IsOpen;
	public PokemonPartyStage GetStage() => _panel.GetStage();
	public int GetColumns() => BoxLayout.Columns;
	public int GetRows() => BoxLayout.Rows;
	public int GetSavedSlots() => SaveFile.BoxSlots;
	public Rect2 GetPartyCardRect(int slot) => _cards[slot].GetGlobalRect();
	public Rect2 GetSlotRect(int slot) => new(_grid.GlobalPosition + _grid.GetSlotRect(slot).Position, _grid.GetSlotRect(slot).Size);
	/// <summary>PNG del Pokémon de una casilla de la caja abierta («» si está vacía).</summary>
	public string GetSlotIconPath(int slot) => _grid.Pokemon.Entries[slot]?.IconPath ?? "";
	/// <summary>Nombre que ve el jugador del Pokémon de una casilla de la caja abierta («» si está vacía).</summary>
	public string GetSlotName(int slot) => _grid.Pokemon.Entries[slot] is { } e ? PartySlotData.NameOf(e.Pokemon) : "";
	public bool IsSlotEgg(int slot) => _grid.Pokemon.Entries[slot]?.Pokemon.IsEgg == true;
	public bool IsSlotOccupied(int slot) => _grid.Pokemon.Entries[slot] != null;
	public Rect2 GetSlotIconRect(int slot) => new(_grid.GlobalPosition + _grid.Pokemon.GetIconRect(slot).Position, _grid.Pokemon.GetIconRect(slot).Size);
	public int GetPendingIcons() => BoxIconCache.PendingCount;
	public Rect2 GetArrowRect(int direction) => _nameBar.GetArrowRect(direction);
	public Rect2 GetPanelRect() => _panel.GetGlobalRect();
	public Rect2 GetPanelModelRect() => new(_panel.GlobalPosition + _panel.ModelRect.Position, _panel.ModelRect.Size);
	public Rect2 GetPanelInfoRect() => new(_panel.GlobalPosition + _panel.InfoRect.Position, _panel.InfoRect.Size);
	public Rect2 GetGridRect() => _grid.GetGlobalRect();
	public Rect2 GetButtonRect(int button) => new(_buttons.GlobalPosition + _buttons.GetButtonRect(button).Position, _buttons.GetButtonRect(button).Size);
	public bool IsMultiple() => _multiple;
	/// <summary>«None», «Selecting» o «Done».</summary>
	public string GetSelectionState() => _selection.State.ToString();
	public Rect2I GetSelectionCells() => _selection.Cells;
	public BoxSelectionList GetSelectionList() => _list;
	public BoxModelPanel GetPanel() => _panel;
	public BoxSearchPanel GetSearch() => _search;
	public string GetHints() => _hints.Describe();
	public bool IsSlotShiny(int slot) => _grid.Pokemon.Entries[slot]?.Pokemon.Shiny == true;
	public bool IsSortMenuOpen() => _sortMenu.Visible;
	public Rect2 GetSortMenuRect() => _sortMenu.GetGlobalRect();

	// ---- Entrada ----

	public override void _UnhandledInput(InputEvent e)
	{
		if (!Visible || e is not InputEventKey { Pressed: true } key)
			return;
		if (_search.IsOpen)
		{
			GetViewport().SetInputAsHandled();	// el campo ya se quedó con lo suyo
			return;
		}
		Key k = key.PhysicalKeycode != Key.None ? key.PhysicalKeycode : key.Keycode;
		if (_menu.Visible)
		{
			if (k is Key.Pageup or Key.Pagedown)
				_list.ScrollRows(k == Key.Pageup ? -4 : 4);
			else if (!key.Echo || e.IsAction(UiUp) || e.IsAction(UiDown) || k is Key.W or Key.S)
				_menu.HandleKey(e.IsAction(UiUp) ? Key.Up : e.IsAction(UiDown) ? Key.Down : k);
		}
		else if (_sortMenu.Visible)
		{
			if (e.IsAction(UiUp) || k == Key.W)
				_sortMenu.Step(-1);
			else if (e.IsAction(UiDown) || k == Key.S)
				_sortMenu.Step(1);
			else if (!key.Echo && k is (Key.Enter or Key.KpEnter or Key.F))
				_sortMenu.Confirm();
			else if (!key.Echo && k is (Key.Z or Key.Escape))
				CloseSortMenu();
		}
		else if (k is Key.Z or Key.Escape)
		{
			if (!key.Echo)
				GoBack();
		}
		else if (k is Key.Enter or Key.KpEnter or Key.F)
		{
			if (!key.Echo)
				Confirm(openMenu: k == Key.F);
		}
		else if (k is Key.Q or Key.E)
		{
			// Sin repetición: mantener pulsada la E que abrió el submenú no debe pasar cajas.
			if (!key.Echo)
				StepBox(k == Key.Q ? -1 : 1);
		}
		else if (e.IsAction(UiUp) || k == Key.W)
			Navigate(Vector2I.Up);
		else if (e.IsAction(UiDown) || k == Key.S)
			Navigate(Vector2I.Down);
		else if (e.IsAction(UiLeft) || k == Key.A)
			Navigate(Vector2I.Left);
		else if (e.IsAction(UiRight) || k == Key.D)
			Navigate(Vector2I.Right);
		GetViewport().SetInputAsHandled();
	}

	private void Navigate(Vector2I dir)
	{
		_locked = false;
		_hoverWait = -1;
		switch (_area)
		{
			case Area.Party:
				if (dir.Y != 0)
					StepParty(dir.Y);
				else
				{
					int row = Mathf.Clamp(Mathf.RoundToInt(_index * (BoxLayout.Rows - 1f) / (PartySize - 1f)), 0, BoxLayout.Rows - 1);
					MoveCursor(Area.Box, row * BoxLayout.Columns + (dir.X > 0 ? 0 : BoxLayout.Columns - 1));
				}
				break;
			case Area.Name:
				if (dir.X != 0)
					StepBox(dir.X);
				else
				{
					if (dir.Y > 0 || _held != null)
						MoveCursor(Area.Box, (dir.Y > 0 ? 0 : BoxLayout.Rows - 1) * BoxLayout.Columns + (BoxLayout.Columns - 1) / 2);
					else
						MoveCursor(Area.Buttons, BoxActionBar.Sort);
				}
				break;
			case Area.Buttons:
				NavigateButtons(dir);
				break;
			case Area.List:
				if (dir.Y != 0)
					MoveCursor(Area.List, Mathf.Clamp(_index + dir.Y, 0, _list.RowCount - 1));
				else if (dir.X < 0)
					MoveCursor(Area.Box, _lastSlot);
				break;
			default:
				NavigateBox(dir);
				break;
		}
	}

	private void NavigateBox(Vector2I dir)
	{
		int column = _index % BoxLayout.Columns + dir.X;
		int row = _index / BoxLayout.Columns + dir.Y;
		Rect2I cells = CursorCells();
		if (_selection.State == BoxSelection.Phase.Selecting)
		{
			// El área no sale de la caja: en el borde el cursor se queda donde está.
			if (row >= 0 && row < BoxLayout.Rows && column >= 0 && column < BoxLayout.Columns)
				MoveCursor(Area.Box, row * BoxLayout.Columns + column);
		}
		else if (row < cells.Position.Y || _held != null && row >= cells.End.Y)
			MoveCursor(Area.Name, 0);
		else if (row >= BoxLayout.Rows)
			MoveCursor(Area.Buttons, column * BoxActionBar.Count / BoxLayout.Columns);
		else if (column >= cells.Position.X && column < cells.End.X)
			MoveCursor(Area.Box, row * BoxLayout.Columns + column);
		else if (column >= BoxLayout.Columns && HasList)
			MoveCursor(Area.List, 0);
		else if (NearestPartySlot(Mathf.RoundToInt(row * (PartySize - 1f) / Mathf.Max(BoxLayout.Rows - 1f, 1f))) is >= 0 and int slot)
			MoveCursor(Area.Party, slot);
		else
			MoveCursor(Area.Box, row * BoxLayout.Columns + Mathf.PosMod(column, BoxLayout.Columns));
	}

	private void NavigateButtons(Vector2I dir)
	{
		int button = _index + dir.X;
		if (dir.Y > 0)
			MoveCursor(Area.Name, 0);
		else if (dir.Y < 0)
			MoveCursor(Area.Box, (BoxLayout.Rows - 1) * BoxLayout.Columns + _index * BoxLayout.Columns / BoxActionBar.Count);
		else if (button >= 0 && button < BoxActionBar.Count)
			MoveCursor(Area.Buttons, button);
		else if (button >= BoxActionBar.Count && HasList)
			MoveCursor(Area.List, 0);
		else if (NearestPartySlot(PartySize - 1) is >= 0 and int slot)
			MoveCursor(Area.Party, slot);
		else
			MoveCursor(Area.Buttons, Mathf.PosMod(button, BoxActionBar.Count));
	}

	/// <summary>El ratón está sobre algo. Con un Pokémon fijado solo cuenta si se queda ahí: así puede cruzar la caja hasta el panel.</summary>
	private void Hover(Area area, int index)
	{
		if (!_locked)
			MoveCursor(area, index, playSound: area != Area.List);
		else if ((area, index) == (_area, _index))
			_hoverWait = -1;
		else if (_hoverWait < 0 || _hovered != (area, index))
		{
			_hovered = (area, index);
			_hoverWait = UnlockSeconds;
		}
	}

	private void MoveCursor(Area area, int index, bool playSound = true, bool instant = false)
	{
		if (_menu.Visible || _held != null && area is Area.Buttons or Area.List)
			return;
		_hoverWait = -1;
		if (area == Area.Box && _held != null)
		{
			// Un grupo no se sale de la caja.
			Rect2I cells = CursorCells();
			index = SlotOf(CellOf(index).Clamp(cells.Position, cells.End - Vector2I.One));
		}
		if (!instant && area == _area && index == _index)
			return;
		// Con un área a medias el cursor solo se mueve por la caja, también con el ratón.
		if (_selection.State == BoxSelection.Phase.Selecting && area != Area.Box)
			return;
		_area = area;
		_index = index;
		if (area == Area.Box)
		{
			_lastSlot = index;
			_selection.Extend(index);
			ShowSelection();
		}
		PlaceCursor(instant);
		UpdateRightPanel();
		if (playSound)
			_click.Play();
	}

	/// <summary>
	/// A la derecha va el Pokémon del cursor, del equipo o de la caja. Con una selección terminada, la caja enseña su lista.
	/// </summary>
	private void UpdateRightPanel()
	{
		bool list = _held?.IsGroup ?? _area != Area.Party && _selection.State == BoxSelection.Phase.Done;
		// Sin nadie en la casilla, el que lleva el cursor.
		BoxPage.Entry entry = (_area == Area.Box ? _boxPokemon[_box][_index] : null) ?? (_held != null ? _held.Items[0].Entry : null);
		if (list)
			_panel.HidePanel();
		else if (_area == Area.Party && _party[_index] != null)
			ShowInPanel(_party[_index], fromBox: false);
		else if (entry != null)
			ShowInPanel(new PartySlotData(entry.Pokemon), fromBox: true);
		else
			_panel.HidePanel();
		if (list)
		{
			_list.Reopen();
			_list.Highlight(_area == Area.List ? _index : -1);
		}
		else
			_list.HideList();
		MarkPartyTargets();
		UpdateHints();
	}

	private void UpdateHints()
	{
		if (_search.IsOpen)
			_hints.Show("ELEGIR", vertical: true, boxes: false, enter: _search.GetList().Count > 0 ? "OPCIONES" : "", back: "CERRAR", onlyEscape: true);
		else if (_menu.Visible)
			_hints.Show("MOVER", vertical: true, boxes: false, enter: "ELEGIR", back: "CERRAR");
		else if (_held != null)
			_hints.Show("MOVER", vertical: false, boxes: true, enter: _area is Area.Party or Area.Box ? "SOLTAR" : "", back: "CANCELAR");
		else if (_sortMenu.Visible)
			_hints.Show("MOVER", vertical: true, boxes: false, enter: "ORDENAR", back: "CERRAR");
		else if (_selection.State == BoxSelection.Phase.Selecting)
			_hints.Show("EXTENDER", vertical: false, boxes: false, enter: "TERMINAR", back: "CANCELAR");
		else
		{
			string enter = _area == Area.Buttons ? "ELEGIR" : _area == Area.Box && _multiple ? "SELECCIONAR" : PlacesUnderCursor().Count > 0 ? "OPCIONES" : "";
			_hints.Show("MOVER", vertical: false, boxes: true, enter, _selection.State == BoxSelection.Phase.Done ? "QUITAR" : "VOLVER");
		}
	}

	private void PlaceCursor(bool instant)
	{
		PlaceHeld(instant);
		// En la lista la fila elegida lleva su propio marco: el cursor no puede salirse de la zona visible.
		_cursor.Visible = _area != Area.List;
		if (_area == Area.List)
			return;
		(Rect2 target, int radius) = _area switch
		{
			Area.Party => (_cards[_index].GetRect(), 16),
			Area.Buttons => (new Rect2(_buttons.Position + _buttons.GetButtonRect(_index).Position, _buttons.GetButtonRect(_index).Size), 15),
			Area.Name => (new Rect2(_nameBar.Position + _nameBar.GetPlateRect().Position, _nameBar.GetPlateRect().Size), 8),
			_ => (new Rect2(_grid.Position + _grid.GetSlotRect(_index).Position, _grid.GetSlotRect(_index).Size), 6),
		};
		_cursor.MoveTo(target, radius, pointerOnLeft: _area == Area.Party, instant);
	}

	// ---- Botones y selección ----

	private bool HasList => _selection.State == BoxSelection.Phase.Done && _list.RowCount > 0;

	/// <summary>Los que lleva el cursor van con él: en el centro de la casilla o al final de la tarjeta, para dejar ver su nombre.</summary>
	private void PlaceHeld(bool instant)
	{
		if (_held == null)
			return;
		Vector2 center = _area switch
		{
			Area.Party => _cards[_index].Position + new Vector2(_cards[_index].Size.X - (_held.IsGroup ? 72f : 40f), _cards[_index].Size.Y * 0.5f),
			Area.Name => _nameBar.Position + _nameBar.GetPlateRect().GetCenter(),
			_ => _grid.Position + _grid.GetSlotRect(_index).GetCenter(),
		};
		_grid.SetCovered(_area == Area.Box ? _held.Items.Select(i => SlotOf(CellOf(_index) + i.Offset)) : Enumerable.Empty<int>());
		_heldView.MoveTo(center, compact: _area != Area.Box, instant);
	}

	/// <summary>
	/// Enter y F: sueltan lo que lleva el cursor, pulsan su botón o abren el menú de su Pokémon. En selección múltiple, sobre
	/// la caja, empiezan o terminan el área; F sobre lo ya seleccionado vuelve a abrir su menú.
	/// </summary>
	private void Confirm(bool openMenu)
	{
		if (_held != null)
			Drop();
		else if (_area == Area.Buttons)
			PressButton(_index, byKey: true);
		else if (_area == Area.Box && _multiple && !(openMenu && _selection.State == BoxSelection.Phase.Done && _selection.Slots().Contains(_index)))
			ToggleArea(_index);
		else
			OpenMenu();
	}

	/// <summary>Clic izquierdo sobre un Pokémon o una casilla.</summary>
	private void Click(Area area, int index)
	{
		_locked = false;
		MoveCursor(area, index, playSound: false);
		if (_held != null)
			Drop();
		else if (area == Area.Box && _multiple)
			ToggleArea(index);
		else
			_locked = PlacesUnderCursor().Count > 0;
	}

	/// <summary>Clic derecho sobre un Pokémon: su menú.</summary>
	private void RightClick(Area area, int index)
	{
		if (_held != null || _selection.State == BoxSelection.Phase.Selecting)
			return;
		MoveCursor(area, index, playSound: false);
		OpenMenu();
	}

	/// <summary>Con Pokémon en la mano, el clic derecho cancela en cualquier sitio de la pantalla.</summary>
	public override void _Input(InputEvent e)
	{
		if (!Visible || _held == null || e is not InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true })
			return;
		CancelMove();
		GetViewport().SetInputAsHandled();
	}

	/// <summary>Z o Esc: cierra lo último que se abrió antes de salir.</summary>
	private void GoBack()
	{
		if (_held != null)
		{
			CancelMove();
			return;
		}
		if (_selection.State == BoxSelection.Phase.None)
		{
			EmitSignal(SignalName.CloseRequested);
			return;
		}
		ClearSelection();
		_click.Play();
	}

	private void PressButton(int button, bool byKey = false)
	{
		_buttons.Bump(button);
		switch (button)
		{
			case BoxActionBar.Select:
				_multiple = !_multiple;
				_buttons.Multiple = _multiple;
				ClearSelection();
				_click.Play();
				break;
			case BoxActionBar.Sort:
				if (_selection.State == BoxSelection.Phase.Selecting)
					ClearSelection();
				MoveCursor(Area.Buttons, button, playSound: false);
				OpenSortMenu();
				_click.Play();
				break;
			case BoxActionBar.Search:
				if (_selection.State == BoxSelection.Phase.Selecting)
					ClearSelection();
				MoveCursor(Area.Buttons, button, playSound: false);
				OpenSearch(byKey);
				_click.Play();
				break;
		}
	}

	private void ToggleArea(int slot)
	{
		if (_selection.State == BoxSelection.Phase.Selecting)
		{
			_selection.Finish();
			FillList();
		}
		else
			_selection.Begin(slot);
		ShowSelection();
		UpdateRightPanel();
		_click.Play();
		if (_selection.State == BoxSelection.Phase.Done)
			OpenMenu();
	}

	private void FillList()
	{
		var items = new List<BoxSelectionList.Item>();
		foreach (int i in _selection.Slots())
		{
			if (_boxPokemon[_box][i] is { } entry)
				items.Add(new BoxSelectionList.Item(entry.Pokemon, entry.IconPath));
		}
		_list.ShowItems(items);
	}

	private void ShowSelection() => _grid.ShowArea(_selection.Cells, _selection.State == BoxSelection.Phase.Done);

	private void ClearSelection()
	{
		_selection.Clear();
		ShowSelection();
		if (_area == Area.List)
			MoveCursor(Area.Box, _lastSlot, playSound: false);
		UpdateRightPanel();
	}

	private void OpenSortMenu()
	{
		Rect2 button = _buttons.GetButtonRect(BoxActionBar.Sort);
		_sortShade.Visible = true;
		_sortMenu.Open();
		_buttons.OpenButton = BoxActionBar.Sort;
		UpdateHints();
		// Encima del botón, dejando sitio a la flecha del cursor.
		_sortMenu.Position = _buttons.Position + new Vector2(button.GetCenter().X - _sortMenu.Size.X * 0.5f, -_sortMenu.Size.Y - 22f).Round();
	}

	private void CloseSortMenu()
	{
		_sortMenu.Close();
		_sortShade.Visible = false;
		_buttons.OpenButton = -1;
		UpdateHints();
	}

	private void OpenSearch(bool byKey)
	{
		var all = new List<BoxResultList.Entry>();
		for (int i = 0; i < _boxPokemon.Count; i++)
		{
			foreach (BoxPage.Entry entry in _boxPokemon[i])
			{
				if (entry != null)
					all.Add(new BoxResultList.Entry(entry.Pokemon) { IconPath = entry.IconPath, BoxName = _boxNames[i] });
			}
		}
		_search.Open(all, byKey);
		UpdateHints();
	}

	private void CloseSearch()
	{
		_search.Close();
		RequestIcons(_box);	// suelta las miniaturas de las demás cajas
		UpdateHints();
	}

	/// <summary>Lleva el cursor al Pokémon elegido en la búsqueda, en su caja, y abre su menú.</summary>
	private void GoToResult(string uid)
	{
		(int box, int slot) = FindInBoxes(uid);
		if (box < 0)
		{
			CloseSearch();
			ShowTip("Ese Pokémon ya no está en las cajas.");
			return;
		}
		_multiple = _buttons.Multiple = false;
		_selection.Clear();
		ShowSelection();
		_search.Close();
		if (box != _box)
		{
			int direction = Mathf.Sign(box - _box);
			ShowBox(box, direction);
			_nameBar.Bump(direction);
		}
		else
			RequestIcons(_box);
		MoveCursor(Area.Box, slot, playSound: false);
		UpdateRightPanel();
		_locked = true;	// como tras un clic: el ratón está donde estaba la lista, no sobre él
		OpenMenu();
	}

	private (int Box, int Slot) FindInBoxes(string uid)
	{
		for (int i = 0; i < _boxPokemon.Count; i++)
		{
			int slot = System.Array.FindIndex(_boxPokemon[i], e => e?.Pokemon.Uid == uid);
			if (slot >= 0)
				return (i, slot);
		}
		return (-1, -1);
	}

	private void HideTip()
	{
		_tipTween?.Kill();
		_tip.Modulate = new Color(1, 1, 1, 0);
	}

	private void ShowTip(string text)
	{
		_tip.Text = text;
		_tip.Modulate = Colors.White;
		_tipTween?.Kill();
		_tipTween = CreateTween().SetPauseMode(Tween.TweenPauseMode.Process);
		_tipTween.TweenInterval(2.4);
		_tipTween.TweenProperty(_tip, "modulate:a", 0f, 0.3f);
	}

	/// <summary>Ordena todas las cajas abiertas y enseña la primera, donde empieza el orden nuevo.</summary>
	private void SortBoxes(string order)
	{
		CloseSortMenu();
		ClearSelection();
		if (GetNodeOrNull<SaveService>("/root/Partida")?.SortBoxes(BoxSortOrder.Get(order)) != true)
		{
			ShowTip("No se pudieron ordenar las cajas.");
			return;
		}
		ReadBoxes();
		ShowBox(0, 0);
		_click.Play();
	}

	// ---- Cajas ----

	/// <summary>Pasa a la caja anterior (-1) o siguiente (1), dando la vuelta entre las abiertas.</summary>
	private void StepBox(int direction)
	{
		if (_boxNames.Count < 2 || _selection.State == BoxSelection.Phase.Selecting)
			return;
		if (_held == null)
			ClearSelection();
		ShowBox(Mathf.PosMod(_box + direction, _boxNames.Count), direction);
		_nameBar.Bump(direction);
		UpdateRightPanel();
		_click.Play();
	}

	private void ShowBox(int box, int direction)
	{
		_box = box;
		RequestIcons(box);
		_grid.ShowPage(LoadImage(BoxLayout.BackgroundPath(box)), _boxPokemon[box], direction);
		ShowHeldOrigin();
		_nameBar.SetBox(_boxNames[box], LoadImage(BoxLayout.NamePlatePath(box)));
		// Las vecinas se piden ya en segundo plano: el siguiente cambio no espera al disco.
		foreach (int step in new[] { -1, 1 })
		{
			int near = Mathf.PosMod(box + step, _boxNames.Count);
			RequestImage(BoxLayout.BackgroundPath(near));
			RequestImage(BoxLayout.NamePlatePath(near));
		}
	}

	/// <summary>Pide las miniaturas de una caja y de sus vecinas, en ese orden, y suelta las demás.</summary>
	private void RequestIcons(int box)
	{
		// También los del equipo y los que lleva el cursor: saltan de una tarjeta o vienen de otra caja.
		var wanted = new HashSet<string>();
		var others = _partyPokemon.Where(p => p != null).Select(BoxPage.EntryOf).ToList();
		if (_held != null)
			others.AddRange(_held.Items.Select(i => i.Entry));
		foreach (BoxPage.Entry entry in others)
		{
			if (entry.IconPath.Length > 0 && wanted.Add(entry.IconPath))
				BoxIconCache.Request(entry.IconPath);
		}
		foreach (int step in new[] { 0, 1, -1 })
		{
			foreach (BoxPage.Entry entry in _boxPokemon[Mathf.PosMod(box + step, _boxPokemon.Count)])
			{
				if (entry != null && entry.IconPath.Length > 0 && wanted.Add(entry.IconPath))
					BoxIconCache.Request(entry.IconPath);
			}
		}
		BoxIconCache.Trim(wanted);
	}

	private void RequestImage(string path)
	{
		if (_images.ContainsKey(path) || !ResourceLoader.Exists(path))
			return;
		if (ResourceLoader.LoadThreadedRequest(path, "Texture2D") == Error.Ok)
			_images[path] = null;	// pedida, sin recoger todavía
	}

	private Texture2D LoadImage(string path)
	{
		bool requested = _images.TryGetValue(path, out Texture2D image);
		if (image != null)
			return image;
		image = requested
			? ResourceLoader.LoadThreadedGet(path) as Texture2D
			: ResourceLoader.Exists(path) ? ResourceLoader.Load<Texture2D>(path) : null;
		if (image != null)
			_images[path] = image;
		return image;
	}

	// ---- Partida ----

	private void ReadSave()
	{
		System.Array.Clear(_partyPokemon);
		_followerAtOpen = GetNodeOrNull<SaveService>("/root/Partida")?.GetFollower() ?? "";
		CharacterState character = GetNodeOrNull<SaveService>("/root/Partida")?.Current?.Character;
		if (character != null)
		{
			for (int i = 0; i < Mathf.Min(character.Party.Count, PartySize); i++)
				_partyPokemon[i] = character.Party[i];
		}
		ReadBoxes();
		ShowParty();
		_nameBar.SetArrowsVisible(_boxNames.Count > 1);
		PinModels(load: true);
	}

	private void ReadBoxes()
	{
		_boxNames.Clear();
		_boxPokemon.Clear();
		CharacterState character = GetNodeOrNull<SaveService>("/root/Partida")?.Current?.Character;
		if (character != null)
		{
			int open = Mathf.Min(character.UnlockedBoxes, character.Boxes.Count);
			for (int i = 0; i < open; i++)
			{
				_boxNames.Add(string.IsNullOrWhiteSpace(character.Boxes[i].Name) ? $"Caja {i + 1}" : character.Boxes[i].Name);
				_boxPokemon.Add(BoxPage.Read(character.Boxes[i]));
			}
		}
		if (_boxNames.Count == 0)
		{
			_boxNames.Add("Caja 1");
			_boxPokemon.Add(new BoxPage.Entry[BoxLayout.SlotCount]);
		}
	}

	/// <summary>
	/// Retiene los modelos del equipo y suelta los de quienes ya no están. Con <paramref name="load"/>, los pide si la
	/// precarga del menú no lo hizo; al mover, los nuevos se cargan cuando se ven, como los de las cajas.
	/// </summary>
	private void PinModels(bool load)
	{
		HashSet<string> wanted = _party.Select(ModelPathOf).Where(p => p.Length > 0).ToHashSet();
		foreach (string path in wanted)
		{
			if (_pinned.Contains(path) || !load && !PokemonModelCache.IsCached(path))
				continue;
			PokemonModelCache.Acquire(path);
			if (load)
				PokemonModelCache.Request(path);
			_pinned.Add(path);
		}
		foreach (string path in _pinned.Where(p => !wanted.Contains(p)).ToList())
		{
			PokemonModelCache.Release(path);
			_pinned.Remove(path);
		}
	}

	private void UnpinModels()
	{
		foreach (string path in _pinned)
			PokemonModelCache.Release(path);
		_pinned.Clear();
	}

	// ---- Construcción ----

	private void Build()
	{
		_content = GetNode<Control>("Content");
		_click = GetNode<AudioStreamPlayer>("GUI_Click");

		_partyTitle = new Control { MouseFilter = MouseFilterEnum.Ignore };
		_partyTitle.Draw += DrawPartyTitle;
		_content.AddChild(_partyTitle);
		for (int i = 0; i < PartySize; i++)
		{
			var card = new BoxPartyCard { Slot = i };
			card.Hovered += slot => Hover(Area.Party, slot);
			card.Clicked += slot => Click(Area.Party, slot);
			card.MenuRequested += slot => RightClick(Area.Party, slot);
			card.MouseExited += () => _hoverWait = -1;
			_content.AddChild(card);
			_cards[i] = card;
		}

		_grid = new BoxGrid();
		_grid.SlotHovered += slot => Hover(Area.Box, slot);
		_grid.SlotClicked += slot => Click(Area.Box, slot);
		_grid.SlotMenuRequested += slot => RightClick(Area.Box, slot);
		_grid.MouseExited += () => _hoverWait = -1;
		_content.AddChild(_grid);
		_buttons = new BoxActionBar();
		_buttons.Hovered += button => Hover(Area.Buttons, button);
		_buttons.MouseExited += () => _hoverWait = -1;
		_buttons.Pressed += button =>
		{
			MoveCursor(Area.Buttons, button, playSound: false);
			PressButton(button);
		};
		_content.AddChild(_buttons);
		_nameBar = new BoxNameBar();
		_nameBar.StepRequested += StepBox;
		_nameBar.PlateHovered += () => Hover(Area.Name, 0);
		_nameBar.MouseExited += () => _hoverWait = -1;
		_content.AddChild(_nameBar);

		_panel = new BoxModelPanel();
		_content.AddChild(_panel);
		_list = new BoxSelectionList();
		_list.RowHovered += row => Hover(Area.List, row);
		_content.AddChild(_list);
		_cursor = new BoxCursor();
		_content.AddChild(_cursor);
		_heldView = new BoxHeldPokemon();
		_content.AddChild(_heldView);

		// Con el menú de ordenar abierto, un clic fuera lo cierra y no llega a lo de debajo.
		_sortShade = new Control { MouseFilter = MouseFilterEnum.Stop, Visible = false };
		_sortShade.SetAnchorsPreset(LayoutPreset.FullRect);
		_sortShade.GuiInput += e =>
		{
			if (e is InputEventMouseButton { Pressed: true })
				CloseSortMenu();
		};
		_content.AddChild(_sortShade);
		_sortMenu = new BoxSortMenu();
		_sortMenu.OptionChosen += SortBoxes;
		_content.AddChild(_sortMenu);
		_tip = new Label
		{
			LabelSettings = PartyTheme.Label(28, Colors.White, 8, PartyTheme.Outline),
			HorizontalAlignment = HorizontalAlignment.Center,
			MouseFilter = MouseFilterEnum.Ignore,
			Modulate = new Color(1, 1, 1, 0),
		};
		_content.AddChild(_tip);
		// Con el menú abierto, un clic fuera lo cierra. No cubre el panel derecho: la rueda sigue desplazando la lista.
		_menuShade = new Control { MouseFilter = MouseFilterEnum.Stop, Visible = false };
		_menuShade.GuiInput += e =>
		{
			if (e is InputEventMouseButton { Pressed: true, DoubleClick: false, ButtonIndex: MouseButton.Left or MouseButton.Right })
				CloseMenu();
		};
		_content.AddChild(_menuShade);
		_menu = new PartyActionMenu();
		_menu.OptionChosen += OnMenuOption;
		_menu.Cancelled += () =>
		{
			CloseMenu();
			_click.Play();
		};
		_content.AddChild(_menu);

		// Encima de todo menos del pie, que sigue nítido con sus teclas.
		_search = new BoxSearchPanel { AnchorRight = 1f, AnchorBottom = 1f, OffsetBottom = -FooterHeight };
		_search.CloseRequested += CloseSearch;
		_search.PokemonChosen += GoToResult;
		_search.ResultsChanged += UpdateHints;
		AddChild(_search);
		_hints = new BoxHints(GetNode<Control>("Footer/HintMargin/Hints"));
	}

	/// <summary>
	/// Tres columnas con el mismo borde de arriba y de abajo: equipo, caja centrada en la pantalla y panel del modelo.
	/// La tarjeta del modelo acaba a la altura de la caja y la ficha del Pokémon, a la del equipo; la caja se reduce lo
	/// necesario para caber a lo ancho (1080×720) y dejar sitio a esa ficha.
	/// </summary>
	private void Layout()
	{
		if (_grid == null)
			return;
		Vector2 size = Size;
		float columnTop = TopMargin + HeaderHeight + HeaderGap;
		float maxHeight = size.Y - FooterHeight - columnTop - TopMargin;
		float columnHeight = Mathf.Min(BoxLayout.BackgroundSize.Y, maxHeight);
		float maxScale = Mathf.Min(1f, (columnHeight - CardGap - MinInfoHeight) / BoxLayout.BackgroundSize.Y);
		float side = Mathf.Clamp((size.X - BoxLayout.BackgroundSize.X * maxScale) * 0.5f - SideMargin - ColumnGap, MinSideWidth, MaxSideWidth);
		float maxWidth = size.X - (side + SideMargin + ColumnGap) * 2f;
		float scale = Mathf.Min(maxScale, maxWidth / BoxLayout.BackgroundSize.X);
		Vector2 gridSize = (BoxLayout.BackgroundSize * scale).Floor();
		float gridX = Mathf.Floor((size.X - gridSize.X) * 0.5f);
		// En pantallas muy anchas los laterales acompañan a la caja en lugar de irse a los bordes.
		float leftX = gridX - ColumnGap - side;
		float rightX = gridX + gridSize.X + ColumnGap;

		_nameBar.Position = new Vector2(gridX, TopMargin);
		_nameBar.Size = new Vector2(gridSize.X, HeaderHeight);
		_grid.Position = new Vector2(gridX, columnTop);
		_grid.Size = gridSize;

		// Los botones, centrados en la franja que queda bajo la caja, a la altura de la ficha del Pokémon.
		float bandTop = columnTop + gridSize.Y + CardGap;
		float band = columnTop + columnHeight - bandTop;
		float buttonHeight = Mathf.Min(MaxButtonHeight, band);
		_buttons.Position = new Vector2(gridX, Mathf.Round(bandTop + (band - buttonHeight) * 0.5f));
		_buttons.Size = new Vector2(gridSize.X, buttonHeight);
		if (_sortMenu.Visible)
			CloseSortMenu();
		_tip.Position = new Vector2(gridX, _buttons.Position.Y + buttonHeight + 14f);
		_tip.Size = new Vector2(gridSize.X, 36);

		_partyTitle.Position = new Vector2(leftX, TopMargin);
		_partyTitle.Size = new Vector2(side, HeaderHeight);
		_partyTitle.QueueRedraw();
		float cardHeight = (columnHeight - CardGap * (PartySize - 1)) / PartySize;
		for (int i = 0; i < PartySize; i++)
		{
			_cards[i].Position = new Vector2(leftX, columnTop + i * (cardHeight + CardGap));
			_cards[i].Size = new Vector2(side, cardHeight);
		}
		_panel.Place(new Rect2(rightX, TopMargin, side, columnTop + columnHeight - TopMargin),
			modelHeight: columnTop + gridSize.Y - TopMargin, gap: CardGap);
		_list.Position = _panel.Position;
		_list.Size = _panel.Size;
		_menuShade.Size = new Vector2(_panel.Position.X - 6f, size.Y);
		_heldView.SetGrid(_grid.GetSlotRect(0).Size, _grid.GetSlotRect(BoxLayout.Columns + 1).Position - _grid.GetSlotRect(0).Position);
		if (_menu.Visible)
			PlaceMenu();
		PlaceCursor(instant: true);
	}

	/// <summary>Rótulo del equipo: el panel blanco con acento oscuro de la cabecera del submenú Pokémon.</summary>
	private void DrawPartyTitle()
	{
		const float accent = 56f;
		const int radius = 14;
		Vector2 size = _partyTitle.Size;
		_partyTitle.DrawStyleBox(PartyTheme.RoundedPanel(PartyTheme.PanelDark, radius), new Rect2(Vector2.Zero, size));
		var white = new StyleBoxFlat { BgColor = PartyTheme.PanelWhite, CornerDetail = 10, AntiAliasing = true };
		white.CornerRadiusTopRight = white.CornerRadiusBottomRight = radius;
		_partyTitle.DrawStyleBox(white, new Rect2(accent, 0, size.X - accent, size.Y));
		_partyTitle.DrawColoredPolygon(new[] { new Vector2(accent - 2, 0), new Vector2(accent + 22, 0), new Vector2(accent, size.Y) }, PartyTheme.PanelDark);
		PartyTheme.DrawPokeBall(_partyTitle, new Vector2(accent * 0.5f + 3, size.Y * 0.5f), 15);
		_partyTitle.DrawString(PartyTheme.Font, new Vector2(accent + 20, size.Y * 0.5f + 11), "EQUIPO", HorizontalAlignment.Center,
			size.X - accent - 32, 32, PartyTheme.TextDark);
	}
}
