using System.Collections.Generic;
using Godot;

namespace Belium.Pokemon;

/// <summary>
/// Cada forma de un Pokémon importado es un <see cref="Skeleton3D"/> con sus mallas (un armature por forma en
/// el .blend). Muestra la forma pedida (por orden del nombre del nodo padre) y oculta las demás. Con una sola forma no hace nada.
/// </summary>
public sealed class PokemonFormSelector
{
	public void Show(Node root, int formIndex)
	{
		var skeletons = new List<Skeleton3D>();
		Collect(root, skeletons);
		if (skeletons.Count < 2)
			return;

		skeletons.Sort((a, b) => string.CompareOrdinal(SortKey(a), SortKey(b)));
		int index = Mathf.Clamp(formIndex, 0, skeletons.Count - 1);
		for (int i = 0; i < skeletons.Count; i++)
			skeletons[i].Visible = i == index;
	}

	/// <summary>Los esqueletos importados se llaman todos «Skeleton3D»; la variante está en el nombre del padre.</summary>
	private static string SortKey(Skeleton3D skeleton) => $"{skeleton.GetParent()?.Name}/{skeleton.Name}";

	private static void Collect(Node node, List<Skeleton3D> into)
	{
		foreach (Node child in node.GetChildren())
		{
			if (child is Skeleton3D skeleton)
				into.Add(skeleton);
			else
				Collect(child, into);
		}
	}
}
