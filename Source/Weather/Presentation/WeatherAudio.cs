using System;
using System.Collections.Generic;
using Belium.Weather.State;
using Godot;

namespace Belium.Weather.Presentation;

/// <summary>Sonido del clima: bucles de lluvia, viento y granizo que siguen a la intensidad, y truenos con retraso.</summary>
public sealed class WeatherAudio
{
	private const string Folder = "res://Resources/Audio/Weather/";
	private const float SilentVolume = 0.004f;
	private const float FollowSeconds = 0.8f;
	private const int ThunderVariants = 3;
	private static readonly StringName Bus = "Map_Sound";

	private sealed class Loop
	{
		public AudioStreamPlayer Player;
		/// <summary>Volumen lineal con el bucle al máximo.</summary>
		public float Loudest;
		public float Volume;
	}

	private readonly Random _random = new();
	private readonly AudioStream[] _thunders = new AudioStream[ThunderVariants];
	private readonly List<(float Wait, float Near)> _pending = new();
	private readonly AudioStreamPlayer[] _thunderPlayers = new AudioStreamPlayer[2];
	private Loop _lightRain, _heavyRain, _wind, _hail;
	private int _nextThunder;
	private bool _snap;

	public void AddTo(Node parent)
	{
		_lightRain = AddLoop(parent, "RainLight", "rain_light.ogg", 0.5f);
		_heavyRain = AddLoop(parent, "RainHeavy", "rain_heavy.ogg", 0.55f);
		_wind = AddLoop(parent, "WindStrong", "wind_strong.ogg", 0.5f);
		_hail = AddLoop(parent, "HailFall", "hail.ogg", 0.45f);
		for (int i = 0; i < ThunderVariants; i++)
			_thunders[i] = Load($"thunder_{i + 1}.ogg", loop: false);
		for (int i = 0; i < _thunderPlayers.Length; i++)
		{
			_thunderPlayers[i] = new AudioStreamPlayer { Name = $"Thunder{i + 1}", Bus = Bus };
			parent.AddChild(_thunderPlayers[i]);
		}
	}

	/// <summary>El siguiente <see cref="Update"/> pone los volúmenes sin transición.</summary>
	public void Snap() => _snap = true;

	/// <summary>Un rayo cercano (1) truena antes y más fuerte que uno lejano (0).</summary>
	public void QueueThunder(float near) => _pending.Add((Mathf.Lerp(3f, 0.6f, near), near));

	public void Update(in WeatherSample sample, float delta)
	{
		float blend = _snap ? 1f : 1f - Mathf.Exp(-delta / FollowSeconds);
		_snap = false;
		float heavy = Mathf.SmoothStep(0.45f, 0.95f, sample.Rain);
		Follow(_lightRain, Mathf.SmoothStep(0f, 0.35f, sample.Rain) * (1f - 0.6f * heavy), blend);
		Follow(_heavyRain, heavy, blend);
		Follow(_wind, Mathf.SmoothStep(1.1f, 2f, sample.Wind), blend);
		Follow(_hail, sample.Hail, blend);
		for (int i = _pending.Count - 1; i >= 0; i--)
		{
			_pending[i] = (_pending[i].Wait - delta, _pending[i].Near);
			if (_pending[i].Wait > 0f)
				continue;
			PlayThunder(_pending[i].Near);
			_pending.RemoveAt(i);
		}
	}

	private void PlayThunder(float near)
	{
		AudioStreamPlayer player = _thunderPlayers[_nextThunder];
		_nextThunder = (_nextThunder + 1) % _thunderPlayers.Length;
		player.Stream = _thunders[_random.Next(ThunderVariants)];
		player.VolumeDb = Mathf.LinearToDb(Mathf.Lerp(0.25f, 0.6f, near));
		player.PitchScale = Mathf.Lerp(0.8f, 1.05f, near);
		player.Play();
	}

	private static void Follow(Loop loop, float target, float blend)
	{
		loop.Volume = Mathf.Lerp(loop.Volume, target * loop.Loudest, blend);
		if (loop.Volume < SilentVolume)
		{
			if (loop.Player.Playing)
				loop.Player.Stop();
			return;
		}
		loop.Player.VolumeDb = Mathf.LinearToDb(loop.Volume);
		if (!loop.Player.Playing)
			loop.Player.Play();
	}

	private static Loop AddLoop(Node parent, string name, string file, float loudest)
	{
		var player = new AudioStreamPlayer { Name = name, Bus = Bus, Stream = Load(file, loop: true) };
		parent.AddChild(player);
		return new Loop { Player = player, Loudest = loudest };
	}

	private static AudioStream Load(string file, bool loop)
	{
		var stream = GD.Load<AudioStream>(Folder + file);
		if (stream is AudioStreamOggVorbis ogg)
			ogg.Loop = loop;
		return stream;
	}
}
