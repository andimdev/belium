using System.Collections.Generic;
using Belium.Pokemon;
using Belium.Save;
using Belium.Save.Model;
using Belium.UI.Pokemon;
using Godot;

namespace Belium.UI.Boxes;

/// <summary>
/// Submenú de cajas (Scenes/GUI/sub_menu_boxes.tscn): el equipo a la izquierda, la caja abierta en el centro con su
/// nombre y flechas arriba, y a la derecha un panel con el modelo 3D que solo se abre con el cursor sobre un Pokémon.
/// Primera versión: las casillas de la caja salen vacías aunque la partida tenga Pokémon guardados.
///
/// Escena: como en el submenú Pokémon, las piezas fijas (Background, Title, Footer, GUI_Click) están en la escena y se
/// ven desde el primer fotograma; lo que depende de la partida se crea aquí dentro de <c>Content</c>, que es lo único
/// que aparece con un fundido. Así nunca se trasluce el mapa.
///
/// Controles: flechas, WASD o el ratón mueven el cursor. En el nombre de la caja (encima de la primera fila) ←/→
/// cambian de caja; Q y E lo hacen desde cualquier sitio. Z o Esc emiten <see cref="CloseRequested"/>.
///
/// Memoria: retiene los modelos del equipo mientras está abierto; las imágenes de las cajas son suyas y se liberan con
/// él (UIRoot lo borra al cerrarlo).
/// </summary>
public partial class BoxScreen : Control
{
	[Signal] public delegate void CloseRequestedEventHandler();

	private enum Area { Party, Name, Box }

	private const int PartySize = 6;
	private const float FooterHeight = 48f;
	private const float SideMargin = 28f;
	private const float ColumnGap = 26f;
	private const float TopMargin = 28f;
	private const float HeaderHeight = 50f;
	private const float HeaderGap = 18f;
	private const float CardGap = 9f;
	/// <summary>Alto mínimo de la ficha del Pokémon, que va por debajo de la caja.</summary>
	private const float MinInfoHeight = 84f;
	private const float MaxSideWidth = 330f;
	private const float MinSideWidth = 250f;

	private static readonly StringName UiUp = "ui_up";
	private static readonly StringName UiDown = "ui_down";
	private static readonly StringName UiLeft = "ui_left";
	private static readonly StringName UiRight = "ui_right";

	private readonly BoxPartyCard[] _cards = new BoxPartyCard[PartySize];
	private readonly List<PartySlotData> _party = new();
	private readonly List<string> _pinned = new();
	private readonly Dictionary<string, Texture2D> _images = new();
	private readonly List<string> _boxNames = new();

	private Control _content;
	private Control _partyTitle;
	private BoxNameBar _nameBar;
	private BoxGrid _grid;
	private BoxModelPanel _panel;
	private BoxCursor _cursor;
	private AudioStreamPlayer _click;
	private Tween _intro;

