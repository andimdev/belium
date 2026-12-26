using Belium.Pokemon.Species;
using Godot;

namespace Belium.Pokemon;

/// <summary>
/// Gritos de <c>Resources/Pokemon/Audio</c>: <c>pmXXXX.ogg</c> por especie. Una forma con archivos propios (megas) usa el
/// suyo (<c>pm0003_51.ogg</c>) y, si falta, el de su especie.
/// </summary>
public static class PokemonCryLibrary
{
	public const string CryFolder = "res://Resources/Pokemon/Audio";

	/// <summary>Grito de un ejemplar (especie + forma), o null si no hay ninguno.</summary>
	public static AudioStream GetCry(string speciesId, int form)
	{
		string resourceId = PokemonSpeciesCatalog.GetForm(speciesId, form)?.ResourceId ?? speciesId;
		return Load(resourceId) ?? (resourceId != speciesId ? Load(speciesId) : null);
	}

	private static AudioStream Load(string id)
	{
		string path = $"{CryFolder}/{id}.ogg";
		return ResourceLoader.Exists(path) ? ResourceLoader.Load<AudioStream>(path) : null;
	}
}
