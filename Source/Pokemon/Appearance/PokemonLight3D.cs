using System.Collections.Generic;
using Belium.Pokemon.Species;
using Belium.World.Environment;
using Belium.World.Movement;
using Godot;

namespace Belium.Pokemon.Appearance;

/// <summary>
/// Luz que da un Pokémon a su alrededor (<c>visual.light</c> de su json), de cualquier tipo. Se enciende y se apaga a la
/// vez que las luces del mapa (<see cref="MapNightLights"/>).
/// <para>
/// Es una sola luz y sale del Pokémon: lo más claro es él y se apaga poco a poco al alejarse. Si sigue a alguien
/// (<see cref="Focus"/>), alcanza más para alumbrar también por delante: los metros de <c>area_m</c> se cuentan desde un punto
/// cercano al jugador, no desde el Pokémon. No poner otra luz junto al jugador: parecería que la da él (Andi, 2026-12-26).
/// </para>
/// <para>
/// Con <c>is_uniform: false</c> parpadea: la intensidad y el área tiemblan y dan un salto con cada chasquido, los mismos de
/// su llama si la tiene. Con <c>true</c> queda fija.
/// </para>
/// La crea <see cref="PokemonView3D"/>. Es hermana del modelo, como <see cref="PokemonFlame3D"/>.
/// </summary>
public partial class PokemonLight3D : Node3D
{
	private const float ShowSeconds = 0.4f;	// al salir de la Poké Ball

	/// <summary>Parte de la distancia hasta <see cref="Focus"/> desde la que se cuentan los metros del área.</summary>
	private const float ReachShare = 0.72f;
	/// <summary>Tope de esos metros de más, en partes del área: un área pequeña sigue siendo pequeña.</summary>
	private const float MaxExtraOfArea = 0.85f;
	/// <summary>
	/// Altura de la luz, en partes del área: si va muy baja, el suelo lejano la recibe de canto y no se ve, y el propio
	/// Pokémon queda oscuro por arriba.
	/// </summary>
	private const float HeightOfArea = 0.35f;
	private const float MinHeight = 1.5f;
	private const float MaxHeight = 3.2f;

	/// <summary>
	/// Marca de esta luz para <c>character_sprite_lit.gdshader</c> (POKEMON_LIGHT_MARK = 2 × este valor), que así aclara menos al
	/// jugador sin cambiar cómo recibe las demás luces. Ninguna otra luz debe usar este valor de light_specular.
	/// </summary>
	private const float SpriteMark = 0.23f;

	/// <summary>Energía de cada <c>strength</c> (calibrada con <c>Tools/Pokemon/test_light_area.gd</c>).</summary>
	private static readonly Dictionary<string, float> Strengths = new()
	{
		["low"] = 1.7f,
		["mid-low"] = 2.6f,
		["medium"] = 3.6f,
		["mid-high"] = 4.8f,
		["high"] = 6.2f,
	};

	/// <summary>Colores como luz, no como pintura: un amarillo puro se vería verdoso sobre el suelo.</summary>
	private static readonly Dictionary<string, Color> NamedColors = new()
	{
		["white"] = new Color(1f, 0.96f, 0.9f),
		["yellow"] = new Color(1f, 0.74f, 0.32f),
		["orange"] = new Color(1f, 0.52f, 0.2f),
		["red"] = new Color(1f, 0.24f, 0.16f),
		["pink"] = new Color(1f, 0.5f, 0.72f),
		["purple"] = new Color(0.66f, 0.4f, 1f),
		["blue"] = new Color(0.28f, 0.52f, 1f),
		["cyan"] = new Color(0.4f, 0.9f, 1f),
		["green"] = new Color(0.45f, 1f, 0.5f),
	};

	private readonly MapNightLights _mapLights = new();
	private readonly List<MeshInstance3D> _meshes = new();
	private IReadOnlyList<PokemonFlame3D> _fires;
	private Node3D _model;
	private OmniLight3D _light;
	private float _energy;
	private float _area;
	private Color _mainColor;
	private Color _secondColor;
	private bool _uniform;
	private float _night;	// 0 apagada, 1 encendida (fundido de las luces del mapa)
	private float _shown;	// 0 en la Poké Ball, 1 fuera
	private bool _started;
	private float _time;
	private float _crackle;
	private float _untilPop;

