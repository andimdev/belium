using System;
using System.Collections.Generic;
using Belium.Pokemon.Species;
using Belium.Save.Model;
using Belium.UI.Pokemon;
using Godot;

namespace Belium.UI.Boxes;

/// <summary>
/// Resultados de la búsqueda, en una lista de tamaño fijo con desplazamiento. Solo dibuja las filas visibles, así que da
/// igual que haya tres o cientos. Una está elegida: con el teclado o con el ratón encima.
/// </summary>
public partial class BoxResultList : Control
{
	/// <summary>Clic izquierdo o derecho en una fila. Sale al soltar el botón: así ese clic no llega a lo que se abra después.</summary>
	[Signal] public delegate void RowClickedEventHandler(int index);

	/// <summary>Un Pokémon guardado, con sus textos ya preparados para buscar.</summary>
	public sealed class Entry
	{
		public PokemonInstance Pokemon { get; init; }
		public string IconPath { get; init; }
		public string BoxName { get; init; }
		public string Name { get; }
		/// <summary>Nombre de la especie si se ve el mote; «» si es el mismo.</summary>
		public string SpeciesName { get; }
		public string NameKey { get; }
		public string SpeciesKey { get; }
		public string Gender { get; }
		public IReadOnlyList<string> Types { get; }

		public Entry(PokemonInstance p)
		{
			Pokemon = p;
			// Un huevo no revela su especie.
			Name = p.IsEgg ? "Huevo" : PartySlotData.NameOf(p);
			string species = p.IsEgg ? "" : PokemonSpeciesCatalog.GetForm(p.Species, p.Form)?.DisplayName ?? p.Species;
			SpeciesName = species == Name ? "" : species;
			NameKey = BoxText.ForSearch(Name);
			SpeciesKey = BoxText.ForSearch(species);
			Gender = p.IsEgg ? "" : PokemonVisualData.NormalizeGender(p.Gender);
			Types = p.IsEgg ? Array.Empty<string>() : PokemonSpeciesCatalog.GetForm(p.Species, p.Form)?.Types ?? Array.Empty<string>();
		}
	}

	private const float RowHeight = 62f;
	private const float RowGap = 6f;
	private const float Pitch = RowHeight + RowGap;
	private const float BarWidth = 8f;
	private const float BarGap = 10f;
	private const float Block = 74f;
	private const float Slant = 14f;
	private const float TypeWidth = 86f;
	private const float TypeHeight = TypeWidth * 44f / 200f;
	private const float IconMax = 48f;

	private IReadOnlyList<Entry> _entries = Array.Empty<Entry>();
	private float _scroll;
	private float _target;
	private float _grab = -1f;
	private int _pressed = -1;
	private Vector2? _mouse;

