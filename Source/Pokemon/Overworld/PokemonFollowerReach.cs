using System.Collections.Generic;
using Godot;

namespace Belium.Pokemon.Overworld;

/// <summary>
/// Cuánto sobresale un Pokémon por delante de su nodo, hacia el jugador, en metros: en reposo (<paramref name="Rest"/>), al rugir o
/// en su animación larga (<paramref name="Still"/>) y al caminar o correr (<paramref name="Move"/>); y a cada lado (<paramref name="Side"/>, solo para las esquinas). De ahí sale a qué distancia sigue
/// al jugador: la cola y las alas no cuentan (Andi, 2026-12-26: todos como la línea de Squirtle, sin chocar con Cynthia).
/// <para>
/// Se lee de <c>Resources/Pokemon/3D/follower_reach.json</c>, que escribe <c>Tools/Pokemon/measure_follower_reach.gd</c>: medir la
/// malla con su esqueleto en todas las poses daría tirones en el juego. Con cada Pokémon nuevo hay que volver a ejecutarlo.
/// </para>
/// </summary>
public readonly record struct PokemonFollowerReach(float Rest, float Still, float Move, float Side)
{
	private const string DataPath = "res://Resources/Pokemon/3D/follower_reach.json";
	/// <summary>Lo que ocupa el jugador alrededor de su casilla (m).</summary>
	public const float PlayerRadius = 0.35f;
	/// <summary>Final de la clave de las medidas en vuelo.</summary>
	public const string FlyingSuffix = "_flying";
	private const float RestGap = 0.15f;	// hueco mínimo en reposo
	private const float StillGap = -0.13f;	// al rugir puede rozar: es lo que hace Wartortle, el peor de su línea
	private const float ArrivalGap = -0.05f;	// al llegar a su sitio aún estirado
	private const float MoveGap = 0.85f;	// hueco mínimo caminando y corriendo

	/// <summary>
	/// Casillas mínimas al andar (<c>walk_min</c>, puesto a mano), para quien con la cuenta normal tocaría al jugador al doblar una
	/// esquina: lo dice <c>Tools/Pokemon/test_follower_contact.gd</c> (Metagross, por sus patas). 0 = ninguna.
	/// </summary>
	public float WalkMinimum { get; init; }

	private static Godot.Collections.Dictionary _data;
	private static readonly HashSet<string> Warned = new();

	/// <summary>
	/// Medidas del modelo <paramref name="resourceId"/> (<c>pm0009</c>, <c>pm0009_51</c>) en esa forma y sexo, por
	/// <paramref name="scale"/>. <paramref name="flying"/>: con sus clips de vuelo (<c>pm0398_flying</c>). False si no está en el archivo.
	/// </summary>
	public static bool TryGet(string resourceId, int form, string gender, float scale, bool flying, out PokemonFollowerReach reach)
	{
		_data ??= PokemonDataFile.Load(DataPath);
		string id = form == 0 || resourceId.Contains('_') ? resourceId : $"{resourceId}_{form}";
		string suffix = flying ? FlyingSuffix : "";
		reach = default;
		if (!_data.TryGetValue($"{id}_{gender}{suffix}", out Variant found) && !_data.TryGetValue(id + suffix, out found))
			return false;
		var row = found.AsGodotDictionary();
		reach = new PokemonFollowerReach(row["rest"].AsSingle() * scale, row["still"].AsSingle() * scale, row["move"].AsSingle() * scale,
			row["side"].AsSingle() * scale)
		{
			WalkMinimum = row.TryGetValue("walk_min", out Variant minimum) ? minimum.AsSingle() : 0f,
		};
		return true;
	}

	/// <summary>Respaldo sin medir: lo más adelantado de los huesos en reposo, con margen por el cuerpo y las animaciones.</summary>
	public static PokemonFollowerReach FromBones(string resourceId, float front, float side)
	{
		if (Warned.Add(resourceId))
			GD.PushWarning($"PokemonFollower3D: {resourceId} no está en follower_reach.json; la distancia sale de sus huesos. Ejecuta Tools/Pokemon/measure_follower_reach.gd.");
		front = Mathf.Max(front, 0f);
		return new PokemonFollowerReach(front + 0.15f, front + 0.3f, front * 1.3f + 0.3f, side + 0.15f);
	}

	/// <summary>Casillas por detrás en reposo: las menos posibles sin tocar al jugador.</summary>
	public int RestCells(float cellSize)
	{
		int cells = 1;
		while (Gap(cells, cellSize, Rest) < RestGap || Gap(cells, cellSize, Still) < StillGap)
			cells++;
		return cells;
	}

	/// <summary>Casillas por detrás al caminar y correr, de media en media: al menos una más que en reposo.</summary>
	public float WalkCells(float cellSize, int restCells)
	{
		float cells = Mathf.Max(restCells + 1, WalkMinimum);
		while (Gap(cells, cellSize, Move) < MoveGap)
			cells += 0.5f;
		return cells;
	}

	/// <summary>Si llega a su sitio de reposo aún con la postura de andar o correr, toca al jugador.</summary>
	public bool TouchesWhenArriving(float cellSize, int restCells) => Gap(restCells, cellSize, Move) < ArrivalGap;

	private static float Gap(float cells, float cellSize, float front) => cells * cellSize - front - PlayerRadius;
}
