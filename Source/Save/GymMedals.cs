using System.Collections.Generic;
using System.Linq;

namespace Belium.Save;

/// <summary>Una medalla de gimnasio: lo fijo. Lo que cambia (si se tiene, cuándo…) está en la partida.</summary>
/// <param name="Id">Id en inglés, el que se guarda en <c>character.medals[].id</c>.</param>
public sealed record GymMedal(string Id, string DisplayName, string IconPath);

/// <summary>Tabla única de las medallas de Sinnoh, en el orden en que se muestran (Docs/sistema_guardado.md §3).</summary>
public static class GymMedals
{
	private const string IconFolder = "res://Resources/Materials/Icons/medals";

	public static readonly IReadOnlyList<GymMedal> All = new[]
	{
		New("coal", "Medalla Lignito", "lignito"),
		New("forest", "Medalla Bosque", "bosque"),
		New("cobble", "Medalla Adoquín", "adoquin"),
		New("fen", "Medalla Ciénaga", "cienaga"),
		New("relic", "Medalla Reliquia", "reliquia"),
		New("mine", "Medalla Mina", "mina"),
		New("icicle", "Medalla Carámbano", "carambano"),
		New("beacon", "Medalla Faro", "faro"),
	};

	public static bool IsMedal(string id) => All.Any(b => b.Id == id);

	private static GymMedal New(string id, string name, string icon) => new(id, name, $"{IconFolder}/{icon}.png");
}