	/// <summary>A quien sigue el Pokémon (el jugador): la luz alcanza también por delante de él. Null = solo alrededor del Pokémon.</summary>
	public Node3D Focus { get; set; }

	/// <summary>Está dando luz ahora.</summary>
	public bool IsLit => _light.Visible;

	/// <summary>Energía actual (pruebas).</summary>
	public float CurrentEnergy => _light.LightEnergy;

	/// <summary>Crea la luz de una especie como hija de <paramref name="owner"/>, o null si no da luz.</summary>
	public static PokemonLight3D Attach(Node3D owner, Node3D model, PokemonLightData data, IReadOnlyList<PokemonFlame3D> fires)
	{
		if (Engine.IsEditorHint() || data is not { EmitsLight: true } || data.AreaMeters <= 0f)
			return null;
		var light = new PokemonLight3D { Name = "Light", TopLevel = true };
		light.Setup(model, data, fires);
		owner.AddChild(light, true);	// nombre legible (Light2) si la de la especie anterior aún no se ha borrado
		return light;
	}

	private void Setup(Node3D model, PokemonLightData data, IReadOnlyList<PokemonFlame3D> fires)
	{
		_model = model;
		_fires = fires;
		_area = data.AreaMeters;
		_uniform = data.IsUniform;
		if (!Strengths.TryGetValue(data.Strength, out _energy))
		{
			_energy = Strengths["medium"];
			GD.PushWarning($"PokemonLight3D: visual.light.strength «{data.Strength}» no existe ({string.Join(", ", Strengths.Keys)}); se usa medium.");
		}
		var colors = new List<Color>();
		foreach (string name in data.Colors)
			colors.Add(ParseColor(name));
		_mainColor = colors.Count > 0 ? colors[0] : NamedColors["white"];
		_secondColor = _mainColor;
		if (colors.Count > 1)
		{
			_secondColor = Colors.Black;
			for (int i = 1; i < colors.Count; i++)
				_secondColor += colors[i] / (colors.Count - 1);
		}
		foreach (Node node in model.FindChildren("*", "MeshInstance3D", true, false))
			_meshes.Add((MeshInstance3D)node);
		_time = GD.Randf() * 200f;
		_light = new OmniLight3D
		{
			Name = "Omni",
			ShadowEnabled = false,
			LightSpecular = SpriteMark,
			LightVolumetricFogEnergy = 0f,
			OmniAttenuation = 0.8f,	// lo más claro queda en el Pokémon y aún se ve por delante del jugador
			OmniRange = _area,
			DistanceFadeEnabled = true,
			DistanceFadeBegin = 35f,
			DistanceFadeLength = 10f,
			Visible = false,
		};
		AddChild(_light);
	}

	private static Color ParseColor(string name)
	{
		string key = (name ?? "").Trim().ToLowerInvariant();
		if (NamedColors.TryGetValue(key, out Color color))
			return color;
		if (Color.HtmlIsValid(key))
			return Color.FromHtml(key);
		GD.PushWarning($"PokemonLight3D: visual.light.colors «{name}» no existe ({string.Join(", ", NamedColors.Keys)} o #rrggbb); se usa white.");
		return NamedColors["white"];
	}

	public override void _Ready()
	{
		ProcessPriority = 106;	// después de PokemonFlame3D
		ProcessMode = ProcessModeEnum.Always;	// las luces del mapa también se funden con el juego en pausa
	}

	public override void _ExitTree()
	{
		foreach (PokemonFlame3D fire in _fires)
			if (IsInstanceValid(fire))
				fire.GlowWeight = 1f;
	}

