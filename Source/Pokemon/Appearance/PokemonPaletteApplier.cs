using System.Collections.Generic;
using Godot;

namespace Belium.Pokemon.Appearance;

/// <summary>
/// Aplica una <see cref="PokemonPalette"/> a todas las mallas bajo un nodo: por cada superficie cuyo material
/// (de <c>pokemon_layered.gdshader</c>) se llame como una entrada de la paleta, pone un duplicado con esos colores
/// como <c>surface_override_material</c>. Con paleta null quita los overrides y vuelven los colores normales.
/// Los materiales originales (compartidos entre instancias) no se tocan.
/// </summary>
public sealed class PokemonPaletteApplier
{
	private static readonly StringName Layer1 = "layer1_color";
	private static readonly StringName Layer2 = "layer2_color";
	private static readonly StringName Layer3 = "layer3_color";
	private static readonly StringName Layer4 = "layer4_color";
	private static readonly StringName Albedo = "albedo_texture";

	public void Apply(Node root, PokemonPalette palette)
	{
		var byName = new Dictionary<string, PokemonMaterialColors>();
		if (palette != null)
		{
			foreach (PokemonMaterialColors entry in palette.Materials)
			{
				if (entry != null && !string.IsNullOrEmpty(entry.MaterialName))
					byName[entry.MaterialName] = entry;
			}
		}
		Visit(root, byName);
	}

	private static void Visit(Node node, Dictionary<string, PokemonMaterialColors> byName)
	{
		if (node is MeshInstance3D mesh && mesh.Mesh != null)
		{
			for (int s = 0; s < mesh.GetSurfaceOverrideMaterialCount(); s++)
			{
				mesh.SetSurfaceOverrideMaterial(s, null);
				if (mesh.Mesh.SurfaceGetMaterial(s) is ShaderMaterial original
					&& byName.TryGetValue(original.ResourceName, out PokemonMaterialColors colors))
				{
					mesh.SetSurfaceOverrideMaterial(s, Recolor(original, colors));
				}
			}
		}
		foreach (Node child in node.GetChildren())
			Visit(child, byName);
	}

	private static ShaderMaterial Recolor(ShaderMaterial original, PokemonMaterialColors colors)
	{
		var copy = (ShaderMaterial)original.Duplicate();
		copy.SetShaderParameter(Layer1, colors.Layer1);
		copy.SetShaderParameter(Layer2, colors.Layer2);
		copy.SetShaderParameter(Layer3, colors.Layer3);
		copy.SetShaderParameter(Layer4, colors.Layer4);
		if (colors.AlbedoOverride != null)
			copy.SetShaderParameter(Albedo, colors.AlbedoOverride);
		return copy;
	}
}
