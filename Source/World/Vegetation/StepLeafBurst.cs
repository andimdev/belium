using System.Collections.Generic;
using Godot;

namespace Belium.World.Vegetation;

/// <summary>Ajustes de las mini hojas que saltan al pisar hierba.</summary>
public sealed class LeafBurstSettings
{
	public int PoolSize = 64;
	public Vector2 Size = new(0.05f, 0.14f);
	public Vector2 Lifetime = new(0.55f, 0.95f);
	public Vector2 UpSpeed = new(1.4f, 2.6f);
	public Vector2 SideSpeed = new(0.5f, 1.4f);
	public float Gravity = 7.5f;
	public float Drag = 1.6f;
	public Color[] Colors = System.Array.Empty<Color>();
}

/// <summary>
/// Mini hojas de las pisadas: simulación en C# y un único MultiMesh que se sube a la GPU en un solo
/// buffer por fotograma (sin una llamada por instancia).
/// </summary>
public sealed class StepLeafBurst
{
	// TRANSFORM_3D (12 floats) + color (4 floats).
	private const int Stride = 16;

	private struct Leaf
	{
		public Vector3 Pos, Vel, Axis, Size;
		public float Angle, Spin, Age, Life;
		public Color Color;
	}

	private readonly LeafBurstSettings _settings;
	private readonly RandomNumberGenerator _rng;
	private readonly List<Leaf> _leaves = new();
	private readonly MultiMesh _multimesh;
	private readonly float[] _buffer;

	public MultiMeshInstance3D Instance { get; }
	public int ActiveCount => _leaves.Count;

	public StepLeafBurst(LeafBurstSettings settings, RandomNumberGenerator rng)
	{
		_settings = settings;
		_rng = rng;
		_multimesh = new MultiMesh
		{
			TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
			UseColors = true,
			Mesh = BuildLeafMesh(),
		};
		_multimesh.InstanceCount = settings.PoolSize;
		_multimesh.VisibleInstanceCount = 0;
		_buffer = new float[settings.PoolSize * Stride];
		Instance = new MultiMeshInstance3D
		{
			Name = "GrassStepLeaves",
			Multimesh = _multimesh,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			TopLevel = true,
			ExtraCullMargin = 4f,
		};
	}

	public void Spawn(Vector3 position, Vector3 forward, Vector3 side, float boost)
	{
		var s = _settings;
		if (_leaves.Count >= s.PoolSize)
			_leaves.RemoveAt(0);
		var spread = forward * _rng.RandfRange(-0.35f, 0.35f);
		var velocity = (Vector3.Up * _rng.RandfRange(s.UpSpeed.X, s.UpSpeed.Y)
			+ side * _rng.RandfRange(s.SideSpeed.X, s.SideSpeed.Y)
			+ spread) * boost;
		var color = s.Colors.Length > 0 ? s.Colors[(int)(_rng.Randi() % (uint)s.Colors.Length)] : Colors.Green;
		color *= _rng.RandfRange(0.85f, 1.1f);
		color.A = 1f;
		var size = new Vector3(s.Size.X, s.Size.Y, s.Size.X) * _rng.RandfRange(0.75f, 1.25f);
		_leaves.Add(new Leaf
		{
			Pos = position + side * _rng.RandfRange(0.05f, 0.2f) + Vector3.Up * _rng.RandfRange(0.08f, 0.3f),
			Vel = velocity,
			Axis = new Vector3(_rng.RandfRange(-1, 1), _rng.RandfRange(-1, 1), _rng.RandfRange(-1, 1)).Normalized(),
			Angle = _rng.Randf() * Mathf.Tau,
			Spin = _rng.RandfRange(6f, 14f) * (_rng.Randf() < 0.5f ? 1f : -1f),
			Age = 0f,
			Life = _rng.RandfRange(s.Lifetime.X, s.Lifetime.Y),
			Size = size,
			Color = color,
		});
	}

