using System.Collections.Generic;
using Belium.Integration.Terrain3D;
using Belium.World.Movement;
using Godot;

namespace Belium.World.Vegetation;

/// <summary>
/// Hace que la hierba alta reaccione a los pasos del personaje.
/// <list type="bullet">
/// <item>Cada fotograma publica la posición del personaje en <c>global_grass_actor</c> y las últimas pisadas en
/// <c>global_grass_step_0..7</c>; Shaders/grass_wind.gdshader abre, aplasta y hace rebotar la hierba en la GPU.</item>
/// <item>En cada paso sobre hierba alta lanza mini hojas: 0..máx por la izquierda y 0..máx por la derecha.</item>
/// </list>
/// Para saber si un punto tiene hierba lee, al arrancar, las instancias de los mesh assets de Terrain3D.
/// <para>Otros actores (<see cref="IGrassActor"/> en el grupo <see cref="ActorGroup"/>, como el Pokémon seguidor)
/// también la pisan: el más cercano al jugador abre la hierba (global_grass_actor_2) y todos dejan pisadas y
/// mini hojas, una cada media casilla recorrida (una por casilla si corren).</para>
/// </summary>
public partial class GrassInteraction3D : Node3D
{
	/// <summary>Grupo de los <see cref="IGrassActor"/> que pisan la hierba además del jugador.</summary>
	public const string ActorGroup = "grass_actors";
	private const double ActorRefreshInterval = 0.5;

	[Export(PropertyHint.NodePathValidTypes, "Node3D")] public NodePath PlayerPath { get; set; }
	[Export(PropertyHint.NodePathValidTypes, "Terrain3D")] public NodePath TerrainPath { get; set; }
	/// <summary>Ids de los mesh assets de Terrain3D que cuentan como hierba alta.</summary>
	[Export] public int[] GrassMeshIds { get; set; } = { 0, 1, 2, 3 };
	/// <summary>Distancia máxima a un mechón para considerar que se pisa hierba (m).</summary>
	[Export(PropertyHint.Range, "0.1,2.0,0.05")] public float GrassDetectRadius { get; set; } = 0.55f;
	/// <summary>Radio en que la hierba se abre bajo el personaje (m).</summary>
	[Export(PropertyHint.Range, "0.1,3.0,0.05")] public float ActorRadius { get; set; } = 0.6f;

	[ExportGroup("Pisadas")]
	[Export(PropertyHint.Range, "1,4")] public int StepsPerCellWalking { get; set; } = 2;
	[Export(PropertyHint.Range, "1,4")] public int StepsPerCellRunning { get; set; } = 1;
	/// <summary>Separación lateral de los pies respecto al centro (m).</summary>
	[Export(PropertyHint.Range, "0.0,0.5,0.01")] public float FootOffset { get; set; } = 0.12f;

	[ExportGroup("Mini hojas")]
	[Export] public bool LeavesEnabled { get; set; } = true;
	/// <summary>Hojas por lado en cada paso: cada lado sortea MinLeavesPerSide..MaxLeavesPerSide por separado.</summary>
	[Export(PropertyHint.Range, "0,8")] public int MinLeavesPerSide { get; set; } = 1;
	[Export(PropertyHint.Range, "0,8")] public int MaxLeavesPerSide { get; set; } = 4;
	[Export(PropertyHint.Range, "8,256")] public int LeafPoolSize { get; set; } = 96;
	/// <summary>Ancho y largo de cada hoja (m). El doble del tamaño original (0.05 × 0.14).</summary>
	[Export] public Vector2 LeafSize { get; set; } = new(0.10f, 0.28f);
	[Export] public Vector2 LeafLifetime { get; set; } = new(0.8f, 1.3f);
	[Export] public Vector2 LeafUpSpeed { get; set; } = new(1.8f, 3.0f);
	[Export] public Vector2 LeafSideSpeed { get; set; } = new(0.5f, 1.4f);
	[Export(PropertyHint.Range, "0.0,30.0,0.1")] public float LeafGravity { get; set; } = 7.5f;
	[Export(PropertyHint.Range, "0.0,10.0,0.1")] public float LeafDrag { get; set; } = 1.6f;
	[Export] public Color[] LeafColors { get; set; } =
	{
		new(0.11f, 0.57f, 0.17f), new(0.29f, 0.78f, 0.20f), new(0.62f, 0.92f, 0.31f),
	};

