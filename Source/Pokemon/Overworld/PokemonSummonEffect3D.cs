using System;
using System.Collections.Generic;
using Godot;

namespace Belium.Pokemon.Overworld;

/// <summary>
/// Aparición del Pokémon seguidor como al salir de su Poké Ball (estilo anime), en tres tiempos:
/// <list type="number">
/// <item>Rayo rojo fino, quebrado y translúcido desde la espalda del jugador hasta donde aparecerá
/// (Shaders/Pokemon/summon_beam.gdshader). Muy tenue a propósito.</item>
/// <item>Destello blanco con estrella, chispas y un pulso de luz (summon_flash.gdshader + OmniLight3D).</item>
/// <item>El Pokémon crece desde el centro del destello como una silueta de luz blanca con borde rojizo y recupera
/// sus colores (summon_materialize.gdshader como material_overlay de sus mallas).</item>
/// </list>
/// Lo usa <see cref="PokemonFollower3D"/> cada vez que su modelo queda listo. No sabe nada de la partida: recibe el
/// <see cref="PokemonView3D"/>, de dónde sale el rayo y el tamaño del Pokémon.
/// </summary>
public partial class PokemonSummonEffect3D : Node3D
{
	private const string BeamShader = "res://Shaders/Pokemon/summon_beam.gdshader";
	private const string FlashShader = "res://Shaders/Pokemon/summon_flash.gdshader";
	private const string MaterializeShader = "res://Shaders/Pokemon/summon_materialize.gdshader";

	// Línea de tiempo (segundos desde Play).
	private const float BeamGrowEnd = 0.24f;	// la punta del rayo llega al destino
	private const float FlashStart = 0.36f;
	private const float FlashPeak = 0.46f;
	private const float FlashEnd = 0.82f;
	private const float RevealAt = 0.42f;	// el Pokémon empieza a verse (silueta blanca)
	private const float GrowEnd = 0.98f;	// ya tiene su tamaño
	private const float BeamFadeStart = 0.40f;
	private const float BeamFadeEnd = 0.58f;
	private const float EnergyFadeStart = 0.78f;
	private const float EnergyFadeEnd = 1.36f;	// colores originales
	private const float ShadowBackAt = 0.35f;	// energía por debajo de la cual vuelve a hacer sombra
	private const float Total = 1.42f;
	/// <summary>Paso máximo de la línea de tiempo: un tirón (carga, shaders) no se salta el rayo ni el crecimiento.</summary>
	private const float MaxStep = 1f / 30f;

	private const int BeamPoints = 22;
	private const float BeamJitterEvery = 0.045f;
	private const float StartScale = 0.08f;

	/// <summary>Se emite cuando el Pokémon empieza a verse (en el destello).</summary>
	public event Action Revealed;
	/// <summary>Se emite al terminar (el Pokémon ya está normal).</summary>
	public event Action Finished;

	/// <summary>True mientras dura la aparición.</summary>
	public bool IsPlaying { get; private set; }
	/// <summary>True desde el destello: el Pokémon ya debe dibujarse.</summary>
	public bool IsRevealed { get; private set; } = true;
	/// <summary>Segundos de la aparición ya recorridos (pruebas y capturas).</summary>
	public float ElapsedTime => _time;

	private readonly RandomNumberGenerator _rng = new();
	private MeshInstance3D _beamInstance;
	private ImmediateMesh _beamMesh;
	private ShaderMaterial _beamMaterial;
	private MeshInstance3D _flash;
	private ShaderMaterial _flashMaterial;
	private CpuParticles3D _sparks;
	private OmniLight3D _light;
	private ShaderMaterial _materialize;

	private PokemonView3D _view;
	private Vector3 _baseScale = Vector3.One;
	private Vector3 _basePosition;
	private float _centerHeight = 0.5f;
	private float _size = 1f;
	private Func<Vector3> _source;
	private float _time;
	private float _jitterIn;
	private bool _revealSent;
	private readonly List<(GeometryInstance3D Mesh, Material Previous, GeometryInstance3D.ShadowCastingSetting Shadow)> _overlaid = new();
	private bool _shadowsBack;
	private readonly Vector3[] _mainOffsets = new Vector3[BeamPoints];
	private readonly Vector3[] _faintOffsets = new Vector3[BeamPoints];
	private float _flicker = 1f;

