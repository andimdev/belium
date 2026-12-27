using Belium.Integration.Wind;
using Belium.Weather.Calendar;
using Belium.Weather.State;
using Godot;

namespace Belium.Weather.Presentation;

/// <summary>
/// Parte visible y sonora del clima en un mapa. Recibe el estado de WeatherService, lo suaviza y lo reparte entre sus
/// piezas: cielo, viento, precipitación, salpicaduras, bruma, rayos, sonido, estación de los modelos y hojas de otoño.
/// Es hijo de la raíz del mapa: se va con él y se detiene en los combates.
/// </summary>
public partial class WeatherPresenter : Node3D
{
	/// <summary>Segundos en que un cambio de clima recorre el 63 % del camino.</summary>
	private const float SmoothSeconds = 1.4f;
	/// <summary>Con más lluvia, nieve, granizo o arena que esto no salen luciérnagas.</summary>
	private const float ShelterIntensity = 0.12f;
	private const float SummerWind = 0.8f;
	private const float WinterWind = 0.6f;
	private const float SpringWind = 1f;
	private const float AutumnNightWind = 0.15f;

	private readonly WeatherMapBinding _map;
	private readonly WindAutoloadDriver _windDriver;
	private readonly WindAutoloadReader _windReader;
	private readonly PrecipitationField _precipitation = new();
	private readonly GroundImpacts _impacts;
	private readonly HazeLayer _haze = new();
	private readonly LightningFlash _lightning = new();
	private readonly WeatherAudio _audio = new();
	private readonly SeasonDresser _dresser;
	private readonly LeafFall _leaves = new();
	private WeatherSample _shown;
	private float _heat;

	public WeatherPresenter(WeatherMapBinding map)
	{
		_map = map;
		_windDriver = new WindAutoloadDriver(this);
		_windReader = new WindAutoloadReader(this);
		_impacts = new GroundImpacts(map.Ground);
		_dresser = new SeasonDresser(map);
	}

	// Godot necesita un constructor sin parámetros para recargar scripts; el nodo siempre lo crea WeatherService.
	private WeatherPresenter() { }

	public bool SoftFlashes { get => _lightning.Soft; set => _lightning.Soft = value; }

	public override void _Ready()
	{
		_precipitation.AddTo(this);
		_impacts.AddTo(this);
		_haze.AddTo(this);
		_lightning.AddTo(this);
		_audio.AddTo(this);
		_leaves.AddTo(this);
		_lightning.Struck += _audio.QueueThunder;
		_dresser.Attach();
	}

	public override void _ExitTree()
	{
		_dresser.Detach();
		_windDriver.SetLineVisibility(1f);	// el autoload sigue vivo en el mapa siguiente
	}

	/// <summary>Aplica el estado sin transición (al cargar la partida o cambiar la fecha).</summary>
	public void Snap(in WeatherNow now, double minute, int startDay)
	{
		_shown = now.Sample;
		_heat = now.HarshSun ? 1f : 0f;
		_dresser.Update(minute, startDay, now.SnowingZones, float.PositiveInfinity);
		_windDriver.SetLevel(WindLevel(now.Sample, GameCalendar.FromMinutes(minute)), instant: true);
		_windDriver.SetLineVisibility(LineVisibility(now.Sample));
		_audio.Snap();
	}

	public void Present(in WeatherNow now, double minute, int startDay, float delta)
	{
		float blend = 1f - Mathf.Exp(-delta / SmoothSeconds);
		Approach(ref _shown, now.Sample, blend);
		_heat = Mathf.Lerp(_heat, now.HarshSun ? 1f : 0f, blend);
		GameDate date = GameCalendar.FromMinutes(minute);
		_dresser.Update(minute, startDay, now.SnowingZones, delta);
		_windDriver.SetLevel(WindLevel(now.Sample, date));	// Viento ya hace su propia transición
		_windDriver.SetLineVisibility(LineVisibility(_shown));

		// Con el mapa detenido (combate) el cielo sigue la hora, pero no caen rayos ni gotas.
		bool visible = CanProcess() && IsInstanceValid(_map.Player);
		_lightning.Update(visible ? _shown.Lightning : 0f, delta);
		_map.Sky?.Apply(_shown.Cloud, _shown.Gloom, _lightning.Level, _heat);
		if (!visible)
			return;

		var view = new WeatherView(
			_map.Player.GetVisualPosition(),
			GetViewport().GetCamera3D(),
			_windReader.GetWindVector(),
			LightColor(_map.Sky?.SunHeight ?? 1f, _shown.Gloom, _lightning.Level));
		_precipitation.Update(_shown, view, delta);
		_impacts.Update(_shown, view, delta);
		_haze.Update(_shown, view, delta);
		_audio.Update(_shown, delta);
		UpdateFireflies(date.Season);
		_leaves.Update(date.Season == Season.Autumn ? _dresser.Trees : null, view, delta);
	}

