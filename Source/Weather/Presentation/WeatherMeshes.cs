using Godot;

namespace Belium.Weather.Presentation;

/// <summary>Piezas comunes de las mallas del clima: no proyectan sombra ni se descartan por la cámara.</summary>
internal static class WeatherMeshes
{
	private static readonly Aabb Everywhere = new(Vector3.One * -1e4f, Vector3.One * 2e4f);

	public static ShaderMaterial Material(string shaderPath, int renderPriority) => new()
	{
		Shader = GD.Load<Shader>(shaderPath),
		RenderPriority = renderPriority,
	};

	public static MultiMeshInstance3D Instances(string name, int count, bool customData, Material material)
	{
		var multimesh = new MultiMesh
		{
			TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
			UseCustomData = customData,
			Mesh = new QuadMesh { Size = Vector2.One },
			InstanceCount = count,
			VisibleInstanceCount = 0,
		};
		var node = new MultiMeshInstance3D { Name = name, Multimesh = multimesh };
		Configure(node, material);
		return node;
	}

	/// <summary>Rectángulo que cubre la pantalla (el shader lo coloca en vertex).</summary>
	public static MeshInstance3D FullScreen(string name, Material material)
	{
		var node = new MeshInstance3D { Name = name, Mesh = new QuadMesh { Size = new Vector2(2f, 2f) } };
		Configure(node, material);
		return node;
	}

	private static void Configure(GeometryInstance3D node, Material material)
	{
		node.MaterialOverride = material;
		node.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
		node.GIMode = GeometryInstance3D.GIModeEnum.Disabled;
		node.CustomAabb = Everywhere;
		node.TopLevel = true;
	}
}
