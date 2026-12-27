using System;
using Belium.Save;
using Belium.Save.Model;
using Belium.Weather.Calendar;
using Belium.Weather.Debug;
using Belium.Weather.Forecast;
using Belium.Weather.Presentation;
using Belium.Weather.State;
using Belium.Weather.Zones;
using Belium.World.Movement;
using Godot;

namespace Belium.Weather;

/// <summary>
/// Autoload <c>Clima</c>: el calendario, las estaciones y el clima del overworld (Docs/clima_estaciones.md).
/// <list type="bullet">
/// <item>Lleva la única hora del juego y se la da a Sky3D. Avanza mientras haya un mapa, también en menús y combates.</item>
/// <item>Se conecta al mapa cuando entra su jugador, igual que <c>Partida</c>, y crea en él la parte visible
/// (<see cref="WeatherPresenter"/>), que desaparece con el mapa.</item>
/// <item>Escribe el calendario y el pronóstico en la partida en memoria; se guardan en disco al Guardar.</item>
/// </list>
/// Este archivo coordina; las consultas para GDScript están en WeatherService.Api.cs.
/// </summary>
public partial class WeatherService : Node
{
	[Signal] public delegate void SlotChangedEventHandler(string slot);
	[Signal] public delegate void DayChangedEventHandler(int absoluteDay);
	[Signal] public delegate void SeasonChangedEventHandler(string season);
	/// <summary>Cambió el clima de la zona donde está el jugador, o el jugador cambió a una zona con otro clima.</summary>
	[Signal] public delegate void WeatherChangedEventHandler(string zoneId, string weather);

	private const double SkyInterval = 0.04;
	private const double WeatherInterval = 0.1;
	/// <summary>Diferencia (h) que delata que alguien cambió la hora de Sky3D desde fuera.</summary>
	private const double ExternalHourTolerance = 0.02;

	private static readonly StringName MapIdProperty = "map_id";

	private readonly GameClock _clock = new();
	private SaveService _saves;
	private SaveFile _save;
	private WeatherMapBinding _map;
	private WeatherSimulation _simulation;
	private WeatherPresenter _presenter;
	private WeatherNow _now;
	private GameDate _announced;
	private double _skyTimer;
	private double _weatherTimer;
	private double _writtenHour = -1.0;
	private int _startDay;

	/// <summary>Hay un mapa y el clima está en marcha.</summary>
	public bool Active => _map != null;
	public GameDate Date => _clock.Date;
	internal GameClock Clock => _clock;
	internal WeatherSimulation Simulation => _simulation;
	internal WeatherNow Now => _now;
	internal Vector3 PlayerPosition => IsInstanceValid(_map?.Player) ? _map.Player.GetVisualPosition() : Vector3.Zero;

	public override void _EnterTree()
	{
		ProcessMode = ProcessModeEnum.Always;
		// Va después de Partida en los autoloads: ella coloca primero al jugador.
		GetTree().NodeAdded += OnNodeAdded;
	}

	public override void _ExitTree()
	{
		GetTree().NodeAdded -= OnNodeAdded;
		Unbind();
	}

	public override void _Ready()
	{
		_softFlashes = WeatherOptions.LoadSoftFlashes();
		if (OS.IsDebugBuild())
			AddChild(new WeatherDebugKeys(this) { Name = "DebugKeys" });
	}

	public override void _Process(double delta)
	{
		if (_map == null)
			return;
		if (_saves?.Current != _save)
			RestoreFromSave();
		AdvanceClock(delta);
		_weatherTimer -= delta;
		if (_weatherTimer <= 0.0)
		{
			_weatherTimer = WeatherInterval;
			RefreshWeather();
		}
		_presenter?.Present(_now, _clock.Minutes, _startDay, (float)delta);
	}

	// ---------------------------------------------------------------- mapa

	private void OnNodeAdded(Node node)
	{
		if (node is not OverworldPlayer3D player || player.Owner is not { } root || root.Get(MapIdProperty).VariantType == Variant.Type.Nil)
			return;
		root.Connect(Node.SignalName.Ready, Callable.From(() => Bind(root, player)), (uint)ConnectFlags.OneShot);
	}

	private void Bind(Node root, OverworldPlayer3D player)
	{
		Unbind();
		_map = new WeatherMapBinding(root, player);
		_saves = GetNodeOrNull<SaveService>("/root/Partida");
		root.Connect(Node.SignalName.TreeExiting, Callable.From(OnMapExiting), (uint)ConnectFlags.OneShot);
		if (_map.Sky != null)
			_map.Sky.TakeClock();
		_presenter = new WeatherPresenter(_map) { Name = "Weather" };
		root.AddChild(_presenter);
		_presenter.SoftFlashes = _softFlashes;
		RestoreFromSave();
	}

	private void OnMapExiting() => Unbind();

	private void Unbind()
	{
		if (_map == null)
			return;
		_map.Sky?.Restore();
		_map = null;
		_simulation = null;
		_presenter = null;
	}

	// ---------------------------------------------------------------- partida

