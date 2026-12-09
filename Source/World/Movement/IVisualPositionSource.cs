using Godot;

namespace Belium.World.Movement;

/// <summary>
/// Personaje que se mueve en la física pero se dibuja interpolado entre los dos últimos ticks.
/// La cámara (<see cref="Belium.World.Camera.FixedFollowCamera3D"/>) sigue esta posición y no la física,
/// así no da «tumbos» aunque un fotograma reciba 0 o 2 ticks.
/// </summary>
public interface IVisualPositionSource
{
	/// <summary>Posición del cuerpo para dibujar este fotograma.</summary>
	Vector3 GetVisualPosition();
}
