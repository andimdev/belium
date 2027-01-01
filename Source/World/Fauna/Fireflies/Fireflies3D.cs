using System.Collections.Generic;
using Belium.Graphics;
using Belium.Integration.Sky3D;
using Belium.Integration.Terrain3D;
using Belium.Integration.Wind;
using Belium.World.Actors;
using Belium.World.Environment;
using Godot;
using Godot.Collections;

namespace Belium.World.Fauna.Fireflies;

/// <summary>
/// Luciérnagas nocturnas que siguen la hora de Sky3D.
/// <list type="bullet">
/// <item>Aparecen poco a poco desde StartHour y se van hacia EndHour. Con el autoload Clima, el horario es el de la estación (NightHours).</item>
/// <item>Son más abundantes sin luna (se lee la energía real de MoonLight de Sky3D).</item>
/// <item>Un MultiMesh para todas, un decal emisivo en el suelo por luciérnaga (capas 19 y 20) y
/// OmniLight3D sin sombra solo para las RealLightCount más cercanas al jugador.</item>
/// <item>Movimiento: deriva + piruetas + tirones; brillo en ciclos de 3 a 15 s.</item>
/// </list>
/// Vuelan en una caja de AreaSize m alrededor del jugador y se envuelven por los bordes.
/// Este nodo solo coordina: la simulación está en <see cref="FireflySwarm"/> y el dibujo en
/// <see cref="FireflySpriteRenderer"/>, <see cref="FireflyGroundGlow"/> y <see cref="FireflyLightPool"/>.
/// </summary>
[Tool]
public partial class Fireflies3D : Node3D
{
	private const uint GroundLayerMask = 1u << 19;   // capa 20 "Ground Decals"
	private const uint FireflyGlowLayer = 1u << 18;  // capa 19 "Firefly Glow": recibe solo el brillo de las luciérnagas
	private const string ShaderPath = "res://Shaders/fireflies.gdshader";

	private bool _enabled = true;
	private const float NoonHour = 12f;

	[Export] public bool Enabled { get => _enabled; set { _enabled = value; if (IsInsideTree()) ApplyVisibility(); } }

	/// <summary>WorldEnvironment con el script Sky3D (hora, sol y luna).</summary>
	[Export(PropertyHint.NodePathValidTypes, "WorldEnvironment")] public NodePath SkyPath { get; set; } = new("../Sky");
	/// <summary>Centro de la nube de luciérnagas (normalmente Cynthia).</summary>
	[Export(PropertyHint.NodePathValidTypes, "Node3D")] public NodePath PlayerPath { get; set; } = new("../World/Player3D");
	[Export(PropertyHint.NodePathValidTypes, "Terrain3D")] public NodePath TerrainPath { get; set; } = new("../Terrain");
	/// <summary>
	/// Nodos bajo los que se buscan colisiones sólidas (CollisionShape3D de un StaticBody3D): edificios, farolas,
	/// buzones... Las luciérnagas no las atraviesan. Por defecto, todas las colisiones del mapa.
	/// </summary>
	[Export] public Array<NodePath> ObstacleRoots { get; set; } = new();
	/// <summary>
	/// Grupo con más raíces de colisiones (las carpetas Collisions de cada zona). Como las zonas se cargan y
	/// descargan, se usa el grupo en vez de NodePath: al entrar o salir un nodo del grupo se vuelve a leer.
	/// </summary>
	[Export] public StringName ObstacleGroup { get; set; } = "firefly_obstacles";
	/// <summary>Formas de esos cuerpos que SÍ se atraviesan, por prefijo de nombre (los árboles).</summary>
	[Export] public string[] PassThroughPrefixes { get; set; } = { "Trees" };
	/// <summary>Formas sueltas extra que tampoco pueden atravesar.</summary>
	[Export] public Array<NodePath> AvoidShapes { get; set; } = new();
	/// <summary>Distancia mínima a la pared de un obstáculo.</summary>
	[Export(PropertyHint.Range, "0.0,2.0,0.05,suffix:m")] public float ObstacleMargin { get; set; } = 0.4f;
	/// <summary>Modelos de suelo que no son Terrain3D: al jugar se les añade la capa 19 «Firefly Glow». No cambia los .glb.</summary>
	[Export] public Array<NodePath> GlowReceivers { get; set; } = new();
	/// <summary>Grupo con más modelos que reciben el brillo (estanque, lago), además de GlowReceivers.</summary>
	[Export] public StringName GlowReceiverGroup { get; set; } = "firefly_glow_receivers";
	/// <summary>Superficies de agua: sobre ellas vuelan por encima del agua y no del fondo. Solo se leen.</summary>
	[Export] public Array<NodePath> WaterSurfaces { get; set; } = new();
	/// <summary>Grupo con más superficies de agua, además de WaterSurfaces.</summary>
	[Export] public StringName WaterGroup { get; set; } = "firefly_water";