	/// <summary>Toma la fecha y el pronóstico de la partida activa y los aplica sin transición.</summary>
	private void RestoreFromSave()
	{
		_save = _saves?.Current;
		CalendarState calendar = _save?.World.Calendar;
		if (calendar != null)
			_clock.Set(GameCalendar.ToMinutes(new GameDate(
				Math.Max(calendar.Year, 1),
				GameCalendar.ParseSeason(calendar.Season),
				Math.Clamp(calendar.Day, 1, GameCalendar.DaysPerSeason),
				Math.Clamp(calendar.Minute, 0, GameCalendar.MinutesPerDay - 1))));
		else if (_map.Sky is { HasClock: true } sky)
			_clock.SetHour(sky.Hour);
		int today = _clock.Date.AbsoluteDay;
		_startDay = calendar?.StartDay ?? today;
		_simulation = _map.Zones.Zones.Count > 0
			? new WeatherSimulation(_save?.World.Weather ?? new WeatherState(), _map.Zones, today)
			: null;
		_clock.Rebase(Time.GetTicksMsec());
		_announced = _clock.Date;
		_writtenHour = -1.0;
		Jump();
	}

	private void StoreCalendar(GameDate date)
	{
		if (_save == null)
			return;
		CalendarState calendar = _save.World.Calendar;
		calendar.Year = date.Year;
		calendar.Season = GameCalendar.Id(date.Season);
		calendar.Day = date.Day;
		calendar.Minute = date.Minute;
		calendar.StartDay = _startDay;
	}

	// ---------------------------------------------------------------- hora

	private void AdvanceClock(double delta)
	{
		_skyTimer -= delta;
		if (_skyTimer > 0.0)
			return;
		_skyTimer = SkyInterval;
		ulong now = Time.GetTicksMsec();
		if (_map.Sky is { HasClock: true } sky)
		{
			// Una prueba o el inspector pueden mover la hora de Sky3D: el calendario la adopta.
			if (sky.FollowsSystemClock || (_writtenHour >= 0.0 && Math.Abs(sky.Hour - _writtenHour) > ExternalHourTolerance))
				_clock.SetHour(sky.Hour);
			if (sky.Running)
				_clock.Advance(now, sky.RealMinutesPerDay);
			else
				_clock.Rebase(now);
			WriteSkyHour(sky);
		}
		else
		{
			_clock.Advance(now, GameCalendar.RealMinutesPerDay);
		}
		AnnounceDate();
	}

	private void WriteSkyHour(Integration.Sky3D.Sky3DWeatherAdapter sky)
	{
		sky.Hour = _clock.HourOfDay;
		_writtenHour = sky.Hour;
	}

	private void AnnounceDate()
	{
		GameDate date = _clock.Date;
		if (date == _announced)
			return;
		GameDate before = _announced;
		_announced = date;
		StoreCalendar(date);
		if (date.AbsoluteDay != before.AbsoluteDay)
		{
			_simulation?.PlanUpTo(date.AbsoluteDay);
			EmitSignal(SignalName.DayChanged, date.AbsoluteDay);
		}
		if (date.Slot != before.Slot)
			EmitSignal(SignalName.SlotChanged, GameCalendar.Id(date.Slot));
		if (date.Season != before.Season)
			EmitSignal(SignalName.SeasonChanged, GameCalendar.Id(date.Season));
	}

	/// <summary>Cambia la fecha a mano (pruebas): rehace el pronóstico y aplica todo sin transición.</summary>
	internal void SetDate(GameDate date, bool restartStory)
	{
		if (_map == null)
			return;
		_clock.Set(GameCalendar.ToMinutes(date));
		if (restartStory)
			_startDay = date.AbsoluteDay;
		_simulation?.Replan(date.AbsoluteDay);
		if (_map.Sky is { HasClock: true } sky)
			WriteSkyHour(sky);
		AnnounceDate();
		Jump();
	}

	/// <summary>Adelanta el reloj (pruebas) y conserva el pronóstico.</summary>
	internal void SkipTo(GameDate date)
	{
		if (_map == null)
			return;
		_clock.Set(GameCalendar.ToMinutes(date));
		AnnounceDate();
		Jump();
	}

	// ---------------------------------------------------------------- clima

	/// <summary>Muestra el estado actual sin suavizar el cambio.</summary>
	private void Jump()
	{
		StoreCalendar(_clock.Date);
		if (_map.Sky is { HasClock: true } sky)
			WriteSkyHour(sky);
		RefreshWeather();
		_presenter?.Snap(_now, _clock.Minutes, _startDay);
	}

	internal void RefreshWeather()
	{
		if (_simulation == null || !IsInstanceValid(_map.Player))
			return;
		Vector3 position = _map.Player.GetVisualPosition();
		var point = new Vector2(position.X, position.Z);
		WeatherZone zone = _map.ActiveZone(point);
		WeatherNow before = _now;
		_now = _simulation.Read(zone, point, _clock.Minutes);
		if (before.Weather != _now.Weather || before.HarshSun != _now.HarshSun)
			EmitSignal(SignalName.WeatherChanged, zone.Id, _now.HarshSun ? BattleWeather.HarshSun : _now.Weather.Id);
	}
}
