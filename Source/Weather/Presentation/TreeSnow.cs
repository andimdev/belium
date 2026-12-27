using System.Collections.Generic;
using Godot;

namespace Belium.Weather.Presentation;

/// <summary>
/// Nieve de los árboles de una zona: su propia capa «Snow» con su material de siempre (<c>tree_wind.gdshader</c>, que además la
/// balancea con las ramas). Está puesta todo el invierno y solo engorda un poco al empezar (Andi, 2026-12-27).
/// </summary>
public sealed class TreeSnow
{
	private const string TreeShaderPath = "res://Shaders/tree_wind.gdshader";
	/// <summary>Parte del primer día de invierno en que la nieve termina de crecer.</summary>
	private const float CoveredAt = 0.2f;
	/// <summary>Con menos, la capa asoma entre las ramas a retazos y parece una textura rota.</summary>
	private const float SmallestGrowth = 0.6f;
	private static readonly StringName PGrowth = "snow_growth";

	private readonly HashSet<ShaderMaterial> _materials = new();

	public TreeSnow(IEnumerable<GeometryInstance3D> layers)
	{
		foreach (GeometryInstance3D layer in layers)
			if (TreeMaterial(layer) is { } material)
				_materials.Add(material);
	}

	/// <summary>La capa es de un árbol, no de una casa.</summary>
	public static bool Owns(GeometryInstance3D layer) => TreeMaterial(layer) != null;

	/// <param name="fraction">Parte de la nieve del invierno que ya está puesta, de 0 a 1.</param>
	public void SetAmount(float fraction)
	{
		float growth = Mathf.Lerp(SmallestGrowth, 1f, Mathf.SmoothStep(0f, CoveredAt, fraction));
		foreach (ShaderMaterial material in _materials)
			material.SetShaderParameter(PGrowth, growth);
	}

	private static ShaderMaterial TreeMaterial(GeometryInstance3D layer)
	{
		Material material = layer.MaterialOverride ?? layer switch
		{
			MeshInstance3D { Mesh: not null } mesh => mesh.GetActiveMaterial(0),
			MultiMeshInstance3D { Multimesh.Mesh: not null } multi => multi.Multimesh.Mesh.SurfaceGetMaterial(0),
			_ => null,
		};
		return material is ShaderMaterial { Shader.ResourcePath: TreeShaderPath } tree ? tree : null;
	}
}
