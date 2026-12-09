using System;
using System.Collections.Generic;
using System.Linq;

namespace Belium.Save;

/// <summary>
/// Tabla única de historias y personajes jugables (Docs/sistema_guardado.md §1 y §3).
/// <list type="bullet">
/// <item><c>story_id</c>: 3 valores fijos. La historia se elige al crear la partida y nunca cambia.</item>
/// <item><c>player_character</c>: 6 valores; cada uno pertenece a una sola historia. Los time lapses de Cynthia y
/// Belium cambian el personaje (<c>cynthia_young</c> → <c>cynthia_grown</c>, <c>belium</c> → <c>cyrus</c>) sin
/// cambiar la historia.</item>
/// </list>
/// La relación personaje → spritesheet no va aquí (paso 2: nodo genérico de personaje).
/// </summary>
public static class PlayableCharacters
{
	public const string StoryCynthia = "cynthia";
	public const string StoryBelium = "belium";
	public const string StoryLucasDawn = "lucas_dawn";

	public static readonly IReadOnlyList<string> Stories = new[] { StoryCynthia, StoryBelium, StoryLucasDawn };

	/// <summary>Personaje → historia a la que pertenece.</summary>
	private static readonly Dictionary<string, string> StoryByCharacter = new(StringComparer.Ordinal)
	{
		["cynthia_young"] = StoryCynthia,
		["cynthia_grown"] = StoryCynthia,
		["belium"] = StoryBelium,
		["cyrus"] = StoryBelium,
		["lucas"] = StoryLucasDawn,
		["dawn"] = StoryLucasDawn,
	};

	public static IReadOnlyCollection<string> Characters => StoryByCharacter.Keys;

	public static bool IsStory(string storyId) => storyId != null && Stories.Contains(storyId);

	public static bool IsCharacter(string characterId) => characterId != null && StoryByCharacter.ContainsKey(characterId);

	/// <summary>Historia del personaje, o "" si no existe.</summary>
	public static string StoryOf(string characterId) =>
		characterId != null && StoryByCharacter.TryGetValue(characterId, out string story) ? story : "";

	public static bool BelongsTo(string characterId, string storyId) => IsStory(storyId) && StoryOf(characterId) == storyId;

	/// <summary>Personajes de una historia, en el orden de la tabla.</summary>
	public static IEnumerable<string> CharactersOf(string storyId) =>
		StoryByCharacter.Where(kv => kv.Value == storyId).Select(kv => kv.Key);
}
