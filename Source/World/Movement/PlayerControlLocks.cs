using System;
using System.Collections.Generic;
using Godot;

namespace Belium.World.Movement;

/// <summary>
/// Bloqueos globales del control de los jugadores del overworld, por motivo (<c>menu</c>, <c>dialogue</c>,
/// <c>battle</c>…). Mientras haya al menos un motivo activo, ningún jugador lee el teclado: el paso en curso
/// termina en su casilla y el personaje se queda quieto. No pausa el árbol ni el reloj del juego.
///
/// Es independiente de <see cref="OverworldPlayer3D.ControlEnabled"/> (puertas, cinemáticas): cada sistema
/// suelta solo su propio motivo, así cerrar el menú no devuelve el control a mitad de una puerta.
/// Desde GDScript se usa a través del autoload <c>ControlJugador</c> (<see cref="PlayerControlService"/>).
/// </summary>
public static class PlayerControlLocks
{
	private static readonly HashSet<StringName> Reasons = new();

	/// <summary>Se emite al pasar de libre a bloqueado o al revés.</summary>
	public static event Action<bool> LockedChanged;

	/// <summary>Hay algún motivo activo: los jugadores no se mueven por teclado.</summary>
	public static bool IsLocked => Reasons.Count > 0;

	public static bool IsLockedBy(StringName reason) => Reasons.Contains(reason);

	/// <summary>Activa o suelta un motivo. Repetir la misma llamada no hace nada.</summary>
	public static void Set(StringName reason, bool locked)
	{
		if (reason == null || reason.IsEmpty)
			return;
		bool wasLocked = IsLocked;
		if (locked)
			Reasons.Add(reason);
		else
			Reasons.Remove(reason);
		if (wasLocked != IsLocked)
			LockedChanged?.Invoke(IsLocked);
	}

	/// <summary>Suelta todos los motivos (p. ej. al volver al título).</summary>
	public static void Clear()
	{
		bool wasLocked = IsLocked;
		Reasons.Clear();
		if (wasLocked)
			LockedChanged?.Invoke(false);
	}

	public static StringName[] GetReasons()
	{
		var copy = new StringName[Reasons.Count];
		Reasons.CopyTo(copy);
		return copy;
	}
}
