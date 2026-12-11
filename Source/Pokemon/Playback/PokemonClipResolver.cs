using System.Collections.Generic;
using Godot;

namespace Belium.Pokemon.Playback;

/// <summary>
/// Traduce un nombre corto de clip (<c>walk01_loop</c>, <c>10030_walk01_loop</c>) al nombre real del
/// AnimationPlayer (<c>pm0350_01_00_00030_walk01_loop_gfbanm</c>), prefiriendo la variante visible.
/// </summary>
public static class PokemonClipResolver
{
	private static readonly string[] SourceSuffixes = { ".gfbanm", "_gfbanm" };

	/// <summary>Nombre sin la extensión de origen (<c>.gfbanm</c> o <c>_gfbanm</c>).</summary>
	public static string Clean(string name)
	{
		foreach (string suffix in SourceSuffixes)
		{
			if (name.EndsWith(suffix))
				return name.Substring(0, name.Length - suffix.Length);
		}
		return name;
	}

	/// <summary>
	/// Clip para <paramref name="name"/>: igual al nombre completo, o cuyo nombre limpio termina en
	/// <c>_<paramref name="name"/></c>. Entre varios, el primero por orden con <paramref name="variantPrefix"/>
	/// (<c>pm0350_01_00</c>); si ninguno lo tiene, el primero de cualquier variante. "" si no hay.
	/// </summary>
	public static string Resolve(AnimationPlayer player, string name, string variantPrefix)
	{
		if (player == null || string.IsNullOrEmpty(name))
			return "";
		if (player.HasAnimation(name))
			return name;

		string wanted = Clean(name);
		var clips = new List<string>();
		foreach (StringName clip in player.GetAnimationList())
			clips.Add(clip);
		clips.Sort(string.CompareOrdinal);

		string other = "";
		foreach (string clip in clips)
		{
			string clean = Clean(clip);
			if (clean != wanted && !clean.EndsWith("_" + wanted))
				continue;
			if (!string.IsNullOrEmpty(variantPrefix) && clean.StartsWith(variantPrefix))
				return clip;
			if (other.Length == 0)
				other = clip;
		}
		return other;
	}

	/// <summary>
	/// Parte del nombre que no depende de la variante: <c>pm0350_00_00_00030_walk01_loop</c> →
	/// <c>00030_walk01_loop</c>. Sirve para seguir el mismo clip al cambiar de variante.
	/// </summary>
	public static string WithoutVariant(string clip)
	{
		string clean = Clean(clip);
		int cut = -1;
		for (int i = 0; i < 3; i++)
		{
			cut = clean.IndexOf('_', cut + 1);
			if (cut < 0)
				return clean;
		}
		return clean.Substring(cut + 1);
	}
}
