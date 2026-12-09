using Godot;

namespace Belium.World.Water;

/// <summary>
/// Estado del oleaje de una masa de agua: sigue al viento con inercia, como el agua real.
/// El oleaje crece en <see cref="RiseSeconds"/> cuando el viento sube y se calma más despacio
/// (<see cref="FallSeconds"/>) cuando baja; la dirección gira suave. Clase pura: se prueba sin escena.
/// </summary>
public sealed class SeaState
{
	public float RiseSeconds { get; set; } = 6f;
	public float FallSeconds { get; set; } = 14f;
	public float TurnSeconds { get; set; } = 8f;

	/// <summary>Viento efectivo que ve el agua (misma escala que la fuerza del autoload Viento: 1 = brisa moderada).</summary>
	public float Wind { get; private set; }
	public Vector2 Direction { get; private set; } = new(0.7071f, 0.7071f);
	private bool _initialized;

	/// <summary>Avanza <paramref name="delta"/> segundos hacia el viento <paramref name="windVector"/> (XZ = dirección × fuerza).</summary>
	public void Step(float delta, Vector3 windVector)
	{
		var flat = new Vector2(windVector.X, windVector.Z);
		float strength = flat.Length();
		if (!_initialized)
		{
			Wind = strength;
			if (strength > 0.0001f) Direction = flat / strength;
			_initialized = true;
			return;
		}

		float tau = strength > Wind ? RiseSeconds : FallSeconds;
		Wind += (strength - Wind) * Blend(delta, tau);

		if (strength > 0.0001f)
		{
			var target = flat / strength;
			var mixed = Direction.Lerp(target, Blend(delta, TurnSeconds));
			if (mixed.LengthSquared() > 0.000001f) Direction = mixed.Normalized();
		}
	}

	private static float Blend(float delta, float tau) => tau <= 0.0001f ? 1f : 1f - Mathf.Exp(-delta / tau);
}
