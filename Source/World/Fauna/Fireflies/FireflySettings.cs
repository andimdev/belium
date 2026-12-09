using Godot;

namespace Belium.World.Fauna.Fireflies;

/// <summary>Valores de comportamiento de la nube de luciérnagas (los rellena <see cref="Fireflies3D"/>).</summary>
public sealed class FireflySettings
{
	// Horario
	public float StartHour = 19f;
	public float EndHour = 6f;
	public float StaggerHours = 0.6f;
	public float AppearSeconds = 2.5f;
	// Cantidad
	public int BaseCount = 60;
	public float MoonlessMultiplier = 1.35f;
	public float AreaSize = 56f;
	// Vuelo
	public float MinHeight = 0.35f;
	public float MaxHeight = 2f;
	public float WanderSpeed = 0.35f;
	public float DriftAmplitude = 0.7f;
	public float DriftVertical = 0.3f;
	public Vector2 PirouetteInterval = new(5f, 16f);
	public Vector2 PirouetteRadius = new(0.18f, 0.5f);
	public Vector2 DartInterval = new(2.5f, 9f);
	public Vector2 DartStrength = new(1.6f, 3.6f);
	// Huida de los personajes
	public float FleeRadius = 1.6f;
	public float FleeSpeed = 3f;
	public float FleeKick = 14f;
	// Brillo
	public float PulseMinSeconds = 3f;
	public float PulseMaxSeconds = 15f;
	public Vector2 RestBrightness = new(0.05f, 0.25f);
	public Vector2 PeakBrightness = new(0.65f, 1f);
	public float MoonlessBrightness = 1.15f;
	// Depuración
	public bool ForceNight;

	public int MaxCount => Mathf.CeilToInt(BaseCount * MoonlessMultiplier);
}
