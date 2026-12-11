using Belium.Integration.Wind;
using Belium.World.Environment;
using Godot;

namespace Belium.World.Water;

/// <summary>
/// Va en la malla de agua (MeshInstance3D con Shaders/water_*.gdshader). Lee el viento global y le pasa al shader
/// el viento con inercia (<c>sea_wind</c>) y su dirección (<c>sea_direction</c>) como instance uniforms, así cada
/// masa de agua tiene su propio ritmo con el mismo material. Las arrugas finas y las ráfagas las lee el shader
/// directamente de los uniforms globales del viento (responden al instante).
/// Sin este nodo, o en el editor, el shader usa el viento global sin inercia.
/// Con <see cref="ReflectsActors"/> el agua refleja a los personajes en sprite (Docs/reflejo_agua.md): entra en el
/// grupo <see cref="ReflectiveGroup"/> (lo busca <see cref="WaterReflectionCaster3D"/>) y pone a 1 el instance
/// uniform <c>actor_reflection</c> del shader.
/// </summary>
public partial class WaterSurface3D : MeshInstance3D
{
	private static readonly StringName SeaWind = "sea_wind";
	private static readonly StringName SeaDirection = "sea_direction";
	private static readonly StringName SeaClock = "sea_clock";
	private static readonly StringName ActorReflection = "actor_reflection";

	/// <summary>Grupo de las aguas que reflejan personajes (lo lee WaterReflectionCaster3D; vale con streaming).</summary>
	public const string ReflectiveGroup = "reflective_water";

	/// <summary>
	/// Refleja a los personajes en sprite que se acercan (Cynthia en la orilla; más adelante, surf). Hoy solo el
	/// estanque de Hojaverde. Se puede cambiar en juego.
	/// </summary>
	[Export]
	public bool ReflectsActors
	{
		get => _reflectsActors;
		set
		{
			_reflectsActors = value;
			if (IsInsideTree())
				ApplyReflection();
		}
	}

	/// <summary>Segundos que tarda el oleaje en crecer cuando sube el viento.</summary>
	[Export(PropertyHint.Range, "0.0,60.0,0.5,suffix:s")] public float RiseSeconds { get; set; } = 6f;
	/// <summary>Segundos que tarda en calmarse cuando baja (el agua se calma más despacio de lo que se agita).</summary>
	[Export(PropertyHint.Range, "0.0,120.0,0.5,suffix:s")] public float FallSeconds { get; set; } = 14f;
	/// <summary>Segundos que tarda el oleaje en girar hacia una dirección nueva del viento.</summary>
	[Export(PropertyHint.Range, "0.0,60.0,0.5,suffix:s")] public float TurnSeconds { get; set; } = 8f;
	/// <summary>Multiplica el viento que recibe esta agua (abrigo de árboles o casas &lt; 1, campo abierto &gt; 1).</summary>
	[Export(PropertyHint.Range, "0.0,3.0,0.05")] public float Exposure { get; set; } = 1f;
	/// <summary>Velocidad del oleaje sin viento (1 = velocidad física). El reloj avanza a Calm + PerWind × viento.</summary>
	[Export(PropertyHint.Range, "0.0,2.0,0.01")] public float CalmWaveSpeed { get; set; } = 1f;
	/// <summary>Velocidad que suma cada unidad de viento (1 = brisa moderada).</summary>
	[Export(PropertyHint.Range, "0.0,2.0,0.01")] public float WaveSpeedPerWind { get; set; } = 0f;
	[Export(PropertyHint.Range, "0.1,4.0,0.01")] public float MaxWaveSpeed { get; set; } = 1.6f;

	private double _clock;
	private bool _reflectsActors;

	private readonly SeaState _sea = new();
	private IWindProvider _wind;

	public override void _Ready()
	{
		_wind = new WindAutoloadReader(this);
		ApplyReflection();
		Publish();
	}

	private void ApplyReflection()
	{
		if (_reflectsActors)
			AddToGroup(ReflectiveGroup);
		else if (IsInGroup(ReflectiveGroup))
			RemoveFromGroup(ReflectiveGroup);
		SetInstanceShaderParameter(ActorReflection, _reflectsActors ? 1f : 0f);
	}

	public override void _Process(double delta)
	{
		_sea.RiseSeconds = RiseSeconds;
		_sea.FallSeconds = FallSeconds;
		_sea.TurnSeconds = TurnSeconds;
		_sea.Step((float)delta, _wind.GetWindVector() * Exposure);
		_clock += delta * Mathf.Min(CalmWaveSpeed + WaveSpeedPerWind * _sea.Wind, MaxWaveSpeed);
		if (_clock > 100000.0) _clock -= 100000.0;
		Publish();
	}

	private void Publish()
	{
		SetInstanceShaderParameter(SeaWind, _sea.Wind);
		SetInstanceShaderParameter(SeaDirection, _sea.Direction);
		SetInstanceShaderParameter(SeaClock, (float)_clock);
	}
}
