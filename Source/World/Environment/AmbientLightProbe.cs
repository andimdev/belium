using System.Collections.Generic;
using Belium.Graphics;
using Godot;

namespace Belium.World.Environment;

/// <summary>
/// Mide la luz ambiente de un <see cref="Godot.Environment"/>: el color fijo o la que sale del cielo (Sky3D), que un shader
/// no puede leer. Solo lee: no cambia el entorno. Hay una por entorno y la comparten todos los que preguntan.
/// El cielo del mapa sale de una tabla por altura del sol (<see cref="SkyAmbientTable"/>): no toca la GPU. Un cielo sin tabla se lee de la GPU, que para el fotograma (0,7 a 12 ms),
/// solo cuando el sol se ha movido <see cref="SunStepDegrees"/> o cambia el ambiente.
/// </summary>
public sealed class AmbientLightProbe
{
	private const float SunStepDegrees = 1.25f;
	private const float AmbientStep = 0.04f;
	private const double CheckInterval = 0.5;
	private const double MinInterval = 2.0;	// entre dos mediciones, aunque el reloj corra muy deprisa
	/// <summary>Un cuerpo visto desde arriba recibe más cielo que suelo.</summary>
	private const float SkyShare = 0.65f;
	private static readonly Vector2I PanoramaSize = new(16, 8);
	private static readonly Dictionary<ulong, AmbientLightProbe> Probes = new();

	private readonly Godot.Environment _environment;
	private readonly List<DirectionalLight3D> _suns = new();
	private readonly List<Vector3> _sunDirections = new();
	private readonly SkyAmbientTable _table;	// null si el cielo de este mapa no tiene tabla
	private Color _ambientColor;
	private float _skyShare;
	private double _nextCheck;
	private double _nextMeasure;
	private bool _pending = true;
	private bool _jumped;

	private AmbientLightProbe(Godot.Environment environment)
	{
		_environment = environment;
		_table = SkyAmbientTable.Load(environment, RenderingServer.GetCurrentRenderingMethod());
	}

	/// <summary>Última luz ambiente medida (lineal, puede pasar de 1). Negro = todavía no se sabe.</summary>
	public Vector3 Ambient { get; private set; }

	/// <summary>El entorno usa el tonemap ACES, que apaga los colores vivos más que los demás.</summary>
	public bool UsesAces => _environment.TonemapMode == Godot.Environment.ToneMapper.Aces;

	/// <summary>Veces que se ha leído el cielo (pruebas).</summary>
	public int MeasureCount { get; private set; }

	/// <summary>La sonda del entorno que ilumina a <paramref name="node"/>, o null si no tiene.</summary>
	public static AmbientLightProbe For(Node3D node)
	{
		World3D world = node.GetWorld3D();
		Godot.Environment environment = world?.Environment ?? world?.FallbackEnvironment;
		if (environment == null)
			return null;
		if (!Probes.TryGetValue(environment.GetInstanceId(), out AmbientLightProbe probe))
		{
			foreach (ulong id in new List<ulong>(Probes.Keys))
				if (!GodotObject.IsInstanceValid(Probes[id]._environment))
					Probes.Remove(id);
			Probes[environment.GetInstanceId()] = probe = new AmbientLightProbe(environment);
		}
		return probe;
	}

	/// <summary>Lo que más ha tardado una llamada a <see cref="Update"/>, en ms (pruebas).</summary>
	public double SlowestMs { get; private set; }

	/// <summary>Llamar cada fotograma quien la use; da igual cuántos lo hagan.</summary>
	public void Update(SceneTree tree)
	{
		ulong start = Time.GetTicksUsec();
		Refresh(tree);
		SlowestMs = Mathf.Max(SlowestMs, (Time.GetTicksUsec() - start) / 1000.0);
	}

	public void ResetSlowest() => SlowestMs = 0.0;

	private void Refresh(SceneTree tree)
	{
		double now = Time.GetTicksMsec() / 1000.0;
		if (now < _nextCheck)
			return;
		_nextCheck = now + CheckInterval;
		if (!UsesSky())
		{
			Ambient = AmbientColor();
			return;
		}
		bool changed = Changed(tree);
		if (_table != null && Sun() is { } sun)
		{
			Ambient = FromTable(sun.GlobalBasis.Z.Y);
			return;
		}
		if (changed)
			_pending = true;
		if (!_pending || now < _nextMeasure)
			return;
		// Tras un salto del reloj el cielo tarda unos fotogramas en redibujarse: se confirma con otra medida.
		bool jumped = _sunDirections.Count == 0 || _jumped;
		_jumped = false;
		Remember();
		bool measured = Measure();
		_pending = !measured || jumped;
		if (measured)
			_nextMeasure = now + MinInterval;
	}

