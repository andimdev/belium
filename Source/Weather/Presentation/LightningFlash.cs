using System;
using Godot;

namespace Belium.Weather.Presentation;

/// <summary>
/// Rayos: un pulso gradual de luz sobre todo el mapa y después el trueno. Pensado para no dañar a personas
/// fotosensibles: sube y baja poco a poco, nunca hay dos en menos de <see cref="ShortestGap"/> s ni se blanquea la pantalla,
/// y con <see cref="Soft"/> casi no se nota la luz.
/// </summary>
public sealed class LightningFlash
{
	private const float Rise = 0.14f;
	private const float Fall = 0.65f;
	private const float ShortestGap = 1.6f;
	private const float LightEnergy = 0.55f;
	private const float SoftFactor = 0.18f;
	private static readonly Vector2 Gap = new(4f, 13f);

	private readonly Random _random = new();
	private DirectionalLight3D _light;
	private float _wait = 3f;
	private float _age = 10f;
	private float _power;

	/// <summary>Cayó un rayo: 0 lejos, 1 encima.</summary>
	public event Action<float> Struck;

	public bool Soft { get; set; }
	/// <summary>Luz del destello ahora, de 0 a 1.</summary>
	public float Level { get; private set; }

	public void AddTo(Node3D parent)
	{
		_light = new DirectionalLight3D
		{
			Name = "Lightning",
			LightColor = new Color(0.78f, 0.84f, 1f),
			LightSpecular = 0.2f,
			ShadowEnabled = false,
			SkyMode = DirectionalLight3D.SkyModeEnum.LightOnly,
			Visible = false,
		};
		parent.AddChild(_light);
	}

	/// <param name="strength">Fuerza de la tormenta eléctrica aquí; 0 = no caen rayos.</param>
	public void Update(float strength, float delta)
	{
		_age += delta;
		_wait -= delta;
		if (strength > 0.05f && _wait <= 0f)
			Strike(strength);
		float pulse = _age < Rise
			? Mathf.SmoothStep(0f, 1f, _age / Rise)
			: Mathf.Pow(Mathf.Clamp(1f - (_age - Rise) / Fall, 0f, 1f), 2f);
		Level = pulse * _power * (Soft ? SoftFactor : 1f);
		_light.Visible = Level > 0.002f;
		_light.LightEnergy = Level * LightEnergy;
	}

	private void Strike(float strength)
	{
		float near = _random.NextSingle();
		_power = Mathf.Lerp(0.45f, 1f, near) * strength;
		_age = 0f;
		_wait = Mathf.Max(Mathf.Lerp(Gap.X, Gap.Y, _random.NextSingle()), ShortestGap);
		_light.RotationDegrees = new Vector3(-Mathf.Lerp(45f, 70f, _random.NextSingle()), _random.NextSingle() * 360f, 0f);
		Struck?.Invoke(near);
	}
}