	public int Count => _entries.Count;
	public float ScrollOffset => _target;
	public float MaxScroll => Mathf.Max(0f, _entries.Count * Pitch - RowGap - Size.Y);
	/// <summary>Fila elegida (-1 si no hay ninguna).</summary>
	public int Selected { get; private set; } = -1;
	public string GetRowName(int index) => _entries[index].Name;
	public string GetRowUid(int index) => _entries[index].Pokemon.Uid;
	/// <summary>Rectángulo global de una fila (pruebas).</summary>
	public Rect2 GetRowRect(int index) => new(GlobalPosition + new Vector2(0, index * Pitch - _scroll), new Vector2(Size.X - BarWidth - BarGap, RowHeight));

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Stop;
		ClipContents = true;
		TextureFilter = TextureFilterEnum.LinearWithMipmaps;
		MouseExited += () => _mouse = null;
	}

	public void SetEntries(IReadOnlyList<Entry> entries)
	{
		_entries = entries;
		Selected = entries.Count > 0 ? 0 : -1;
		_pressed = -1;
		_scroll = _target = 0f;
		QueueRedraw();
	}

	/// <summary>Cambia la fila elegida (teclado) y desplaza la lista para que se vea entera.</summary>
	public void MoveSelection(int rows)
	{
		if (_entries.Count == 0)
			return;
		_mouse = null;
		Select(Mathf.Clamp(Selected + rows, 0, _entries.Count - 1));
		float top = Selected * Pitch;
		ScrollTo(Mathf.Clamp(_target, top + RowHeight - Size.Y, top));
	}

	private void Select(int row)
	{
		if (row < 0 || row == Selected)
			return;
		Selected = row;
		QueueRedraw();
	}

	private int RowAt(Vector2 point)
	{
		float y = point.Y + _scroll;
		int row = Mathf.FloorToInt(y / Pitch);
		bool inside = point.X >= 0f && point.X < Size.X - BarWidth - BarGap && point.Y >= 0f && point.Y < Size.Y && y - row * Pitch < RowHeight;
		return inside && row < _entries.Count ? row : -1;
	}

	/// <summary>Desplaza un número de filas (rueda); la elegida pasa a ser la que quede bajo el ratón.</summary>
	private void ScrollRows(float rows) => ScrollTo(_target + rows * Pitch);

	private void ScrollTo(float offset) => _target = Mathf.Clamp(offset, 0f, MaxScroll);

	public override void _Process(double delta)
	{
		if (Mathf.IsEqualApprox(_scroll, _target))
			return;
		_scroll = Mathf.Abs(_scroll - _target) < 0.5f ? _target : Mathf.Lerp(_scroll, _target, 1f - Mathf.Exp(-22f * (float)delta));
		if (_mouse is { } mouse)
			Select(RowAt(mouse));
		QueueRedraw();
	}

	public override void _GuiInput(InputEvent e)
	{
		if (e is InputEventMouse at && (e is not InputEventMouseMotion move || move.Relative.LengthSquared() > 0.5f))
			_mouse = at.Position;
		switch (e)
		{
			case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp }:
				ScrollRows(-1f);
				break;
			case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelDown }:
				ScrollRows(1f);
				break;
			case InputEventMouseButton { ButtonIndex: MouseButton.Left or MouseButton.Right } click when click.Pressed && RowAt(click.Position) >= 0:
				_pressed = RowAt(click.Position);
				Select(_pressed);
				break;
			case InputEventMouseButton { ButtonIndex: MouseButton.Left or MouseButton.Right, Pressed: false } click when _pressed >= 0:
				int row = RowAt(click.Position) == _pressed ? _pressed : -1;
				_pressed = -1;
				if (row >= 0)
					EmitSignal(SignalName.RowClicked, row);
				break;
			case InputEventMouseButton { ButtonIndex: MouseButton.Left } button:
				Rect2 bar = GrabberRect();
				if (!button.Pressed || MaxScroll <= 0f || button.Position.X < bar.Position.X - BarGap)
					_grab = -1f;
				else
				{
					_grab = bar.HasPoint(new Vector2(bar.GetCenter().X, button.Position.Y)) ? button.Position.Y - bar.Position.Y : bar.Size.Y * 0.5f;
					DragTo(button.Position.Y);
				}
				QueueRedraw();
				break;
			case InputEventMouseMotion motion when _grab >= 0f:
				DragTo(motion.Position.Y);
				break;
			case InputEventMouseMotion when _pressed < 0 && _mouse is { } mouse:
				Select(RowAt(mouse));
				break;
		}
		AcceptEvent();
	}

	private void DragTo(float y)
	{
		ScrollTo((y - _grab) / (Size.Y - GrabberRect().Size.Y) * MaxScroll);
		_scroll = _target;
		QueueRedraw();
	}

	private Rect2 GrabberRect()
	{
		float height = Mathf.Max(36f, Size.Y * Size.Y / Mathf.Max(Size.Y, Size.Y + MaxScroll));
		float y = MaxScroll > 0f ? _scroll / MaxScroll * (Size.Y - height) : 0f;
		return new Rect2(Size.X - BarWidth, y, BarWidth, height);
	}

	public override void _Draw()
	{
		int first = Mathf.Max(0, Mathf.FloorToInt(_scroll / Pitch));
		for (int i = first; i < _entries.Count && i * Pitch - _scroll < Size.Y; i++)
			DrawRow(_entries[i], new Rect2(0, i * Pitch - _scroll, Size.X - BarWidth - BarGap, RowHeight), i == Selected);
		if (MaxScroll <= 0f)
			return;
		DrawStyleBox(PartyTheme.RoundedPanel(new Color(PartyTheme.TextDark, 0.12f), 4, 0f), new Rect2(Size.X - BarWidth, 0, BarWidth, Size.Y));
		DrawStyleBox(PartyTheme.RoundedPanel(_grab >= 0f ? PartyTheme.Accent : new Color(PartyTheme.TextDark, 0.5f), 4, 0f), GrabberRect());
	}

	private void DrawRow(Entry entry, Rect2 row, bool selected)
	{
		PokemonInstance p = entry.Pokemon;
		Color color = PartyTheme.TypeColor(PokemonTypeCatalog.Get(entry.Types.Count > 0 ? entry.Types[0] : "")?.Resource).Darkened(0.28f);
		float middle = row.GetCenter().Y;

		// Bloque del color del tipo con el Pokémon, cortado en diagonal, y el resto de la fila en gris claro.
		DrawStyleBox(PartyTheme.RoundedPanel(new Color(0.9f, 0.9f, 0.925f), 12, 0f), row);
		StyleBoxFlat block = PartyTheme.RoundedPanel(color, 12, 0f);
		block.CornerRadiusTopRight = block.CornerRadiusBottomRight = 0;
		DrawStyleBox(block, new Rect2(row.Position, new Vector2(Block, RowHeight)));
		DrawColoredPolygon(new[]
		{
			new Vector2(row.Position.X + Block - 1, row.Position.Y), new Vector2(row.Position.X + Block + Slant, row.Position.Y),
			new Vector2(row.Position.X + Block - 1, row.End.Y),
		}, color);
		var iconCenter = new Vector2(row.Position.X + Block * 0.5f + 2f, middle);
		if (entry.IconPath.Length == 0)
			PartyTheme.DrawPokeBall(this, iconCenter, 17f, ballId: p.Ball, ring: 0f);
		else if (BoxIconCache.Get(entry.IconPath) is { } icon)
		{
			Vector2 size = icon.GetSize() * (IconMax / Mathf.Max(icon.GetWidth(), icon.GetHeight()));
			DrawTextureRect(icon, new Rect2(iconCenter - size * 0.5f, size), false);
		}
		else
			BoxIconCache.Request(entry.IconPath);

		// De derecha a izquierda: tipos (uno encima del otro), nivel y Poké Ball.
		float x = row.End.X - 10f - TypeWidth;
		for (int i = 0; i < Mathf.Min(entry.Types.Count, 2); i++)
		{
			float y = entry.Types.Count == 1 ? middle - TypeHeight * 0.5f : middle + (i == 0 ? -TypeHeight - 2.5f : 2.5f);
			if (PartyTheme.TypeCard(PokemonTypeCatalog.Get(entry.Types[i])?.Resource) is { } card)
				DrawTextureRect(card, new Rect2(x, y, TypeWidth, TypeHeight), false);
		}
		x -= 74f;
		if (!p.IsEgg)
			DrawString(PartyTheme.Font, new Vector2(x, middle + 9), $"Nv. {p.Level}", HorizontalAlignment.Center, 68, 26, PartyTheme.TextDark);
		x -= 22f;
		PartyTheme.DrawPokeBall(this, new Vector2(x, middle), 13f, ballId: p.Ball, ring: 3f);
		x -= 24f;

		// Nombre, con el sexo y el shiny detrás; debajo, la especie si tiene mote y la caja.
		float left = row.Position.X + Block + Slant + 10f;
		bool gender = entry.Gender is "male" or "female";
		float width = x - left - (gender ? 26f : 0f) - (p.Shiny ? 28f : 0f);
		int fontSize = 27;
		while (fontSize > 17 && TextWidth(entry.Name, fontSize) > width)
			fontSize--;
		float nameWidth = Mathf.Min(TextWidth(entry.Name, fontSize), width);
		DrawString(PartyTheme.Font, new Vector2(left, row.Position.Y + 29), entry.Name, HorizontalAlignment.Left, width, fontSize, PartyTheme.TextDark);
		float mark = left + nameWidth + 17f;
		if (gender)
		{
			PartyTheme.DrawGender(this, new Vector2(mark, row.Position.Y + 21), 9f, entry.Gender);
			mark += 25f;
		}
		if (p.Shiny && !p.IsEgg)
			PartyTheme.DrawShinyIcon(this, new Vector2(mark, row.Position.Y + 21), 20f);
		string detail = entry.SpeciesName.Length > 0 ? $"{entry.SpeciesName} · {entry.BoxName}" : entry.BoxName;
		DrawString(PartyTheme.Font, new Vector2(left, row.Position.Y + 51), detail, HorizontalAlignment.Left, x - left, 20, PartyTheme.TextMuted);
		if (!selected)
			return;
		StyleBoxFlat frame = PartyTheme.RoundedPanel(new Color(PartyTheme.Accent, 0.1f), 12, 0f);
		frame.SetBorderWidthAll(4);
		frame.BorderColor = PartyTheme.Accent;
		DrawStyleBox(frame, row);
	}

	private static float TextWidth(string text, int size) => PartyTheme.Font.GetStringSize(text, HorizontalAlignment.Left, -1, size).X;
}
