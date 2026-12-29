using Godot;

namespace Belium.World.Movement;

/// <summary>
/// Trayectoria vertical de un salto al pie de un desnivel: sube <see cref="Apex"/> metros sobre el punto de partida y cae
/// hasta quedar <see cref="Drop"/> metros por debajo. La usan el jugador y el Pokémon seguidor, cada uno con su altura y su
/// gravedad; el avance horizontal es uniforme y lo pone quien salta.
/// </summary>
public readonly struct LedgeJumpArc
{
	/// <summary>Metros que baja el terreno.</summary>
	public float Drop { get; }
	/// <summary>Metros que sube por encima del punto de partida.</summary>
	public float Apex { get; }
	public float Gravity { get; }
	/// <summary>Segundos subiendo.</summary>
	public float RiseTime { get; }
	/// <summary>Segundos cayendo.</summary>
	public float FallTime { get; }
	public float Duration => RiseTime + FallTime;

	public LedgeJumpArc(float drop, float apex, float gravity)
	{
		Drop = Mathf.Max(drop, 0f);
		Apex = Mathf.Max(apex, 0.01f);
		Gravity = Mathf.Max(gravity, 0.1f);
		RiseTime = Mathf.Sqrt(2f * Apex / Gravity);
		FallTime = Mathf.Sqrt(2f * (Apex + Drop) / Gravity);
	}

	/// <summary>Altura respecto al punto de partida a los <paramref name="time"/> segundos: 0 al salir, −Drop al caer.</summary>
	public float HeightAt(float time)
	{
		float fromApex = Mathf.Clamp(time, 0f, Duration) - RiseTime;
		return Apex - 0.5f * Gravity * fromApex * fromApex;
	}
}
