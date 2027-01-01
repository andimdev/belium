using System.Collections.Generic;
using Belium.Pokemon.Species;
using Belium.Save;
using Belium.Save.Model;
using Belium.World.Movement;
using Belium.World.Vegetation;
using Belium.World.Water;
using Godot;

namespace Belium.Pokemon.Overworld;

/// <summary>
/// Pokémon que sigue al jugador por el overworld (nodo <c>PokemonFollower</c> de <c>Scenes/Character/player_3d.tscn</c>).
///
/// Quién sigue: <c>character.follower</c> de la partida (autoload Partida). No sigue si está debilitado (y nadie lo
/// sustituye), si es un huevo o si su especie tiene <c>visual.overworld.follow: false</c> (Wailmer, Wailord).
///
/// Cómo sigue: recorre el mismo camino que el jugador (medido en metros sobre ese camino), con dos distancias:
/// en reposo queda a <see cref="RestCellsBehind"/> casillas y caminando a <see cref="WalkCellsBehind"/>. Salen de cuánto
/// sobresale su cuerpo hacia el jugador, no de su tamaño total (<see cref="PokemonFollowerReach"/>): todos van tan cerca
/// como la línea de Squirtle sin tocarlo (Andi, 26-12-2026). Cuando el jugador echa a andar, el Pokémon espera quieto hasta que la distancia llega a la de caminar y
/// desde ahí va a su ritmo (posición visual del jugador), sin alcanzarlo ni quedarse atrás. Cuando el jugador se
/// detiene, el Pokémon avanza lo que va de más y vuelve a la de reposo. Escala real del modelo
/// (<c>visual.overworld.scale</c>, 1 por defecto), sin tamaño máximo.
///
/// Animaciones (roles de <c>visual.animations</c>): <c>wait</c> en reposo; <c>walk</c> o <c>run</c> según el paso del
/// jugador, a la velocidad que toca; <c>turn_left</c>/<c>turn_right</c> al girar 90°; <c>idle_1</c>, <c>idle_2</c> y
/// <c>sleep</c> si el jugador no se mueve (PokemonFollower3D.Rest.cs); <c>roar</c> con su grito (<c>Resources/Pokemon/Audio/pmXXXX.ogg</c>, bus
/// Pokemon_Sound) cuando el jugador lo mira y pulsa Enter o F (UIRoot llama a <see cref="TryInteract"/>). Si
/// duerme, antes se levanta. Hasta que el rugido termina y pasan <see cref="CryCooldownSeconds"/>, otra pulsación no hace nada.
///
/// Aparición: cada vez que su modelo queda listo (al cargar el mapa o al cambiar de seguidor) sale como de su Poké
/// Ball (<see cref="PokemonSummonEffect3D"/>): rayo rojo tenue desde la espalda del jugador, destello blanco y el
/// Pokémon crece desde el destello como silueta de luz que recupera sus colores. Hasta el destello no se ve.
///
/// Colisiones (PokemonFollower3D.Placement.cs): una caja del tamaño de su cuerpo recorre el camino del jugador por
/// detrás de él y se prueba contra la física del mapa mientras caminan. Donde no cabe no entra: se para antes, y a los
/// dos pasos del jugador alejándose vuelve a su Poké Ball. Sale solo cuando la caja tiene sitio y paso libre, también
/// con el jugador caminando o corriendo.
///
/// Posición y mirada (PokemonFollower3D.Position.cs): se aparta si el jugador se queda cerca o encima, no recorre el camino viejo si el
/// jugador da media vuelta, y siempre mira hacia donde se mueve.
///
/// Desniveles (PokemonFollower3D.Ledge.cs): por donde el jugador saltó, espera arriba y salta después de él.
///
/// Volando (PokemonFollower3D.Flight.cs): los que tienen clips de tierra y de vuelo preguntan tras el rugido si siguen de la otra
/// manera. En el aire va por el mismo camino y con las mismas reglas; solo sube el modelo, el nodo sigue en el suelo.
///
/// Agua: se refleja en el estanque como Cynthia (<see cref="WaterReflectionModel3D"/>, nodo WaterReflection).
///
/// Hierba alta: es un <see cref="IGrassActor"/> (grupo <c>grass_actors</c>), así que GrassInteraction3D abre la
/// hierba bajo él y saca las mini hojas con sus pisadas, igual que con el jugador.
///
/// El desplazamiento lo pone el código: el movimiento del hueso raíz (<c>origin</c>) de los clips se descarta
/// (root motion) para que caminar o girar no arrastre el modelo.
/// </summary>
[GlobalClass]
public partial class PokemonFollower3D : Node3D, IGrassActor
{
	/// <summary>Grupo para encontrar a los seguidores (UIRoot, pruebas).</summary>
	public const string Group = "pokemon_follower";

	private const double RefreshInterval = 0.5;
	private const double MoveBlend = 0.2;

	/// <summary>Jugador al que sigue. Vacío: el padre, o el primer <see cref="OverworldPlayer3D"/> del árbol.</summary>
	[Export(PropertyHint.NodePathValidTypes, "OverworldPlayer3D")] public NodePath PlayerPath { get; set; } = new();
	/// <summary>Casillas de separación mínimas en reposo (el cuerpo del Pokémon puede pedir más).</summary>
	[Export(PropertyHint.Range, "1,6,1")] public int MinimumCellsBehind { get; set; } = 1;
	/// <summary>Casillas de separación máximas, también para Pokémon enormes.</summary>
	[Export(PropertyHint.Range, "1,10,1")] public int MaximumCellsBehind { get; set; } = 6;
	/// <summary>Segundos que dura el clip turn_* de un giro de 90° (se acelera para durar esto). El cuerpo gira al doblar, según el camino.</summary>
	[Export(PropertyHint.Range, "0.15,2,0.05")] public float TurnDuration { get; set; } = 0.45f;
	/// <summary>Peso máximo del clip turn_* sobre walk/run (0 = solo walk/run, 1 = solo el giro en torso y cabeza).</summary>
	[Export(PropertyHint.Range, "0,1,0.05")] public float TurnBlendWeight { get; set; } = 0.85f;

	/// <summary>Descanso, en segundos, entre el final de un rugido (termine o se corte al andar) y el siguiente grito.</summary>
	[Export(PropertyHint.Range, "0,3,0.05")] public float CryCooldownSeconds { get; set; } = 0.3f;