	private Area _area = Area.Box;
	private int _index;
	private int _box;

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
		if (_party.Count > 0)
			MoveCursor(Area.Party, 0, playSound: false, instant: true);
		else
			MoveCursor(Area.Box, 0, playSound: false, instant: true);
		_intro?.Kill();
		_content.Modulate = new Color(1, 1, 1, 0);
		_intro = CreateTween().SetPauseMode(Tween.TweenPauseMode.Process);
		_intro.TweenProperty(_content, "modulate:a", 1f, 0.16f);
	}

	public void Close()
	{
		Visible = false;
		_intro?.Kill();
		UnpinModels();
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

	public int GetShownCount() => _party.Count;
	public int GetBoxIndex() => _box;
	public int GetBoxCount() => _boxNames.Count;
	public string GetBoxName() => _boxNames[_box];
	/// <summary>Dónde está el cursor: «Party», «Name» o «Box».</summary>
	public string GetCursorArea() => _area.ToString();
	public int GetCursorIndex() => _index;
	public bool IsPanelOpen() => _panel.IsOpen;
	public PokemonPartyStage GetStage() => _panel.GetStage();
	public int GetColumns() => BoxLayout.Columns;
	public int GetRows() => BoxLayout.Rows;
	public Rect2 GetPartyCardRect(int slot) => _cards[slot].GetGlobalRect();
	public Rect2 GetSlotRect(int slot) => new(_grid.GlobalPosition + _grid.GetSlotRect(slot).Position, _grid.GetSlotRect(slot).Size);
	public Rect2 GetArrowRect(int direction) => _nameBar.GetArrowRect(direction);
	public Rect2 GetPanelRect() => _panel.GetGlobalRect();
	public Rect2 GetPanelModelRect() => new(_panel.GlobalPosition + _panel.ModelRect.Position, _panel.ModelRect.Size);
	public Rect2 GetPanelInfoRect() => new(_panel.GlobalPosition + _panel.InfoRect.Position, _panel.InfoRect.Size);
	public Rect2 GetGridRect() => _grid.GetGlobalRect();

	// ---- Entrada ----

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
		switch (_area)
		{
			case Area.Party:
				if (dir.Y != 0)
					MoveCursor(Area.Party, Mathf.PosMod(_index + dir.Y, _party.Count));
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
					MoveCursor(Area.Box, (dir.Y > 0 ? 0 : BoxLayout.Rows - 1) * BoxLayout.Columns + (BoxLayout.Columns - 1) / 2);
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
		if (row < 0 || row >= BoxLayout.Rows)
			MoveCursor(Area.Name, 0);
		else if (column >= 0 && column < BoxLayout.Columns)
			MoveCursor(Area.Box, row * BoxLayout.Columns + column);
		else if (_party.Count > 0)
		{
			int slot = Mathf.RoundToInt(row * (PartySize - 1f) / Mathf.Max(BoxLayout.Rows - 1f, 1f));
			MoveCursor(Area.Party, Mathf.Min(slot, _party.Count - 1));
		}
		else
			MoveCursor(Area.Box, row * BoxLayout.Columns + Mathf.PosMod(column, BoxLayout.Columns));
	}

	private void MoveCursor(Area area, int index, bool playSound = true, bool instant = false)
	{
		if (!instant && area == _area && index == _index)
			return;
		_area = area;
		_index = index;
		PlaceCursor(instant);
		if (area == Area.Party)
			_panel.ShowPokemon(_party[index]);
		else
			_panel.HidePanel();	// las casillas de la caja aún no muestran Pokémon
		if (playSound)
			_click.Play();
	}

	private void PlaceCursor(bool instant)
	{
		(Rect2 target, int radius) = _area switch
		{
			Area.Party => (_cards[_index].GetRect(), 16),
			Area.Name => (new Rect2(_nameBar.Position + _nameBar.GetPlateRect().Position, _nameBar.GetPlateRect().Size), 8),
			_ => (new Rect2(_grid.Position + _grid.GetSlotRect(_index).Position, _grid.GetSlotRect(_index).Size), 6),
		};
		_cursor.MoveTo(target, radius, pointerOnLeft: _area == Area.Party, instant);
	}

	// ---- Cajas ----

	/// <summary>Pasa a la caja anterior (-1) o siguiente (1), dando la vuelta entre las abiertas.</summary>
	private void StepBox(int direction)
	{
		if (_boxNames.Count < 2)
			return;
		ShowBox(Mathf.PosMod(_box + direction, _boxNames.Count), direction);
		_nameBar.Bump(direction);
		_click.Play();
	}

	private void ShowBox(int box, int direction)
	{
		_box = box;
		_grid.ShowPage(LoadImage(BoxLayout.BackgroundPath(box)), direction);
		_nameBar.SetBox(_boxNames[box], LoadImage(BoxLayout.NamePlatePath(box)));
		// Las vecinas se piden ya en segundo plano: el siguiente cambio no espera al disco.
		foreach (int step in new[] { -1, 1 })
		{
			int near = Mathf.PosMod(box + step, _boxNames.Count);
			RequestImage(BoxLayout.BackgroundPath(near));
			RequestImage(BoxLayout.NamePlatePath(near));
		}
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
		_party.Clear();
		_boxNames.Clear();
		CharacterState character = GetNodeOrNull<SaveService>("/root/Partida")?.Current?.Character;
		if (character != null)
		{
			foreach (PokemonInstance p in character.Party)
			{
				if (p != null && _party.Count < PartySize)
					_party.Add(new PartySlotData(p));
			}
			int open = Mathf.Min(character.UnlockedBoxes, character.Boxes.Count);
			for (int i = 0; i < open; i++)
				_boxNames.Add(string.IsNullOrWhiteSpace(character.Boxes[i].Name) ? $"Caja {i + 1}" : character.Boxes[i].Name);
		}
		if (_boxNames.Count == 0)
			_boxNames.Add("Caja 1");
		for (int i = 0; i < PartySize; i++)
			_cards[i].SetData(i < _party.Count ? _party[i] : null);
		_nameBar.SetArrowsVisible(_boxNames.Count > 1);
		PinModels();
	}

	/// <summary>Retiene los modelos del equipo (y los pide, si la precarga del menú no lo hizo).</summary>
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
			card.Hovered += slot => MoveCursor(Area.Party, slot);
			_content.AddChild(card);
			_cards[i] = card;
		}

		_grid = new BoxGrid();
		_grid.SlotHovered += slot => MoveCursor(Area.Box, slot);
		_content.AddChild(_grid);
		_nameBar = new BoxNameBar();
		_nameBar.StepRequested += StepBox;
		_nameBar.PlateHovered += () => MoveCursor(Area.Name, 0);
		_content.AddChild(_nameBar);

		_panel = new BoxModelPanel();
		_content.AddChild(_panel);
		_cursor = new BoxCursor();
		_content.AddChild(_cursor);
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