	public override void _Process(double delta)
	{
		bool known = _mapLights.Known;
		_mapLights.Update(GetTree(), delta);
		float target = _mapLights.On ? 1f : 0f;
		if (!known || _mapLights.FadeSeconds <= 0f)
			_night = target;	// al cargar el mapa, sus luces tampoco se funden
		else
			_night = Mathf.MoveToward(_night, target, (float)delta / _mapLights.FadeSeconds);

		bool outside = IsOutside();
		_shown = !outside ? 0f : _started ? Mathf.MoveToward(_shown, 1f, (float)delta / ShowSeconds) : 1f;
		_started = true;
		float blend = (0.5f - 0.5f * Mathf.Cos(Mathf.Pi * _night)) * _shown;	// misma curva que el mapa
		foreach (PokemonFlame3D fire in _fires)
			if (IsInstanceValid(fire))
				fire.GlowWeight = 1f - blend;	// de noche la sustituye esta luz
		_light.Visible = blend > 0f;
		if (!_light.Visible)
			return;

		float reach = PlaceLight();
		float flicker = 1f;
		float mix = 0.3f;
		if (!_uniform)
		{
			UpdateFlicker((float)delta);
			flicker = 0.88f + 0.09f * Mathf.Sin(_time * 3.1f) + 0.09f * Mathf.Sin(_time * 11f + 0.7f)
				+ 0.06f * Mathf.Sin(_time * 23.7f + 1.3f) + 0.45f * _crackle;
			mix = Mathf.Clamp(0.25f + 0.1f * Mathf.Sin(_time * 1.7f) + 0.4f * _crackle, 0f, 0.75f);
		}
		float energy = _energy * flicker * blend;
		// Más alta alumbra menos el suelo que tiene debajo: con esto, el mismo strength brilla igual con 2 m que con 12 m.
		_light.LightEnergy = energy * Mathf.Sqrt(AreaHeight);
		// El radio se mide en el suelo: la luz está en alto y su esfera tiene que ser algo mayor.
		_light.OmniRange = new Vector2(reach, AreaHeight).Length() * Mathf.Lerp(1f, flicker, 0.25f);
		_light.LightColor = _mainColor.Lerp(_secondColor, mix);
	}

	/// <summary>Se ve y no está saliendo de su Poké Ball ni volviendo (que le pone un material_overlay).</summary>
	private bool IsOutside()
	{
		if (!IsInstanceValid(_model) || !_model.IsInsideTree() || !_model.IsVisibleInTree())
			return false;
		foreach (MeshInstance3D mesh in _meshes)
			if (IsInstanceValid(mesh) && mesh.MaterialOverlay != null)
				return false;
		return true;
	}

	private float AreaHeight => Mathf.Clamp(_area * HeightOfArea, MinHeight, MaxHeight);

	/// <summary>Pone el foco encima del Pokémon y devuelve hasta dónde alumbra el suelo, en metros.</summary>
	private float PlaceLight()
	{
		Vector3 ground = _model.GlobalPosition;
		float reach = _area;
		if (IsInstanceValid(Focus) && Focus.IsInsideTree())
		{
			// La posición visual: la del nodo avanza a saltos con cada tick de física y la luz temblaría.
			Vector3 ahead = (Focus is OverworldPlayer3D player ? player.GetVisualPosition() : Focus.GlobalPosition) - ground;
			float distance = new Vector2(ahead.X, ahead.Z).Length();
			reach += Mathf.Min(distance * ReachShare, _area * MaxExtraOfArea);
		}
		_light.GlobalPosition = ground + Vector3.Up * AreaHeight;
		return reach;
	}

	/// <summary>Chasquidos de la llama o, sin ella, propios a intervalos irregulares.</summary>
	private void UpdateFlicker(float delta)
	{
		_time += delta;
		if (_fires.Count > 0 && IsInstanceValid(_fires[0]))
		{
			_crackle = _fires[0].Crackle;
			return;
		}
		_untilPop -= delta;
		if (_untilPop <= 0f)
		{
			_untilPop = 0.15f + 1.05f * GD.Randf() * GD.Randf() + 0.1f * GD.Randf();
			_crackle = Mathf.Max(_crackle, 0.45f + 0.55f * GD.Randf());
		}
		else
		{
			_crackle *= Mathf.Exp(-delta / 0.11f);
		}
	}
}