	public override void _Ready()
	{
		TopLevel = true;
		_rng.Randomize();
		SetProcess(false);

		_beamMaterial = NewMaterial(BeamShader);
		_beamMesh = new ImmediateMesh();
		_beamInstance = new MeshInstance3D
		{
			Name = "Beam",
			Mesh = _beamMesh,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			TopLevel = true,
			Visible = false,
		};
		AddChild(_beamInstance);

		_flashMaterial = NewMaterial(FlashShader);
		_flash = new MeshInstance3D
		{
			Name = "Flash",
			Mesh = new QuadMesh { Size = Vector2.One },
			MaterialOverride = _flashMaterial,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			TopLevel = true,
			Visible = false,
		};
		AddChild(_flash);

		ShaderMaterial sparkMaterial = NewMaterial(FlashShader);
		sparkMaterial?.SetShaderParameter("rays", 0.0f);
		sparkMaterial?.SetShaderParameter("intensity", 1.6f);
		var fade = new Gradient();
		fade.SetColor(0, new Color(1, 1, 1, 1));
		fade.SetColor(1, new Color(1, 1, 1, 0));
		_sparks = new CpuParticles3D
		{
			Name = "Sparks",
			Emitting = false,
			OneShot = true,
			Amount = 18,
			Lifetime = 0.6,
			Explosiveness = 1f,
			Mesh = new QuadMesh { Size = Vector2.One, Material = sparkMaterial },
			EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere,
			Direction = Vector3.Up,
			Spread = 180f,
			Gravity = new Vector3(0, -1.2f, 0),
			DampingMin = 2.5f,
			DampingMax = 4f,
			ColorRamp = fade,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			TopLevel = true,
		};
		AddChild(_sparks);

		_light = new OmniLight3D
		{
			Name = "FlashLight",
			LightColor = new Color(1f, 0.95f, 0.94f),
			LightEnergy = 0f,
			ShadowEnabled = false,
			TopLevel = true,
			Visible = false,
		};
		AddChild(_light);

		_materialize = NewMaterial(MaterializeShader);
	}

	/// <summary>
	/// Empieza la aparición. <paramref name="view"/> ya debe tener su modelo; se le aplican escala y posición base al
	/// terminar. <paramref name="centerHeight"/>: altura (m, desde los pies) del centro del Pokémon, de donde crece.
	/// <paramref name="size"/>: tamaño aproximado (m) para el destello. <paramref name="source"/>: punto de la espalda
	/// del jugador (se consulta cada fotograma, por si se mueve).
	/// </summary>
	public void Play(PokemonView3D view, Vector3 baseScale, Vector3 basePosition, float centerHeight, float size, Func<Vector3> source)
	{
		Stop();
		_view = view;
		_baseScale = baseScale;
		_basePosition = basePosition;
		_centerHeight = Mathf.Max(centerHeight, 0.1f);
		_size = Mathf.Clamp(size, 0.5f, 3f);
		_source = source;
		_time = 0f;
		_jitterIn = 0f;
		_revealSent = false;
		IsPlaying = true;
		IsRevealed = false;
		ApplyGrowth(StartScale);
		_beamInstance.Visible = true;
		SetProcess(true);
	}

	/// <summary>Termina en el acto: el Pokémon queda normal y no queda nada del efecto.</summary>
	public void Stop()
	{
		if (!IsPlaying)
			return;
		IsPlaying = false;
		IsRevealed = true;
		SetProcess(false);
		RemoveOverlay();
		if (_view != null && IsInstanceValid(_view))
		{
			_view.Scale = _baseScale;
			_view.Position = _basePosition;
		}
		_beamMesh.ClearSurfaces();
		_beamInstance.Visible = false;
		_flash.Visible = false;
		_light.Visible = false;
		_light.LightEnergy = 0f;
	}

	public override void _ExitTree() => Stop();

	public override void _Process(double delta)
	{
		if (_view == null || !IsInstanceValid(_view))
		{
			Stop();
			return;
		}
		float dt = Mathf.Min((float)delta, MaxStep);
		_time += dt;
		Vector3 target = _view.GetParent<Node3D>()?.GlobalPosition ?? _view.GlobalPosition;
		Vector3 center = target + Vector3.Up * (_basePosition.Y + _centerHeight);

		UpdateBeam(dt, center);
		UpdateFlash(center);
		UpdateModel();

		if (_time >= Total)
		{
			Stop();
			Finished?.Invoke();
		}
	}

	// ---------------------------------------------------------------- rayo

