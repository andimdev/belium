using Godot;

namespace Belium.World.Fauna.Fireflies;

/// <summary>
/// Dibuja todas las luciérnagas en un MultiMesh (un draw call) con Shaders/fireflies.gdshader.
/// INSTANCE_CUSTOM: r = brillo, g = semilla, b = tamaño, a = calidez. Se sube un solo buffer por fotograma.
/// </summary>
public sealed class FireflySpriteRenderer
{
	private const int Stride = 16; // TRANSFORM_3D (12) + custom data (4)
	private static readonly StringName ParamGlowColor = "glow_color";
	private static readonly StringName ParamEnergy = "energy";

	private readonly MultiMesh _multimesh;
	private readonly float[] _buffer;
	private int _count;

	public MultiMeshInstance3D Instance { get; }
	public ShaderMaterial Material { get; }

	public FireflySpriteRenderer(Shader shader, int capacity, Color glowColor, float energy)
	{
		Material = new ShaderMaterial
		{
			Shader = shader,
			// Después del multiplicado de CloudShadows (90) y antes de la niebla de Sky3D (100).
			RenderPriority = 95,
		};
		SetGlowColor(glowColor);
		SetEnergy(energy);

		_multimesh = new MultiMesh
		{
			TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
			UseCustomData = true,
			Mesh = new QuadMesh { Size = Vector2.One },
		};
		_multimesh.InstanceCount = capacity;
		_multimesh.VisibleInstanceCount = 0;
		_buffer = new float[Mathf.Max(capacity, 1) * Stride];

		Instance = new MultiMeshInstance3D
		{
			Name = "_FirefliesSprites",
			Multimesh = _multimesh,
			MaterialOverride = Material,
			TopLevel = true,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			GIMode = GeometryInstance3D.GIModeEnum.Disabled,
			CustomAabb = new Aabb(new Vector3(-1e5f, -1e5f, -1e5f), new Vector3(2e5f, 2e5f, 2e5f)),
		};
	}

	public void SetGlowColor(Color c) => Material.SetShaderParameter(ParamGlowColor, c);
	public void SetEnergy(float e) => Material.SetShaderParameter(ParamEnergy, e);

	public void Begin() => _count = 0;

	public void Add(Vector3 position, float brightness, float seed, float size, float warmth)
	{
		int o = _count * Stride;
		_buffer[o + 0] = 1f; _buffer[o + 1] = 0f; _buffer[o + 2] = 0f; _buffer[o + 3] = position.X;
		_buffer[o + 4] = 0f; _buffer[o + 5] = 1f; _buffer[o + 6] = 0f; _buffer[o + 7] = position.Y;
		_buffer[o + 8] = 0f; _buffer[o + 9] = 0f; _buffer[o + 10] = 1f; _buffer[o + 11] = position.Z;
		_buffer[o + 12] = brightness;
		_buffer[o + 13] = seed;
		_buffer[o + 14] = size;
		_buffer[o + 15] = warmth;
		_count++;
	}

	public void End()
	{
		_multimesh.VisibleInstanceCount = _count;
		if (_count > 0)
			RenderingServer.MultimeshSetBuffer(_multimesh.GetRid(), _buffer);
	}
}
