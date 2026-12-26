using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;

namespace Belium.Pokemon.Species;

/// <summary>Un tipo de <c>Resources/Pokemon/utils/types.json</c>.</summary>
public sealed class PokemonType
{
	/// <summary>Clave del json, en inglés (<c>water</c>); es lo que usan las especies.</summary>
	public string Key { get; init; } = "";
	public int Id { get; init; }
	public string DisplayName { get; init; } = "";
	/// <summary>Nombre en inglés para recursos (imágenes por idioma: <c>es/water</c>…).</summary>
	public string Resource { get; init; } = "";
	/// <summary>Multiplicador contra cada tipo defensor (solo los distintos de ×1).</summary>
	public IReadOnlyDictionary<string, float> Vs { get; init; } = new Dictionary<string, float>();

	/// <summary>Multiplicador de este tipo atacando a <paramref name="defender"/> (×1 si no figura).</summary>
	public float Against(string defender) => Vs.TryGetValue(defender, out float m) ? m : 1f;
}

/// <summary>Lee <c>utils/types.json</c> una vez. Tipos desconocidos dan null, nunca una excepción.</summary>
public static class PokemonTypeCatalog
{
	public const string TypesPath = "res://Resources/Pokemon/utils/types.json";

	private static Dictionary<string, PokemonType> _types;

	public static PokemonType Get(string key)
	{
		EnsureLoaded();
		return key != null && _types.TryGetValue(key, out PokemonType t) ? t : null;
	}

	/// <summary>Multiplicador total de un ataque de <paramref name="attacker"/> contra unos tipos defensores.</summary>
	public static float Effectiveness(string attacker, IEnumerable<string> defenders)
	{
		PokemonType type = Get(attacker);
		if (type == null)
			return 1f;
		float total = 1f;
		foreach (string d in defenders)
			total *= type.Against(d);
		return total;
	}

	public static void Clear() => _types = null;

	private static void EnsureLoaded()
	{
		if (_types != null)
			return;
		_types = new Dictionary<string, PokemonType>();
		if (!FileAccess.FileExists(TypesPath))
		{
			GD.PushWarning($"PokemonTypeCatalog: no existe {TypesPath}.");
			return;
		}
		try
		{
			using JsonDocument doc = JsonDocument.Parse(FileAccess.GetFileAsString(TypesPath));
			foreach (JsonProperty p in doc.RootElement.EnumerateObject())
			{
				JsonElement e = p.Value;
				var vs = new Dictionary<string, float>();
				if (e.TryGetProperty("vs", out JsonElement vsNode) && vsNode.ValueKind == JsonValueKind.Object)
				{
					foreach (JsonProperty v in vsNode.EnumerateObject())
					{
						if (v.Value.ValueKind == JsonValueKind.Number)
							vs[v.Name] = (float)v.Value.GetDouble();
					}
				}
				_types[p.Name] = new PokemonType
				{
					Key = p.Name,
					Id = e.TryGetProperty("id", out JsonElement id) && id.ValueKind == JsonValueKind.Number ? (int)id.GetDouble() : 0,
					DisplayName = e.TryGetProperty("display_name", out JsonElement dn) && dn.ValueKind == JsonValueKind.String ? dn.GetString() : p.Name,
					Resource = e.TryGetProperty("resource", out JsonElement r) && r.ValueKind == JsonValueKind.String ? r.GetString().ToLowerInvariant() : p.Name,
					Vs = vs,
				};
			}
		}
		catch (Exception e) when (e is JsonException or InvalidOperationException)
		{
			GD.PushWarning($"PokemonTypeCatalog: {TypesPath} no se pudo leer ({e.Message}).");
		}
	}
}