	[ExportGroup("Horario")]
	[Export(PropertyHint.Range, "0.0,23.99,0.01")] public float StartHour { get; set; } = 19f;
	[Export(PropertyHint.Range, "0.0,23.99,0.01")] public float EndHour { get; set; } = 6f;
	/// <summary>Horas de juego durante las que van saliendo (o yéndose) una a una.</summary>
	[Export(PropertyHint.Range, "0.0,3.0,0.05")] public float StaggerHours { get; set; } = 0.6f;
	/// <summary>Segundos reales que tarda cada una en encenderse o apagarse.</summary>
	[Export(PropertyHint.Range, "0.1,10.0,0.1")] public float AppearSeconds { get; set; } = 2.5f;

	[ExportGroup("Cantidad")]
	private int _baseCount = 60;
	[Export(PropertyHint.Range, "0,300")] public int BaseCount { get => _baseCount; set { _baseCount = value; _needsRebuild = true; } }
	private float _moonlessMultiplier = 1.35f;
	[Export(PropertyHint.Range, "1.0,3.0,0.01")] public float MoonlessMultiplier { get => _moonlessMultiplier; set { _moonlessMultiplier = value; _needsRebuild = true; } }
	[Export(PropertyHint.Range, "10.0,200.0,1.0,suffix:m")] public float AreaSize { get; set; } = 56f;

	[ExportGroup("Vuelo")]
	[Export(PropertyHint.Range, "0.1,5.0,0.05,suffix:m")] public float MinHeight { get; set; } = 0.35f;
	[Export(PropertyHint.Range, "0.2,8.0,0.05,suffix:m")] public float MaxHeight { get; set; } = 2f;
	[Export(PropertyHint.Range, "0.0,3.0,0.01,suffix:m/s")] public float WanderSpeed { get; set; } = 0.35f;
	[Export(PropertyHint.Range, "0.0,3.0,0.01,suffix:m")] public float DriftAmplitude { get; set; } = 0.7f;
	[Export(PropertyHint.Range, "0.0,2.0,0.01,suffix:m")] public float DriftVertical { get; set; } = 0.3f;
	/// <summary>Cada cuántos segundos (rango) hace una pirueta. 0 en ambos = nunca.</summary>
	[Export] public Vector2 PirouetteInterval { get; set; } = new(5f, 16f);
	[Export] public Vector2 PirouetteRadius { get; set; } = new(0.18f, 0.5f);
	[Export] public Vector2 DartInterval { get; set; } = new(2.5f, 9f);
	[Export] public Vector2 DartStrength { get; set; } = new(1.6f, 3.6f);
	/// <summary>Cuánto las empuja el viento del autoload Viento (0 = nada).</summary>
	[Export(PropertyHint.Range, "0.0,1.0,0.01")] public float WindInfluence { get; set; } = 0.12f;

