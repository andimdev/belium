using System.Collections.Generic;
using Godot;

namespace Belium.Graphics.Preparation;

/// <summary>
/// Una copia pequeña de cada malla con algún material que aún no haya salido, visible o no: las ventanas encendidas, la nieve, la
/// lluvia o las luciérnagas están escondidas casi siempre, y sin esto se prepararían al aparecer.
/// </summary>
public sealed class MaterialSamples
{
	private const float SampleSize = 0.8f;
	private static readonly StringName MeshList = "mesh_list";
	private static readonly StringName MaterialOverride = "material_override";

	// Lo que se dibuja repetido (MultiMesh, partículas) usa otra versión del mismo shader.
	private readonly HashSet<(ulong Material, bool Repeated)> _seen = new();
	private readonly HashSet<Shader> _shaders = new();
	private readonly List<GeometryInstance3D> _samples = new();
	private readonly QuadMesh _quad = new() { Size = Vector2.One };

	public List<GeometryInstance3D> Samples => _samples;
	public IReadOnlyCollection<Shader> Shaders => _shaders;

	public void Add(Shader shader, bool repeated) => AddMesh(_quad, new ShaderMaterial { Shader = shader }, null, null, repeated);

	/// <param name="lights">Aquí van las luces encendidas.</param>
	public void Collect(Node node, List<Light3D> lights)
	{
		switch (node)
		{
			case Light3D { Visible: true } light:
				lights.Add(light);
				break;
			case MeshInstance3D { Mesh: { } mesh } single:
				AddMesh(mesh, single.MaterialOverride, single.MaterialOverlay, single, repeated: false);
				break;
			case MultiMeshInstance3D { Multimesh.Mesh: { } mesh } many:
				AddMesh(mesh, many.MaterialOverride, many.MaterialOverlay, null, repeated: true);
				break;
			case CpuParticles3D { Mesh: { } mesh } particles:
				AddMesh(mesh, particles.MaterialOverride, null, null, repeated: true);
				break;
			case GpuParticles3D particles:
				for (int i = 0; i < particles.DrawPasses; i++)
					if (particles.GetDrawPassMesh(i) is { } pass)
						AddMesh(pass, particles.MaterialOverride, null, null, repeated: true);
				break;
			default:
				if (node.IsClass("Terrain3D"))
					AddGrass(node);
				break;
		}
		foreach (Node child in node.GetChildren(true))
			Collect(child, lights);
	}

	/// <summary>La hierba de Terrain3D no son nodos: sus materiales están en la lista de mallas.</summary>
	private void AddGrass(Node terrain)
	{
		if (terrain.Get("assets").AsGodotObject() is not Resource assets)
			return;
		foreach (Resource grass in assets.Get(MeshList).AsGodotArray<Resource>())
			if (grass?.Get(MaterialOverride).AsGodotObject() is Material material)
				AddMesh(_quad, material, null, null, repeated: true);
	}

	private void AddMesh(Mesh mesh, Material replaced, Material overlay, MeshInstance3D source, bool repeated)
	{
		int surfaces = mesh.GetSurfaceCount();
		bool isNew = IsNew(overlay, repeated);
		if (replaced != null)
			isNew |= IsNew(replaced, repeated);
		else
			for (int i = 0; i < surfaces; i++)
				isNew |= IsNew(source?.GetActiveMaterial(i) ?? mesh.SurfaceGetMaterial(i), repeated);
		if (!isNew || surfaces == 0)
			return;

		GeometryInstance3D sample;
		if (repeated)
		{
			var one = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, UseCustomData = true, Mesh = mesh };
			one.InstanceCount = 1;
			one.SetInstanceTransform(0, Transform3D.Identity);
			sample = new MultiMeshInstance3D { Multimesh = one };
		}
		else
		{
			var copy = new MeshInstance3D { Mesh = mesh };
			if (source != null)
				for (int i = 0; i < source.GetSurfaceOverrideMaterialCount(); i++)
					copy.SetSurfaceOverrideMaterial(i, source.GetSurfaceOverrideMaterial(i));
			sample = copy;
		}
		sample.MaterialOverride = replaced;
		sample.MaterialOverlay = overlay;
		sample.Scale = Vector3.One * (SampleSize / Mathf.Max(mesh.GetAabb().GetLongestAxisSize(), 0.01f));
		_samples.Add(sample);
	}

	private bool IsNew(Material material, bool repeated)
	{
		bool isNew = false;
		for (; material != null; material = material.NextPass)
		{
			if (material is ShaderMaterial { Shader: { } shader })
				_shaders.Add(shader);
			isNew |= _seen.Add((material.GetInstanceId(), repeated));
		}
		return isNew;
	}
}
