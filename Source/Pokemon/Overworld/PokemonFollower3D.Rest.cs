using System.Collections.Generic;
using Godot;

namespace Belium.Pokemon.Overworld;

/// <summary>
/// Descanso y sueño del Pokémon seguidor (Docs/pokemon_3d.md, «Descanso y sueño del seguidor»). Pedido por Andi (28-12-2026):
/// <list type="number">
/// <item>Cada <see cref="IdleEverySeconds"/> sin que el jugador se mueva hace <c>idle_1</c> o <c>idle_2</c>, al azar.</item>
/// <item>A los <see cref="SleepAfterSeconds"/> se duerme (<c>sleep</c>: start y luego loop) hasta que el jugador se mueva.</item>
/// <item>Cuando el jugador da un paso, se levanta deprisa (<c>sleep</c> end) y después lo sigue como siempre.</item>
/// <item>Las animaciones que su especie no tenga se saltan: sin ninguna, se queda en <c>wait</c>.</item>
/// </list>
/// Solo cuenta como actividad que el jugador cambie de sitio; el tiempo con un menú abierto también suma.
/// </summary>
public partial class PokemonFollower3D
{
	private const string SleepRole = "sleep";
	private static readonly string[] IdleRoles = { "idle_1", "idle_2" };

	/// <summary>Segundos sin moverse el jugador entre una animación de idle y la siguiente.</summary>
	[Export(PropertyHint.Range, "1,600,1")] public float IdleEverySeconds { get; set; } = 15f;
	/// <summary>Segundos sin moverse el jugador hasta que el Pokémon se duerme.</summary>
	[Export(PropertyHint.Range, "1,3600,1")] public float SleepAfterSeconds { get; set; } = 120f;
	/// <summary>Lo que tarda como mucho en levantarse: el end de sleep (1 a 2,5 s) se acelera para caber aquí.</summary>
	[Export(PropertyHint.Range, "0.2,3,0.05")] public float WakeUpSeconds { get; set; } = 0.6f;

	private double _inactiveTime;	// segundos desde que el jugador se movió (o desde que salió el Pokémon)
	private double _nextRestAt;
	private bool _roarOnWake;

	/// <summary>Segundos que lleva el jugador sin moverse (pruebas).</summary>
	public double InactiveSeconds => _inactiveTime;
	/// <summary>Está dormido, durmiéndose o levantándose: no se mueve del sitio.</summary>
	public bool IsSleeping => _view?.CurrentAction == SleepRole;
	/// <summary>Levantándose.</summary>
	public bool IsWakingUp => IsSleeping && _view.CurrentActionPhase == "End";

	private void ResetInactivity()
	{
		_inactiveTime = 0;
		_nextRestAt = System.Math.Min(IdleEverySeconds, SleepAfterSeconds);
	}

	/// <summary>Cuenta también con un menú abierto: el juego no se pausa y el jugador no puede moverse.</summary>
	private void CountInactivity(double delta)
	{
		if (_player == null || _player.IsStepping || IsFlightBusy)	// no se duerme con la pregunta abierta
			ResetInactivity();
		else
			_inactiveTime += delta;
	}

	/// <summary>Quieto en <c>wait</c>: si toca, una animación de idle o a dormir.</summary>
	private void RestWhenDue()
	{
		if (_inactiveTime < _nextRestAt || IsSummoning || _recalling)
			return;
		bool sleepy = _inactiveTime >= SleepAfterSeconds;
		_nextRestAt = (System.Math.Floor(_inactiveTime / IdleEverySeconds) + 1) * IdleEverySeconds;
		if (!sleepy)
			_nextRestAt = System.Math.Min(_nextRestAt, SleepAfterSeconds);
		if (sleepy && _view.HasAction(SleepRole))
		{
			PlayRole(SleepRole);
			return;
		}
		var available = new List<string>();
		foreach (string role in IdleRoles)
		{
			if (_view.HasAction(role))
				available.Add(role);
		}
		if (available.Count > 0)
			PlayRole(available[(int)(GD.Randi() % (uint)available.Count)]);
	}

	/// <summary>Si duerme, se levanta deprisa. No hace nada si está despierto o ya se levanta.</summary>
	private void WakeUp()
	{
		if (!IsSleeping || IsWakingUp)
			return;
		string end = _species?.Visual.GetRole(SleepRole)?.End;
		double length = end == null ? 0 : _view.GetClipLength(end);
		_view.EndAction();
		if (IsWakingUp)
			_view.AnimationSpeed = (float)Mathf.Max(length / WakeUpSeconds, 1.0);
	}

	/// <summary>El jugador apareció en otro sitio o el Pokémon acaba de salir: despierto y con la cuenta a cero.</summary>
	private void ResetRest()
	{
		ResetInactivity();
		_roarOnWake = false;
		if (IsSleeping)
			PlayRole("wait");
	}
}
