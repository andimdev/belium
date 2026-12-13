using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;

namespace Belium.Pokemon.Species;

/// <summary>
/// Lee y guarda en caché las especies de <c>Resources/Pokemon/species/pmXXXX.json</c>. Cada archivo se lee una vez.
/// Un archivo ausente o roto da null y un aviso, nunca una excepción.
/// </summary>
public static class PokemonSpeciesCatalog
{
	public const string SpeciesFolder = "res://Resources/Pokemon/species";
	public const string ModelsFolder = "res://Resources/Pokemon/3D";

	private static readonly Dictionary<string, PokemonSpecies> Cache = new();

	/// <summary>Ruta del json de una especie.</summary>
	public static string PathFor(string speciesId) => $"{SpeciesFolder}/{speciesId}.json";

	/// <summary>Ruta del modelo por convención (si el json no trae <c>visual.model</c>).</summary>
	public static string DefaultModelPath(string speciesId) => $"{ModelsFolder}/{speciesId}/{speciesId}.glb";

	/// <summary>La especie, o null si su json no existe o no se puede leer.</summary>
	public static PokemonSpecies Get(string speciesId)
	{
		if (string.IsNullOrEmpty(speciesId))
			return null;
		if (Cache.TryGetValue(speciesId, out PokemonSpecies cached))
			return cached;

		PokemonSpecies species = Load(speciesId);
		Cache[speciesId] = species;	// también los null: no reintentar cada frame
		return species;
	}

	/// <summary>Olvida lo leído (p. ej. tras editar un json con el juego abierto).</summary>
	public static void Clear() => Cache.Clear();

	/// <summary>Interpreta el texto de un json de especie. Público para poder probarlo sin archivos.</summary>
	public static PokemonSpecies Parse(string speciesId, string json)
	{
		using JsonDocument doc = JsonDocument.Parse(json, new JsonDocumentOptions
		{
			CommentHandling = JsonCommentHandling.Skip,
			AllowTrailingCommas = true,
		});
		JsonElement root = doc.RootElement;
		string id = String(root, "species_id") ?? speciesId;
		JsonElement visual = Child(root, "visual");
		JsonElement species = Child(root, "species");
		JsonElement stats = Child(species, "base_stats");

		return new PokemonSpecies
		{
			SpeciesId = id,
			NationalDex = Int(root, "national_dex"),
			DisplayName = String(root, "display_name") ?? id,
			Types = ReadStrings(Child(species, "types")),
			BaseStats = new PokemonBaseStats
			{
				Hp = Int(stats, "hp"),
				Attack = Int(stats, "attack"),
				Defense = Int(stats, "defense"),
				SpecialAttack = Int(stats, "special_attack"),
				SpecialDefense = Int(stats, "special_defense"),
				Speed = Int(stats, "speed"),
			},
			Visual = new PokemonVisualData
			{
				ModelPath = String(visual, "model") ?? DefaultModelPath(id),
				GenderDifferences = Bool(visual, "gender_differences"),
				ModelVariants = ReadVariants(Child(visual, "model_variants")),
				MenuYawDegrees = Float(Child(visual, "menu"), "rotation_y"),
				OverworldFollows = Child(Child(visual, "overworld"), "follow").ValueKind != JsonValueKind.False,
				OverworldScale = Child(Child(visual, "overworld"), "scale") is { ValueKind: JsonValueKind.Number } scale
					? Mathf.Max((float)scale.GetDouble(), 0.01f)
					: 1f,
				OverworldGroundOffset = Float(Child(visual, "overworld"), "ground_offset"),
				OverworldWalkSpeed = Mathf.Max(Float(Child(visual, "overworld"), "walk_speed"), 0f),
				OverworldRunSpeed = Mathf.Max(Float(Child(visual, "overworld"), "run_speed"), 0f),
				Animations = ReadAnimations(id, Child(visual, "animations")),
			},
		};
	}

	private static PokemonSpecies Load(string speciesId)
	{
		string path = PathFor(speciesId);
		if (!FileAccess.FileExists(path))
		{
			GD.PushWarning($"PokemonSpeciesCatalog: no existe {path}.");
			return null;
		}
		try
		{
			return Parse(speciesId, FileAccess.GetFileAsString(path));
		}
		catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException)
		{
			GD.PushWarning($"PokemonSpeciesCatalog: {path} no se pudo leer ({e.Message}).");
			return null;
		}
	}

	private static List<string> ReadStrings(JsonElement node)
	{
		var result = new List<string>();
		if (node.ValueKind == JsonValueKind.String)
			result.Add(node.GetString());
		else if (node.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement item in node.EnumerateArray())
			{
				if (item.ValueKind == JsonValueKind.String)
					result.Add(item.GetString());
			}
		}
		return result;
	}

	private static Dictionary<string, int> ReadVariants(JsonElement node)
	{
		var result = new Dictionary<string, int>();
		if (node.ValueKind != JsonValueKind.Object)
			return result;
		foreach (JsonProperty p in node.EnumerateObject())
		{
			if (p.Value.ValueKind == JsonValueKind.Number)
				result[p.Name] = p.Value.GetInt32();
		}
		return result;
	}

	private static Dictionary<string, PokemonAnimationRole> ReadAnimations(string id, JsonElement node)
	{
		var result = new Dictionary<string, PokemonAnimationRole>();
		if (node.ValueKind != JsonValueKind.Object)
			return result;
		foreach (JsonProperty p in node.EnumerateObject())
		{
			switch (p.Value.ValueKind)
			{
				case JsonValueKind.String:
					result[p.Name] = PokemonAnimationRole.Single(p.Value.GetString());
					break;
				case JsonValueKind.Object:
					result[p.Name] = new PokemonAnimationRole(
						String(p.Value, "start"), String(p.Value, "main"), String(p.Value, "loop"), String(p.Value, "end"),
						isPhased: true);
					break;
				case JsonValueKind.Null:
					result[p.Name] = new PokemonAnimationRole(null, null, null, null, false);
					break;
				default:
					GD.PushWarning($"PokemonSpeciesCatalog: {id} visual.animations.{p.Name} debe ser texto, objeto o null.");
					break;
			}
		}
		return result;
	}

	private static JsonElement Child(JsonElement node, string name) =>
		node.ValueKind == JsonValueKind.Object && node.TryGetProperty(name, out JsonElement v) ? v : default;

	private static string String(JsonElement node, string name) =>
		Child(node, name) is { ValueKind: JsonValueKind.String } v ? v.GetString() : null;

	private static int Int(JsonElement node, string name) =>
		Child(node, name) is { ValueKind: JsonValueKind.Number } v ? (int)v.GetDouble() : 0;

	private static float Float(JsonElement node, string name) =>
		Child(node, name) is { ValueKind: JsonValueKind.Number } v ? (float)v.GetDouble() : 0f;

	private static bool Bool(JsonElement node, string name) =>
		Child(node, name).ValueKind == JsonValueKind.True;
}
