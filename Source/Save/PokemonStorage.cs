using System;
using System.Collections.Generic;
using System.Linq;
using Belium.Save.Model;

namespace Belium.Save;

/// <summary>Sitio de un Pokémon: una casilla de una caja, o un puesto del equipo si <c>Box</c> es <see cref="Party"/>.</summary>
public readonly record struct StoragePlace(int Box, int Slot)
{
	public const int Party = -1;
	public bool InParty => Box == Party;
}

/// <summary>Lo que hay en <c>From</c> (también si está vacío) pasa a <c>To</c>.</summary>
public readonly record struct StorageMove(StoragePlace From, StoragePlace To);

/// <summary>
/// Mueve Pokémon entre el equipo y las cajas abiertas. Un movimiento es siempre una permutación: los sitios de los que se
/// sale son los mismos a los que se llega, así que ningún Pokémon puede perderse ni repetirse.
/// </summary>
public static class PokemonStorage
{
	public const int PartySize = 6;
	public const string NeedsFighter = "El equipo necesita al menos un Pokémon que pueda luchar.";

	/// <summary>
	/// Aplica <paramref name="moves"/> a la vez. <paramref name="party"/> son los seis puestos tal como se ven, con huecos
	/// (<c>null</c>); en la partida el equipo queda sin ellos. El seguidor es <paramref name="follower"/> si está en el
	/// equipo; si no, el que hubiera, y si también ha salido, el primero que pueda seguir. Devuelve "" o el motivo, sin haber cambiado nada.
	/// </summary>
	public static string Apply(CharacterState character, PokemonInstance[] party, IReadOnlyList<StorageMove> moves,
		string follower, Func<PokemonInstance, bool> canFollow)
	{
		var from = moves.Select(m => m.From).ToHashSet();
		if (moves.Count == 0 || from.Count != moves.Count || !from.SetEquals(moves.Select(m => m.To)))
			return "El movimiento no es un intercambio.";
		int open = Math.Min(character.UnlockedBoxes, character.Boxes.Count);
		if (party.Length != PartySize || from.Any(p => p.InParty ? p.Slot is < 0 or >= PartySize
			: p.Box < 0 || p.Box >= open || p.Slot < 0 || p.Slot >= character.Boxes[p.Box].Slots.Count))
			return "El movimiento sale del equipo o de las cajas abiertas.";
		if (!party.Where(p => p != null).SequenceEqual(character.Party))
			return "El equipo en pantalla no es el de la partida.";

		var newParty = (PokemonInstance[])party.Clone();
		var newBoxes = from.Where(p => !p.InParty).Select(p => p.Box).Distinct()
			.ToDictionary(b => b, b => new List<PokemonInstance>(character.Boxes[b].Slots));
		foreach (StorageMove move in moves)
		{
			PokemonInstance pokemon = move.From.InParty ? party[move.From.Slot] : character.Boxes[move.From.Box].Slots[move.From.Slot];
			if (move.To.InParty)
				newParty[move.To.Slot] = pokemon;
			else
				newBoxes[move.To.Box][move.To.Slot] = pokemon;
		}
		if (!newParty.Any(CanFight))
			return NeedsFighter;
		var before = Uids(party, newBoxes.Keys.Select(b => character.Boxes[b].Slots));
		if (!before.SequenceEqual(Uids(newParty, newBoxes.Values)))
			return "Los Pokémon no coincidían: no se ha movido ninguno.";

		Array.Copy(newParty, party, PartySize);
		foreach ((int box, List<PokemonInstance> slots) in newBoxes)
			character.Boxes[box].Slots = slots;
		character.Party = newParty.Where(p => p != null).ToList();
		if (character.Party.Any(p => p.Uid == follower))
			character.Follower = follower;
		else if (character.Party.All(p => p.Uid != character.Follower))
			character.Follower = character.Party.FirstOrDefault(canFollow)?.Uid ?? "";
		SaveJson.NormalizeFollower(character);
		return "";
	}

	/// <summary>Intercambia dos sitios (uno puede estar vacío).</summary>
	public static List<StorageMove> Swap(StoragePlace a, StoragePlace b) => new() { new(a, b), new(b, a) };

	/// <summary>
	/// Lleva un grupo de <paramref name="from"/> a <paramref name="to"/>, en ese orden. Los que ocupaban el destino pasan a
	/// los sitios que el grupo deja libres, en orden de lectura; origen y destino pueden solaparse.
	/// </summary>
	public static List<StorageMove> Group(IReadOnlyList<StoragePlace> from, IReadOnlyList<StoragePlace> to, Func<StoragePlace, bool> isOccupied)
	{
		var moves = from.Zip(to, (a, b) => new StorageMove(a, b)).ToList();
		List<StoragePlace> freed = InOrder(from.Except(to)).ToList();
		// Primero los ocupados: así ocupan los primeros sitios libres.
		IEnumerable<StoragePlace> displaced = InOrder(to.Except(from)).OrderBy(p => isOccupied(p) ? 0 : 1);
		moves.AddRange(displaced.Zip(freed, (a, b) => new StorageMove(a, b)));
		return moves;
	}

	private static bool CanFight(PokemonInstance p) => p is { IsEgg: false, Hp: > 0 };

	private static IEnumerable<StoragePlace> InOrder(IEnumerable<StoragePlace> places) => places.OrderBy(p => p.Box).ThenBy(p => p.Slot);

	private static List<string> Uids(IEnumerable<PokemonInstance> party, IEnumerable<List<PokemonInstance>> boxes) =>
		party.Concat(boxes.SelectMany(b => b)).Where(p => p != null).Select(p => p.Uid).Order(StringComparer.Ordinal).ToList();
}
