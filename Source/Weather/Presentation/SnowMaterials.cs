using System.Collections.Generic;
using Godot;

namespace Belium.Weather.Presentation;

/// <summary>
/// Cantidad de nieve en las capas «Snow» de una zona.
/// <list type="bullet">
/// <item><b>Árboles:</b> su propia capa, con su material de siempre (<c>tree_wind.gdshader</c>, que además la balancea con las
/// ramas). Solo engorda un poco al empezar el invierno y se ve entera en cualquier zona (Andi, 2026-12-27).</item>
/// <item><b>Casas:</b> un material gradual (<c>Shaders/Weather/snow_layer.gdshader</c>): con poca cantidad solo quedan manchas de
/// escarcha en lo que mira hacia arriba. Hay uno por cada original, no por nodo.</item>
/// </list>
/// </summary>
public sealed class SnowMaterials
{
	private const string LayerShaderPath = "res://Shaders/Weather/snow_layer.gdshader";
	private const string TreeShaderPath = "res://Shaders/tree_wind.gdshader";
	/// <summary>Parte del primer día de invierno en que la nieve de los árboles termina de crecer.</summary>
	private const float TreesCoveredAt = 0.2f;
	/// <summary>Con menos, la capa asoma entre las ramas a retazos y parece una textura rota.</summary>
	private const float SmallestGrowth = 0.6f;
	private static readonly StringName PAmount = "amount";
	private static readonly StringName PColor = "snow_color";
	private static readonly StringName PTexture = "snow_texture";
	private static readonly StringName PUseTexture = "use_texture";
	private static readonly StringName PGrowth = "snow_growth";

	private readonly Dictionary<Material, ShaderMaterial> _materials = new();
	private readonly HashSet<ShaderMaterial> _trees = new();
	private readonly ShaderMaterial _plain;

	public SnowMaterials(IEnumerable<GeometryInstance3D> layers)
	{
		var shader = GD.Load<Shader>(LayerShaderPath);
		_plain = new ShaderMaterial { Shader = shader };
		foreach (GeometryInstance3D layer in layers)
		{
			Material original = layer.MaterialOverride ?? SurfaceMaterial(layer);
			if (original is ShaderMaterial { Shader.ResourcePath: TreeShaderPath } tree)
				_trees.Add(tree);
			else
				layer.MaterialOverride = MaterialFor(original, shader);
		}
	}

	/// <param name="fraction">Parte de la nieve de la zona que ya está puesta, de 0 a 1.</param>
	/// <param name="full">Nieve máxima de la zona, de 0 a 1.</param>
	public void SetAmount(float fraction, float full)
	{
		float growth = Mathf.Lerp(SmallestGrowth, 1f, Mathf.SmoothStep(0f, TreesCoveredAt, fraction));
		foreach (ShaderMaterial tree in _trees)
			tree.SetShaderParameter(PGrowth, growth);
		_plain.SetShaderParameter(PAmount, fraction * full);
		foreach (ShaderMaterial material in _materials.Values)
			material.SetShaderParameter(PAmount, fraction * full);
	}

	private ShaderMaterial MaterialFor(Material original, Shader shader)
	{
		if (original is not BaseMaterial3D source)
			return _plain;
		if (_materials.TryGetValue(original, out ShaderMaterial known))
			return known;
		var material = new ShaderMaterial { Shader = shader };
		material.SetShaderParameter(PColor, source.AlbedoColor);
		material.SetShaderParameter(PTexture, source.AlbedoTexture);
		material.SetShaderParameter(PUseTexture, source.AlbedoTexture != null);
		_materials[original] = material;
		return material;
	}

	private static Material SurfaceMaterial(GeometryInstance3D layer) => layer switch
	{
		MeshInstance3D { Mesh: not null } mesh => mesh.GetActiveMaterial(0),
		MultiMeshInstance3D { Multimesh.Mesh: not null } multi => multi.Multimesh.Mesh.SurfaceGetMaterial(0),
		_ => null,
	};
}