	[ExportGroup("Huida")]
	/// <summary>Distancia a un personaje (Cynthia, NPCs) a la que se apartan. 0 = no huyen.</summary>
	[Export(PropertyHint.Range, "0.0,5.0,0.05,suffix:m")] public float FleeRadius { get; set; } = 1.6f;
	/// <summary>Velocidad con la que se desplaza su punto de paseo al huir.</summary>
	[Export(PropertyHint.Range, "0.0,10.0,0.1,suffix:m/s")] public float FleeSpeed { get; set; } = 3f;
	/// <summary>Impulso del aleteo de escape (se suma al tirón).</summary>
	[Export(PropertyHint.Range, "0.0,40.0,0.5")] public float FleeKick { get; set; } = 14f;

	[ExportGroup("Brillo")]
	[Export(PropertyHint.Range, "0.5,30.0,0.1,suffix:s")] public float PulseMinSeconds { get; set; } = 3f;
	[Export(PropertyHint.Range, "0.5,30.0,0.1,suffix:s")] public float PulseMaxSeconds { get; set; } = 15f;
	[Export] public Vector2 RestBrightness { get; set; } = new(0.05f, 0.25f);
	[Export] public Vector2 PeakBrightness { get; set; } = new(0.65f, 1f);
	[Export(PropertyHint.Range, "1.0,2.0,0.01")] public float MoonlessBrightness { get; set; } = 1.15f;
	private Color _glowColor = new(0.74f, 1f, 0.20f);
	[Export] public Color GlowColor { get => _glowColor; set { _glowColor = value; _sprites?.SetGlowColor(value); _needsTextures = true; } }
	private float _spriteEnergy = 7f;
	[Export(PropertyHint.Range, "0.0,32.0,0.1")] public float SpriteEnergy { get => _spriteEnergy; set { _spriteEnergy = value; _sprites?.SetEnergy(value); } }
	[Export(PropertyHint.Range, "0.05,2.0,0.01,suffix:m")] public float SpriteSize { get; set; } = 0.42f;

	[ExportGroup("Luz sobre el suelo")]
	private bool _groundGlowEnabled = true;
	[Export] public bool GroundGlow { get => _groundGlowEnabled; set { _groundGlowEnabled = value; _needsRebuild = true; } }
	[Export(PropertyHint.Range, "0.0,8.0,0.01")] public float GroundGlowEnergy { get; set; } = 1.1f;
	[Export(PropertyHint.Range, "0.1,5.0,0.01,suffix:m")] public float GroundGlowRadius { get; set; } = 1.1f;
	[Export(PropertyHint.Range, "0.0,3.0,0.01")] public float GroundGlowSpread { get; set; } = 0.55f;
	[Export(PropertyHint.Layers3DRender)] public uint GroundGlowLayers { get; set; } = GroundLayerMask | FireflyGlowLayer;

	[ExportGroup("Luces reales")]
	private int _realLightCount = 5;
	[Export(PropertyHint.Range, "0,16")] public int RealLightCount { get => _realLightCount; set { _realLightCount = value; _needsRebuild = true; } }
	[Export(PropertyHint.Range, "0.0,8.0,0.01")] public float RealLightEnergy { get; set; } = 0.9f;
	[Export(PropertyHint.Range, "0.5,10.0,0.1,suffix:m")] public float RealLightRange { get; set; } = 3.2f;

	[ExportGroup("Depuracion")]
	/// <summary>Ignora la hora y las muestra siempre (para ajustarlas de día).</summary>
	[Export] public bool DebugForceNight { get; set; }
	/// <summary>Fuerza «noche sin luna» (cantidad máxima).</summary>
	[Export] public bool DebugForceMoonless { get; set; }
	private bool _previewInEditor;
	[Export] public bool PreviewInEditor { get => _previewInEditor; set { _previewInEditor = value; if (IsInsideTree()) ApplyVisibility(); } }

	// Estado leído de Sky3D (solo lectura, útil para depurar).
	/// <summary>Las aleja como si fuera de día. Lo pone el clima con lluvia, nieve, granizo o arena.</summary>
	public bool Sheltered { get; set; }
	public float NightFactor { get; private set; }
	public float MoonlessFactor { get; private set; }
	public int ActiveCount { get; private set; }