	/// <summary>Uid del Pokémon que sigue ahora ("" si ninguno).</summary>
	public string FollowerUid { get; private set; } = "";
	/// <summary>Hay un Pokémon visible siguiendo al jugador.</summary>
	public bool IsActive => _active && _view.Visible;
	/// <summary>Casillas por detrás del jugador en reposo.</summary>
	public int RestCellsBehind => _restCells;
	/// <summary>Casillas por detrás del jugador mientras camina o corre (de media en media).</summary>
	public float WalkCellsBehind => _walkCells;
	/// <summary>Distancia actual sobre el camino del jugador, en casillas (entre la de reposo y la de caminar).</summary>
	public float CurrentCellsBehind => _player == null ? _restCells : (float)((PlayerPathDistance() - _followDistance) / _player.CellSize);
	/// <summary>Esperando sitio libre (y al jugador quieto) para salir de la Poké Ball.</summary>
	public bool IsWaitingForSpace => _waitingForSpace;
	/// <summary>Está girando con el clip turn_* mezclado encima de walk/run.</summary>
	public bool IsTurnBlended => _turning && _turnBlended;
	/// <summary>True mientras sale de la Poké Ball (rayo, destello y crecimiento).</summary>
	public bool IsSummoning => (_summon?.IsPlaying ?? false) && !_summon.IsRecalling;
	/// <summary>True mientras vuelve a su Poké Ball porque se eligió otro seguidor (o ya no hay ninguno).</summary>
	public bool IsRecalling => _recalling;
	/// <summary>Está rugiendo o en el descanso de después: Enter/F no repite el grito.</summary>
	public bool IsCryBlocked => _roaring || _roarOnWake || _cryCooldown > 0;
	/// <summary>Rol de animación en curso (wait, walk, run, turn_left, idle_1, sleep, roar…).</summary>
	public string CurrentAction => _view?.CurrentAction ?? "";
	public PokemonView3D View => _view;

	// IGrassActor: la hierba alta lo trata como al jugador.
	public bool GrassActive => IsActive;
	public Vector3 GrassPosition => GlobalPosition;
	/// <summary>Radio en que se abre la hierba: algo más de la mitad de su tamaño (0,45 a 1,2 m).</summary>
	public float GrassRadius => Mathf.Clamp(_radius * 0.6f, 0.45f, 1.2f);
	public bool GrassRunning => _running;

	private PokemonView3D _view;
	private PokemonSummonEffect3D _summon;
	private WaterReflectionModel3D _reflection;
	private Vector3 _viewScale = Vector3.One;
	private Vector3 _viewPosition;
	private float _centerHeight = 0.5f;
	private const float CatchUpFactor = 1.4f;
	private bool _awaitingSummon;	// modelo cargado pero aún sin salir de la Poké Ball: no se dibuja
	private bool _recalling;	// volviendo a la Poké Ball antes de cambiar de seguidor
	private bool _recalled;	// ya volvió a la Poké Ball: no se dibuja hasta que se aplique el cambio
	private const string RecalledKey = "\u0001recalled";	// fuerza a aplicar el seguidor tras la vuelta
	private int _loadToken;	// solo cuenta la última preparación del modelo (puede pedirse dos veces seguidas)
	private AudioStreamPlayer _cry;
	private bool _roaring;	// rugido en curso (sin clip roar, mientras suena el grito)
	private bool _roarAnimated;
	private double _cryCooldown;
	private OverworldPlayer3D _player;
	private PokemonSpecies _species;
	private string _dataKey = "";
	private bool _active;
	private double _refreshIn;

	// Camino del jugador: casillas que ha pisado; la última es donde está (o desde donde da el paso en curso).
	// _trailDistance[i] = metros recorridos por el camino hasta _trail[i]; _followDistance = dónde va el Pokémon.
	private readonly List<Vector3> _trail = new();
	private readonly List<double> _trailDistance = new();
	private double _followDistance;
	private Vector3 _stepStart;
	private Vector3 _stepTarget;
	private bool _playerStepping;
	private bool _lastStepRunning;
	private bool _running;
	private int _restCells = 1;
	private float _walkCells = 2;
	private PokemonFollowerReach _reach;
	private bool _settlesEarly;	// con la postura de andar o correr tocaría al jugador en reposo
	private float _radius = 0.5f;

	private float _yaw;
	private int _segmentKey = -1;
	private bool _turning;
	private bool _turnBlended;	// giro mezclado encima de walk/run (no lo sustituye)
	private float _turnT;	// parte del clip de giro ya hecha
	private string _appliedRole = "";
	private float _walkClipSpeed;
	private float _runClipSpeed;

	public override void _Ready()
	{
		TopLevel = true;
		AddToGroup(Group);
		WatchFlightOption();
		AddToGroup(GrassInteraction3D.ActorGroup);
		_view = new PokemonView3D { Name = "Model", LoadInBackground = true, AutoplayAction = "wait", AutoplayClip = "" };
		_view.ModelLoaded += OnModelLoaded;
		_view.ActionFinished += OnActionFinished;
		_view.Visible = false;
		AddChild(_view);
		_cry = new AudioStreamPlayer { Name = "Cry", Bus = "Pokemon_Sound" };
		AddChild(_cry);
		_summon = new PokemonSummonEffect3D { Name = "Summon" };
		AddChild(_summon);
		// Reflejo en el agua (estanque de Hojaverde), como el de Cynthia: segunda ranura del shader del agua.
		_reflection = new WaterReflectionModel3D { Name = "WaterReflection", Source = _view };
		AddChild(_reflection);
		CreateBodyBox();
		Callable.From(BindPlayer).CallDeferred();
	}

	public override void _ExitTree()
	{
		UnbindPlayer();
		ReleaseFlightLock();
		UnwatchFlightOption();
	}

	public override void _Process(double delta)
	{
		UpdateCryLock(delta);
		CountInactivity(delta);
		UpdateFlightQuestion();
		UpdateFlightOption();
		_refreshIn -= delta;
		if (_refreshIn <= 0)
		{
			_refreshIn = RefreshInterval;
			if (_player == null)
				BindPlayer();
			RefreshFromSave();
		}
		if (!_active || _player == null || _view.Model == null)
			return;

		// Hasta el destello de la Poké Ball no se ve.
		_view.Visible = (_player.AnimatedSprite?.Visible ?? true) && !_awaitingSummon && !_recalled && !_stored && _summon.IsRevealed;
		DetectTeleport();
		UpdateMotion((float)delta);
	}

