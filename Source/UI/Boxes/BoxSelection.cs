using System;
using System.Collections.Generic;
using Godot;

namespace Belium.UI.Boxes;

/// <summary>
/// Área de selección múltiple de una caja, en casillas enteras: empieza en una casilla, crece como un rectángulo hasta
/// la que tenga el cursor y se termina con otra pulsación. Solo estado: la dibuja <see cref="BoxGrid"/>.
/// </summary>
public sealed class BoxSelection
{
	public enum Phase { None, Selecting, Done }

	private int _from;
	private int _to;

	public Phase State { get; private set; } = Phase.None;

	/// <summary>Columnas y filas que ocupa el área (vacío si no hay).</summary>
	public Rect2I Cells
	{
		get
		{
			if (State == Phase.None)
				return default;
			Vector2I a = CellOf(_from);
			Vector2I b = CellOf(_to);
			var start = new Vector2I(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y));
			var end = new Vector2I(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
			return new Rect2I(start, end - start + Vector2I.One);
		}
	}

	public void Begin(int slot)
	{
		_from = _to = slot;
		State = Phase.Selecting;
	}

	/// <summary>Lleva la esquina libre a otra casilla.</summary>
	public void Extend(int slot)
	{
		if (State == Phase.Selecting)
			_to = slot;
	}

	public void Finish()
	{
		if (State == Phase.Selecting)
			State = Phase.Done;
	}

	public void Clear() => State = Phase.None;

	/// <summary>Casillas del área, de izquierda a derecha y de arriba abajo.</summary>
	public IEnumerable<int> Slots()
	{
		Rect2I cells = Cells;
		for (int row = cells.Position.Y; row < cells.End.Y; row++)
		{
			for (int column = cells.Position.X; column < cells.End.X; column++)
				yield return row * BoxLayout.Columns + column;
		}
	}

	private static Vector2I CellOf(int slot) => new(slot % BoxLayout.Columns, slot / BoxLayout.Columns);
}