	private readonly FireflySettings _settings = new();
	private readonly RandomNumberGenerator _rng = new();
	private readonly FireflyGroundGlow _groundGlow = new();
	private readonly FireflyLightPool _lights = new();
	private readonly ActorTracker _actors = new();
	private ISkyStateProvider _sky;
	private IWindProvider _wind;
	private Terrain3DGateway _terrain;
	private FireflyWorldProbe _probe;
	private FireflySwarm _swarm;
	private FireflySpriteRenderer _sprites;
	private Node3D _player;
	private bool _needsRebuild = true;
	private GraphicsQuality _quality;	// con la que se construyó: decide el brillo en el suelo y las luces
	private bool _needsTextures = true;
	private bool _worldDirty;
	private float _hour;

	public override void _Ready()
	{
		_rng.Seed = IsInsideTree() ? (ulong)(uint)GD.Hash(GetPath()) : 1UL;
		_sky = new Sky3DSkyReader(this, SkyPath ?? new NodePath());
		_wind = new WindAutoloadReader(this);
		_terrain = new Terrain3DGateway(this, TerrainPath ?? new NodePath());
		_probe = new FireflyWorldProbe(_terrain);
		RefreshWorld();
		Rebuild();
		ApplyVisibility();
	}

	public override void _EnterTree()
	{
		if (!Engine.IsEditorHint())
		{
			_actors.Attach(this);
			var tree = GetTree();
			tree.NodeAdded += OnTreeNodeChanged;
			tree.NodeRemoved += OnTreeNodeChanged;
		}
	}

	public override void _ExitTree()
	{
		_needsRebuild = true;
		_actors.Detach();
		if (!Engine.IsEditorHint())
		{
			var tree = GetTree();
			tree.NodeAdded -= OnTreeNodeChanged;
			tree.NodeRemoved -= OnTreeNodeChanged;
		}
	}

	/// <summary>Una zona se cargó o descargó: si trae colisiones, agua o suelo con brillo, se relee el mundo.</summary>
	private void OnTreeNodeChanged(Node node)
	{
		if (_worldDirty)
			return;
		if (IsInGroup(node, ObstacleGroup) || IsInGroup(node, WaterGroup) || IsInGroup(node, GlowReceiverGroup))
			_worldDirty = true;
	}

	private static bool IsInGroup(Node node, StringName group) =>
		group != null && !group.IsEmpty && node.IsInGroup(group);

	/// <summary>Vuelve a leer obstáculos, agua y receptores del brillo (rutas fijas + grupos).</summary>
	private void RefreshWorld()
	{
		_worldDirty = false;
		_probe ??= new FireflyWorldProbe(_terrain);
		_probe.SetAvoidAreas(CollectAvoidAreas());
		_probe.SetWaterAreas(CollectWaterAreas());
		SetupGlowReceivers();
	}

	/// <summary>Nodos de las rutas fijas más los del grupo, sin repetir y solo si están en el árbol.</summary>
	private IEnumerable<T> ResolveNodes<T>(Array<NodePath> paths, StringName group) where T : Node
	{
		var seen = new HashSet<ulong>();
		if (paths != null)
			foreach (var path in paths)
				if (GetNodeOrNull(path) is T n && seen.Add(n.GetInstanceId()))
					yield return n;
		if (group == null || group.IsEmpty || !IsInsideTree())
			yield break;
		foreach (var node in GetTree().GetNodesInGroup(group))
			if (node is T n && !n.IsQueuedForDeletion() && seen.Add(n.GetInstanceId()))
				yield return n;
	}

	private bool HasGroundGlow => _groundGlowEnabled && GraphicsQuality.Current.FireflyGroundGlow;

	private bool IsActive() => _enabled && (!Engine.IsEditorHint() || _previewInEditor);

