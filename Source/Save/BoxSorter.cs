using System.Collections.Generic;
using System.Linq;
using Belium.Save.Model;

namespace Belium.Save;

/// <summary>
/// Ordena los Pokémon de las cajas abiertas como una sola lista: llena la primera caja, luego la segunda, y así. Los huecos
/// quedan al final. Las cajas aún cerradas, el equipo y la guardería no se tocan.
/// </summary>
public static class BoxSorter
{
	/// <summary>False, sin cambiar nada, si el resultado no tuviera exactamente los mismos Pokémon.</summary>
	public static bool Sort(CharacterState character, IComparer<PokemonInstance> order)
	{
		List<PcBox> open = character.Boxes.Take(character.UnlockedBoxes).ToList();
		List<PokemonInstance> before = open.SelectMany(b => b.Slots).Where(p => p != null).ToList();
		// Los huevos van los últimos: su sitio no debe revelar la especie. OrderBy conserva el orden de los iguales.
		List<PokemonInstance> sorted = before.Where(p => !p.IsEgg).OrderBy(p => p, order).Concat(before.Where(p => p.IsEgg)).ToList();

		int next = 0;
		List<List<PokemonInstance>> slots = open
			.Select(b => b.Slots.Select(_ => next < sorted.Count ? sorted[next++] : null).ToList()).ToList();
		IEnumerable<string> after = slots.SelectMany(s => s).Where(p => p != null).Select(p => p.Uid).Order();
		if (!before.Select(p => p.Uid).Order().SequenceEqual(after))
			return false;

		for (int i = 0; i < open.Count; i++)
			open[i].Slots = slots[i];
		return true;
	}
}