	// ---------------------------------------------------------------- interacción

	/// <summary>
	/// Enter/F en el overworld: si el jugador está quieto y mira hacia el Pokémon, ruge y suena su grito. Devuelve
	/// true si lo atendió (UIRoot no abre entonces el menú), también si aún no puede volver a gritar.
	/// </summary>
	public bool TryInteract()
	{
		if (IsFlightBusy)
			return true;	// preguntando, despegando o bajando: la tecla no abre el menú
		if (!IsActive || _player == null || _player.IsStepping || IsSummoning || _recalling || _ledgeJumping)
			return false;
		Vector3 facing = _player.GetFacingVector();
		Vector3 toPokemon = GlobalPosition - _player.GlobalPosition;
		toPokemon.Y = 0;
		float along = toPokemon.Dot(facing);
		float lateral = (toPokemon - facing * along).Length();
		float cell = _player.CellSize;
		if (along < cell * 0.3f || along > cell * (CurrentCellsBehind + 0.6f) + _radius * 0.5f)
			return false;
		if (lateral > cell * 0.6f + _radius * 0.5f)
			return false;
		if (_retreating)
			return true;	// se está apartando: la tecla no abre el menú
		if (!IsCryBlocked)
			_askAfterRoar = CanChooseFlight;
		Roar();
		return true;
	}

	/// <summary>Ruge (rol <c>roar</c>) con su grito. No hace nada mientras <see cref="IsCryBlocked"/>.</summary>
	public void Roar()
	{
		if (IsCryBlocked)
			return;
		if (IsSleeping)
		{
			// Dormido: primero se levanta y entonces ruge (OnActionFinished). Vuelve a contar para dormirse otra vez.
			ResetInactivity();
			_roarOnWake = true;
			WakeUp();
			return;
		}
		if (_view.PlayAction("roar"))
			_appliedRole = "roar";
		if (_cry.Stream != null)
			_cry.Play();
		_roarAnimated = _view.CurrentAction == "roar";
		_roaring = true;
	}

	private void RoarAfterWaking()
	{
		if (!_roarOnWake)
			return;
		_roarOnWake = false;
		if (IsActive && !_recalling && !_player.IsStepping)	// si el jugador ya se va, lo sigue sin rugir
			Roar();
	}

	/// <summary>El descanso empieza cuando el rugido deja de reproducirse, termine solo o lo corte el paso del jugador.</summary>
	private void UpdateCryLock(double delta)
	{
		if (!_roaring)
		{
			_cryCooldown = System.Math.Max(_cryCooldown - delta, 0);
			return;
		}
		if (_roarAnimated ? _view.CurrentAction == "roar" : _cry.Playing)
			return;
		_roaring = false;
		_cryCooldown = CryCooldownSeconds;
	}

	private void ResetCryLock()
	{
		_roaring = false;
		_roarOnWake = false;
		_cryCooldown = 0;
	}

	// ---------------------------------------------------------------- jugador

	private void BindPlayer()
	{
		if (_player != null)
			return;
		_player = GetNodeOrNull<OverworldPlayer3D>(PlayerPath ?? new NodePath())
			?? GetParent() as OverworldPlayer3D;
		if (_player == null)
		{
			foreach (Node node in GetTree().GetNodesInGroup(OverworldPlayer3D.Group))
			{
				if (node is OverworldPlayer3D player)
				{
					_player = player;
					break;
				}
			}
		}
		if (_player == null)
			return;
		_view.LightFocus = _player;	// su luz alumbra también por delante del jugador
		_player.GridStepStarted += OnStepStarted;
		_player.GridStepCompleted += OnStepCompleted;
		if (_active && _view.Model != null)
			ResetTrail();
	}

	private void UnbindPlayer()
	{
		if (_player == null || !IsInstanceValid(_player))
			return;
		_player.GridStepStarted -= OnStepStarted;
		_player.GridStepCompleted -= OnStepCompleted;
		_view.LightFocus = null;
		_player = null;
	}

	private void OnStepStarted(Vector3 start, Vector3 target, Vector3 direction)
	{
		if (_trail.Count == 0 || Flat(_trail[^1] - start).Length() > 0.05f)
		{
			// El jugador apareció en otro sitio (puerta, guion): el camino empieza de nuevo.
			ResetTrail();
			_placementRequested = true;
		}
		_stepStart = start;
		_stepTarget = target;
		_playerStepping = true;
		_lastStepRunning = _player.ActiveRunning;
		OnLedgeStepStarted();
		OnPlayerStartedWalking();
		CancelFlightQuestion();
		WatchPlayerStep(direction);
	}

	private void OnStepCompleted(Vector3 position, Vector3 direction)
	{
		_playerStepping = false;
		if (_trail.Count == 0)
		{
			ResetTrail();
			return;
		}
		if (_held && !_recalling && OnHeldStep(_trail[^1], position))
			return;
		AddTrailPoint(position);
		// Olvidar los puntos que el Pokémon ya dejó atrás (salvo un par de casillas: la caja gira en la última esquina) y
		// volver a contar desde 0 (los números no crecen sin fin).
		while (_trail.Count > 2 && _trailDistance[1] <= _followDistance - 2 * _player.CellSize)
		{
			_trail.RemoveAt(0);
			_trailDistance.RemoveAt(0);
		}
		double offset = _trailDistance[0];
		for (int i = 0; i < _trailDistance.Count; i++)
			_trailDistance[i] -= offset;
		_followDistance -= offset;
		_turnBackDistance -= offset;
		_sweepDistance -= offset;
		_lastBlocked -= offset;
		_ledgeEdgeDistance -= offset;
		_ledgeLandingDistance -= offset;
	}

