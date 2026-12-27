using System;
using System.Collections.Generic;
using Belium.Pokemon.Species;
using Belium.Save.Model;

namespace Belium.UI.Boxes;

/// <summary>
/// Las opciones del botón Ordenar (decisión de Andi): número de la Pokédex, o nombre de la especie de la A a la Z sin contar
/// los motes. A igualdad deciden el número y luego la forma.
/// </summary>
public static class BoxSortOrder
{
	public const string ById = "id";
	public const string ByName = "name";

	public static readonly (string Id, string Text)[] Options =
	{
		(ById, "ID"),
		(ByName, "Nombre"),
	};

	public static IComparer<PokemonInstance> Get(string id) => Comparer<PokemonInstance>.Create((a, b) =>
	{
		int result = id == ByName ? string.CompareOrdinal(NameKey(a), NameKey(b)) : 0;
		if (result == 0)
			result = Number(a).CompareTo(Number(b));
		return result != 0 ? result : a.Form.CompareTo(b.Form);
	});

	/// <summary>Especie sin forma: una mega va junto a la suya, no en la M.</summary>
	private static string NameKey(PokemonInstance p) =>
		BoxText.ForSorting(PokemonSpeciesCatalog.GetForm(p.Species, 0)?.DisplayName ?? p.Species);

	/// <summary>Número de la especie: pm0350 → 350.</summary>
	private static int Number(PokemonInstance p) =>
		p.Species.Length > 2 && int.TryParse(p.Species.AsSpan(2), out int number) ? number : int.MaxValue;
}
