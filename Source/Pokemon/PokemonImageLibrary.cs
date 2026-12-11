using System.Collections.Generic;
using Belium.Pokemon.Species;
using Godot;

namespace Belium.Pokemon;

/// <summary>
/// Imágenes de <c>Resources/Pokemon/Img/pmXXXX/</c> con el formato <c>pmXXXX[_formN][_f|_m][_shiny].png</c>
/// (Docs/integración_pokemon.md §0). Si falta la variante pedida usa la más cercana: primero sin shiny, luego sin
/// sexo, luego la forma 0. Las texturas quedan en caché.
/// </summary>
public static class PokemonImageLibrary
{
	public const string ImageFolder = "res://Resources/Pokemon/Img";

	private static readonly Dictionary<string, Texture2D> Cache = new();

	/// <summary>Arte de un ejemplar, o null si la especie no tiene ninguna imagen.</summary>
	public static Texture2D GetArt(string speciesId, int form, string gender, bool shiny)
	{
		foreach (string path in Candidates(speciesId, form, gender, shiny))
		{
			if (Cache.TryGetValue(path, out Texture2D cached))
				return cached;
			if (!ResourceLoader.Exists(path))
				continue;
			var texture = ResourceLoader.Load<Texture2D>(path);
			Cache[path] = texture;
			if (texture != null)
				return texture;
		}
		return null;
	}

	/// <summary>Rutas a probar, de la más exacta a la más general.</summary>
	public static IEnumerable<string> Candidates(string speciesId, int form, string gender, bool shiny)
	{
		string g = PokemonVisualData.NormalizeGender(gender) switch { "female" => "_f", "male" => "_m", _ => "" };
		var forms = form > 0 ? new[] { $"_form{form}", "" } : new[] { "" };
		var genders = g.Length > 0 ? new[] { g, "", g == "_f" ? "_m" : "_f" } : new[] { "", "_m", "_f" };
		var shinies = shiny ? new[] { "_shiny", "" } : new[] { "" };
		var seen = new HashSet<string>();
		foreach (string f in forms)
		foreach (string s in shinies)
		foreach (string gg in genders)
		{
			string path = $"{ImageFolder}/{speciesId}/{speciesId}{f}{gg}{s}.png";
			if (seen.Add(path))
				yield return path;
		}
	}
}