	/// <summary>Coloca al Pokémon detrás del jugador, en línea recta según hacia dónde mira.</summary>
	private void ResetTrail()
	{
		CancelLedgeJump();
		SettleFlight();
		ResetRest();
		ResetPositionFix();
		_trail.Clear();
		_trailDistance.Clear();
		_followDistance = 0;
		ResetSweep(0);
		_held = false;
		_heldSteps = 0;
		if (_player == null)
			return;
		Vector3 back = -_player.GetFacingVector();
		float cell = _player.CellSize;
		Vector3 here = _player.IsStepping ? _stepStart : _player.GlobalPosition;
		for (int i = _restCells; i >= 1; i--)
		{
			Vector3 point = _player.GroundPosition(here + back * cell * i);
			_trail.Add(point.IsFinite() ? point : here);
			_trailDistance.Add((_restCells - i) * (double)cell);
		}
		_trail.Add(here);
		_trailDistance.Add(_restCells * (double)cell);
		JoinLedgeJumps();
		_playerStepping = false;
		_segmentKey = -1;
		_turning = false;
		_turnBlended = false;
		_restLagOverride = 0;
		_yaw = YawOf(-back);
		GlobalPosition = _trail[0];
		Rotation = new Vector3(0, _yaw, 0);
	}

	/// <summary>Si el jugador se movió sin pasos (teletransporte, caminata guionada), recolocar el camino.</summary>
	private void DetectTeleport()
	{
		if (_player.IsStepping || _playerStepping || _trail.Count == 0)
			return;
		if (Flat(_player.GlobalPosition - _trail[^1]).Length() > _player.CellSize * 0.5f)
		{
			ResetTrail();
			_placementRequested = true;
		}
	}

	// ---------------------------------------------------------------- movimiento y animación

	private void UpdateMotion(float delta)
	{
		if (_trail.Count == 0)
			ResetTrail();
		if (_trail.Count == 0)
			return;
		_landingHold = Mathf.Max(_landingHold - delta, 0f);
		_roleBlendLeft = Mathf.Max(_roleBlendLeft - delta, 0f);
		if (_flightChanging)
		{
			AdvanceFlightChange(delta);
			return;
		}
		if (_ledgeJumping)
		{
			AdvanceLedgeJump(delta);
			return;
		}
		StopTailLiftWhenFar();
		// Dónde va el jugador sobre su camino y cuánto debe quedarse atrás el Pokémon.
		float cell = _player.CellSize;
		double playerDistance = PlayerPathDistance();
		bool walking = _playerStepping && _player.IsStepping;
		_pivoting = false;
		AdvanceTurnClip(delta);
		WatchPosition(delta, walking);
		if (_retreating)
		{
			AdvanceRetreat(delta);
			return;
		}
		playerDistance = PlayerPathDistance();
		float stepSpeed = (walking ? _player.ActiveRunning : _lastStepRunning) ? _player.RunSpeed : _player.WalkSpeed;
		double lag = walking ? _walkCells * (double)cell : System.Math.Max(_restCells * (double)cell, _restLagOverride);
		double target = System.Math.Min(playerDistance - lag, playerDistance);
		if (!walking)
			target = ClearOfPlayer(target);
		double limit = target;
		bool ownPace = false;
		if (!IsRidingHidden)
		{
			// No entra donde la caja de su cuerpo no cabe (PokemonFollower3D.Placement.cs): se para antes.
			limit = System.Math.Min(target, System.Math.Max(_sweepDistance, _followDistance));
			bool held = _sweepBlocked && target > limit + 0.02 && _followDistance >= limit - 0.001;
			limit = LimitAtLedge(limit, out ownPace);
			if (IsSleeping)
			{
				limit = _followDistance;	// hasta que se levante no va a ningún sitio
				ownPace = false;
			}
			else if (_turnBackWait && !ownPace)
			{
				limit = System.Math.Min(limit, System.Math.Max(_turnBackDistance, _followDistance));	// el jugador dio media vuelta
				held = false;
			}
			if (ownPace)
			{
				if (TryJumpFromEdge(_lastStepRunning, out bool blockedBelow))
				{
					AdvanceLedgeJump(delta);
					return;
				}
				held |= blockedBelow;
			}
			_held = held;
			if (!_held)
				_heldSteps = 0;
		}
		// Primero mirar hacia donde va: si está muy girado, este fotograma solo gira.
		bool advancing = _followDistance < limit;
		if (advancing && !IsRidingHidden)
		{
			PathPose(_followDistance + 0.001, _arcScale, out Vector3 next);
			if (next.LengthSquared() > 1e-6f)
			{
				StartTurnClip(OutgoingDirection(_followDistance + 0.001, next), walking ? _player.ActiveRunning : _lastStepRunning);
				advancing = TurnTowards(YawOf(next), delta);
			}
		}
		double from = _followDistance;
		if (advancing)
		{
			if (ownPace)
				// Arriba de un desnivel, a su paso; si el jugador ya va lejos, algo más rápido.
				_followDistance = System.Math.Min(limit, _followDistance
					+ stepSpeed * (playerDistance - _followDistance > (_walkCells + 0.5) * cell ? CatchUpFactor : 1f) * delta);
			else if (walking && (limit - _followDistance < 0.05 || IsRidingHidden))
				_followDistance = limit;	// a su ritmo, pegado al jugador (sin verse: sin alcanzarlo poco a poco)
			else
				// Con el jugador quieto avanza las casillas de más; si se quedó lejos, lo alcanza algo más rápido, sin saltos.
				_followDistance = System.Math.Min(limit, _followDistance + stepSpeed * (walking ? CatchUpFactor : 1f) * delta);
			if (!IsRidingHidden)
				_followDistance = StopAtSharpCorner(from, _followDistance);
		}

		float arc = _arcScale;
		UpdateArc(from, limit, walking);
		Vector3 position = PathPose(_followDistance, _arcScale, out Vector3 heading);
		Vector3 grounded = _player.GroundPosition(position);
		if (grounded.IsFinite())
			position.Y = grounded.Y;
		Vector3 segment = Flat(position - GlobalPosition);
		GlobalPosition = position;
		FollowTerrainInFlight(delta);
		if (IsRidingHidden)
		{
			// Solo va la caja: mira como irá él y no hay nada que animar.
			_yaw = PathYaw(_followDistance);
			Rotation = new Vector3(0, _yaw, 0);
			return;
		}

		bool moving = segment.Length() > 0.0005f;
		// Estirado al correr no cabe a su distancia de reposo (Milotic, Mega-Venusaur…): se recoge justo antes de llegar.
		bool settling = moving && !walking && !ownPace && _settlesEarly && limit - _followDistance <= stepSpeed * MoveBlend;
		_running = walking ? _player.ActiveRunning : _lastStepRunning;
		if (moving)
		{
			// La mirada es la dirección de la curva en la que está, o la de su paso si se le está cerrando para pararse.
			if (_arcScale < arc)
				heading = segment;
			if (heading.LengthSquared() > 1e-6f && (_followDistance < limit || _arcScale < arc))
				_yaw = Mathf.RotateToward(_yaw, YawOf(heading), Mathf.DegToRad(MovingTurnRate) * delta);
			_faceWhenStopped = true;
		}
		else if (!_pivoting)
		{
			FaceAlongPath(delta);
			settling = _settlesEarly;	// ya recogido: estirado, al girar la tocaría
		}
		Rotation = new Vector3(0, _yaw, 0);
		Animate(moving || _pivoting, settling);
	}

