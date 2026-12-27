using System;
using System.Collections.Generic;
using System.Linq;
using Belium.Pokemon;
using Belium.Pokemon.Species;
using Belium.Save;
using Belium.Save.Model;
using Belium.UI.Pokemon;
using Godot;

namespace Belium.UI.Boxes;

/// <summary>
/// Menú flotante y Mover del submenú de cajas.
///
/// Mover: los que lleva el cursor siguen en la partida en su sitio de origen; llevarlos es solo un dibujo. Soltar uno
/// intercambia su origen con la casilla del cursor y guarda: si estaba ocupada, el que había queda en el origen y pasa a
/// la mano, y así hasta soltar en un hueco o cancelar. Por eso cancelar no tiene que deshacer nada y cerrar el juego a
/// medias no pierde a nadie.
/// </summary>
public partial class BoxScreen
{
	private sealed record Held(StoragePlace[] From, BoxHeldPokemon.Item[] Items)
	{
		public bool IsGroup => From.Length > 1;
	}

	private readonly PokemonInstance[] _partyPokemon = new PokemonInstance[PartySize];
	/// <summary>Si sale del equipo y vuelve antes de cerrar las cajas, sigue siendo el seguidor.</summary>
	private string _followerAtOpen = "";
	private PartyActionMenu _menu;
	private Control _menuShade;
	private BoxHeldPokemon _heldView;
	private Held _held;
	private readonly List<StoragePlace> _menuPlaces = new();

	// ---- Consultas para las pruebas ----

	public bool IsMenuOpen() => _menu.Visible;
	public PartyActionMenu GetMenu() => _menu;
	public bool IsHolding() => _held != null;
	public int GetHeldCount() => _held?.From.Length ?? 0;
	public string GetHeldName() => _held is { IsGroup: false } ? PartySlotData.NameOf(_held.Items[0].Entry.Pokemon) : "";
	public BoxHeldPokemon GetHeldView() => _heldView;
	public string GetTip() => _tip.Modulate.A > 0f ? _tip.Text : "";
	public string GetPartyUid(int slot) => _partyPokemon[slot]?.Uid ?? "";
	public string GetSlotUid(int slot) => _boxPokemon[_box][slot]?.Pokemon.Uid ?? "";
	public bool IsPartySlotMarked(int slot) => _cards[slot].Marked;

	private BoxPage.Entry EntryAt(StoragePlace place) => place.InParty
		? _partyPokemon[place.Slot] is { } p ? BoxPage.EntryOf(p) : null
		: _boxPokemon[place.Box][place.Slot];

	// ---- Menú flotante ----

	/// <summary>Los Pokémon del cursor: los seleccionados, si está sobre la selección terminada, o el suyo.</summary>
	private List<StoragePlace> PlacesUnderCursor()
	{
		var places = new List<StoragePlace>();
		bool onSelection = _selection.State == BoxSelection.Phase.Done
			&& (_area == Area.List || _area == Area.Box && _selection.Slots().Contains(_index));
		if (onSelection)
			places.AddRange(_selection.Slots().Where(i => _boxPokemon[_box][i] != null).Select(i => new StoragePlace(_box, i)));
		else if (_area == Area.Party && _party[_index] != null)
			places.Add(new StoragePlace(StoragePlace.Party, _index));
		else if (_area == Area.Box && _boxPokemon[_box][_index] != null)
			places.Add(new StoragePlace(_box, _index));
		return places;
	}

	private void OpenMenu()
	{
		List<StoragePlace> places = PlacesUnderCursor();
		if (places.Count == 0 || _held != null)
			return;
		_menuPlaces.Clear();
		_menuPlaces.AddRange(places);
		var options = new List<(string, string, bool)>
		{
			(PartyActionMenu.Data, "Datos", true),
			(PartyActionMenu.Move, "Mover", true),
			(PartyActionMenu.TakeItem, "Quitar objeto", true),
			(PartyActionMenu.Exit, "Salir", true),
		};
		if (places.Count == 1)
			options.Insert(options.Count - 1, (PartyActionMenu.Rename, "Cambiar nombre", true));
		_menu.Open(options);
		_menuShade.Visible = true;
		PlaceMenu();
		UpdateHints();
		_click.Play();
	}

	/// <summary>Junto al Pokémon o a la selección, sin taparlos ni pisar el panel de la derecha, que se sigue usando.</summary>
	private void PlaceMenu()
	{
		const float gap = 16f;
		Rect2 target = _area == Area.Party ? _cards[_index].GetRect()
			: _menuPlaces.Count > 1 || _area == Area.List ? new Rect2(_grid.Position + _grid.GetAreaRect().Position, _grid.GetAreaRect().Size)
			: new Rect2(_grid.Position + _grid.GetSlotRect(_index).Position, _grid.GetSlotRect(_index).Size);
		float right = _panel.Position.X - 10f - _menu.Size.X;
		float x = target.End.X + gap;
		bool fromLeft = x <= right;
		if (!fromLeft)
			x = target.Position.X - gap - _menu.Size.X;
		if (x < 8f)
			x = right;	// un área de lado a lado no deja sitio fuera
		float maxY = Size.Y - FooterHeight - 12f - _menu.Size.Y;
		_menu.Position = new Vector2(x, Mathf.Clamp(target.Position.Y - 6f, 8f, maxY)).Round();
		_menu.SetPivotSide(fromLeft);
	}