	private void ApplyVisibility()
	{
		bool on = IsActive();
		if (_sprites != null)
			_sprites.Instance.Visible = on;
		_groundGlow.SetVisible(on && HasGroundGlow);
		_lights.SetVisible(on);
		SetProcess(true);
	}

	// --- Construcción ---------------------------------------------------------------------

	private void SyncSettings()
	{
		var s = _settings;
		s.StartHour = StartHour; s.EndHour = EndHour; s.StaggerHours = StaggerHours; s.AppearSeconds = AppearSeconds;
		s.BaseCount = _baseCount; s.MoonlessMultiplier = _moonlessMultiplier; s.AreaSize = AreaSize;
		s.MinHeight = MinHeight; s.MaxHeight = MaxHeight; s.WanderSpeed = WanderSpeed;
		s.DriftAmplitude = DriftAmplitude; s.DriftVertical = DriftVertical;
		s.PirouetteInterval = PirouetteInterval; s.PirouetteRadius = PirouetteRadius;
		s.DartInterval = DartInterval; s.DartStrength = DartStrength;
		s.PulseMinSeconds = PulseMinSeconds; s.PulseMaxSeconds = PulseMaxSeconds;
		s.RestBrightness = RestBrightness; s.PeakBrightness = PeakBrightness; s.MoonlessBrightness = MoonlessBrightness;
		s.ForceNight = DebugForceNight;
		s.FleeRadius = FleeRadius; s.FleeSpeed = FleeSpeed; s.FleeKick = FleeKick;
		_groundGlow.Energy = GroundGlowEnergy; _groundGlow.Radius = GroundGlowRadius; _groundGlow.Spread = GroundGlowSpread;
		_lights.Energy = RealLightEnergy; _lights.Range = RealLightRange;
	}

	private void Rebuild()
	{
		_needsRebuild = false;
		_quality = GraphicsQuality.Current;
		foreach (var c in GetChildren(true))
		{
			if (c.Name.ToString().StartsWith("_Firefl"))
			{
				RemoveChild(c);
				c.QueueFree();
			}
		}
		_groundGlow.Clear();
		_lights.Clear();
		_probe ??= new FireflyWorldProbe(_terrain);

		SyncSettings();
		int n = _settings.MaxCount;
		_sprites = new FireflySpriteRenderer(GD.Load<Shader>(ShaderPath), n, _glowColor, _spriteEnergy);
		AddChild(_sprites.Instance, false, InternalMode.Front);
		_sprites.Instance.GlobalTransform = Transform3D.Identity;

		MakeTextures();
		if (HasGroundGlow)
			_groundGlow.Create(this, n, GroundGlowLayers);
		_lights.Create(this, _quality.FireflyLights ? _realLightCount : 0, _glowColor);

		_swarm = new FireflySwarm(_settings, _probe, _rng);
		_swarm.Allocate(n, Center());
		ApplyVisibility();
	}

	private void MakeTextures()
	{
		_needsTextures = false;
		_groundGlow.SetColor(_glowColor);
		_lights.SetColor(_glowColor);
	}

	private IEnumerable<Aabb> CollectAvoidAreas()
	{
		var shapes = new List<CollisionShape3D>();
		foreach (var root in ResolveNodes<Node>(ObstacleRoots, ObstacleGroup))
			CollectSolidShapes(root, shapes);
		foreach (var path in AvoidShapes)
			if (GetNodeOrNull<CollisionShape3D>(path) is { } cs && !shapes.Contains(cs))
				shapes.Add(cs);

		foreach (var cs in shapes)
		{
			if (cs.Shape == null)
				continue;
			var local = cs.Shape is BoxShape3D box
				? new Aabb(-box.Size * 0.5f, box.Size)
				: cs.Shape.GetDebugMesh().GetAabb();
			yield return (cs.GlobalTransform * local).Grow(ObstacleMargin);
		}
	}