	/// <summary>Camina, corre o descansa, según se mueva.</summary>
	private void Animate(bool moving, bool settling)
	{
		// Un giro sin mezcla (clip suelto) no deja que walk/run lo corten; uno mezclado sí sigue con walk/run debajo.
		if (_turning && !_turnBlended)
			return;
		string current = _view.CurrentAction;
		bool oneShot = current is "roar" or "idle_1" or "idle_2" or SleepRole or FallRole;	// FallRole aquí es ya su end: aterrizando
		if (moving && !settling)
		{
			string role = _running && _view.HasAction("run") ? "run" : "walk";
			if ((role != _appliedRole || oneShot) && !IsTurningInFlight)
			{
				PlayRole(role);
				_view.AnimationSpeed = MoveAnimationSpeed(role, _running);
			}
		}
		else if (!oneShot)
		{
			if (_appliedRole != "wait")
				PlayRole("wait");
			RestWhenDue();
		}
	}

	/// <summary>La dirección de la cuadrícula más parecida.</summary>
	private static Vector3 GridDirection(Vector3 direction) => Mathf.Abs(direction.X) >= Mathf.Abs(direction.Z)
		? new Vector3(Mathf.Sign(direction.X), 0, 0)
		: new Vector3(0, 0, Mathf.Sign(direction.Z));

	/// <summary>Metros recorridos por el jugador sobre su camino (con el paso en curso, según su posición visual).</summary>
	private double PlayerPathDistance()
	{
		if (_trailDistance.Count == 0)
			return 0;
		double distance = _trailDistance[^1];
		if (_playerStepping && _player != null && _player.IsStepping)
		{
			Vector3 step = Flat(_stepTarget - _stepStart);
			float length = step.Length();
			if (length > 0.001f)
				distance += length * Mathf.Clamp(Flat(_player.GetVisualPosition() - _stepStart).Dot(step / length) / length, 0f, 1f);
		}
		return distance;
	}

	// Puntos del camino contando la casilla a la que va el jugador en este paso.
	private bool HasStepPoint => _playerStepping && _player != null && _player.IsStepping;
	private int PathPointCount => _trail.Count + (HasStepPoint ? 1 : 0);
	private Vector3 PathPointAt(int i) => i < _trail.Count ? _trail[i] : _stepTarget;
	private double PathDistanceAt(int i) => i < _trail.Count
		? _trailDistance[i]
		: _trailDistance[^1] + Flat(_stepTarget - _trail[^1]).Length();
	private double PathEndDistance() => PathDistanceAt(PathPointCount - 1);

	/// <summary>Tramo del camino (índice de su primer punto) en el que cae <paramref name="distance"/>.</summary>
	private int PathSegmentAt(double distance)
	{
		int last = PathPointCount - 2;
		for (int i = 0; i < last; i++)
		{
			if (distance < PathDistanceAt(i + 1))
				return i;
		}
		return Mathf.Max(last, 0);
	}

	/// <summary>Punto del camino a <paramref name="distance"/> metros y dirección del tramo en el que cae.</summary>
	private Vector3 PathPoint(double distance, out Vector3 direction)
	{
		direction = Vector3.Zero;
		if (PathPointCount == 1)
			return _trail[0];
		int i = PathSegmentAt(distance);
		double a = PathDistanceAt(i);
		double b = PathDistanceAt(i + 1);
		direction = Flat(PathPointAt(i + 1) - PathPointAt(i));
		float t = b - a > 0.0001 ? (float)System.Math.Clamp((distance - a) / (b - a), 0, 1) : 1f;
		return PathPointAt(i).Lerp(PathPointAt(i + 1), t);
	}

	/// <summary>Hacia dónde mirará el Pokémon en ese punto del camino.</summary>
	private float PathYaw(double distance)
	{
		if (PathPointCount < 2)
			return _yaw;
		PathPose(distance, 1f, out Vector3 heading);
		return heading.LengthSquared() > 1e-6f ? YawOf(heading) : _yaw;
	}

	/// <summary>A medio girar, si se para en una esquina; si no, <paramref name="yaw"/>.</summary>
	private float HalfTurnYaw(double distance, float yaw) => CornerAt(distance) is { } corner ? YawOf(corner.In + corner.Out) : yaw;

	/// <summary>Hacia dónde sale de la esquina que dobla a esa distancia; fuera de una, <paramref name="heading"/>.</summary>
	private Vector3 OutgoingDirection(double distance, Vector3 heading) => CornerAt(distance) is { } corner ? corner.Out : heading;