	private void CloseMenu()
	{
		if (!_menu.Visible)
			return;
		_menu.Close();
		_menuShade.Visible = false;
		UpdateHints();
	}

	private void OnMenuOption(string id)
	{
		switch (id)
		{
			case PartyActionMenu.Exit:
				CloseMenu();
				_click.Play();
				break;
			case PartyActionMenu.Move:
				CloseMenu();
				StartMove(_menuPlaces.ToArray());
				break;
			// Datos, Quitar objeto y Cambiar nombre: todavía sin función, como en el submenú Pokémon.
		}
	}

	// ---- Mover ----

	private void StartMove(StoragePlace[] places)
	{
		if (places.Length == 1)
		{
			Rect2 from = places[0].InParty ? _cards[places[0].Slot].GetArtRect() : _grid.GetSlotRect(places[0].Slot);
			Vector2 origin = (places[0].InParty ? _cards[places[0].Slot].Position : _grid.Position) + from.GetCenter();
			Hold(places, new[] { new BoxHeldPokemon.Item(EntryAt(places[0]), Vector2I.Zero) }, origin,
				places[0].InParty ? from.Size.X : BoxLayout.PokemonIconSize);
		}
		else
		{
			// El cursor coge al grupo por la casilla en la que está; si no está sobre él, por la primera.
			Vector2I anchor = CellOf(places.Any(p => p.Slot == _index) && _area == Area.Box ? _index : places[0].Slot);
			int slot = SlotOf(anchor);
			Hold(places, places.Select(p => new BoxHeldPokemon.Item(EntryAt(p), CellOf(p.Slot) - anchor)).ToArray(),
				_grid.Position + _grid.GetSlotRect(slot).GetCenter(), BoxLayout.PokemonIconSize);
			_area = Area.Box;
			_index = _lastSlot = slot;
		}
		_selection.Clear();
		ShowSelection();
		PlaceCursor(instant: false);
		UpdateRightPanel();
		_click.Play();
	}

	private void Hold(StoragePlace[] from, BoxHeldPokemon.Item[] items, Vector2 origin, float size)
	{
		_held = new Held(from, items);
		_locked = false;
		_buttons.Disabled = true;
		_heldView.PickUp(items, origin, size);
		ShowHeldOrigin();
	}

	/// <summary>Suelta lo que lleva el cursor sin mover nada: sigue en su sitio de origen.</summary>
	private void EndMove()
	{
		if (_held == null)
			return;
		_held = null;
		_buttons.Disabled = false;
		_heldView.Clear();
		_grid.SetCovered(Enumerable.Empty<int>());
		HideTip();
		ShowHeldOrigin();
		if (_area == Area.Party && _party[_index] == null)
			MoveCursor(Area.Party, NearestPartySlot(_index), playSound: false);
		UpdateRightPanel();
	}

	private void CancelMove()
	{
		EndMove();
		_click.Play();
	}

	private void Drop()
	{
		if (_area is not (Area.Party or Area.Box))
			return;
		if (_held.IsGroup)
			DropGroup();
		else
			DropOne();
	}

	private void DropOne()
	{
		StoragePlace from = _held.From[0];
		var to = new StoragePlace(_area == Area.Party ? StoragePlace.Party : _box, _index);
		if (to == from)
		{
			CancelMove();
			return;
		}
		bool occupied = EntryAt(to) != null;
		if (!ApplyMoves(PokemonStorage.Swap(from, to)))
			return;
		if (occupied)
		{
			// El que estaba aquí ya está guardado en el origen; ahora lo lleva el cursor.
			Rect2 rect = to.InParty ? _cards[to.Slot].GetArtRect() : _grid.GetSlotRect(to.Slot);
			Hold(new[] { from }, new[] { new BoxHeldPokemon.Item(EntryAt(from), Vector2I.Zero) },
				(to.InParty ? _cards[to.Slot].Position : _grid.Position) + rect.GetCenter(), to.InParty ? rect.Size.X : BoxLayout.PokemonIconSize);
			PlaceCursor(instant: false);
			UpdateRightPanel();
		}
		else
			EndMove();
		_click.Play();
	}

	private void DropGroup()
	{
		StoragePlace[] to;
		if (_area == Area.Party)
		{
			if (_held.From.Length > PartySize)
			{
				ShowTip($"En el equipo solo caben {PartySize} Pokémon.");
				return;
			}
			to = PartyTargets().Select(i => new StoragePlace(StoragePlace.Party, i)).ToArray();
		}
		else
		{
			Vector2I anchor = CellOf(_index);
			to = _held.Items.Select(i => new StoragePlace(_box, SlotOf(anchor + i.Offset))).ToArray();
		}
		if (to.SequenceEqual(_held.From))
		{
			CancelMove();
			return;
		}
		if (!ApplyMoves(PokemonStorage.Group(_held.From, to, p => EntryAt(p) != null)))
			return;
		EndMove();
		_click.Play();
	}

