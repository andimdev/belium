using System;
using Belium.Pokemon.Species;
using Godot;

namespace Belium.Pokemon.Playback;

/// <summary>
/// Reproduce los roles de <c>visual.animations</c> sobre un AnimationPlayer. Un rol de clip suelto se reproduce y,
/// si no es bucle, al terminar vuelve al reposo. Un rol por fases va <c>start → main → loop</c> y se queda en
/// <c>loop</c> hasta <see cref="End"/>; entonces reproduce <c>end</c> y vuelve al reposo. Sin <c>loop</c>, las fases
/// siguen solas hasta <c>end</c>. Las fases que falten se saltan.
///
/// Clase normal (sin nodo): el nodo <see cref="PokemonView3D"/> la crea y le pasa los eventos del AnimationPlayer.
/// </summary>
public sealed class PokemonActionPlayer
{
	public enum Phase { None, Start, Main, Loop, End }

	private readonly AnimationPlayer _player;
	private readonly Func<string, string> _resolveClip;
	private PokemonVisualData _visual;

	private string _role = "";
	private PokemonAnimationRole _current;
	private Phase _phase = Phase.None;
	private string _clip = "";

	/// <summary>Se emite al llegar a la fase <c>loop</c> de un rol (p. ej. el ataque ya está cargando).</summary>
	public event Action<string> Looping;

	/// <summary>Se emite cuando un rol termina del todo (tras <c>end</c>, o al acabar un clip suelto sin bucle).</summary>
	public event Action<string> Finished;

	/// <summary>Rol al que se vuelve al terminar otro. Vacío = quedarse en la última pose.</summary>
	public string RestRole { get; set; } = "wait";

	/// <summary>Mezcla al encadenar fases, en segundos.</summary>
	public double PhaseBlend { get; set; } = 0.1;

	public string CurrentRole => _role;
	public Phase CurrentPhase => _phase;

	public PokemonActionPlayer(AnimationPlayer player, PokemonVisualData visual, Func<string, string> resolveClip)
	{
		_player = player;
		_visual = visual;
		_resolveClip = resolveClip;
	}

	/// <summary>
	/// Cambia los datos de especie con el modelo ya cargado (cambio de forma). Un rol en curso sigue con su versión de
	/// la forma nueva (llamar a <see cref="Refresh"/> después); si esa forma no lo tiene, vuelve al reposo.
	/// </summary>
	public void SetVisual(PokemonVisualData visual)
	{
		_visual = visual;
		if (_current == null)
			return;
		PokemonAnimationRole role = visual?.GetRole(_role);
		if (role != null)
		{
			_current = role;
			return;
		}
		Reset();
		Play(RestRole, 0);
	}

	/// <summary>True si la especie tiene ese rol con algún clip.</summary>
	public bool HasRole(string role) => _visual?.GetRole(role) != null;

	/// <summary>Empieza un rol desde su primera fase. False si la especie no lo tiene.</summary>
	public bool Play(string role, double blend)
	{
		PokemonAnimationRole found = _visual?.GetRole(role);
		if (found == null)
			return false;
		_role = role;
		_current = found;
		_phase = Phase.None;
		Advance(blend);
		return true;
	}

	/// <summary>
	/// Pide el final del rol en curso: salta a <c>end</c> (o termina si no hay). False si no hay rol en curso o ya
	/// está terminando.
	/// </summary>
	public bool End(double blend)
	{
		if (_current == null || _phase == Phase.None || _phase == Phase.End)
			return false;
		if (_current.End != null && PlayPhase(Phase.End, _current.End, blend))
			return true;
		Finish();
		return true;
	}

	/// <summary>Vuelve a poner el clip de la fase actual (tras cambiar de variante, el nombre real cambia).</summary>
	public void Refresh()
	{
		if (_current == null || _phase == Phase.None)
			return;
		string name = ClipOf(_phase);
		string clip = name == null ? "" : _resolveClip(name);
		if (clip.Length > 0 && clip != _clip)
		{
			double position = _player.CurrentAnimationPosition;
			_clip = clip;
			_player.Play(clip, 0);
			_player.Seek(Math.Min(position, _player.CurrentAnimationLength), true);
		}
	}

	/// <summary>Llamar desde <c>AnimationPlayer.AnimationFinished</c>.</summary>
	public void OnClipFinished(StringName clip)
	{
		if (_current == null || clip != _clip)
			return;
		switch (_phase)
		{
			case Phase.Start:
			case Phase.Main:
				Advance(PhaseBlend);
				break;
			case Phase.Loop:
				_player.Play(_clip, 0);	// el clip de loop no estaba marcado como bucle: repetir a mano
				break;
			case Phase.End:
				Finish();
				break;
		}
	}

	/// <summary>Olvida el rol en curso sin emitir nada (al cambiar de modelo).</summary>
	public void Reset()
	{
		_role = "";
		_current = null;
		_phase = Phase.None;
		_clip = "";
	}

	private void Advance(double blend)
	{
		for (Phase next = _phase + 1; next <= Phase.Loop; next++)
		{
			string name = ClipOf(next);
			if (name == null || !PlayPhase(next, name, blend))
				continue;
			if (next == Phase.Loop)
				Looping?.Invoke(_role);
			else if (next == Phase.Main && !_current.IsPhased && IsLooping(_clip))
				return;	// clip suelto en bucle (walk, wait…): no termina nunca
			return;
		}
		// Sin loop: las fases que quedaban ya pasaron.
		if (_current.End != null && _phase != Phase.End && PlayPhase(Phase.End, _current.End, blend))
			return;
		Finish();
	}

	private bool PlayPhase(Phase phase, string name, double blend)
	{
		string clip = _resolveClip(name);
		if (clip.Length == 0)
		{
			GD.PushWarning($"PokemonActionPlayer: el rol «{_role}» pide el clip «{name}», que el modelo no tiene.");
			return false;
		}
		_phase = phase;
		_clip = clip;
		_player.Play(clip, blend);
		return true;
	}

	private void Finish()
	{
		string role = _role;
		Reset();
		Finished?.Invoke(role);
		if (!string.IsNullOrEmpty(RestRole) && role != RestRole && _current == null)
			Play(RestRole, PhaseBlend);
	}

	private bool IsLooping(string clip) =>
		_player.GetAnimation(clip) is { } anim && anim.LoopMode != Animation.LoopModeEnum.None;

	private string ClipOf(Phase phase) => phase switch
	{
		Phase.Start => _current.Start,
		Phase.Main => _current.Main,
		Phase.Loop => _current.Loop,
		Phase.End => _current.End,
		_ => null,
	};
}
