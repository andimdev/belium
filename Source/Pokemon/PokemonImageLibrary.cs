using System.Collections.Generic;
using Belium.Pokemon.Species;
using Godot;

namespace Belium.Pokemon;

/// <summary>
/// Imágenes de <c>Resources/Pokemon/Img/pmXXXX/</c> con el formato <c>pmXXXX[_formN|_id][_f|_m][_shiny].png</c>
/// (<c>id</c> = <c>forms.list[].id</c> del json, p. ej. <c>pm0487_origin.png</c>)
/// (Docs/integración_pokemon.md §0). Una forma con archivos propios (megas) usa su carpeta y su id:
/// <c>Img/pm0003/pm0003_51/pm0003_51[_f|_m][_shiny].png</c>. Si falta la variante pedida usa la más cercana: primero sin shiny, luego sin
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

	/// <summary>Ruta del arte de un ejemplar sin cargarlo, o "" si la especie no tiene ninguna imagen.</summary>
	public static string FindPath(string speciesId, int form, string gender, bool shiny)
	{
		foreach (string path in Candidates(speciesId, form, gender, shiny))
		{
			if (ResourceLoader.Exists(path))
				return path;
		}
		return "";
	}

	/// <summary>Rutas a probar, de la más exacta a la más general.</summary>
	public static IEnumerable<string> Candidates(string speciesId, int form, string gender, bool shiny)
	{
		string g = PokemonVisualData.NormalizeGender(gender) switch { "female" => "_f", "male" => "_m", _ => "" };
		PokemonSpecies species = PokemonSpeciesCatalog.GetForm(speciesId, form);
		var names = new List<string>();	// carpeta/nombre, sin sufijos de sexo ni shiny
		string resourceId = species?.ResourceId ?? "";
		if (resourceId.Length > 0 && resourceId != speciesId)
			names.Add($"{PokemonSpeciesCatalog.ResourceFolder(resourceId)}/{resourceId}");	// pm0003/pm0003_51/pm0003_51
		if (form > 0)
			names.Add($"{speciesId}/{speciesId}_form{form}");
		string formId = species?.FormId ?? "";
		if (formId.Length > 0)
			names.Add($"{speciesId}/{speciesId}_{formId}");	// p. ej. pm0487_origin.png
		names.Add($"{speciesId}/{speciesId}");
		var genders = g.Length > 0 ? new[] { g, "", g == "_f" ? "_m" : "_f" } : new[] { "", "_m", "_f" };
		var shinies = shiny ? new[] { "_shiny", "" } : new[] { "" };
		var seen = new HashSet<string>();
		foreach (string name in names)
		foreach (string s in shinies)
		foreach (string gg in genders)
		{
			string path = $"{ImageFolder}/{name}{gg}{s}.png";
			if (seen.Add(path))
				yield return path;
		}
	}
}