	private bool UsesSky() => _environment.AmbientLightSource switch
	{
		Godot.Environment.AmbientSource.Sky => true,
		Godot.Environment.AmbientSource.Bg => _environment.BackgroundMode == Godot.Environment.BGMode.Sky,
		_ => false,
	};

	private Vector3 AmbientColor()
	{
		if (_environment.AmbientLightSource != Godot.Environment.AmbientSource.Color)
			return Vector3.Zero;
		Color c = _environment.AmbientLightColor.SrgbToLinear() * _environment.AmbientLightEnergy;
		return new Vector3(c.R, c.G, c.B);
	}

	private DirectionalLight3D Sun() => _suns.Find(s => s.Name.ToString().Contains("Sun"));

	/// <summary>La misma mezcla que hace Godot: color fijo y cielo según <c>ambient_light_sky_contribution</c>.</summary>
	private Vector3 FromTable(float sunHeight)
	{
		Vector3 sky = _table.At(sunHeight) * _environment.BackgroundEnergyMultiplier;
		Color c = _environment.AmbientLightColor.SrgbToLinear() * _environment.AmbientLightEnergy;
		return new Vector3(c.R, c.G, c.B).Lerp(sky, _environment.AmbientLightSkyContribution);
	}

	private bool Changed(SceneTree tree)
	{
		if (_suns.Count == 0 || !_suns.TrueForAll(s => GodotObject.IsInstanceValid(s) && s.IsInsideTree()))
		{
			_suns.Clear();
			foreach (Node node in tree.Root.FindChildren("*", nameof(DirectionalLight3D), true, false))
				if (node is DirectionalLight3D sun && (sun.GetWorld3D()?.Environment == _environment))
					_suns.Add(sun);
			return true;
		}
		if (_suns.Count != _sunDirections.Count || Mathf.Abs(_environment.AmbientLightSkyContribution - _skyShare) > AmbientStep)
			return true;
		Color c = _environment.AmbientLightColor;
		if (Mathf.Abs(c.R - _ambientColor.R) + Mathf.Abs(c.G - _ambientColor.G) + Mathf.Abs(c.B - _ambientColor.B) > AmbientStep)
			return true;
		for (int i = 0; i < _suns.Count; i++)
		{
			float moved = _suns[i].GlobalBasis.Z.AngleTo(_sunDirections[i]);
			_jumped |= moved > Mathf.DegToRad(SunStepDegrees * 4f);
			if (moved > Mathf.DegToRad(SunStepDegrees))
				return true;
		}
		return false;
	}

	private void Remember()
	{
		_ambientColor = _environment.AmbientLightColor;
		_skyShare = _environment.AmbientLightSkyContribution;
		_sunDirections.Clear();
		foreach (DirectionalLight3D sun in _suns)
			_sunDirections.Add(sun.GlobalBasis.Z);
	}

	/// <summary>Media del cielo ya suavizado (irradiancia). False si aún no se ha dibujado o no hay GPU (headless).</summary>
	private bool Measure()
	{
		Image image = RenderingServer.EnvironmentBakePanorama(_environment.GetRid(), true, PanoramaSize);
		if (image == null || image.IsEmpty())
			return false;
		MeasureCount++;
		Vector3 up = Vector3.Zero, down = Vector3.Zero;
		float upWeight = 0f, downWeight = 0f;
		for (int y = 0; y < image.GetHeight(); y++)
		{
			float v = (y + 0.5f) / image.GetHeight();
			float weight = Mathf.Sin(v * Mathf.Pi);
			for (int x = 0; x < image.GetWidth(); x++)
			{
				Color c = image.GetPixel(x, y);
				if (OpenGlOutput.IsActive)
					c = c.SrgbToLinear();	// OpenGL guarda el cielo como se ve en pantalla
				var light = new Vector3(c.R, c.G, c.B) * weight;
				if (v < 0.5f) { up += light; upWeight += weight; }
				else { down += light; downWeight += weight; }
			}
		}
		Vector3 ambient = up / upWeight * SkyShare + down / downWeight * (1f - SkyShare);
		if (!ambient.IsFinite() || ambient.Length() < 0.0001f)
			return false;
		Ambient = ambient;
		return true;
	}
}
