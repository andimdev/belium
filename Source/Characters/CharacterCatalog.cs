using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Belium.Save;

namespace Belium.Characters;

/// <summary>
/// Catálogo personaje → spritesheet (<c>res://Resources/Character/characters.json</c>, Docs/personajes.md).
/// Una entrada por cada <c>player_character</c> de <see cref="PlayableCharacters"/> (ni más ni menos): hoja de
/// sprites, tamaño de cuadro, píxel de los pies, <c>pixel_size</c>, cápsula de colisión y animaciones extra.
/// Todas comparten las animaciones base (<c>idle</c>/<c>walk</c>/<c>run</c> en 4 direcciones).
/// Sin dependencias de Godot: se puede probar fuera del motor.
/// </summary>
public sealed class CharacterCatalog
{
	public const int SupportedFormatVersion = 1;
	public static readonly string[] Directions = { "down", "left", "right", "up" };

	public static readonly JsonSerializerOptions Options = new()
	{
		PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
		ReadCommentHandling = JsonCommentHandling.Skip,
		AllowTrailingCommas = true,
	};

	public int FormatVersion { get; set; }
	/// <summary>Personaje cuyos sprites usa quien aún no tiene hoja (<c>spritesheet</c> vacío).</summary>
	public string FallbackCharacter { get; set; } = "";
	public BaseAnimationSet BaseAnimations { get; set; } = new();
	public Dictionary<string, CharacterDefinition> Characters { get; set; } = new(StringComparer.Ordinal);

	/// <summary>Lee y valida. Lanza <see cref="CharacterCatalogException"/> con todos los errores juntos.</summary>
	public static CharacterCatalog Parse(string json)
	{
		CharacterCatalog catalog;
		try
		{
			catalog = JsonSerializer.Deserialize<CharacterCatalog>(json, Options);
		}
		catch (JsonException e)
		{
			throw new CharacterCatalogException($"JSON no válido: {e.Message}", e);
		}
		if (catalog == null)
			throw new CharacterCatalogException("JSON vacío.");
		catalog.Characters ??= new(StringComparer.Ordinal);
		catalog.BaseAnimations ??= new();
		foreach ((string id, CharacterDefinition def) in catalog.Characters)
		{
			if (def != null)
			{
				def.Id = id;
				def.ExtraAnimations ??= new(StringComparer.Ordinal);
			}
		}
		catalog.Validate();
		return catalog;
	}

	/// <summary>Nombres de las animaciones base: <c>idle_down</c>, <c>walk_left</c>…</summary>
	public IEnumerable<string> BaseAnimationNames() =>
		BaseAnimations.Animations.Keys.SelectMany(a => Directions.Select(d => $"{a}_{d}"));

	public bool HasSprites(string characterId) =>
		characterId != null && Characters.TryGetValue(characterId, out var def) && def.HasSpritesheet;

	/// <summary>
	/// Definición a usar para <paramref name="characterId"/>: la suya si tiene hoja; si no (o si no existe), la del
	/// respaldo, con <paramref name="usedFallback"/> = true.
	/// </summary>
	public CharacterDefinition Resolve(string characterId, out bool usedFallback)
	{
		if (HasSprites(characterId))
		{
			usedFallback = false;
			return Characters[characterId];
		}
		usedFallback = true;
		return Characters[FallbackCharacter];
	}

	/// <summary>Fila de la hoja para una dirección (la del personaje si la redefine; si no, la base).</summary>
	public int RowFor(CharacterDefinition def, string direction)
	{
		if (def.DirectionRows != null && def.DirectionRows.TryGetValue(direction, out int row))
			return row;
		return BaseAnimations.DirectionRows[direction];
	}

	private void Validate()
	{
		var errors = new List<string>();
		if (FormatVersion != SupportedFormatVersion)
			errors.Add($"format_version {FormatVersion} no soportado (se espera {SupportedFormatVersion}).");

		foreach (string id in PlayableCharacters.Characters)
		{
			if (!Characters.ContainsKey(id))
				errors.Add($"falta el personaje «{id}» (PlayableCharacters).");
		}
		foreach (string id in Characters.Keys)
		{
			if (!PlayableCharacters.IsCharacter(id))
				errors.Add($"«{id}» no es un player_character de PlayableCharacters.");
		}

		if (!Characters.TryGetValue(FallbackCharacter ?? "", out var fallback) || fallback == null)
			errors.Add($"fallback_character «{FallbackCharacter}» no está en characters.");
		else if (!fallback.HasSpritesheet)
			errors.Add($"fallback_character «{FallbackCharacter}» no tiene spritesheet.");

		var rows = BaseAnimations.DirectionRows ?? new();
		foreach (string d in Directions)
		{
			if (!rows.TryGetValue(d, out int r) || r < 0)
				errors.Add($"base_animations.direction_rows: falta «{d}» o es negativa.");
		}
		if (BaseAnimations.Animations == null || BaseAnimations.Animations.Count == 0)
			errors.Add("base_animations.animations está vacío.");
		else
		{
			foreach (string required in new[] { "idle", "walk", "run" })
			{
				if (!BaseAnimations.Animations.ContainsKey(required))
					errors.Add($"base_animations.animations: falta «{required}».");
			}
			foreach ((string name, var anim) in BaseAnimations.Animations)
				ValidateAnimation($"base_animations.{name}", anim?.Columns, anim?.Speed ?? 0, errors);
		}

		var baseNames = BaseAnimations.Animations == null ? new HashSet<string>() : BaseAnimationNames().ToHashSet();
		foreach ((string id, CharacterDefinition def) in Characters)
		{
			if (def == null)
			{
				errors.Add($"{id}: entrada vacía.");
				continue;
			}
			if (string.IsNullOrWhiteSpace(def.DisplayName))
				errors.Add($"{id}: falta display_name.");
			if (def.FrameSize == null || def.FrameSize.Length != 2 || def.FrameSize[0] <= 0 || def.FrameSize[1] <= 0)
				errors.Add($"{id}: frame_size debe ser [ancho, alto] en píxeles, mayores que 0.");
			else if (def.FeetPixel <= 0 || def.FeetPixel > def.FrameSize[1])
				errors.Add($"{id}: feet_pixel {def.FeetPixel} fuera del cuadro (1–{def.FrameSize[1]}).");
			if (!(def.PixelSize > 0))
				errors.Add($"{id}: pixel_size debe ser mayor que 0.");
			if (def.Collision == null || !(def.Collision.Radius > 0) || def.Collision.Height < def.Collision.Radius * 2)
				errors.Add($"{id}: collision necesita radius > 0 y height ≥ 2 × radius.");
			if (def.DirectionRows != null)
			{
				foreach ((string d, int r) in def.DirectionRows)
				{
					if (!Directions.Contains(d) || r < 0)
						errors.Add($"{id}: direction_rows «{d}»: {r} no válido.");
				}
			}
			foreach ((string name, var extra) in def.ExtraAnimations)
			{
				if (baseNames.Contains(name))
					errors.Add($"{id}: la animación extra «{name}» repite una animación base.");
				if (extra?.Frames == null || extra.Frames.Count == 0 || extra.Frames.Any(f => f == null || f.Length != 2 || f[0] < 0 || f[1] < 0))
					errors.Add($"{id}: extra_animations.{name} necesita frames [[columna, fila], …] no negativos.");
				if (extra != null && !(extra.Speed > 0))
					errors.Add($"{id}: extra_animations.{name}: speed debe ser mayor que 0.");
			}
		}

		if (errors.Count > 0)
			throw new CharacterCatalogException(string.Join("\n", errors));
	}

