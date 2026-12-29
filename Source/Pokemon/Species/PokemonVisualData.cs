using System.Collections.Generic;

namespace Belium.Pokemon.Species;

/// <summary>
/// Bloque <c>visual</c> de <c>species/pmXXXX.json</c>: cómo se ve y se anima la especie. Solo lectura.
/// </summary>
public sealed record PokemonVisualData
{
	/// <summary>Ruta del modelo (<c>visual.model</c>). Si falta: <c>Resources/Pokemon/3D/pmXXXX/pmXXXX.glb</c>.</summary>
	public string ModelPath { get; init; } = "";

	/// <summary>Macho y hembra se ven distintos (cada uno es una variante del modelo).</summary>
	public bool GenderDifferences { get; init; }

	/// <summary>Variante del modelo por clave (<c>"male": 0</c>, <c>"female": 1</c>…).</summary>
	public IReadOnlyDictionary<string, int> ModelVariants { get; init; } = new Dictionary<string, int>();

	/// <summary>
	/// Variante del modelo fijada por la forma (<c>visual.model_variant</c>; manda sobre el sexo). -1 = sin dato.
	/// </summary>
	public int ModelVariant { get; init; } = -1;

	/// <summary>Giro inicial del modelo en los menús, en grados (<c>visual.menu.rotation_y</c>).</summary>
	public float MenuYawDegrees { get; init; }

	/// <summary>Sigue al jugador por el overworld (<c>visual.overworld.follow</c>; Wailmer/Wailord no).</summary>
	public bool OverworldFollows { get; init; } = true;

	/// <summary>Escala del modelo en el overworld (<c>visual.overworld.scale</c>; 1 = tamaño real del modelo).</summary>
	public float OverworldScale { get; init; } = 1f;

	/// <summary>Altura extra sobre el suelo en el overworld, en metros (<c>visual.overworld.ground_offset</c>).</summary>
	public float OverworldGroundOffset { get; init; }

	/// <summary>
	/// Metros por segundo que avanza el clip de caminar a velocidad 1 y escala 1 (<c>visual.overworld.walk_speed</c>).
	/// Solo hace falta si el clip no mueve el hueso raíz (Roserade): con root motion se mide del propio clip. 0 = sin dato.
	/// </summary>
	public float OverworldWalkSpeed { get; init; }

	/// <summary>Igual que <see cref="OverworldWalkSpeed"/> para el clip de correr (<c>visual.overworld.run_speed</c>).</summary>
	public float OverworldRunSpeed { get; init; }

	/// <summary>Luz que da, siempre encendida (<c>visual.light</c>), o null si el json no la trae.</summary>
	public PokemonLightData Light { get; init; }

	/// <summary>Roles de animación por nombre (<c>wait</c>, <c>walk</c>, <c>sleep</c>…).</summary>
	public IReadOnlyDictionary<string, PokemonAnimationRole> Animations { get; init; } =
		new Dictionary<string, PokemonAnimationRole>();

	/// <summary>
	/// Clips volando, con los mismos nombres de rol (<c>visual.animations_flying</c>). Solo lo traen las especies con los dos juegos de
	/// clips, el de tierra y el de vuelo; vacío en las demás, también en las que solo flotan.
	/// </summary>
	public IReadOnlyDictionary<string, PokemonAnimationRole> AnimationsFlying { get; init; } =
		new Dictionary<string, PokemonAnimationRole>();

	/// <summary>Metros que sube el modelo sobre el suelo cuando vuela (<c>visual.overworld.fly_height</c>).</summary>
	public float OverworldFlyHeight { get; init; }

	/// <summary>Puede seguir al jugador caminando o volando: tiene los clips de quieto y de andar de los dos juegos.</summary>
	public bool CanFly => HasClips(AnimationsFlying, "wait") && HasClips(AnimationsFlying, "walk")
		&& HasClips(Animations, "wait") && HasClips(Animations, "walk");

	/// <summary>
	/// Estos datos con los roles de vuelo en lugar de los de tierra. En el aire no se duerme, y un idle que no tenga volando no se
	/// cambia por el de tierra; el resto (saltos, ojos…) es igual. Si no puede volar, los mismos datos.
	/// </summary>
	public PokemonVisualData ToFlying() => CanFly ? _flying ??= BuildFlying() : this;
	private PokemonVisualData _flying;

	private PokemonVisualData BuildFlying()
	{
		var roles = new Dictionary<string, PokemonAnimationRole>(Animations);
		foreach (string grounded in new[] { "sleep", "idle_1", "idle_2" })
			roles.Remove(grounded);
		foreach (KeyValuePair<string, PokemonAnimationRole> role in AnimationsFlying)
			roles[role.Key] = role.Value;
		return this with { Animations = roles, _flying = null };
	}

	private static bool HasClips(IReadOnlyDictionary<string, PokemonAnimationRole> roles, string role) =>
		roles.TryGetValue(role, out PokemonAnimationRole found) && !found.IsEmpty;

	/// <summary>Variante para un sexo (<c>"male"</c>/<c>"female"</c>), o 0 si la especie no los distingue.</summary>
	public int VariantFor(string gender)
	{
		if (ModelVariant >= 0)
			return ModelVariant;
		string key = NormalizeGender(gender);
		if (!GenderDifferences || key.Length == 0)
			return 0;
		return ModelVariants.TryGetValue(key, out int index) ? index : 0;
	}

	/// <summary>
	/// <c>"f"</c>/<c>"female"</c> → <c>"female"</c>, <c>"m"</c>/<c>"male"</c> → <c>"male"</c>; cualquier otra cosa → "".
	/// El guardado usa la forma corta y <c>model_variants</c> la larga.
	/// </summary>
	public static string NormalizeGender(string gender) => (gender ?? "").Trim().ToLowerInvariant() switch
	{
		"f" or "female" => "female",
		"m" or "male" => "male",
		_ => "",
	};

	/// <summary>Rol con clips, o null si no existe o está declarado como <c>null</c>.</summary>
	public PokemonAnimationRole GetRole(string role)
	{
		if (string.IsNullOrEmpty(role) || !Animations.TryGetValue(role, out PokemonAnimationRole found))
			return null;
		return found.IsEmpty ? null : found;
	}
}
