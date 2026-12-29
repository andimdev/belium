using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Nodes;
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

	/// <summary>
	/// Ruta del modelo por convención (si el json no trae <c>visual.model</c>): <c>3D/pm0003/pm0003.glb</c>, o
	/// <c>3D/pm0003/pm0003_51/pm0003_51.glb</c> para una forma con archivos propios.
	/// </summary>
	public static string DefaultModelPath(string resourceId) => $"{ModelsFolder}/{ResourceFolder(resourceId)}/{resourceId}.glb";

	/// <summary>
	/// Carpeta de los archivos de un id dentro de <c>3D/</c> o <c>Img/</c>: <c>pm0003</c> → <c>pm0003</c>;
	/// <c>pm0003_51</c> → <c>pm0003/pm0003_51</c> (cada mega va dentro de su especie).
	/// </summary>
	public static string ResourceFolder(string resourceId)
	{
		int separator = resourceId.IndexOf('_');
		return separator > 0 ? $"{resourceId[..separator]}/{resourceId}" : resourceId;
	}

	/// <summary>Hay json de esa especie (sin leerlo ni avisar si falta).</summary>
	public static bool Exists(string speciesId) => !string.IsNullOrEmpty(speciesId) && FileAccess.FileExists(PathFor(speciesId));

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

	/// <summary>
	/// La especie en una forma (<c>forms.list[].index</c>, el <c>form</c> del guardado): la raíz del json con los
	/// <c>overrides</c> de esa forma encima (Docs/integración_pokemon.md, convención de formas). La forma 0, una forma
	/// que no existe o una especie sin <c>forms</c> dan lo mismo que <see cref="Get"/>. Nombre propio (no sobrecarga)
	/// para que GDScript lo vea.
	///
	/// Si la forma apunta a otro json (<c>overrides.species.species_id</c>, p. ej. <c>pm0003_51</c>), todos sus datos
	/// salen de ese archivo y el resto de <c>overrides</c> no se usa. En su bloque <c>species</c>, un null significa
	/// «igual que la especie» (sexo, ratio de captura…).
	/// </summary>
	public static PokemonSpecies GetForm(string speciesId, int form)
	{
		PokemonSpecies baseSpecies = Get(speciesId);
		if (baseSpecies == null || form <= 0)
			return baseSpecies;
		string key = $"{speciesId}#form{form}";
		if (Cache.TryGetValue(key, out PokemonSpecies cached))
			return cached;

		PokemonSpecies result = baseSpecies;
		try
		{
			string baseJson = FileAccess.GetFileAsString(PathFor(speciesId));
			string ownId = FormResourceId(baseJson, speciesId, form);
			if (ownId != null && !FileAccess.FileExists(PathFor(ownId)))
			{
				GD.PushWarning($"PokemonSpeciesCatalog: {speciesId} forma {form} apunta a {PathFor(ownId)}, que no existe.");
				ownId = null;
			}
			string merged = ownId != null
				? ApplyFormFile(baseJson, FileAccess.GetFileAsString(PathFor(ownId)), speciesId, form)
				: ApplyForm(baseJson, form);
			if (merged != null)
				result = Parse(ownId ?? speciesId, merged);
		}
		catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException)
		{
			GD.PushWarning($"PokemonSpeciesCatalog: {speciesId} forma {form} no se pudo leer ({e.Message}).");
		}
		Cache[key] = result;
		return result;
	}

	/// <summary>
	/// Json de la especie con los <c>overrides</c> de la forma <paramref name="form"/> aplicados, o null si esa forma no
	/// existe. Objetos: se mezclan clave a clave; números, textos, listas y null: sustituyen. Público para pruebas.
	/// </summary>
	public static string ApplyForm(string json, int form)
	{
		if (ParseObject(json) is not { } root || FindForm(root, form) is not { } formObject)
			return null;
		if (formObject["overrides"] is JsonObject overrides)
		{
			foreach (string section in new[] { "species", "learnset", "pokedex", "visual" })
			{
				if (overrides[section] is not JsonObject patch)
					continue;
				if (root[section] is not JsonObject target)
					root[section] = target = new JsonObject();
				Merge(target, patch);
			}
		}
		root["form_index"] = form;
		root["form_id"] = formObject["id"]?.DeepClone();
		return root.ToJsonString();
	}

	/// <summary>Id del json propio de una forma (<c>pm0003_51</c>), o null si sus datos van en <c>overrides</c>.</summary>
	public static string FormResourceId(string json, string speciesId, int form)
	{
		if (ParseObject(json) is not { } root || FindForm(root, form) is not { } formObject)
			return null;
		return formObject["overrides"] is JsonObject overrides && overrides["species"] is JsonObject species
			&& species["species_id"] is JsonValue value && value.TryGetValue(out string id)
			&& !string.IsNullOrEmpty(id) && id != speciesId
			? id
			: null;
	}

	/// <summary>
	/// Json propio de una forma, listo para <see cref="Parse"/>: conserva la identidad de la especie, toma de ella los
	/// null del bloque <c>species</c> y lleva el índice y la clave con que la especie la declara. Público para pruebas.
	/// </summary>
	public static string ApplyFormFile(string baseJson, string formJson, string speciesId, int form)
	{
		if (ParseObject(baseJson) is not { } baseRoot || ParseObject(formJson) is not { } root)
			return null;
		if (baseRoot["species"] is JsonObject baseSpecies)
		{
			if (root["species"] is not JsonObject species)
				root["species"] = species = new JsonObject();
			foreach (KeyValuePair<string, JsonNode> p in baseSpecies)
				species[p.Key] ??= p.Value?.DeepClone();
		}
		root["species_id"] = speciesId;
		root["form_index"] = form;
		root["form_id"] = FindForm(baseRoot, form)?["id"]?.DeepClone();
		return root.ToJsonString();
	}

	private static JsonObject ParseObject(string json) => JsonNode.Parse(json, null, new JsonDocumentOptions
	{
		CommentHandling = JsonCommentHandling.Skip,
		AllowTrailingCommas = true,
	}) as JsonObject;

	private static JsonObject FindForm(JsonObject root, int form)
	{
		if (root["forms"] is not JsonObject forms || forms["list"] is not JsonArray list)
			return null;
		foreach (JsonNode entry in list)
		{
			if (entry is JsonObject formObject && formObject["index"] is JsonValue value
				&& value.TryGetValue(out int index) && index == form)
				return formObject;
		}
		return null;
	}

	private static void Merge(JsonObject target, JsonObject patch)
	{
		foreach (KeyValuePair<string, JsonNode> p in patch)
		{
			if (p.Value is JsonObject patchChild && target[p.Key] is JsonObject targetChild)
				Merge(targetChild, patchChild);
			else
				target[p.Key] = p.Value?.DeepClone();
		}
	}

	/// <summary>Olvida lo leído (p. ej. tras editar un json con el juego abierto).</summary>
	public static void Clear() => Cache.Clear();

	/// <summary>
	/// Interpreta el texto de un json de especie. <paramref name="resourceId"/> es el nombre del archivo (<c>pm0003</c>,
	/// <c>pm0003_51</c>). Público para poder probarlo sin archivos.
	/// </summary>
	public static PokemonSpecies Parse(string resourceId, string json)
	{
		using JsonDocument doc = JsonDocument.Parse(json, new JsonDocumentOptions
		{
			CommentHandling = JsonCommentHandling.Skip,
			AllowTrailingCommas = true,
		});
		JsonElement root = doc.RootElement;
		string id = String(root, "species_id") ?? resourceId;
		JsonElement visual = Child(root, "visual");
		JsonElement species = Child(root, "species");
		JsonElement stats = Child(species, "base_stats");

		return new PokemonSpecies
		{
			SpeciesId = id,
			ResourceId = resourceId,
			NationalDex = Int(root, "national_dex"),
			Form = Int(root, "form_index"),
			FormId = String(root, "form_id") ?? String(Child(root, "forms"), "default") ?? "",
			DisplayName = String(root, "display_name") ?? id,
			EvolvesFrom = String(species, "evolves_from") ?? "",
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
				ModelPath = String(visual, "model") ?? DefaultModelPath(resourceId),
				GenderDifferences = Bool(visual, "gender_differences"),
				ModelVariants = ReadVariants(Child(visual, "model_variants")),
				ModelVariant = Child(visual, "model_variant") is { ValueKind: JsonValueKind.Number } variant
					? Math.Max((int)variant.GetDouble(), 0)
					: -1,
				MenuYawDegrees = Float(Child(visual, "menu"), "rotation_y"),
				OverworldFollows = Child(Child(visual, "overworld"), "follow").ValueKind != JsonValueKind.False,
				OverworldScale = Child(Child(visual, "overworld"), "scale") is { ValueKind: JsonValueKind.Number } scale
					? Mathf.Max((float)scale.GetDouble(), 0.01f)
					: 1f,
				OverworldGroundOffset = Float(Child(visual, "overworld"), "ground_offset"),
				OverworldWalkSpeed = Mathf.Max(Float(Child(visual, "overworld"), "walk_speed"), 0f),
				OverworldRunSpeed = Mathf.Max(Float(Child(visual, "overworld"), "run_speed"), 0f),
				OverworldFlyHeight = Mathf.Max(Float(Child(visual, "overworld"), "fly_height"), 0f),
				Light = ReadLight(Child(visual, "light")),
				Animations = ReadAnimations(resourceId, "animations", visual),
				AnimationsFlying = ReadAnimations(resourceId, "animations_flying", visual),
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

	private static PokemonLightData ReadLight(JsonElement node) => node.ValueKind != JsonValueKind.Object
		? null
		: new PokemonLightData
		{
			EmitsLight = Bool(node, "emits_light"),
			AreaMeters = Mathf.Max(Float(node, "area_m"), 0f),
			Strength = String(node, "strength") ?? "",
			Colors = ReadStrings(Child(node, "colors")),
			IsUniform = Child(node, "is_uniform").ValueKind != JsonValueKind.False,
		};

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

	private static Dictionary<string, PokemonAnimationRole> ReadAnimations(string id, string block, JsonElement visual)
	{
		JsonElement node = Child(visual, block);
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
					GD.PushWarning($"PokemonSpeciesCatalog: {id} visual.{block}.{p.Name} debe ser texto, objeto o null.");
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