	private void UpdateBeam(float dt, Vector3 end)
	{
		float fade = 1f - Smooth(BeamFadeStart, BeamFadeEnd, _time);
		if (fade <= 0.01f || _source == null)
		{
			_beamMesh.ClearSurfaces();
			_beamInstance.Visible = false;
			return;
		}
		_jitterIn -= dt;
		if (_jitterIn <= 0f)
		{
			_jitterIn = BeamJitterEvery;
			Jitter(_mainOffsets, 0.07f);
			Jitter(_faintOffsets, 0.11f);
			_flicker = _rng.RandfRange(0.7f, 1f);
		}
		Vector3 start = _source();
		float head = EaseOutCubic(Mathf.Clamp(_time / BeamGrowEnd, 0f, 1f));
		Camera3D camera = GetViewport()?.GetCamera3D();
		Vector3 eye = camera?.GlobalPosition ?? start + Vector3.Back * 5f;

		_beamMesh.ClearSurfaces();
		if (head <= 0.02f)
			return;
		_beamMesh.SurfaceBegin(Mesh.PrimitiveType.Triangles, _beamMaterial);
		DrawStrand(start, end, head, _mainOffsets, 0.036f * Mathf.Sqrt(_size), fade * _flicker, eye);
		DrawStrand(start, end, head, _faintOffsets, 0.022f * Mathf.Sqrt(_size), 0.45f * fade * _flicker, eye);
		_beamMesh.SurfaceEnd();
		_beamInstance.Visible = true;
	}

	/// <summary>Quiebres al azar perpendiculares al rayo (más fuertes en el medio, nulos en los extremos).</summary>
	private void Jitter(Vector3[] offsets, float amplitude)
	{
		for (int i = 0; i < offsets.Length; i++)
		{
			float t = i / (float)(offsets.Length - 1);
			float envelope = Mathf.Sin(t * Mathf.Pi);
			offsets[i] = new Vector3(_rng.RandfRange(-1f, 1f), _rng.RandfRange(-1f, 1f), _rng.RandfRange(-1f, 1f))
				* amplitude * envelope;
		}
	}

	private void DrawStrand(Vector3 start, Vector3 end, float head, Vector3[] offsets, float width, float alpha, Vector3 eye)
	{
		if (head <= 0.01f || alpha <= 0.001f)
			return;
		// Arco suave hacia arriba (como la trayectoria del rayo de la Poké Ball) más los quiebres.
		float distance = start.DistanceTo(end);
		Vector3 control = (start + end) * 0.5f + Vector3.Up * (0.18f + distance * 0.12f);
		int count = Mathf.Max(2, Mathf.CeilToInt(BeamPoints * head));
		var points = new Vector3[count];
		for (int i = 0; i < count; i++)
		{
			float t = head * i / (count - 1);
			Vector3 a = start.Lerp(control, t);
			Vector3 b = control.Lerp(end, t);
			int k = Mathf.Clamp(Mathf.RoundToInt(t * (BeamPoints - 1)), 0, BeamPoints - 1);
			points[i] = a.Lerp(b, t) + offsets[k];
		}
		// Lado de la cinta en cada punto (con la tangente de sus vecinos, para que los quiebres no dejen huecos).
		var sides = new Vector3[count];
		for (int i = 0; i < count; i++)
			sides[i] = Side(points[Mathf.Max(i - 1, 0)], points[Mathf.Min(i + 1, count - 1)], points[i], eye) * width;
		for (int i = 0; i < count - 1; i++)
		{
			Vector3 p0 = points[i];
			Vector3 p1 = points[i + 1];
			float t0 = head * i / (count - 1);
			float t1 = head * (i + 1) / (count - 1);
			Vector3 side0 = sides[i];
			Vector3 side1 = sides[i + 1];
			Color c0 = new(1, 1, 1, alpha * Taper(t0, head));
			Color c1 = new(1, 1, 1, alpha * Taper(t1, head));
			Vertex(p0 - side0, t0, 0f, c0);
			Vertex(p0 + side0, t0, 1f, c0);
			Vertex(p1 + side1, t1, 1f, c1);
			Vertex(p0 - side0, t0, 0f, c0);
			Vertex(p1 + side1, t1, 1f, c1);
			Vertex(p1 - side1, t1, 0f, c1);
		}
	}

	private static Vector3 Side(Vector3 a, Vector3 b, Vector3 at, Vector3 eye)
	{
		Vector3 tangent = (b - a).Normalized();
		Vector3 toEye = (eye - at).Normalized();
		Vector3 side = tangent.Cross(toEye);
		return side.LengthSquared() > 1e-6f ? side.Normalized() : Vector3.Up;
	}

	/// <summary>Opacidad a lo largo: nace fina en la espalda y se afina en la punta.</summary>
	private static float Taper(float t, float head) =>
		Mathf.SmoothStep(0f, 0.12f, t) * (1f - Mathf.SmoothStep(head - 0.1f, head, t) * 0.6f);

	private void Vertex(Vector3 p, float u, float v, Color color)
	{
		_beamMesh.SurfaceSetColor(color);
		_beamMesh.SurfaceSetUV(new Vector2(u, v));
		_beamMesh.SurfaceAddVertex(p);
	}

	// ---------------------------------------------------------------- destello

