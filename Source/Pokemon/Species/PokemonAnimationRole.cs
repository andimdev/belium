using System.Collections.Generic;

namespace Belium.Pokemon.Species;

/// <summary>
/// Una entrada de <c>visual.animations</c>: un clip suelto (<c>"roar": "roar01"</c>) o una acción por fases
/// (<c>"sleep": { "start": …, "loop": …, "end": … }</c>). Todas las fases son opcionales:
/// <list type="bullet">
/// <item><c>start</c>: entrada, una vez.</item>
/// <item><c>main</c>: tramo central, una vez.</item>
/// <item><c>loop</c>: se repite hasta que alguien pida el final (cargar un ataque, dormir, stun…).</item>
/// <item><c>end</c>: salida, una vez; después el Pokémon vuelve al reposo.</item>
/// </list>
/// Los valores son nombres de clip completos o su final, sin el prefijo de variante ni <c>.gfbanm</c>.
/// </summary>
public sealed class PokemonAnimationRole
{
	public string Start { get; }
	public string Main { get; }
	public string Loop { get; }
	public string End { get; }

	/// <summary>True si vino como objeto con fases; false si era un clip suelto (guardado en <see cref="Main"/>).</summary>
	public bool IsPhased { get; }

	public PokemonAnimationRole(string start, string main, string loop, string end, bool isPhased)
	{
		Start = Clean(start);
		Main = Clean(main);
		Loop = Clean(loop);
		End = Clean(end);
		IsPhased = isPhased;
	}

	/// <summary>Un clip suelto.</summary>
	public static PokemonAnimationRole Single(string clip) => new(null, clip, null, null, false);

	/// <summary>True si no tiene ningún clip (rol declarado con <c>null</c>: «esta especie no lo tiene»).</summary>
	public bool IsEmpty => Start == null && Main == null && Loop == null && End == null;

	/// <summary>Todos los clips del rol, en orden de reproducción.</summary>
	public IEnumerable<string> Clips()
	{
		if (Start != null) yield return Start;
		if (Main != null) yield return Main;
		if (Loop != null) yield return Loop;
		if (End != null) yield return End;
	}

	private static string Clean(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
