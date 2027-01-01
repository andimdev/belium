using Godot;

namespace Belium.Integration.Sky3D;

/// <summary>
/// Pone la hora y el clima en un nodo Sky3D sin tocar el addon. Todo se calcula a partir de los valores que trae la
/// escena, y <see cref="Restore"/> los devuelve: el Environment se comparte entre cargas del mismo mapa.
/// </summary>
public sealed class Sky3DWeatherAdapter
{
	private static readonly StringName PropTod = "tod";
	private static readonly StringName PropSkyDome = "sky";
	private static readonly StringName PropSun = "sun";
	private static readonly StringName PropMoon = "moon";
	private static readonly StringName PropCurrentTime = "current_time";
	private static readonly StringName PropMinutesPerDay = "minutes_per_day";
	private static readonly StringName PropGameTimeEnabled = "game_time_enabled";
	private static readonly StringName PropSystemSync = "system_sync";
	private static readonly StringName MethodPause = "pause";
	private static readonly StringName PropCoverage = "cumulus_coverage";
	private static readonly StringName PropThickness = "cumulus_thickness";
	private static readonly StringName PropAbsorption = "cumulus_absorption";
	private static readonly StringName PropCloudLight = "cumulus_intensity";
	private static readonly StringName PropSunEnergy = "sun_light_energy";
	private static readonly StringName PropMoonEnergy = "moon_light_energy";
	private static readonly StringName PropDayStrength = "day_strength";
	private static readonly StringName PropNightStrength = "night_strength";

	private const float ClearCoverage = 0.40f;
	private const float Epsilon = 0.0015f;

	private readonly WorldEnvironment _sky;
	private readonly Node _tod;
	private readonly GodotObject _dome;
	private readonly Node _cloudShadows;
	private readonly DirectionalLight3D _sun;
	private readonly DirectionalLight3D _moon;
	private readonly Godot.Environment _environment;
	private readonly OpenGlSkyLight _openGl;	// null con Vulkan
	private float _sunScale = 1f, _moonScale = 1f;	// lo que OpenGL baja el sol y la luna

	private readonly float _coverage, _thickness, _absorption, _cloudLight, _sunEnergy, _moonEnergy, _background;
	private readonly float _sunShadow, _moonShadow, _dayStrength, _nightStrength;
	private readonly float[] _applied = new float[11];

	/// <param name="cloudShadows">Nodo CloudShadows3D del mapa, o null.</param>
	public Sky3DWeatherAdapter(WorldEnvironment sky, Node cloudShadows)
	{
		_sky = sky;
		_cloudShadows = cloudShadows;
		_tod = sky.Get(PropTod).AsGodotObject() as Node;
		_dome = sky.Get(PropSkyDome).AsGodotObject();
		_sun = sky.Get(PropSun).AsGodotObject() as DirectionalLight3D;
		_moon = sky.Get(PropMoon).AsGodotObject() as DirectionalLight3D;
		_environment = sky.Environment;
		_coverage = Read(_dome, PropCoverage);
		_thickness = Read(_dome, PropThickness);
		_absorption = Read(_dome, PropAbsorption);
		_cloudLight = Read(_dome, PropCloudLight);
		_sunEnergy = Read(_dome, PropSunEnergy);
		_moonEnergy = Read(_dome, PropMoonEnergy);
		_background = _environment.BackgroundEnergyMultiplier;
		_sunShadow = _sun?.ShadowOpacity ?? 1f;
		_moonShadow = _moon?.ShadowOpacity ?? 1f;
		_dayStrength = Read(_cloudShadows, PropDayStrength);
		_nightStrength = Read(_cloudShadows, PropNightStrength);
		_openGl = OpenGlSkyLight.For(sky);
		System.Array.Fill(_applied, float.NaN);
	}

	/// <summary>El nodo tiene lo que se necesita de Sky3D.</summary>
	public static bool IsSky(Node node) => node is WorldEnvironment { Environment: not null } && node.Get(PropSkyDome).AsGodotObject() != null;

	public bool HasClock => GodotObject.IsInstanceValid(_tod);

	/// <summary>Sky3D no corre por su cuenta: lo lleva el calendario del juego.</summary>
	public void TakeClock() => _tod?.Call(MethodPause);

	/// <summary>Hora del cielo, de 0 a 24.</summary>
	public double Hour
	{
		get => _tod.Get(PropCurrentTime).AsDouble();
		set => _tod.Set(PropCurrentTime, Mathf.Clamp(value, 0.0, 23.9998));
	}

	/// <summary>Permite pararlo desde el inspector o una prueba con <c>game_time_enabled</c>.</summary>
	public bool Running => _tod.Get(PropGameTimeEnabled).AsBool();
	public bool FollowsSystemClock => _tod.Get(PropSystemSync).AsBool();
	public double RealMinutesPerDay => _tod.Get(PropMinutesPerDay).AsDouble();