	private void UpdateFireflies(Season season)
	{
		if (!IsInstanceValid(_map.Fireflies))
			return;
		NightHours hours = NightHours.Of(season);
		bool badWeather = Mathf.Max(Mathf.Max(_shown.Rain, _shown.Snow), Mathf.Max(_shown.Hail, _shown.Sand)) > ShelterIntensity;
		_map.Fireflies.Sheltered = badWeather || hours.FirefliesFrom == null;
		if (hours.FirefliesFrom is not { } from)
			return;
		_map.Fireflies.StartHour = from;
		_map.Fireflies.EndHour = hours.FirefliesUntil;
	}

	/// <summary>Viento de la estación y la hora; el clima solo puede subirlo (Docs/clima_estaciones.md §4.1).</summary>
	private static float WindLevel(in WeatherSample sample, GameDate date)
	{
		bool night = date.Slot == DaySlot.Night;
		float season = date.Season switch
		{
			Season.Summer => SummerWind,
			Season.Autumn => night ? AutumnNightWind : SummerWind,
			Season.Winter => WinterWind,
			_ => SpringWind,
		};
		return Mathf.Max(season, sample.Wind);
	}

	/// <summary>Con arena el viento ya se ve en los granos: las líneas blancas parecerían rayas cruzando la pantalla.</summary>
	private static float LineVisibility(in WeatherSample sample) => 1f - Mathf.SmoothStep(0.05f, 0.5f, sample.Sand);

	/// <summary>Color con que se ven gotas, copos y bruma: no reciben luces, así que siguen a la hora a mano.</summary>
	private static Color LightColor(float sunHeight, float gloom, float flash)
	{
		float day = Mathf.SmoothStep(-0.12f, 0.3f, sunHeight);
		Color color = new Color(0.10f, 0.13f, 0.22f).Lerp(new Color(0.80f, 0.85f, 0.91f), day);
		float dusk = Mathf.Clamp(1f - Mathf.Abs(sunHeight - 0.08f) / 0.2f, 0f, 1f) * (1f - gloom);
		color = color.Lerp(new Color(0.75f, 0.58f, 0.48f), dusk * 0.5f);
		color = color * (1f - 0.35f * gloom) + new Color(0.35f, 0.38f, 0.48f) * flash;
		color.A = 1f;
		return color;
	}

	private static void Approach(ref WeatherSample shown, in WeatherSample target, float blend)
	{
		shown.Cloud = Mathf.Lerp(shown.Cloud, target.Cloud, blend);
		shown.Gloom = Mathf.Lerp(shown.Gloom, target.Gloom, blend);
		shown.Rain = Mathf.Lerp(shown.Rain, target.Rain, blend);
		shown.Snow = Mathf.Lerp(shown.Snow, target.Snow, blend);
		shown.Hail = Mathf.Lerp(shown.Hail, target.Hail, blend);
		shown.Fog = Mathf.Lerp(shown.Fog, target.Fog, blend);
		shown.Sand = Mathf.Lerp(shown.Sand, target.Sand, blend);
		shown.Wind = Mathf.Lerp(shown.Wind, target.Wind, blend);
		shown.Lightning = Mathf.Lerp(shown.Lightning, target.Lightning, blend);
		shown.Intensity = target.Intensity;
		if (target.FogLevel > 0)
			shown.FogLevel = target.FogLevel;
	}
}

/// <summary>Desde dónde se mira y con qué luz y viento, para las piezas del clima.</summary>
/// <param name="Focus">Posición visual del jugador.</param>
/// <param name="Wind">Dirección en planta por la fuerza actual.</param>
/// <param name="Light">Luz del aire a esta hora.</param>
public readonly record struct WeatherView(Vector3 Focus, Camera3D Camera, Vector3 Wind, Color Light)
{
	/// <summary>
	/// Luz de gotas y copos. De noche no baja tanto como la del aire: no los iluminan los faroles y, más oscuros que el
	/// suelo iluminado, se verían como rayas negras.
	/// </summary>
	public Color ParticleLight => new(Mathf.Max(Light.R, 0.42f), Mathf.Max(Light.G, 0.47f), Mathf.Max(Light.B, 0.58f));

	/// <summary>Color de la bruma: de noche es un gris azulado, para que se vea como niebla y no como oscuridad.</summary>
	public Color HazeLight => new(Mathf.Max(Light.R, 0.27f), Mathf.Max(Light.G, 0.31f), Mathf.Max(Light.B, 0.38f));

	/// <summary>Hacia dónde mira la cámara, en planta.</summary>
	public Vector3 Forward
	{
		get
		{
			if (Camera == null)
				return Vector3.Zero;
			Vector3 forward = -Camera.GlobalBasis.Z;
			forward.Y = 0f;
			return forward.LengthSquared() > 0.0001f ? forward.Normalized() : Vector3.Zero;
		}
	}
}