	private struct PendingStep
	{
		public float Time;
		public Vector3 Position, Direction;
		public bool Running;
	}

	private readonly GrassLookup _grass = new(1f);
	private readonly RandomNumberGenerator _rng = new();
	private readonly List<PendingStep> _pending = new();
	private Node3D _player;
	private Terrain3DGateway _terrain;
	private StepLeafBurst _leaves;
	private float _clock;
	private int _stepIndex;

	// Otros actores: dónde dejaron la última pisada y qué pie toca.
	private sealed class ActorTrack
	{
		public IGrassActor Actor;
		public Vector3 LastStep;
		public Vector3 LastFrame;
		public int Foot;
		public bool Airborne;
	}

	private readonly List<ActorTrack> _actors = new();
	private double _actorRefreshIn;
	private float _cellSize = 1f;

	/// <summary>Reloj que se publica en global_grass_clock (s).</summary>
	public float Clock => _clock;
	/// <summary>Mechones de hierba indexados.</summary>
	public int IndexedTufts => _grass.Count;
	/// <summary>Pisadas sobre hierba publicadas desde el inicio.</summary>
	public int StepsOnGrass => _stepIndex;
	/// <summary>Pisadas sobre hierba de otros actores (el Pokémon seguidor) desde el inicio.</summary>
	public int ActorStepsOnGrass { get; private set; }
	/// <summary>Mini hojas vivas ahora mismo.</summary>
	public int ActiveLeaves => _leaves?.ActiveCount ?? 0;

	public override void _Ready()
	{
		_rng.Randomize();
		_player = GetNodeOrNull<Node3D>(PlayerPath ?? new NodePath());
		_terrain = new Terrain3DGateway(this, TerrainPath ?? new NodePath());
		GrassShaderGlobals.Reset();
		if (_player == null)
		{
			GD.PushWarning("GrassInteraction3D: asigna PlayerPath.");
			return;
		}
		if (_player is OverworldPlayer3D stepper)
			stepper.GridStepStarted += OnGridStepStarted;
		Callable.From(RebuildGrassLookup).CallDeferred();
		if (LeavesEnabled)
		{
			_leaves = new StepLeafBurst(new LeafBurstSettings
			{
				PoolSize = LeafPoolSize,
				Size = LeafSize,
				Lifetime = LeafLifetime,
				UpSpeed = LeafUpSpeed,
				SideSpeed = LeafSideSpeed,
				Gravity = LeafGravity,
				Drag = LeafDrag,
				Colors = LeafColors ?? System.Array.Empty<Color>(),
			}, _rng);
			AddChild(_leaves.Instance);
		}
	}

	public override void _ExitTree() => GrassShaderGlobals.Reset();

	public override void _Process(double delta)
	{
		float dt = (float)delta;
		_clock += dt;
		GrassShaderGlobals.SetClock(_clock);
		if (IsInstanceValid(_player))
		{
			var p = _player.GlobalPosition;
			bool airborne = _player is OverworldPlayer3D { IsLedgeJumping: true };
			float radius = !airborne && IsOnGrass(p) ? ActorRadius : 0f;
			GrassShaderGlobals.SetActor(p, Mathf.Max(radius, 0.001f));
		}
		ProcessPendingSteps();
		UpdateActors(delta);
		_leaves?.Update(dt);
	}

	/// <summary>Añade un mechón a mano (pruebas sin Terrain3D, hierba que no sea de Terrain3D).</summary>
	public void AddGrassTuft(Vector3 worldPosition) => _grass.Add(new Vector2(worldPosition.X, worldPosition.Z));