	/// <summary>Altura del sol: −1 en el nadir, 0 en el horizonte, 1 en el cenit.</summary>
	public float SunHeight => _sun != null ? _sun.GlobalBasis.Z.Y : 1f;

	/// <param name="cloud">0 casi sin nubes, 0,4 parcial, 1 cubierto.</param>
	/// <param name="gloom">Luz que se pierde y gris de las nubes, de 0 a 1.</param>
	/// <param name="flash">Destello de un rayo, de 0 a 1.</param>
	/// <param name="heat">Sol intenso, de 0 a 1.</param>
	public void Apply(float cloud, float gloom, float flash, float heat)
	{
		// Con 0,4 se ven las nubes que trae la escena: es el cielo parcialmente nublado.
		float coverage = cloud < 0.4f
			? Mathf.Lerp(Mathf.Min(ClearCoverage, _coverage), _coverage, cloud / 0.4f)
			: Mathf.Lerp(_coverage, 1f, (cloud - 0.4f) / 0.6f);
		float overcast = Mathf.SmoothStep(0.4f, 0.9f, cloud);
		Set(0, _dome, PropCoverage, coverage);
		Set(1, _dome, PropThickness, _thickness * (1f + 0.8f * overcast));
		Set(2, _dome, PropAbsorption, _absorption * (1f + 1.2f * gloom));
		Set(3, _dome, PropCloudLight, _cloudLight * (1f - 0.62f * gloom) * (1f + 1.5f * flash));
		Set(4, _dome, PropSunEnergy, _sunEnergy * (1f - 0.85f * Mathf.Pow(gloom, 0.8f)) * (1f + 0.18f * heat) * _sunScale);
		Set(5, _dome, PropMoonEnergy, _moonEnergy * (1f - 0.1f * gloom) * _moonScale);
		// El ambiente de los Pokémon también lee este valor (AmbientLightProbe), así que se oscurecen a la par.
		// De noche ya hay poca luz y las nubes tapan el cielo que ilumina: se compensa para que se siga viendo el camino.
		float lost = Mathf.Lerp(-1.9f, 0.45f, Mathf.SmoothStep(-0.1f, 0.2f, SunHeight));
		float background = _background * (1f - lost * gloom) * (1f + 0.8f * flash);
		if (Changed(6, background))
			_environment.BackgroundEnergyMultiplier = background;
		if (_openGl != null)
		{
			_openGl.Apply(SunHeight, background, cloud, gloom);
			_sunScale = _openGl.ScaleOf(_sun, (_sun?.LightEnergy ?? 0f) / _sunScale);
			_moonScale = _openGl.ScaleOf(_moon, (_moon?.LightEnergy ?? 0f) / _moonScale);
		}
		float softShadows = 1f - 0.7f * Mathf.SmoothStep(0.15f, 0.8f, gloom);
		if (_sun != null && Changed(7, _sunShadow * softShadows))
			_sun.ShadowOpacity = _sunShadow * softShadows;
		if (_moon != null && Changed(8, _moonShadow * softShadows))
			_moon.ShadowOpacity = _moonShadow * softShadows;
		// Con el cielo cubierto no hay manchas de nube en el suelo: la luz ya es más baja en todas partes.
		Set(9, _cloudShadows, PropDayStrength, _dayStrength * (1f - 0.9f * overcast));
		Set(10, _cloudShadows, PropNightStrength, _nightStrength * (1f - 0.9f * overcast));
	}

	public void Restore()
	{
		_openGl?.Restore();
		if (GodotObject.IsInstanceValid(_environment))
			_environment.BackgroundEnergyMultiplier = _background;
		if (!GodotObject.IsInstanceValid(_sky))
			return;
		// El material del cielo también se comparte: se deja como en la escena.
		Set(0, _dome, PropCoverage, _coverage);
		Set(1, _dome, PropThickness, _thickness);
		Set(2, _dome, PropAbsorption, _absorption);
		Set(3, _dome, PropCloudLight, _cloudLight);
	}

	private void Set(int slot, GodotObject target, StringName property, float value)
	{
		if (GodotObject.IsInstanceValid(target) && Changed(slot, value))
			target.Set(property, value);
	}

	private bool Changed(int slot, float value)
	{
		if (Mathf.Abs(_applied[slot] - value) < Epsilon * Mathf.Max(Mathf.Abs(value), 0.02f))
			return false;
		_applied[slot] = value;
		return true;
	}

	private static float Read(GodotObject source, StringName property) =>
		GodotObject.IsInstanceValid(source) ? (float)source.Get(property).AsDouble() : 0f;
}