	public void Update(float delta)
	{
		var s = _settings;
		float drag = 1f / (1f + s.Drag * delta);
		int n = 0;
		for (int i = 0; i < _leaves.Count; i++)
		{
			var leaf = _leaves[i];
			leaf.Age += delta;
			if (leaf.Age >= leaf.Life)
				continue;
			leaf.Vel.Y -= s.Gravity * delta;
			leaf.Vel *= drag;
			leaf.Pos += leaf.Vel * delta;
			leaf.Angle += leaf.Spin * delta;
			_leaves[n++] = leaf;
		}
		if (n < _leaves.Count)
			_leaves.RemoveRange(n, _leaves.Count - n);

		for (int k = 0; k < n; k++)
		{
			var leaf = _leaves[k];
			float t = leaf.Age / leaf.Life;
			// Crece rápido al salir y se encoge al final (sin transparencias).
			float sc = Mathf.SmoothStep(0f, 0.12f, t) * (1f - Mathf.SmoothStep(0.7f, 1f, t));
			var basis = new Basis(leaf.Axis, leaf.Angle).Scaled(leaf.Size * Mathf.Max(sc, 0.001f));
			int o = k * Stride;
			WriteTransform(_buffer, o, basis, leaf.Pos);
			_buffer[o + 12] = leaf.Color.R;
			_buffer[o + 13] = leaf.Color.G;
			_buffer[o + 14] = leaf.Color.B;
			_buffer[o + 15] = leaf.Color.A;
		}
		_multimesh.VisibleInstanceCount = n;
		if (n > 0)
			RenderingServer.MultimeshSetBuffer(_multimesh.GetRid(), _buffer);
	}

	/// <summary>Escribe un Transform3D en el formato de buffer de MultiMesh (filas de la base + origen).</summary>
	internal static void WriteTransform(float[] buffer, int o, in Basis b, in Vector3 origin)
	{
		buffer[o + 0] = b.Row0.X; buffer[o + 1] = b.Row0.Y; buffer[o + 2] = b.Row0.Z; buffer[o + 3] = origin.X;
		buffer[o + 4] = b.Row1.X; buffer[o + 5] = b.Row1.Y; buffer[o + 6] = b.Row1.Z; buffer[o + 7] = origin.Y;
		buffer[o + 8] = b.Row2.X; buffer[o + 9] = b.Row2.Y; buffer[o + 10] = b.Row2.Z; buffer[o + 11] = origin.Z;
	}

	private static ArrayMesh BuildLeafMesh()
	{
		// Hoja en forma de rombo alargado con pliegue central, pivote en el centro.
		const float w = 0.5f;
		var verts = new[]
		{
			new Vector3(0, -0.5f, 0), new Vector3(-w, -0.1f, 0.06f), new Vector3(0, 0, -0.04f),
			new Vector3(w, -0.1f, 0.06f), new Vector3(0, 0.5f, 0),
		};
		var cols = new[]
		{
			new Color(0.75f, 0.75f, 0.75f), new Color(0.95f, 0.95f, 0.95f), new Color(1, 1, 1),
			new Color(0.95f, 0.95f, 0.95f), new Color(1.15f, 1.15f, 1.15f),
		};
		var normals = new Vector3[verts.Length];
		for (int i = 0; i < normals.Length; i++)
			normals[i] = Vector3.Back;
		var arrays = new Godot.Collections.Array();
		arrays.Resize((int)Mesh.ArrayType.Max);
		arrays[(int)Mesh.ArrayType.Vertex] = verts;
		arrays[(int)Mesh.ArrayType.Color] = cols;
		arrays[(int)Mesh.ArrayType.Normal] = normals;
		arrays[(int)Mesh.ArrayType.Index] = new[] { 0, 1, 2, 0, 2, 3, 1, 4, 2, 2, 4, 3 };
		var mesh = new ArrayMesh();
		mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
		mesh.SurfaceSetMaterial(0, new StandardMaterial3D
		{
			CullMode = BaseMaterial3D.CullModeEnum.Disabled,
			VertexColorUseAsAlbedo = true,
			Roughness = 0.8f,
		});
		return mesh;
	}
}
