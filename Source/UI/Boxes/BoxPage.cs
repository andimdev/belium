using System;
using System.Collections.Generic;
using Belium.Pokemon;
using Belium.Save.Model;
using Belium.UI.Pokemon;
using Godot;

namespace Belium.UI.Boxes;

/// <summary>
/// Pokémon de una caja, dibujados en el centro de sus casillas. Solo imagen: no recibe el ratón. Va en una capa aparte del
/// fondo para quedar por encima de las casillas, y se desliza con él.
/// </summary>
public partial class BoxPage : Control
{
	/// <summary>Lo que se dibuja en una casilla. Sin PNG (o si es un huevo) se dibuja su Poké Ball.</summary>
	public sealed record Entry(PokemonInstance Pokemon, string IconPath)
	{
		public string Ball => Pokemon.Ball;
	}

	private Entry[] _entries = Array.Empty<Entry>();

	/// <summary>Casillas de una caja de la partida; null = vacía.</summary>
	public static Entry[] Read(PcBox box)
	{
		var entries = new Entry[BoxLayout.SlotCount];
		for (int i = 0; i < entries.Length && i < box.Slots.Count; i++)
		{
			PokemonInstance p = box.Slots[i];
			if (p != null)
				entries[i] = EntryOf(p);
		}
		return entries;
	}

	public static Entry EntryOf(PokemonInstance p) =>
		new(p, p.IsEgg ? "" : PokemonImageLibrary.FindPath(p.Species, p.Form, p.Gender, p.Shiny));

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Ignore;
		TextureFilter = TextureFilterEnum.LinearWithMipmaps;
	}

	public IReadOnlyList<Entry> Entries => _entries;

	/// <summary>Casillas de los que lleva el cursor: se dibujan tenues.</summary>
	public IReadOnlySet<int> Ghosts
	{
		get => _ghosts;
		set
		{
			_ghosts = value;
			QueueRedraw();
		}
	}
	private IReadOnlySet<int> _ghosts = new HashSet<int>();

	/// <summary>Casillas con un Pokémon de la mano encima: el suyo se atenúa para que no se mezclen.</summary>
	public IReadOnlySet<int> Covered
	{
		get => _covered;
		set
		{
			if (_covered.SetEquals(value))
				return;
			_covered = value;
			QueueRedraw();
		}
	}
	private IReadOnlySet<int> _covered = new HashSet<int>();

	public void SetEntries(Entry[] entries)
	{
		_entries = entries ?? Array.Empty<Entry>();
		QueueRedraw();
	}

	/// <summary>Rectángulo del dibujo de una casilla en coordenadas de este control (vacío si no hay nada que dibujar aún).</summary>
	public Rect2 GetIconRect(int slot)
	{
		Texture2D icon = slot < _entries.Length && _entries[slot] != null ? BoxIconCache.Get(_entries[slot].IconPath) : null;
		if (icon == null)
			return default;
		Vector2 size = icon.GetSize();
		size *= BoxLayout.PokemonIconSize / Mathf.Max(size.X, size.Y);
		return new Rect2(SlotCenter(slot) - size * 0.5f, size);
	}

	public override void _Draw()
	{
		for (int i = 0; i < _entries.Length; i++)
		{
			if (_entries[i] == null)
				continue;
			bool ghost = _ghosts.Contains(i);
			if (_entries[i].IconPath.Length == 0)
				PartyTheme.DrawPokeBall(this, SlotCenter(i), BoxLayout.PokemonIconSize * (ghost ? 0.2f : 0.4f), ballId: _entries[i].Ball, ring: 0f);
			else if (BoxIconCache.Get(_entries[i].IconPath) is { } icon)
				DrawTextureRect(icon, GetIconRect(i), false, new Color(1, 1, 1, ghost ? 0.28f : _covered.Contains(i) ? 0.4f : 1f));
		}
	}

	private Vector2 SlotCenter(int slot) => BoxLayout.SlotRect(slot).GetCenter() * (Size.X / BoxLayout.BackgroundSize.X);
}