	/// <summary>
	/// Al cambiar de dirección. 90°: clip de giro (l090 gira a la izquierda = +90° en Y) mezclado ENCIMA del walk o run que toque (las patas
	/// siguen caminando; el torso, la cabeza y la cola acompañan) durante TurnDuration. 180°: solo gira el modelo, sin clip.
	/// El giro del cuerpo no depende del clip: sale del camino (PokemonFollower3D.Position.cs).
	/// </summary>
	private void StartTurnClip(Vector3 direction, bool running)
	{
		int key = YawKey(YawOf(direction));
		if (key == _segmentKey)
			return;
		_segmentKey = key;
		float diff = Mathf.AngleDifference(_yaw, YawOf(direction));
		if (Mathf.Abs(diff) < Mathf.DegToRad(45) || Mathf.Abs(diff) > Mathf.DegToRad(135))
			return;
		string role = diff > 0 ? "turn_left" : "turn_right";
		string clip = RoleClip(role);
		if (clip == null || RoleClipLength(role) <= 0)
			return;
		_turning = true;
		_turnT = 0;
		_turnBlended = false;
		string moveRole = running && _view.HasAction("run") ? "run" : "walk";
		if (_appliedRole != moveRole || _view.CurrentAction != moveRole)
			PlayRole(moveRole);
		_view.AnimationSpeed = MoveAnimationSpeed(moveRole, running);
		// En plena mezcla de vuelo gira sin la capa, que la cortaría.
		if (IsBlendingInFlight || _view.PlayOverlayClip(clip, TurnClipSeconds, TurnBlendWeight))
		{
			_turnBlended = true;
			return;
		}
		// Sin mezcla posible: el clip de giro suelto, acelerado para durar TurnDuration.
		double length = RoleClipLength(role);
		if (PlayRole(role))
			_view.AnimationSpeed = (float)Mathf.Clamp(length / TurnDuration, 1.0, 8.0);
	}

	/// <summary>Volando, el clip de giro cambia además la altura del cuerpo: entra y sale algo más despacio.</summary>
	private float TurnClipSeconds => TurnDuration * (_flying ? 1.2f : 1f);

	private void AdvanceTurnClip(float delta)
	{
		if (!_turning)
			return;
		_turnT += delta / Mathf.Max(TurnClipSeconds, 0.05f);
		if (_turnT < 1f)
			return;
		_turning = false;
		if (!_turnBlended)
			_appliedRole = "";	// volver a walk/run/wait
		_turnBlended = false;
	}

	private bool PlayRole(string role)
	{
		if (!_view.PlayActionBlended(role, MoveBlend))
			return false;
		_appliedRole = role;
		_roleBlendLeft = (float)MoveBlend;
		if (role is not ("walk" or "run"))
			_view.AnimationSpeed = role.StartsWith("turn_") ? _view.AnimationSpeed : 1f;
		return true;
	}

	private void OnActionFinished(string role)
	{
		// roar, los idle, sleep (tras su end) y los giros vuelven solos a wait.
		if (role == _appliedRole)
		{
			_appliedRole = "wait";
			_view.AnimationSpeed = 1f;
		}
		if (role == SleepRole && _roarOnWake)
			Callable.From(RoarAfterWaking).CallDeferred();	// cuando el reproductor ya haya vuelto a wait
	}

	/// <summary>Velocidad del clip para que las patas (o el cuerpo) vayan al ritmo del jugador.</summary>
	private float MoveAnimationSpeed(string role, bool running)
	{
		float clipSpeed = role == "run" ? _runClipSpeed : _walkClipSpeed;
		if (clipSpeed <= 0.01f)
			return 1f;
		float speed = running ? _player.RunSpeed : _player.WalkSpeed;
		return Mathf.Clamp(speed / clipSpeed, 0.5f, 3f);
	}

	// ---------------------------------------------------------------- partida y modelo

	private void RefreshFromSave()
	{
		PokemonInstance pokemon = FindFollower();
		PokemonSpecies species = pokemon != null ? PokemonSpeciesCatalog.GetForm(pokemon.Species, pokemon.Form) : null;
		bool show = pokemon != null && species != null && !pokemon.IsEgg && pokemon.Hp > 0 && species.Visual.OverworldFollows;
		string key = show ? $"{pokemon.Uid}|{pokemon.Species}|{pokemon.Form}|{pokemon.Gender}|{pokemon.Shiny}" : "";
		if (key == _dataKey)
			return;
		// Cambio de seguidor (p. ej. «Seguir» en el submenú Pokémon): espera a que se cierren los menús y el jugador
		// recupere el control, para que el nuevo salga de su Poké Ball a la vista y no detrás de un menú. Tampoco a mitad de
		// un salto.
		if (PlayerControlLocks.IsLocked || _recalling || IsLedgeBusy)
			return;
		// El que estaba a la vista vuelve antes a su Poké Ball (rayo rojo, luz blanca, se encoge y destello); al
		// terminar se aplica el cambio y el nuevo sale con su aparición de siempre.
		if (CanRecall())
		{
			StartRecall();
			return;
		}
		_recalled = false;
		_stored = false;
		_spaceSearchFailed = false;
		ResetCryLock();
		_dataKey = key;
		_active = show;
		FollowerUid = show ? pokemon.Uid : "";
		if (!show)
		{
			_waitingForSpace = false;
			_summon.Stop();
			_view.Visible = false;
			_view.SpeciesId = "";
			_view.ModelPath = "";
			_species = null;
			_cry.Stream = null;
			return;
		}
		_species = species;
		_view.Visible = false;
		_summon.Stop();
		_awaitingSummon = true;
		_viewScale = Vector3.One * species.Visual.OverworldScale;
		_viewPosition = new Vector3(0, species.Visual.OverworldGroundOffset, 0);
		_view.Scale = _viewScale;
		LoadFlight(pokemon.Species);
		_view.Position = _viewPosition;
		_view.Gender = PokemonVisualData.NormalizeGender(pokemon.Gender);
		_view.Shiny = pokemon.Shiny;
		_view.ShowSpecies(pokemon.Species, pokemon.Form);
		_cry.Stream = PokemonCryLibrary.GetCry(pokemon.Species, pokemon.Form);
		_appliedRole = "";
		if (_view.Model != null && !_view.IsLoading)
			OnModelLoaded(_view.Model);
	}

	/// <summary>Solo vuelve a la Poké Ball el que ya está fuera y se ve (no uno a medio salir o esperando sitio).</summary>
	private bool CanRecall() =>
		_active && !_recalled && _player != null && _view.Model != null && !_view.IsLoading && !_awaitingSummon
		&& !_waitingForSpace && !_summon.IsPlaying && !IsLedgeBusy && _view.Visible;

	private void StartRecall()
	{
		_recalling = true;
		_summon.PlayRecall(_view, _viewScale, BodyPosition, _centerHeight, _radius * 1.3f, PlayerBackPoint, OnRecalled);
	}