	private void CollectSolidShapes(Node node, List<CollisionShape3D> into)
	{
		foreach (var child in node.GetChildren())
		{
			if (child is CollisionShape3D cs && node is StaticBody3D && !cs.Disabled && !IsPassThrough(cs.Name))
				into.Add(cs);
			CollectSolidShapes(child, into);
		}
	}

	private bool IsPassThrough(StringName name)
	{
		string n = name.ToString();
		foreach (var prefix in PassThroughPrefixes ?? System.Array.Empty<string>())
			if (!string.IsNullOrEmpty(prefix) && n.StartsWith(prefix, System.StringComparison.OrdinalIgnoreCase))
				return true;
		return false;
	}

	/// <summary>Posiciones de las luciérnagas visibles (para depurar y validar).</summary>
	public Vector3[] GetActivePositions()
	{
		if (_swarm == null)
			return System.Array.Empty<Vector3>();
		var list = new List<Vector3>();
		foreach (var f in _swarm.Flies)
			if (f.Presence > 0f)
				list.Add(f.Pos);
		return list.ToArray();
	}

	/// <summary>Obstáculos que no pueden atravesar (útil para depurar).</summary>
	public int ObstacleCount => _probe?.ObstacleCount ?? 0;

	private IEnumerable<Aabb> CollectWaterAreas()
	{
		foreach (var w in ResolveNodes<VisualInstance3D>(WaterSurfaces, WaterGroup))
			yield return w.GlobalTransform * w.GetAabb();
	}

	private void SetupGlowReceivers()
	{
		// Solo en juego: en el editor no se toca nada que pueda acabar guardado en la escena.
		if (Engine.IsEditorHint())
			return;
		foreach (var n in ResolveNodes<Node>(GlowReceivers, GlowReceiverGroup))
			AddGlowLayer(n);
	}

	private static void AddGlowLayer(Node n)
	{
		if (n is VisualInstance3D vi)
			vi.Layers |= FireflyGlowLayer;
		foreach (var c in n.GetChildren())
			AddGlowLayer(c);
	}

	private Vector3 Center()
	{
		if (!IsInstanceValid(_player))
			_player = GetNodeOrNull<Node3D>(PlayerPath ?? new NodePath());
		return _player?.GlobalPosition ?? GlobalPosition;
	}

	// --- Simulación -----------------------------------------------------------------------

	public override void _Process(double delta)
	{
		if (_needsRebuild || _sprites == null || _quality != GraphicsQuality.Current)
			Rebuild();
		if (_needsTextures)
			MakeTextures();
		if (_worldDirty)
			RefreshWorld();
		if (!IsActive())
			return;
		float dt = Mathf.Min((float)delta, 0.1f);
		SyncSettings();

		var sky = _sky.Read();
		if (sky.Available)
		{
			_hour = sky.Hour;
			MoonlessFactor = DebugForceMoonless ? 1f : NightSchedule.MoonlessFactor(sky.MoonLight01);
		}
		else
		{
			// Sin Sky3D se conserva la última hora leída; cantidad máxima.
			MoonlessFactor = 1f;
		}

		var center = Center();
		var wind = _wind.GetWindVector() * WindInfluence;
		_actors.Update(dt);
		NightFactor = _swarm.Update(dt, Sheltered ? NoonHour : _hour, MoonlessFactor, center, wind, _actors.Samples);

		var flies = _swarm.Flies;
		int active = 0;
		_sprites.Begin();
		for (int i = 0; i < flies.Length; i++)
		{
			ref readonly var f = ref flies[i];
			if (f.Presence <= 0f)
			{
				if (HasGroundGlow)
					_groundGlow.Hide(i);
				continue;
			}
			active++;
			_sprites.Add(f.Pos, f.Brightness, (i % 97) / 97f, SpriteSize * (0.85f + 0.3f * f.Personality.Z), f.Personality.Z);
			if (HasGroundGlow)
				_groundGlow.Update(i, f.Pos, f.Ground, f.Brightness);
		}
		_sprites.End();
		ActiveCount = active;

		_lights.Update(dt, center, flies);
	}
}
