using System;
using System.Collections.Generic;
using Godot;

namespace Belium.Pokemon.Overworld;

/// <summary>
/// Brillo de Pokémon shiny al aparecer, al estilo de Escarlata/Púrpura: un destello suave en el centro y tres oleadas de
/// estrellas de cuatro puntas de varios tamaños (grandes, medianas y pequeñas) que aparecen alrededor del cuerpo, giran
/// un poco, titilan y se apagan, más un polvo de chispitas que sube. Blancas con tonos celeste y dorado.
/// Lo dispara <see cref="PokemonSummonEffect3D"/> cuando su <see cref="PokemonSummonEffect3D.Shiny"/> es true; no sabe
/// nada de la partida: recibe el centro del Pokémon (se consulta cada fotograma) y su tamaño.
/// Shader: Shaders/Pokemon/shiny_sparkle.gdshader (un material para todas; brillo, giro y color por instancia).
/// </summary>
public partial class PokemonShinySparkle3D : Node3D
{
	private const string SparkleShader = "res://Shaders/Pokemon/shiny_sparkle.gdshader";

	/// <summary>Duración total (s).</summary>
	public const float Total = 1.7f;
	private const float GlowEnd = 0.55f;
	private const float MaxStep = 1f / 30f;

	// Oleadas: inicio (s), cantidad, tamaño relativo (× tamaño del Pokémon), vida (s).
	private static readonly (float Start, int Count, float Size, float Life)[] Waves =
	{
		(0.00f, 4, 0.50f, 0.70f),
		(0.18f, 6, 0.32f, 0.62f),
		(0.40f, 7, 0.20f, 0.55f),
		(0.70f, 5, 0.26f, 0.60f),
	};

	private static readonly Color[] Tints =
	{
		new(0.80f, 0.92f, 1.00f),	// celeste
		new(1.00f, 0.94f, 0.72f),	// dorado
		new(0.92f, 0.96f, 1.00f),	// casi blanco
		new(0.86f, 0.84f, 1.00f),	// lila muy suave
	};

	/// <summary>True mientras dura el brillo.</summary>
	public bool IsPlaying { get; private set; }
	/// <summary>Segundos recorridos (pruebas y capturas).</summary>
	public float ElapsedTime => _time;
	/// <summary>Estrellas visibles ahora (pruebas).</summary>
	public int VisibleStars { get; private set; }

	private sealed class Star
	{
		public MeshInstance3D Mesh;
		public float Start;
		public float Life;
		public float Size;
		public float Spin;
		public float Rotation;
		public float Phase;
		public Vector3 Offset;	// desde el centro del Pokémon
		public Vector3 Drift;	// m/s
	}

	private readonly RandomNumberGenerator _rng = new();
	private readonly List<Star> _stars = new();
	private ShaderMaterial _material;
	private MeshInstance3D _glow;
	private CpuParticles3D _dust;
	private Func<Vector3> _center;
	private float _size = 1f;
	private float _height = 1f;
	private float _time;

	public override void _Ready()
	{
		TopLevel = true;
		_rng.Randomize();
		SetProcess(false);
		var shader = ResourceLoader.Exists(SparkleShader) ? ResourceLoader.Load<Shader>(SparkleShader) : null;
		if (shader == null)
			GD.PushWarning($"PokemonShinySparkle3D: falta {SparkleShader}.");
		else
			_material = new ShaderMaterial { Shader = shader };

		int count = 0;
		foreach (var wave in Waves)
			count += wave.Count;
		for (int i = 0; i < count; i++)
			_stars.Add(new Star { Mesh = NewQuad($"Star{i}") });

		_glow = NewQuad("Glow");
		_glow.SetInstanceShaderParameter("diagonal", 0.0f);
		_glow.SetInstanceShaderParameter("tint", new Color(0.85f, 0.93f, 1f));

		var fade = new Gradient
		{
			Offsets = new[] { 0f, 0.2f, 1f },
			Colors = new[] { new Color(1, 1, 1, 0), new Color(1, 1, 1, 1), new Color(1, 1, 1, 0) },
		};
		_dust = new CpuParticles3D
		{
			Name = "Dust",
			Emitting = false,
			OneShot = true,
			Amount = 28,
			Lifetime = 1.1,
			Explosiveness = 0.55f,
			Mesh = new QuadMesh { Size = Vector2.One, Material = _material },
			EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere,
			Direction = Vector3.Up,
			Spread = 50f,
			Gravity = new Vector3(0, 0.25f, 0),
			DampingMin = 0.6f,
			DampingMax = 1.2f,
			ColorRamp = fade,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			TopLevel = true,
		};
		_dust.SetInstanceShaderParameter("intensity", 1.3f);
		_dust.SetInstanceShaderParameter("diagonal", 0.0f);
		_dust.SetInstanceShaderParameter("tint", new Color(0.9f, 0.95f, 1f));
		AddChild(_dust);
	}

	private MeshInstance3D NewQuad(string name)
	{
		var mesh = new MeshInstance3D
		{
			Name = name,
			Mesh = new QuadMesh { Size = Vector2.One },
			MaterialOverride = _material,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			TopLevel = true,
			Visible = false,
		};
		AddChild(mesh);
		return mesh;
	}