	private void OnRecalled()
	{
		_recalling = false;
		_recalled = true;
		_view.Visible = false;
		// Aunque mientras tanto se haya vuelto a elegir al mismo, se aplica (y sale otra vez de su Poké Ball).
		_dataKey = RecalledKey;
		RefreshFromSave();
	}

	/// <summary>Otra copia del modelo del seguidor elegido, escondida, para prepararlo antes de que salga; null si no hay ninguno.</summary>
	public PokemonView3D NewPreview()
	{
		PokemonInstance pokemon = FindFollower();
		if (pokemon == null || PokemonSpeciesCatalog.GetForm(pokemon.Species, pokemon.Form) is not { Visual.OverworldFollows: true })
			return null;
		var preview = new PokemonView3D { Visible = false, Gender = PokemonVisualData.NormalizeGender(pokemon.Gender), Shiny = pokemon.Shiny };
		preview.ShowSpecies(pokemon.Species, pokemon.Form);
		return preview;
	}

	private PokemonInstance FindFollower()
	{
		SaveFile save = GetNodeOrNull<SaveService>("/root/Partida")?.Current;
		if (save == null)
			return null;
		string uid = save.Character.Follower;
		if (string.IsNullOrEmpty(uid))
			return null;
		foreach (PokemonInstance p in save.Character.Party)
		{
			if (p != null && p.Uid == uid)
				return p;
		}
		return null;
	}

	private void OnModelLoaded(Node3D model)
	{
		// Esperar a que la variante (sexo) y la pose de reposo estén aplicadas para medir.
		int token = ++_loadToken;
		GetTree().CreateTimer(0.1, processAlways: true).Timeout += () =>
		{
			if (token != _loadToken || _view.Model != model || !_active)
				return;
			// Medir siempre con su tamaño real (no a mitad de una aparición).
			_summon.Stop();
			_view.Scale = _viewScale;
			_view.Position = _viewPosition;
			DisableRootMotion();
			MeasureClipSpeeds();
			MeasureSize();
			MeasureFlight();
			ResetTrail();
			_appliedRole = "";
			// Sale cuando haya sitio para su cuerpo y el jugador esté quieto (PokemonFollower3D.Placement.cs).
			_waitingForSpace = true;
			_spaceSearchFailed = false;
			_placementRequested = false;
		};
	}

	private void MeasureClipSpeeds()
	{
		_walkClipSpeed = RoleRootSpeed("walk");
		_runClipSpeed = RoleRootSpeed("run");
		if (_view.Flying)
			return;	// lo que dice el json es de los clips de tierra; sin dato, aletea a su ritmo
		// Clips sin root motion (el hueso raíz no avanza): la velocidad la da el json de la especie.
		if (_walkClipSpeed <= 0.01f)
			_walkClipSpeed = (_species?.Visual.OverworldWalkSpeed ?? 0f) * ModelWorldScale();
		if (_runClipSpeed <= 0.01f)
			_runClipSpeed = (_species?.Visual.OverworldRunSpeed ?? 0f) * ModelWorldScale();
	}

	/// <summary>Sale de la Poké Ball: rayo desde la espalda del jugador, destello y crece desde el destello.</summary>
	private void Summon()
	{
		_awaitingSummon = false;
		ResetInactivity();
		if (_player == null)
		{
			_view.Visible = true;
			return;
		}
		_summon.Shiny = _view.Shiny;
		_summon.Play(_view, _viewScale, BodyPosition, _centerHeight, _radius * 1.3f, PlayerBackPoint);
	}

	/// <summary>Espalda del jugador, a media altura de su sprite.</summary>
	private Vector3 PlayerBackPoint()
	{
		if (_player == null || !IsInstanceValid(_player))
			return GlobalPosition;
		float height = 1.6f;
		AnimatedSprite3D sprite = _player.AnimatedSprite;
		if (sprite != null && IsInstanceValid(sprite))
		{
			Aabb box = sprite.GetAabb();
			float h = box.Size.Y * sprite.GlobalTransform.Basis.Scale.Y;
			if (h > 0.2f)
				height = h;
		}
		return _player.GlobalPosition + Vector3.Up * (height * 0.5f) - _player.GetFacingVector() * (_player.CellSize * 0.12f);
	}

	/// <summary>
	/// Los clips mueven y giran el hueso raíz (<c>origin</c>; en modelos de otras generaciones <c>Origin</c>): walk avanza el modelo y turn_* lo gira 90°. Aquí la
	/// posición y el giro los pone el código, así que esa pista se usa como root motion y no se aplica al hueso.
	/// </summary>
	private void DisableRootMotion()
	{
		AnimationPlayer player = _view.Animations;
		Skeleton3D skeleton = VisibleSkeleton();
		if (player == null || skeleton == null)
			return;
		Node root = player.GetNodeOrNull(player.RootNode);
		string clip = _view.FindClip(RoleClip("walk") ?? RoleClip("wait") ?? "");
		if (root == null || clip.Length == 0)
			return;
		Animation animation = player.GetAnimation(clip);
		for (int i = 0; i < animation.GetTrackCount(); i++)
		{
			NodePath path = animation.TrackGetPath(i);
			if (path.GetSubNameCount() == 0 || !string.Equals(path.GetSubName(0), "origin", System.StringComparison.OrdinalIgnoreCase))
				continue;
			if (root.GetNodeOrNull(new NodePath(path.GetConcatenatedNames())) != skeleton)
				continue;
			player.RootMotionTrack = path;
			return;
		}
	}

	/// <summary>Metros por segundo que avanza el hueso raíz en el clip del rol (0 si no avanza).</summary>
	/// <summary>Velocidad (m/s) del clip de caminar a velocidad 1, medida o del json; 0 = sin dato (pruebas).</summary>
	public float WalkClipSpeed => _walkClipSpeed;
	/// <summary>Velocidad (m/s) del clip de correr a velocidad 1, medida o del json; 0 = sin dato (pruebas).</summary>
	public float RunClipSpeed => _runClipSpeed;

	/// <summary>Escala del esqueleto visible en el mundo (modelo × escala del overworld).</summary>
	private float ModelWorldScale()
	{
		Skeleton3D skeleton = VisibleSkeleton();
		return skeleton != null ? skeleton.GlobalTransform.Basis.Scale.X : _view.Scale.X;
	}