	/// <summary>True si hay hierba alta de Terrain3D a menos de GrassDetectRadius del punto.</summary>
	public bool IsOnGrass(Vector3 worldPosition) => _grass.AnyWithin(worldPosition, GrassDetectRadius);

	/// <summary>Vuelve a leer las instancias de Terrain3D (por ejemplo, tras pintar hierba en ejecución).</summary>
	public void RebuildGrassLookup()
	{
		_grass.Clear();
		if (_terrain == null || !_terrain.HasData)
		{
			GD.PushWarning("GrassInteraction3D: asigna TerrainPath para detectar la hierba.");
			return;
		}
		foreach (var q in _terrain.EnumerateInstancePositions(GrassMeshIds ?? System.Array.Empty<int>()))
			_grass.Add(q);
		if (OS.IsStdOutVerbose())
			GD.Print($"GrassInteraction3D: {_grass.Count} mechones de hierba indexados.");
	}

	// ---------------------------------------------------------------- otros actores

	private void UpdateActors(double delta)
	{
		_actorRefreshIn -= delta;
		if (_actorRefreshIn <= 0)
		{
			_actorRefreshIn = ActorRefreshInterval;
			RefreshActors();
		}
		if (_player is OverworldPlayer3D stepper)
			_cellSize = stepper.CellSize;

		ActorTrack nearest = null;
		float nearestDistance = float.MaxValue;
		for (int i = _actors.Count - 1; i >= 0; i--)
		{
			ActorTrack track = _actors[i];
			if (track.Actor is not GodotObject obj || !IsInstanceValid(obj))
			{
				_actors.RemoveAt(i);
				continue;
			}
			if (!track.Actor.GrassActive)
			{
				track.LastStep = new Vector3(float.NaN, 0, 0);
				continue;
			}
			Vector3 p = track.Actor.GrassPosition;
			TrackActorSteps(track, p);
			float d = IsInstanceValid(_player) ? Flat(p - _player.GlobalPosition).Length() : 0f;
			if (d < nearestDistance)
			{
				nearestDistance = d;
				nearest = track;
			}
		}

		if (nearest != null)
		{
			Vector3 p = nearest.Actor.GrassPosition;
			float radius = !nearest.Actor.GrassAirborne && IsOnGrass(p) ? nearest.Actor.GrassRadius : 0f;
			GrassShaderGlobals.SetSecondActor(p, Mathf.Max(radius, 0.001f));
		}
		else
		{
			GrassShaderGlobals.SetSecondActor(new Vector3(0, -10000, 0), 0f);
		}
	}

	private void RefreshActors()
	{
		foreach (Node node in GetTree().GetNodesInGroup(ActorGroup))
		{
			if (node is not IGrassActor actor || node == _player)
				continue;
			bool known = false;
			foreach (ActorTrack t in _actors)
				known |= ReferenceEquals(t.Actor, actor);
			if (!known)
				_actors.Add(new ActorTrack { Actor = actor, LastStep = new Vector3(float.NaN, 0, 0) });
		}
	}

