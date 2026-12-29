using Godot;

namespace Belium.World.Vegetation;

/// <summary>
/// Algo que, además del jugador, pisa la hierba alta (por ahora el Pokémon seguidor). Se apunta al grupo
/// <see cref="GrassInteraction3D.ActorGroup"/>; GrassInteraction3D abre la hierba bajo él (global_grass_actor_2),
/// publica sus pisadas y lanza las mini hojas.
/// </summary>
public interface IGrassActor
{
	/// <summary>Está en el mundo y visible (si no, no pisa nada).</summary>
	bool GrassActive { get; }
	/// <summary>Punto de apoyo en el suelo.</summary>
	Vector3 GrassPosition { get; }
	/// <summary>Radio (m) en que la hierba se abre bajo él; también separa sus pisadas izquierda y derecha.</summary>
	float GrassRadius { get; }
	/// <summary>Va corriendo (menos pisadas por casilla, hojas con más fuerza).</summary>
	bool GrassRunning { get; }
	/// <summary>Está en el aire (saltando): no aplasta la hierba ni la pisa hasta que cae.</summary>
	bool GrassAirborne => false;
}