	/// <summary>Puestos del equipo que ocuparía el grupo: primero los vacíos y, si faltan, desde el primero.</summary>
	private IEnumerable<int> PartyTargets()
	{
		if (_held is not { IsGroup: true } || _held.From.Length > PartySize)
			return Enumerable.Empty<int>();
		return Enumerable.Range(0, PartySize).OrderBy(i => _partyPokemon[i] == null ? 0 : 1).Take(_held.From.Length);
	}

	private bool ApplyMoves(List<StorageMove> moves)
	{
		SaveService save = GetNodeOrNull<SaveService>("/root/Partida");
		if (save == null || !save.MovePokemon(_partyPokemon, moves, _followerAtOpen, CanFollow))
		{
			ShowTip(save?.LastError == PokemonStorage.NeedsFighter ? PokemonStorage.NeedsFighter : "No se pudo mover.");
			return false;
		}
		HideTip();
		CharacterState character = save.Current.Character;
		foreach (int box in moves.Where(m => !m.To.InParty).Select(m => m.To.Box).Distinct())
			_boxPokemon[box] = BoxPage.Read(character.Boxes[box]);
		_grid.SetPokemon(_boxPokemon[_box]);
		if (moves.Any(m => m.To.InParty))
		{
			ShowParty();
			PinModels(load: false);
		}
		RequestIcons(_box);
		return true;
	}

	/// <summary>Las mismas condiciones que Seguir en el submenú Pokémon.</summary>
	private static bool CanFollow(PokemonInstance p) => p is { IsEgg: false, Hp: > 0 }
		&& PokemonSpeciesCatalog.GetForm(p.Species, p.Form) is { Visual.OverworldFollows: true };

	/// <summary>Marca tenue en la casilla de la que salieron los que lleva el cursor.</summary>
	private void ShowHeldOrigin()
	{
		_grid.SetGhosts(_held?.From.Where(p => p.Box == _box).Select(p => p.Slot));
		for (int i = 0; i < PartySize; i++)
		{
			_cards[i].Moving = _held?.From.Contains(new StoragePlace(StoragePlace.Party, i)) == true;
			_cards[i].AcceptsEmpty = _held != null;
		}
	}

	private void MarkPartyTargets()
	{
		HashSet<int> marked = _area == Area.Party ? PartyTargets().ToHashSet() : new HashSet<int>();
		for (int i = 0; i < PartySize; i++)
			_cards[i].Marked = marked.Contains(i);
	}

	/// <summary>Casillas a las que puede ir el cursor: con un grupo, las que no lo sacan de la caja.</summary>
	private Rect2I CursorCells()
	{
		var min = Vector2I.Zero;
		var max = new Vector2I(BoxLayout.Columns - 1, BoxLayout.Rows - 1);
		if (_held != null)
		{
			foreach (BoxHeldPokemon.Item item in _held.Items)
			{
				min = min.Max(-item.Offset);
				max = max.Min(new Vector2I(BoxLayout.Columns - 1, BoxLayout.Rows - 1) - item.Offset);
			}
		}
		return new Rect2I(min, max - min + Vector2I.One);
	}

	private static Vector2I CellOf(int slot) => new(slot % BoxLayout.Columns, slot / BoxLayout.Columns);

	private static int SlotOf(Vector2I cell) => cell.Y * BoxLayout.Columns + cell.X;

	// ---- Equipo ----

	private bool CanEnterParty(int slot) => _held != null || _party[slot] != null;

	/// <summary>Puesto más cercano al que puede ir el cursor (-1 si no hay ninguno).</summary>
	private int NearestPartySlot(int slot)
	{
		int[] options = Enumerable.Range(0, PartySize).Where(CanEnterParty).ToArray();
		return options.Length == 0 ? -1 : options.MinBy(i => Math.Abs(i - slot));
	}

	private void StepParty(int direction)
	{
		int slot = _index;
		do
			slot = Mathf.PosMod(slot + direction, PartySize);
		while (!CanEnterParty(slot) && slot != _index);
		MoveCursor(Area.Party, slot);
	}

	private void ShowParty()
	{
		for (int i = 0; i < PartySize; i++)
		{
			PokemonInstance p = _partyPokemon[i];
			_party[i] = p != null ? new PartySlotData(p) : null;
			_cards[i].SetData(_party[i]);
		}
	}

	private static string ModelPathOf(PartySlotData data) =>
		data == null || data.Instance.IsEgg ? "" : data.Species?.Visual.ModelPath ?? "";

	private void ShowInPanel(PartySlotData data, bool fromBox) =>
		_panel.ShowPokemon(data, fromBox || !PokemonModelCache.IsCached(ModelPathOf(data)));
}