	private void UpdateFlash(Vector3 center)
	{
		if (_time < FlashStart || _time > FlashEnd)
		{
			_flash.Visible = false;
			_light.Visible = false;
			return;
		}
		if (!_flash.Visible)
		{
			_sparks.GlobalPosition = center;
			_sparks.EmissionSphereRadius = 0.15f * _size;
			_sparks.InitialVelocityMin = 1.0f * Mathf.Sqrt(_size);
			_sparks.InitialVelocityMax = 2.2f * Mathf.Sqrt(_size);
			_sparks.ScaleAmountMin = 0.05f * Mathf.Sqrt(_size);
			_sparks.ScaleAmountMax = 0.09f * Mathf.Sqrt(_size);
			_sparks.Restart();
		}
		// Sube muy rápido y se apaga más despacio.
		float rise = Smooth(FlashStart, FlashPeak, _time);
		float fall = 1f - Smooth(FlashPeak, FlashEnd, _time);
		float k = rise * fall;
		_flash.Visible = true;
		_flash.GlobalPosition = center;
		float scale = _size * (0.9f + 1.4f * rise) * (0.85f + 0.15f * fall);
		_flash.Scale = Vector3.One * scale;
		_flashMaterial?.SetShaderParameter("intensity", 1.6f * k);
		_flashMaterial?.SetShaderParameter("rays_rotation", _time * 1.4f);

		_light.Visible = true;
		_light.GlobalPosition = center;
		_light.OmniRange = 2f + _size * 1.5f;
		_light.LightEnergy = 2.2f * k;
	}

	// ---------------------------------------------------------------- Pokémon

	private void UpdateModel()
	{
		if (_time < RevealAt)
			return;
		if (!_revealSent)
		{
			_revealSent = true;
			IsRevealed = true;
			ApplyOverlay();
			Revealed?.Invoke();
		}
		// Crece desde el destello con un pequeño rebote al final.
		float g = Mathf.Clamp((_time - RevealAt) / (GrowEnd - RevealAt), 0f, 1f);
		ApplyGrowth(Mathf.Lerp(StartScale, 1f, EaseOutBack(g)));
		float energy = 1f - Smooth(EnergyFadeStart, EnergyFadeEnd, _time);
		_materialize?.SetShaderParameter("energy", energy);
		// La silueta de luz no hace sombra; la recupera cuando vuelve a ser el Pokémon.
		if (!_shadowsBack && energy < ShadowBackAt)
			RestoreShadows();
	}

	private void RestoreShadows()
	{
		_shadowsBack = true;
		foreach ((GeometryInstance3D mesh, Material _, GeometryInstance3D.ShadowCastingSetting shadow) in _overlaid)
		{
			if (IsInstanceValid(mesh))
				mesh.CastShadow = shadow;
		}
	}

	/// <summary>Escala alrededor del centro del Pokémon (no de los pies), para que salga del destello.</summary>
	private void ApplyGrowth(float k)
	{
		if (_view == null || !IsInstanceValid(_view))
			return;
		_view.Scale = _baseScale * k;
		_view.Position = _basePosition + Vector3.Up * (_centerHeight * (1f - k));
	}

	private void ApplyOverlay()
	{
		RemoveOverlay();
		if (_materialize == null || _view?.Model == null)
			return;
		_materialize.SetShaderParameter("energy", 1f);
		foreach (Node node in _view.Model.FindChildren("*", "GeometryInstance3D", true, false))
		{
			if (node is GeometryInstance3D mesh)
			{
				_overlaid.Add((mesh, mesh.MaterialOverlay, mesh.CastShadow));
				mesh.MaterialOverlay = _materialize;
				mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
			}
		}
	}

	private void RemoveOverlay()
	{
		foreach ((GeometryInstance3D mesh, Material previous, GeometryInstance3D.ShadowCastingSetting shadow) in _overlaid)
		{
			if (!IsInstanceValid(mesh))
				continue;
			mesh.MaterialOverlay = previous;
			mesh.CastShadow = shadow;
		}
		_overlaid.Clear();
		_shadowsBack = false;
	}

	// ---------------------------------------------------------------- utilidades

	private static ShaderMaterial NewMaterial(string path)
	{
		var shader = ResourceLoader.Exists(path) ? ResourceLoader.Load<Shader>(path) : null;
		if (shader == null)
		{
			GD.PushWarning($"PokemonSummonEffect3D: falta {path}.");
			return null;
		}
		return new ShaderMaterial { Shader = shader };
	}

	private static float Smooth(float from, float to, float t) => Mathf.SmoothStep(from, to, t);

	private static float EaseOutCubic(float t)
	{
		float u = 1f - t;
		return 1f - u * u * u;
	}

	private static float EaseOutBack(float t)
	{
		const float c1 = 1.25f;
		const float c3 = c1 + 1f;
		float u = t - 1f;
		return 1f + c3 * u * u * u + c1 * u * u;
	}
}