	private float RoleRootSpeed(string role)
	{
		AnimationPlayer player = _view.Animations;
		string name = RoleClip(role);
		if (player == null || name == null || player.RootMotionTrack.IsEmpty)
			return 0f;
		string clip = _view.FindClip(name);
		if (clip.Length == 0)
			return 0f;
		Animation animation = player.GetAnimation(clip);
		int track = animation.FindTrack(player.RootMotionTrack, Animation.TrackType.Position3D);
		if (track < 0 || animation.TrackGetKeyCount(track) < 2 || animation.Length <= 0)
			return 0f;
		var first = (Vector3)animation.TrackGetKeyValue(track, 0);
		var last = (Vector3)animation.TrackGetKeyValue(track, animation.TrackGetKeyCount(track) - 1);
		// La pista está en el espacio del esqueleto: pasar a metros del mundo con su escala global.
		Skeleton3D skeleton = VisibleSkeleton();
		float scale = skeleton != null ? skeleton.GlobalTransform.Basis.Scale.X : _view.Scale.X;
		return Flat(last - first).Length() * scale / (float)animation.Length;
	}

	/// <summary>
	/// Radio horizontal del Pokémon en reposo (con sus huesos; hierba, efectos e interacción) y casillas de separación, que
	/// solo dependen de lo que sobresale hacia el jugador.
	/// </summary>
	private void MeasureSize()
	{
		Skeleton3D skeleton = VisibleSkeleton();
		float cell = _player?.CellSize ?? 1f;
		if (skeleton == null)
		{
			_radius = 0.5f;
			SetCells(FindReach(_radius, _radius), cell);
			return;
		}
		Aabb? box = null;
		Transform3D toLocal = GlobalTransform.AffineInverse() * skeleton.GlobalTransform;
		for (int i = 0; i < skeleton.GetBoneCount(); i++)
		{
			Vector3 p = toLocal * skeleton.GetBoneGlobalPose(i).Origin;
			box = box?.Expand(p) ?? new Aabb(p, Vector3.Zero);
		}
		Aabb b = box ?? new Aabb(Vector3.Zero, Vector3.One);
		_bodyBox = MeasureBodyBox(b);
		UpdateBodyBox();
		// Centro del cuerpo sobre los pies del modelo: de ahí crece al salir de la Poké Ball.
		_centerHeight = Mathf.Max(b.GetCenter().Y - _viewPosition.Y, 0.15f);
		// Distancia del centro (donde está el nodo) a lo más lejano en horizontal, con margen por el grosor.
		float reach = 0f;
		foreach (Vector3 corner in new[] { b.Position, b.End, new Vector3(b.Position.X, 0, b.End.Z), new Vector3(b.End.X, 0, b.Position.Z) })
			reach = Mathf.Max(reach, Flat(corner).Length());
		_radius = reach * 1.1f;
		SetCells(FindReach(b.End.Z, Mathf.Max(b.End.X, -b.Position.X)), cell);
	}

	/// <summary>Lo que sobresale por delante: medido (follower_reach.json) o, si falta, según sus huesos.</summary>
	private PokemonFollowerReach FindReach(float bonesFront, float bonesSide)
	{
		string id = _species?.ResourceId ?? "";
		return PokemonFollowerReach.TryGet(id, _view.Form, _view.Gender, _viewScale.X, _view.Flying, out PokemonFollowerReach reach)
			? reach : PokemonFollowerReach.FromBones(id, bonesFront, bonesSide);
	}

	/// <summary>
	/// Con el jugador parado justo después de una esquina, las casillas del camino están más cerca en línea recta y un cuerpo ancho lo
	/// tocaría de lado: se queda un poco más atrás, lo justo. En línea recta no cambia nada.
	/// </summary>
	private double ClearOfPlayer(double distance)
	{
		const double Step = 0.05;
		double farthest = distance - _player.CellSize * 2;
		double clear = distance;
		while (clear > _followDistance && clear > farthest)
		{
			Vector3 point = PathPoint(clear, out Vector3 direction);
			float yaw = direction.LengthSquared() > 1e-6f ? YawOf(direction) : _yaw;
			// Ya girado y a medio girar: al doblar la esquina las alas barren hacia el jugador.
			if (!TouchesPlayer(point, yaw, _player.GlobalPosition) && !TouchesPlayer(point, HalfTurnYaw(clear, yaw), _player.GlobalPosition))
				break;
			clear -= Step;
		}
		return clear;
	}

	private void SetCells(PokemonFollowerReach reach, float cell)
	{
		_reach = reach;
		_restCells = Mathf.Clamp(reach.RestCells(cell), MinimumCellsBehind, Mathf.Max(MinimumCellsBehind, MaximumCellsBehind));
		_walkCells = Mathf.Clamp(reach.WalkCells(cell, _restCells), _restCells, Mathf.Max(_restCells, MaximumCellsBehind));
		_settlesEarly = reach.TouchesWhenArriving(cell, _restCells);
	}

	private Skeleton3D VisibleSkeleton()
	{
		if (_view.Model == null)
			return null;
		foreach (Node n in _view.Model.FindChildren("*", "Skeleton3D", true, false))
		{
			if (n is Skeleton3D s && IsShownInModel(s))
				return s;
		}
		return null;
	}

	/// <summary>
	/// Variante visible dentro del modelo (sin contar si el propio PokemonView3D está oculto: antes de salir de la Poké
	/// Ball no se dibuja, pero hay que medirlo igual).
	/// </summary>
	private bool IsShownInModel(Node3D node)
	{
		for (Node n = node; n != null && n != _view; n = n.GetParent())
		{
			if (n is Node3D n3 && !n3.Visible)
				return false;
		}
		return true;
	}

	private string RoleClip(string role)
	{
		PokemonAnimationRole r = _view.ActiveVisual?.GetRole(role);
		return r?.Main ?? r?.Loop ?? r?.Start;
	}

	private double RoleClipLength(string role)
	{
		string name = RoleClip(role);
		return name == null ? 0 : _view.GetClipLength(name);
	}

	private static Vector3 Flat(Vector3 v) => new(v.X, 0, v.Z);

	/// <summary>Giro en Y para que el modelo (que mira a +Z) mire hacia <paramref name="direction"/>.</summary>
	private static float YawOf(Vector3 direction) => Mathf.Atan2(direction.X, direction.Z);
}
