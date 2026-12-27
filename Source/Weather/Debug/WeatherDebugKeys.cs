using System.Collections.Generic;
using System.Linq;
using Belium.Weather.Calendar;
using Belium.Weather.Forecast;
using Belium.Weather.State;
using Godot;

namespace Belium.Weather.Debug;

/// <summary>
/// Teclas de prueba del clima y las estaciones, solo en builds de depuración (tabla en Docs/clima_estaciones.md §11).
/// Un clima que no puede darse en la fecha actual se rechaza y se dice por qué; con Mayús se pone igual.
/// F8 no se usa: el editor de Godot cierra el juego al pulsarla.
/// </summary>
public partial class WeatherDebugKeys : Node
{
	private const float MessageSeconds = 3.5f;

	/// <summary>Una tecla recorre estas intensidades cada vez que se pulsa.</summary>
	private sealed record Choice(string Weather, params int[] Levels);

	private static readonly Dictionary<Key, Choice> WeatherKeys = new()
	{
		[Key.F2] = new(WeatherIds.Clear, 0),
		[Key.F3] = new(WeatherIds.Cloudy, 0, 1, 2),
		[Key.F4] = new(WeatherIds.Showers, 0),
		[Key.F5] = new(WeatherIds.Rain, 0),
		[Key.F6] = new(WeatherIds.HeavyRain, 0),
		[Key.F7] = new(WeatherIds.Storm, 0),
		[Key.Key1] = new(WeatherIds.Thunderstorm, 0),
		[Key.Key2] = new(WeatherIds.Fog, 1, 2, 3),
		[Key.Key3] = new(WeatherIds.Hail, 0),
		[Key.Key4] = new(WeatherIds.Snow, 1, 2),
		[Key.Key5] = new(WeatherIds.Blizzard, 0),
		[Key.Key6] = new(WeatherIds.Windy, 0),
		[Key.Key7] = new(WeatherIds.Sandstorm, 0),
	};

	private static readonly Dictionary<Key, Season> SeasonKeys = new()
	{
		[Key.I] = Season.Summer,
		[Key.J] = Season.Autumn,
		[Key.K] = Season.Winter,
		[Key.L] = Season.Spring,
	};

	private readonly WeatherService _service;
	private readonly List<(string Weather, int Level)> _forced = new();
	private Label _message;
	private double _messageLeft;

	public WeatherDebugKeys(WeatherService service) => _service = service;

	// Para que Godot pueda recargar el script; el nodo siempre lo crea WeatherService.
	private WeatherDebugKeys() { }

	public override void _Ready()
	{
		var layer = new CanvasLayer { Layer = 120 };
		AddChild(layer);
		_message = new Label
		{
			Position = new Vector2(24f, 176f),
			Visible = false,
			MouseFilter = Control.MouseFilterEnum.Ignore,
			LabelSettings = new LabelSettings { FontSize = 20, OutlineSize = 7, OutlineColor = new Color(0f, 0f, 0f, 0.85f) },
		};
		layer.AddChild(_message);
	}

	public override void _Process(double delta)
	{
		_messageLeft -= delta;
		if (_messageLeft <= 0.0 && _message.Visible)
			_message.Visible = false;
	}

	// _UnhandledKeyInput: no roba las letras mientras se escribe en un campo de texto.
	public override void _UnhandledKeyInput(InputEvent @event)
	{
		if (@event is not InputEventKey { Pressed: true, Echo: false } key || !_service.Active || key.CtrlPressed || key.AltPressed)
			return;
		Key code = key.PhysicalKeycode != Key.None ? key.PhysicalKeycode : key.Keycode;
		if (SeasonKeys.TryGetValue(code, out Season season))
			SetSeason(season);
		else if (_service.Simulation != null && WeatherKeys.TryGetValue(code, out Choice choice))
			Choose(choice, key.ShiftPressed);
		else if (code == Key.Key9)
			NextSlot();
		else if (_service.Simulation != null && code == Key.Key0)
			BackToForecast();
		else
			return;
		GetViewport().SetInputAsHandled();
	}

	private void Choose(Choice choice, bool ignoreRules)
	{
		string reason = WeatherRules.WhyNot(choice.Weather, _service.Date, _service.Now.Zone, _service.Simulation.Map);
		string name = WeatherCatalog.DisplayName(choice.Weather, choice.Levels[0], _service.Date.Slot == DaySlot.Night);
		if (reason.Length > 0 && !ignoreRules)
		{
			Say($"{name}: {reason}.\nMayús + la tecla lo pone igual.");
			return;
		}
		int current = _forced.FindIndex(f => f.Weather == choice.Weather);
		int level = current < 0
			? choice.Levels[0]
			: choice.Levels[(System.Array.IndexOf(choice.Levels, _forced[current].Level) + 1) % choice.Levels.Length];
		// El ventoso acompaña al despejado o al nublado, y al revés; lo demás se sustituye.
		_forced.RemoveAll(f => f.Weather == choice.Weather || !WeatherCatalog.CanCombine(f.Weather, choice.Weather)
			|| !IsWindyPair(f.Weather, choice.Weather));
		_forced.Add((choice.Weather, level));
		Vector3 position = _service.PlayerPosition;
		_service.Simulation.Force(_forced, _service.Now.Zone, new Vector2(position.X, position.Z), _service.Clock.Minutes, ignoreRules);
		_service.RefreshWeather();
		string combined = _service.Now.Weather is { Windy: true, Id: not WeatherIds.Windy } ? " y ventoso" : "";
		Say(WeatherIcons.Name(_service.Now, _service.Date) + combined);
	}

	private static bool IsWindyPair(string a, string b) => a == WeatherIds.Windy || b == WeatherIds.Windy;

	private void BackToForecast()
	{
		_forced.Clear();
		_service.Simulation.ClearForced();
		_service.RefreshWeather();
		Say($"Pronóstico: {WeatherIcons.Name(_service.Now, _service.Date)}");
	}

	private void SetSeason(Season season)
	{
		GameDate date = _service.Date;
		BackToForecastQuietly();
		_service.SetDate(date with { Season = season }, restartStory: true);
		Say($"{GameCalendar.DisplayName(season)}, día {date.Day}\n{WeatherIcons.Name(_service.Now, _service.Date)}");
	}

	private void NextSlot()
	{
		GameDate date = _service.Date;
		DaySlot next = (DaySlot)(((int)date.Slot + 1) % 4);
		int minute = GameCalendar.StartOf(next);
		int day = date.AbsoluteDay + (minute <= date.Minute ? 1 : 0);
		_service.SkipTo(GameCalendar.FromDay(day, minute));
		Say($"{GameCalendar.WeekdayName(_service.Date.Weekday)}, {minute / 60:00}:{minute % 60:00}");
	}

	private void BackToForecastQuietly()
	{
		_forced.Clear();
		_service.Simulation?.ClearForced();
	}

	private void Say(string text)
	{
		_message.Text = text;
		_message.Visible = true;
		_messageLeft = MessageSeconds;
		GD.Print($"[Clima] {text.Replace("\n", " ")}");
	}
}