	/// <summary>Una pisada cada media casilla recorrida (una por casilla corriendo), pie izquierdo y derecho alternos.</summary>
	private void TrackActorSteps(ActorTrack track, Vector3 position)
	{
		if (track.Actor.GrassAirborne)
		{
			track.Airborne = true;
			track.LastStep = track.LastFrame = position;
			return;
		}
		if (track.Airborne)
		{
			// Acaba de caer de un salto: una pisada donde aterriza.
			track.Airborne = false;
			track.LastStep = position;
			Vector3 landing = Flat(position - track.LastFrame);
			track.LastFrame = position;
			if (Footstep(position, landing.LengthSquared() > 1e-6f ? landing.Normalized() : Vector3.Forward, true))
				ActorStepsOnGrass++;
			return;
		}
		if (!track.LastStep.IsFinite())
		{
			track.LastStep = track.LastFrame = position;
			return;
		}
		// Saltó de un fotograma a otro (aparece, puerta, teletransporte): empezar de nuevo sin pisada.
		bool jumped = Flat(position - track.LastFrame).Length() > _cellSize * 0.75f;
		track.LastFrame = position;
		Vector3 moved = Flat(position - track.LastStep);
		float length = moved.Length();
		if (jumped || length > _cellSize * 2f)
		{
			track.LastStep = position;
			return;
		}
		bool running = track.Actor.GrassRunning;
		float stride = _cellSize / Mathf.Max(running ? StepsPerCellRunning : StepsPerCellWalking, 1);
		if (length < stride)
			return;
		Vector3 direction = moved / length;
		Vector3 side = direction.Cross(Vector3.Up).Normalized();
		float offset = Mathf.Clamp(track.Actor.GrassRadius * 0.25f, FootOffset, 0.4f);
		float foot = track.Foot++ % 2 == 0 ? -1f : 1f;
		track.LastStep = position;
		if (Footstep(position + side * foot * offset, direction, running))
			ActorStepsOnGrass++;
	}

	private static Vector3 Flat(Vector3 v) => new(v.X, 0, v.Z);

	// ---------------------------------------------------------------- jugador

	private void OnGridStepStarted(Vector3 startPosition, Vector3 targetPosition, Vector3 direction)
	{
		if (_player is not OverworldPlayer3D stepper)
			return;
		if (stepper.IsLedgeJumping)
		{
			// Saltando un desnivel no pisa por el camino, solo al caer.
			_pending.Add(new PendingStep
			{
				Time = _clock + stepper.LedgeJumpDuration, Position = targetPosition, Direction = direction, Running = true,
			});
			return;
		}
		bool running = stepper.ActiveRunning;
		int steps = running ? StepsPerCellRunning : StepsPerCellWalking;
		float speed = running ? stepper.RunSpeed : stepper.WalkSpeed;
		float distance = new Vector2(targetPosition.X - startPosition.X, targetPosition.Z - startPosition.Z).Length();
		float duration = distance / Mathf.Max(speed, 0.01f);
		var side = direction.Cross(Vector3.Up).Normalized();
		for (int i = 0; i < steps; i++)
		{
			float f = (i + 0.5f) / steps;
			float footSide = (_stepIndex + i) % 2 == 0 ? -1f : 1f;
			_pending.Add(new PendingStep
			{
				Time = _clock + duration * f,
				Position = startPosition.Lerp(targetPosition, f) + side * footSide * FootOffset,
				Direction = direction,
				Running = running,
			});
		}
	}

	private void ProcessPendingSteps()
	{
		int i = 0;
		while (i < _pending.Count)
		{
			var s = _pending[i];
			if (s.Time <= _clock)
			{
				_pending.RemoveAt(i);
				Footstep(s.Position, s.Direction, s.Running);
			}
			else
			{
				i++;
			}
		}
	}

	private bool Footstep(Vector3 position, Vector3 direction, bool running)
	{
		if (!IsOnGrass(position))
			return false;
		int slot = _stepIndex % GrassShaderGlobals.StepSlots;
		_stepIndex++;
		GrassShaderGlobals.SetStep(slot, position, _clock);
		if (_leaves == null)
			return true;
		var side = direction.Cross(Vector3.Up).Normalized();
		float boost = running ? 1.2f : 1f;
		// Izquierda y derecha se sortean por separado: min..max hojas cada una (siempre se ve alguna).
		int min = Mathf.Min(MinLeavesPerSide, MaxLeavesPerSide);
		for (int i = _rng.RandiRange(min, MaxLeavesPerSide); i > 0; i--)
			_leaves.Spawn(position, direction, -side, boost);
		for (int i = _rng.RandiRange(min, MaxLeavesPerSide); i > 0; i--)
			_leaves.Spawn(position, direction, side, boost);
		return true;
	}
}
