using Godot;
using Godot.Collections;

namespace Belium.Pokemon;

/// <summary>Lee el <c>data.json</c> de un Pokémon. Un archivo vacío, ausente o inválido da un diccionario vacío.</summary>
public static class PokemonDataFile
{
	public static Dictionary Load(string path)
	{
		if (string.IsNullOrEmpty(path) || !FileAccess.FileExists(path))
			return new Dictionary();

		string text = FileAccess.GetFileAsString(path);
		if (string.IsNullOrWhiteSpace(text))
			return new Dictionary();

		Variant parsed = Json.ParseString(text);
		if (parsed.VariantType == Variant.Type.Dictionary)
			return parsed.AsGodotDictionary();

		GD.PushWarning($"PokemonDataFile: {path} no es un objeto JSON; se ignora.");
		return new Dictionary();
	}
}