	/// <summary>
	/// Empieza el brillo. <paramref name="center"/>: centro del Pokémon (se consulta cada fotograma, por si camina).
	/// <paramref name="size"/>: tamaño aproximado (m) del Pokémon; <paramref name="height"/>: su altura (m), para
	/// repartir las estrellas por todo el cuerpo.
	/// </summary>
	public void Play(Func<Vector3> center, float size, float height)
	{
		Stop();
		if (_material == null || center == null)
			return;
		_center = center;
		_size = Mathf.Clamp(size, 0.5f, 3f);
		_height = Mathf.Clamp(height, 0.3f, 4f);
		_time = 0f;
		int k = 0;
		foreach ((float start, int count, float rel, float life) in Waves)
		{
			// Repartidas por ángulo (con algo de azar) para que no se amontonen en un lado.
			float baseAngle = _rng.RandfRange(0f, Mathf.Tau);
			for (int i = 0; i < count; i++, k++)
			{
				Star star = _stars[k];
				float angle = baseAngle + Mathf.Tau * i / count + _rng.RandfRange(-0.35f, 0.35f);
				float radius = _size * _rng.RandfRange(0.32f, 0.6f);
				float y = _height * _rng.RandfRange(-0.42f, 0.5f);
				star.Offset = new Vector3(Mathf.Cos(angle) * radius, y, Mathf.Sin(angle) * radius);
				Vector3 outward = new Vector3(star.Offset.X, 0f, star.Offset.Z).Normalized();
				star.Drift = outward * _rng.RandfRange(0.05f, 0.15f) * _size + Vector3.Up * _rng.RandfRange(0.08f, 0.22f) * _size;
				star.Start = start + _rng.RandfRange(0f, 0.08f);
				star.Life = life * _rng.RandfRange(0.85f, 1.15f);
				star.Size = rel * _size * _rng.RandfRange(0.8f, 1.2f);
				star.Spin = _rng.RandfRange(-1.2f, 1.2f);
				star.Rotation = _rng.RandfRange(-0.25f, 0.25f);
				star.Phase = _rng.RandfRange(0f, Mathf.Tau);
				star.Mesh.SetInstanceShaderParameter("tint", Tints[_rng.RandiRange(0, Tints.Length - 1)]);
				// Las grandes con puntas diagonales; las pequeñas, solo cuatro puntas.
				star.Mesh.SetInstanceShaderParameter("diagonal", rel >= 0.3f ? 0.45f : 0.2f);
				star.Mesh.SetInstanceShaderParameter("intensity", 0f);
				star.Mesh.Visible = false;
			}
		}
		Vector3 c = _center();
		_dust.GlobalPosition = c;
		_dust.EmissionSphereRadius = 0.45f * _size;
		_dust.InitialVelocityMin = 0.2f * _size;
		_dust.InitialVelocityMax = 0.6f * _size;
		_dust.ScaleAmountMin = 0.05f * _size;
		_dust.ScaleAmountMax = 0.11f * _size;
		_dust.Restart();
		IsPlaying = true;
		SetProcess(true);
		Update(0f);
	}

	/// <summary>Corta el brillo en el acto.</summary>
	public void Stop()
	{
		IsPlaying = false;
		SetProcess(false);
		VisibleStars = 0;
		foreach (Star star in _stars)
			star.Mesh.Visible = false;
		if (_glow != null)
			_glow.Visible = false;
		if (_dust != null)
			_dust.Emitting = false;
	}

	public override void _ExitTree() => Stop();

	public override void _Process(double delta)
	{
		Update(Mathf.Min((float)delta, MaxStep));
		if (_time >= Total)
			Stop();
	}

	private void Update(float dt)
	{
		_time += dt;
		Vector3 center = _center?.Invoke() ?? GlobalPosition;
		_dust.GlobalPosition = center;

		// Destello suave del centro: sube rápido y se apaga.
		float glow = Mathf.SmoothStep(0f, 0.12f, _time) * (1f - Mathf.SmoothStep(0.12f, GlowEnd, _time));
		_glow.Visible = glow > 0.01f;
		if (_glow.Visible)
		{
			_glow.GlobalPosition = center;
			_glow.Scale = Vector3.One * _size * (1.1f + 0.5f * Mathf.SmoothStep(0f, GlowEnd, _time));
			_glow.SetInstanceShaderParameter("intensity", 0.55f * glow);
			_glow.SetInstanceShaderParameter("rotation", _time * 0.6f);
		}

		int visible = 0;
		foreach (Star star in _stars)
		{
			float t = (_time - star.Start) / star.Life;
			if (t <= 0f || t >= 1f)
			{
				star.Mesh.Visible = false;
				continue;
			}
			// Aparece de golpe con un rebote, se mantiene y se apaga encogiéndose; titila mientras tanto.
			float rise = Mathf.Clamp(t / 0.22f, 0f, 1f);
			float fall = Mathf.SmoothStep(0.55f, 1f, t);
			float local = _time - star.Start;
			float twinkle = 0.82f + 0.18f * Mathf.Sin(local * 34f + star.Phase);
			float intensity = EaseOutCubic(rise) * (1f - fall) * twinkle * 1.5f;
			float scale = star.Size * (0.25f + 0.75f * EaseOutBack(rise)) * (1f - 0.55f * fall);
			star.Mesh.Visible = true;
			star.Mesh.GlobalPosition = center + star.Offset + star.Drift * local;
			star.Mesh.Scale = Vector3.One * Mathf.Max(scale, 0.001f);
			star.Mesh.SetInstanceShaderParameter("intensity", intensity);
			star.Mesh.SetInstanceShaderParameter("rotation", star.Rotation + star.Spin * local);
			visible++;
		}
		VisibleStars = visible;
	}

	private static float EaseOutCubic(float t)
	{
		float u = 1f - t;
		return 1f - u * u * u;
	}

	private static float EaseOutBack(float t)
	{
		const float c1 = 1.7f;
		const float c3 = c1 + 1f;
		float u = t - 1f;
		return 1f + c3 * u * u * u + c1 * u * u;
	}
}