	private static void ValidateAnimation(string label, int[] columns, double speed, List<string> errors)
	{
		if (columns == null || columns.Length == 0 || columns.Any(c => c < 0))
			errors.Add($"{label}: columns debe tener al menos una columna no negativa.");
		if (!(speed > 0))
			errors.Add($"{label}: speed debe ser mayor que 0.");
	}
}

/// <summary>Animaciones que tienen todos los personajes: cada una se repite en las 4 direcciones (una fila cada una).</summary>
public sealed class BaseAnimationSet
{
	/// <summary>Dirección → fila de la hoja (0 = arriba de la imagen).</summary>
	public Dictionary<string, int> DirectionRows { get; set; } = new(StringComparer.Ordinal);
	/// <summary><c>idle</c>, <c>walk</c>, <c>run</c>…: columnas de la fila de su dirección.</summary>
	public Dictionary<string, BaseAnimation> Animations { get; set; } = new(StringComparer.Ordinal);
}

public sealed class BaseAnimation
{
	public int[] Columns { get; set; } = Array.Empty<int>();
	/// <summary>Fotogramas por segundo.</summary>
	public double Speed { get; set; } = 5.0;
	public bool Loop { get; set; } = true;
}

/// <summary>Animación propia de un personaje: lista de cuadros (columna, fila) de su hoja.</summary>
public sealed class ExtraAnimation
{
	public List<int[]> Frames { get; set; } = new();
	public double Speed { get; set; } = 5.0;
	public bool Loop { get; set; } = true;
}

public sealed class CollisionCapsule
{
	public double Radius { get; set; }
	/// <summary>Alto total de la cápsula (incluye las semiesferas). Se coloca con la base en los pies.</summary>
	public double Height { get; set; }
}

public sealed class CharacterDefinition
{
	/// <summary>Clave del catálogo (se rellena al leer).</summary>
	[JsonIgnore] public string Id { get; set; } = "";
	/// <summary>Nombre que ve el jugador.</summary>
	public string DisplayName { get; set; } = "";
	/// <summary>Texto libre para quien edita el JSON; el juego no lo usa.</summary>
	public string Note { get; set; } = "";
	/// <summary>Ruta relativa a <c>res://Resources/Character/</c>. Vacía = aún sin sprites (usa el respaldo).</summary>
	public string Spritesheet { get; set; } = "";
	/// <summary>[ancho, alto] de un cuadro en píxeles. Cada personaje puede tener el suyo.</summary>
	public int[] FrameSize { get; set; } = { 48, 64 };
	/// <summary>Fila (desde arriba del cuadro) donde apoyan los pies en <c>idle_down</c>: los pies quedan en el suelo.</summary>
	public int FeetPixel { get; set; }
	/// <summary>Metros por píxel del sprite.</summary>
	public double PixelSize { get; set; } = 0.026;
	public CollisionCapsule Collision { get; set; } = new();
	/// <summary>Opcional: filas propias si la hoja no sigue el orden base.</summary>
	public Dictionary<string, int> DirectionRows { get; set; }
	public Dictionary<string, ExtraAnimation> ExtraAnimations { get; set; } = new(StringComparer.Ordinal);

	[JsonIgnore] public bool HasSpritesheet => !string.IsNullOrWhiteSpace(Spritesheet);

	/// <summary>Altura (m) a la que va el centro del sprite para que los pies toquen el suelo.</summary>
	[JsonIgnore] public double SpriteOffsetY => (FeetPixel - FrameSize[1] / 2.0) * PixelSize;
}

public sealed class CharacterCatalogException : Exception
{
	public CharacterCatalogException(string message, Exception inner = null)
		: base("characters.json: " + message, inner) { }
}
