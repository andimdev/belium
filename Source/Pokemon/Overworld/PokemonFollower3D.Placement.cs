using System.Collections.Generic;
using Belium.World.Ground;
using Belium.World.Movement;
using Godot;

namespace Belium.Pokemon.Overworld;

/// <summary>
/// Colisiones del Pokémon seguidor. Lleva una caja de su tamaño visible (nodo <c>BodyBox</c>; se ve en el juego con
/// Depuración › Formas de colisión visibles) que recorre el camino de Cynthia por detrás de ella. No empuja ni frena al
/// jugador: solo decide si el Pokémon pasa.
/// <list type="bullet">
/// <item>Mientras el jugador camina, la caja se prueba a lo largo del camino por delante del Pokémon, girada como irá él
/// (<see cref="AdvanceSweep"/>). El Pokémon nunca entra en un tramo donde no cabe: se para antes.</item>
/// <item>Si está parado por eso y el jugador da <see cref="StepsBeforeRecall"/> pasos alejándose, vuelve a su Poké Ball
/// (<see cref="StoreInBall"/>). La caja sigue recorriendo el camino sin él.</item>
/// <item>Guardado así, sale solo en cuanto la caja está en un sitio libre y tiene libre todo el camino hasta el jugador,
/// también si este camina o corre (<see cref="ComeOutOnPath"/>): sale ya a su paso.</item>
/// <item>Al cargar la partida, al cambiar de seguidor y tras un teletransporte se busca un sitio libre cerca del jugador
/// (<see cref="FindFreeSpot"/>); las dos primeras esperan a que esté quieto.</item>
/// </list>
/// No cuentan como obstáculo el terreno ni los escalones de entrada (se pisan). Se usa la máscara de colisión del jugador.
/// </summary>
public partial class PokemonFollower3D
{
	private const float BodyPadding = 0.08f;	// margen si solo se pueden medir los huesos (grosor del cuerpo)
	private const float BodyLift = 0.3f;	// la caja empieza a esta altura: el suelo y los bordillos no cuentan
	private const float BodyTop = 1.8f;	// y no pasa de esta (aleros, copas altas)
	private const float MaxHeightStep = 0.75f;	// un sitio más alto o más bajo que esto respecto al jugador no vale
	private const double SummonIdleDelay = 0.3;
	private const double SpaceRetryInterval = 0.25;
	private const double SweepStep = 0.1;	// metros entre dos pruebas de la caja sobre el camino
	private const int MaxSweepsPerTick = 48;

	/// <summary>Pasos del jugador alejándose, con el Pokémon parado porque no cabe, antes de volver a la Poké Ball.</summary>
	[Export(PropertyHint.Range, "1,6,1")] public int StepsBeforeRecall { get; set; } = 2;
	/// <summary>
	/// Tamaño de la caja de colisión respecto al cuerpo visible (1 = igual). Más bajo: pasa rozando hojas o colas.
	/// </summary>
	[Export(PropertyHint.Range, "0.5,1.2,0.05")] public float BodyBoxScale { get; set; } = 1f;

	private static readonly Color BoxFreeColor = new(0.2f, 0.9f, 0.4f, 0.42f);
	private static readonly Color BoxBlockedColor = new(1f, 0.25f, 0.2f, 0.42f);

	// Caja del cuerpo en el espacio del seguidor (pies en el origen, mirando a +Z).
	private Aabb _bodyBox = new(new Vector3(-0.3f, 0, -0.3f), new Vector3(0.6f, 0.8f, 0.6f));
	private CollisionShape3D _bodyBoxShape;

	private bool _waitingForSpace;
	private bool _spaceSearchFailed;	// quieto no hubo sitio: también puede salir por el camino, andando
	private double _playerIdle;
	private double _spaceRetryIn;
	private bool _placementRequested;	// tras un salto: comprobar el sitio donde quedó
	private double _restLagOverride;	// distancia de reposo mientras no se mueva desde que se colocó (metros)

	// Recorrido de la caja sobre el camino (metros, como _followDistance).
	private double _sweepDistance;	// hasta aquí está probado
	private double _lastBlocked = double.NegativeInfinity;	// último punto donde no cupo (guardado en la Poké Ball)
	private bool _sweepBlocked;	// justo delante de _sweepDistance no cabe
	private double _selfCheckIn;

	private bool _held;	// parado porque no cabe por donde pasó el jugador
	private int _heldSteps;
	private bool _comeOutElsewhere;	// al volver a la Poké Ball porque no tenía a dónde apartarse
	private bool _stored;	// en la Poké Ball por falta de sitio; el nodo sigue el camino sin dibujarse

	private BoxShape3D _probeShape;
	private PhysicsShapeQueryParameters3D _probe;

	/// <summary>Su cuerpo cabe donde está ahora (pruebas).</summary>
	public bool IsBodyClearNow() => _player == null || IsBodyFree(GlobalPosition, _yaw);
	/// <summary>Parado porque por donde pasó el jugador no cabe.</summary>
	public bool IsHeldByCollision => _held;
	/// <summary>En la Poké Ball porque no cabía; saldrá solo cuando haya sitio.</summary>
	public bool IsStoredForSpace => _stored;
	/// <summary>Medidas (m) de la caja de colisión.</summary>
	public Vector3 BodyBoxSize => BoxExtents(1f);
	/// <summary>No se ve y su posición no la limita ninguna colisión (guardado o aún sin salir).</summary>
	private bool IsRidingHidden => _stored || _waitingForSpace || _awaitingSummon;

	public override void _PhysicsProcess(double delta)
	{
		if (!_active || _player == null || _view.Model == null || _trail.Count == 0)
			return;
		_playerIdle = _player.IsStepping ? 0 : _playerIdle + delta;
		_spaceRetryIn -= delta;

		if (_stored)
		{
			_placementRequested = false;
			RetrySweepWhenIdle();
			AdvanceSweep();
			UpdateBoxColor();
			if (IsPathReady())
				ComeOutOnPath();
			return;
		}
		if (_waitingForSpace)
		{
			WaitForSpace();
			return;
		}
		if (_awaitingSummon)
			return;
		if (_placementRequested)
			CheckPlacement();
		if (_stored)
			return;

		// Un obstáculo que apareció encima de él (o un giro más ancho de lo previsto): volver a probar desde donde está.
		_selfCheckIn -= delta;
		if (_selfCheckIn <= 0)
		{
			_selfCheckIn = SpaceRetryInterval;
			if (!_turning && !_pivoting && !_ledgeJumping && !IsBodyFree(GlobalPosition, _yaw, 0.85f))
				_sweepDistance = System.Math.Min(_sweepDistance, _followDistance);
		}
		AdvanceSweep();
		UpdateBoxColor();
		if (_held && _heldSteps >= StepsBeforeRecall)
			StoreInBall();
	}

	// ---------------------------------------------------------------- la caja sobre el camino

	/// <summary>
	/// Prueba la caja sobre el camino, de donde quedó la última vez hasta el final (la casilla a la que va el jugador).
	/// Con el Pokémon fuera se detiene en el primer punto donde no cabe, que es hasta donde puede llegar. Guardado en la
	/// Poké Ball sigue adelante y recuerda el último punto donde no cupo.
	/// </summary>
	private void AdvanceSweep()
	{
		double end = PathEndDistance();
		_sweepDistance = System.Math.Min(_sweepDistance, end);
		_sweepBlocked = false;
		for (int i = 0; i < MaxSweepsPerTick && _sweepDistance < end - 1e-4; i++)
		{
			double next = System.Math.Min(_sweepDistance + SweepStep, end);
			if (!IsPathPointFree(next))
			{
				_sweepBlocked = true;
				if (!IsRidingHidden)
					return;
				_lastBlocked = next;
			}
			_sweepDistance = next;
		}
	}

	private void ResetSweep(double distance)
	{
		_sweepDistance = distance;
		_lastBlocked = double.NegativeInfinity;
		_sweepBlocked = false;
	}

	/// <summary>Con el jugador quieto se vuelve a mirar de vez en cuando, por si se quitó lo que estorbaba.</summary>
	private void RetrySweepWhenIdle()
	{
		if (_playerIdle < SummonIdleDelay || _spaceRetryIn > 0)
			return;
		_spaceRetryIn = SpaceRetryInterval;
		ResetSweep(_followDistance);
		if (!IsPathPointFree(_followDistance))
			_lastBlocked = _followDistance;
	}

	/// <summary>Guardado: el último punto donde no cupo está por delante o a menos de una prueba por detrás.</summary>
	private bool IsBoxBlockedHere => _lastBlocked > _followDistance - SweepStep;

	private bool IsPathPointFree(double distance)
	{
		PathCorner? corner = CornerAt(distance);
		float scale = corner?.Point == _arcCorner ? _arcScale : 1f;
		Vector3 ground = _player.GroundPosition(PathPose(distance, scale, out Vector3 heading));
		if (!ground.IsFinite())
			return false;
		if (IsBodyFree(ground, heading.LengthSquared() > 1e-6f ? YawOf(heading) : _yaw))
			return true;
		// El arco no cabe: si aún no ha empezado a doblar, irá por el centro de las casillas y girará en la esquina.
		if (corner is not { } tight || _followDistance > tight.At - tight.Radius + 1e-3 || !_tightCorners.Add(CornerKey(tight.Point)))
			return false;
		ground = _player.GroundPosition(PathPoint(distance, out heading));
		return ground.IsFinite() && IsBodyFree(ground, YawOf(heading));
	}

	/// <summary>La caja está en un sitio libre y desde ahí hasta el jugador no hay nada que le impida el paso.</summary>
	private bool IsPathReady()
	{
		if (_summon.IsPlaying || _recalling || PlayerControlLocks.IsLocked || IsOnLedgeFace() || !(_player.AnimatedSprite?.Visible ?? true))
			return false;
		if (_sweepDistance < PathEndDistance() - 1e-3 || _sweepDistance < _followDistance || IsBoxBlockedHere)
			return false;
		// Si el jugador volvió sobre sus pasos, no salirle encima.
		return Flat(_player.GlobalPosition - GlobalPosition).Length() >= _restCells * _player.CellSize * 0.7f;
	}

	/// <summary>Vuelve a la Poké Ball (con su animación) porque no cabe; la caja sigue tras el jugador.</summary>
	private void StoreInBall()
	{
		if (!CanRecall())
			return;	// a medio salir: en cuanto termine
		_recalling = true;
		_summon.PlayRecall(_view, _viewScale, BodyPosition, _centerHeight, _radius * 1.3f, PlayerBackPoint, OnStored);
	}

	private void OnStored()
	{
		_recalling = false;
		Store();
		if (!_comeOutElsewhere)
			return;
		// No tenía a dónde apartarse: sale otra vez en el sitio libre más cercano al jugador, como al cargar la partida.
		_comeOutElsewhere = false;
		_stored = false;
		_waitingForSpace = true;
		_awaitingSummon = true;
		_spaceSearchFailed = false;
	}

	private void Store()
	{
		CancelFlightQuestion();
		ResetPositionFix();
		_stored = true;
		ResetCryLock();
		_held = false;
		_heldSteps = 0;
		_view.Visible = false;
		_turning = false;
		_turnBlended = false;
	}

	/// <summary>Sale donde está la caja y sigue ya al paso del jugador (quieto, caminando o corriendo).</summary>
	private void ComeOutOnPath()
	{
		ResetPositionFix();
		_stored = false;
		_waitingForSpace = false;
		_spaceSearchFailed = false;
		_held = false;
		_heldSteps = 0;
		_turning = false;
		_turnBlended = false;
		_segmentKey = -1;
		_appliedRole = "";
		_yaw = PathYaw(_followDistance);
		Rotation = new Vector3(0, _yaw, 0);
		Summon();
	}

	/// <summary>
	/// El jugador terminó un paso con el Pokémon parado: contar si se aleja. Si volvió a una casilla del camino que el
	/// Pokémon aún tiene por delante, se borra ese rodeo (entró en un callejón y salió): ya no tiene que pasar por ahí.
	/// Devuelve true si el paso ya está en el camino.
	/// </summary>
	private bool OnHeldStep(Vector3 from, Vector3 position)
	{
		for (int i = 0; i < _trail.Count - 1; i++)
		{
			if (_trailDistance[i] < _followDistance - 1e-3 || Flat(_trail[i] - position).Length() > 0.05f)
				continue;
			_trail.RemoveRange(i + 1, _trail.Count - i - 1);
			_trailDistance.RemoveRange(i + 1, _trailDistance.Count - i - 1);
			_sweepDistance = System.Math.Min(_sweepDistance, _trailDistance[^1]);
			_heldSteps = 0;
			return true;
		}
		if (Flat(position - GlobalPosition).Length() > Flat(from - GlobalPosition).Length() + 0.01f)
			_heldSteps++;
		return false;
	}

	private void OnPlayerStartedWalking()
	{
		_restLagOverride = 0;
		WakeUp();
	}

	// ---------------------------------------------------------------- aparecer y teletransportes

	/// <summary>Recién cargado o recién elegido: sale cuando el jugador lleva un momento quieto y hay un sitio libre.</summary>
	private void WaitForSpace()
	{
		if (_spaceSearchFailed)
		{
			// Quieto no cabía en ningún lado: también vale salir por el camino en cuanto haya sitio.
			AdvanceSweep();
			UpdateBoxColor();
			if (_player.IsStepping && IsPathReady())
			{
				ComeOutOnPath();
				return;
			}
		}
		if (_playerIdle < SummonIdleDelay || _spaceRetryIn > 0)
			return;
		_spaceRetryIn = SpaceRetryInterval;
		if (FindFreeSpot(TrailHome, out Vector3 spot, out float yaw))
		{
			_waitingForSpace = false;
			_spaceSearchFailed = false;
			PlaceAt(spot, yaw);
			Summon();
		}
		else if (!_spaceSearchFailed)
		{
			_spaceSearchFailed = true;
			ResetSweep(_followDistance);
			_lastBlocked = _followDistance;
		}
	}

	/// <summary>Tras un salto quedó detrás del jugador en línea recta: si ahí no cabe, al sitio libre más cercano.</summary>
	private void CheckPlacement()
	{
		_placementRequested = false;
		if (_recalling)
			return;
		if (IsBodyFree(GlobalPosition, _yaw) && IsLineFree(TrailHome, GlobalPosition))
			return;
		if (FindFreeSpot(TrailHome, out Vector3 free, out float freeYaw))
			PlaceAt(free, freeYaw);
		else if (CanRecall())
			StoreInBall();
		else
			Store();
	}

	/// <summary>Casilla del jugador donde termina el camino (de la que sale el paso en curso).</summary>
	private Vector3 TrailHome => _player.IsStepping ? _stepStart : _player.GlobalPosition;

	/// <summary>
	/// Busca un sitio donde quepa su cuerpo, a casillas enteras del jugador (<paramref name="player"/>) y al menos a la
	/// distancia de reposo: detrás, a los lados, en diagonal, más atrás; delante como último recurso.
	/// </summary>
	private bool FindFreeSpot(Vector3 player, out Vector3 spot, out float yaw)
	{
		spot = player;
		yaw = _yaw;
		float cell = _player.CellSize;
		Vector3 facing = _player.GetFacingVector();
		Vector3 side = Vector3.Up.Cross(facing).Normalized();
		int n = _restCells;
		var candidates = new List<Vector3>
		{
			player - facing * n * cell,
			player + side * n * cell,
			player - side * n * cell,
			player - facing * n * cell + side * cell,
			player - facing * n * cell - side * cell,
			player - facing * (n + 1) * cell,
			player + side * n * cell - facing * cell,
			player - side * n * cell - facing * cell,
			player - facing * (n + 1) * cell + side * cell,
			player - facing * (n + 1) * cell - side * cell,
			player + facing * n * cell,
		};
		foreach (Vector3 candidate in candidates)
		{
			Vector3 ground = _player.GroundPosition(candidate);
			if (!ground.IsFinite() || Mathf.Abs(ground.Y - player.Y) > MaxHeightStep)
				continue;
			// Nada entre el jugador y el sitio: con los grandes, que descansan a varias casillas, el centro puede quedar ya al
			// otro lado de una pared. Y el centro del trayecto, libre para el núcleo del cuerpo.
			if (!IsLineFree(player, ground))
				continue;
			Vector3 travel = Flat(ground - player);
			if (!IsBodyFree(player.Lerp(ground, 0.5f), YawOf(travel), 0.5f))
				continue;
			foreach (float tryYaw in CandidateYaws(ground, player, facing, side))
			{
				if (!IsBodyFree(ground, tryYaw) || TouchesPlayer(ground, tryYaw, player))
					continue;
				spot = ground;
				yaw = tryYaw;
				return true;
			}
		}
		return false;
	}

	/// <summary>
	/// Su cuerpo tocaría al jugador (con las puntas de las alas, que la caja de colisión no cuenta). De frente no pasa nunca (la distancia de reposo lo evita), pero de lado un ala o la cola sí pueden
	/// llegar hasta él.
	/// </summary>
	private bool TouchesPlayer(Vector3 at, float yaw, Vector3 player)
	{
		Vector3 local = new Basis(Vector3.Up, -yaw) * Flat(player - at);
		float dx = Mathf.Max(Mathf.Abs(local.X) - _reach.Side, 0f);
		float dz = Mathf.Max(Mathf.Max(_bodyBox.Position.Z - local.Z, local.Z - Mathf.Max(_bodyBox.End.Z, _reach.Rest)), 0f);
		return new Vector2(dx, dz).Length() < PokemonFollowerReach.PlayerRadius;
	}

	/// <summary>Orientaciones a probar: mirando al jugador, como el jugador y de lado.</summary>
	private IEnumerable<float> CandidateYaws(Vector3 at, Vector3 player, Vector3 facing, Vector3 side)
	{
		Vector3 look = Flat(player - at);
		if (look.LengthSquared() > 0.01f)
			yield return YawOf(look);
		yield return YawOf(facing);
		yield return YawOf(side);
		yield return YawOf(-side);
	}

	/// <summary>
	/// Lo pone ahí y el camino pasa a ser de su sitio a la casilla del jugador, siempre por líneas de la cuadrícula: si
	/// está en diagonal, con una esquina. Así, al echar a andar, camina hacia donde mira (nunca de lado).
	/// </summary>
	private void PlaceAt(Vector3 spot, float yaw)
	{
		CancelLedgeJump();
		SettleFlight();
		ResetPositionFix();
		StartTrailAt(spot);
		_followDistance = 0;
		ResetSweep(0);
		_restLagOverride = _trailDistance[^1];
		_held = false;
		_heldSteps = 0;
		_yaw = yaw;
		_turning = false;
		_turnBlended = false;
		_segmentKey = -1;
		GlobalPosition = spot;
		Rotation = new Vector3(0, _yaw, 0);
	}

	/// <summary>El camino pasa a ser de <paramref name="spot"/> a la casilla del jugador.</summary>
	private void StartTrailAt(Vector3 spot)
	{
		Vector3 home = TrailHome;
		_trail.Clear();
		_trailDistance.Clear();
		_trail.Add(spot);
		_trailDistance.Add(0);
		Vector3 offset = Flat(home - spot);
		if (Mathf.Abs(offset.X) > OnTopDistance && Mathf.Abs(offset.Z) > OnTopDistance)
		{
			// Primero el lado largo; si por ahí no cabe, por la otra esquina.
			Vector3 cornerX = _player.GroundPosition(spot + new Vector3(offset.X, 0, 0));
			Vector3 cornerZ = _player.GroundPosition(spot + new Vector3(0, 0, offset.Z));
			bool longX = Mathf.Abs(offset.X) >= Mathf.Abs(offset.Z);
			Vector3 first = longX ? cornerX : cornerZ;
			Vector3 second = longX ? cornerZ : cornerX;
			Vector3 corner = IsCornerFree(spot, first, home) || !IsCornerFree(spot, second, home) ? first : second;
			AddTrailLeg(corner.IsFinite() ? corner : spot.Lerp(home, 0.5f));
		}
		AddTrailLeg(home);
		JoinLedgeJumps();
	}

	/// <summary>Tramo recto hasta <paramref name="end"/>, casilla a casilla, para reconocer los desniveles que cruza.</summary>
	private void AddTrailLeg(Vector3 end)
	{
		Vector3 start = _trail[^1];
		int cells = Mathf.RoundToInt(Flat(end - start).Length() / _player.CellSize);
		for (int i = 1; i < cells; i++)
		{
			Vector3 point = _player.GroundPosition(start.Lerp(end, i / (float)cells));
			if (point.IsFinite())
				AddTrailPoint(point);
		}
		AddTrailPoint(end);
	}

	private void AddTrailPoint(Vector3 point)
	{
		_trailDistance.Add(_trailDistance[^1] + Flat(point - _trail[^1]).Length());
		_trail.Add(point);
	}

	private bool IsCornerFree(Vector3 from, Vector3 corner, Vector3 to)
	{
		return corner.IsFinite() && IsLegFree(from, corner) && IsBodyFree(corner, YawOf(Flat(to - corner)));
	}

	private bool IsLegFree(Vector3 from, Vector3 to)
	{
		float yaw = YawOf(Flat(to - from));
		int samples = Mathf.Max(1, Mathf.CeilToInt(Flat(to - from).Length() / 0.25f));
		for (int i = 1; i <= samples; i++)
		{
			if (!IsBodyFree(from.Lerp(to, i / (float)samples), yaw))
				return false;
		}
		return true;
	}

	// ---------------------------------------------------------------- consultas a la física

	/// <summary>Tamaño de la caja, de <see cref="BodyLift"/> hacia arriba.</summary>
	private Vector3 BoxExtents(float scale)
	{
		float top = Mathf.Clamp(_bodyBox.End.Y, BodyLift + 0.3f, BodyTop);
		return new Vector3(_bodyBox.Size.X * BodyBoxScale * scale, top - BodyLift, _bodyBox.Size.Z * BodyBoxScale * scale);
	}

	/// <summary>
	/// True si su cuerpo cabe con los pies en <paramref name="ground"/> mirando a <paramref name="yaw"/>:
	/// <paramref name="scale"/> &lt; 1 prueba solo el núcleo.
	/// </summary>
	private bool IsBodyFree(Vector3 ground, float yaw, float scale = 1f)
	{
		Vector3 size = BoxExtents(scale);
		Vector3 center = _bodyBox.GetCenter();
		var basis = new Basis(Vector3.Up, yaw);
		Vector3 origin = ground + basis * new Vector3(center.X, 0, center.Z) + Vector3.Up * (BodyLift + size.Y * 0.5f);
		return IsBoxFree(size, new Transform3D(basis, origin));
	}

	/// <summary>True si no hay ningún obstáculo en línea recta entre dos puntos del suelo (a la altura del cuerpo).</summary>
	private bool IsLineFree(Vector3 from, Vector3 to)
	{
		const float Width = 0.1f;
		const float Height = 0.6f;
		Vector3 travel = Flat(to - from);
		float length = travel.Length();
		if (length < 0.01f)
			return true;
		Vector3 origin = from.Lerp(to, 0.5f) + Vector3.Up * (BodyLift + Height * 0.5f);
		return IsBoxFree(new Vector3(Width, Height, length), new Transform3D(new Basis(Vector3.Up, YawOf(travel)), origin));
	}

	/// <summary>True si una caja no toca nada que bloquee al jugador (lo que se pisa, <see cref="WalkableGround"/>, no cuenta).</summary>
	private bool IsBoxFree(Vector3 size, Transform3D transform)
	{
		World3D world = GetWorld3D();
		if (world == null || _player == null)
			return true;
		_probeShape ??= new BoxShape3D();
		_probe ??= new PhysicsShapeQueryParameters3D
		{
			CollideWithAreas = false,
			CollideWithBodies = true,
			Exclude = new Godot.Collections.Array<Rid> { _player.GetRid() },
		};
		_probeShape.Size = size;
		_probe.Shape = _probeShape;
		_probe.Transform = transform;
		_probe.CollisionMask = _player.CollisionMask;

		var hits = world.DirectSpaceState.IntersectShape(_probe, 16);
		foreach (Godot.Collections.Dictionary hit in hits)
		{
			if (hit.TryGetValue("collider", out Variant value) && value.AsGodotObject() is Node node && !WalkableGround.IsWalkable(node))
				return false;
		}
		return true;
	}

	// ---------------------------------------------------------------- la caja como nodo

	/// <summary>
	/// Nodo de la caja: hijo del seguidor, así que va siempre donde él (también guardado en la Poké Ball). Sin capa ni
	/// máscara: no choca con nada, está para verla con Depuración › Formas de colisión visibles (verde cabe, rojo no).
	/// </summary>
	private void CreateBodyBox()
	{
		var area = new Area3D { Name = "BodyBox", CollisionLayer = 0, CollisionMask = 0, Monitoring = false, Monitorable = false };
		_bodyBoxShape = new CollisionShape3D { Name = "Shape", Shape = new BoxShape3D(), DebugColor = BoxFreeColor };
		area.AddChild(_bodyBoxShape);
		AddChild(area);
	}

	private void UpdateBodyBox()
	{
		Vector3 size = BoxExtents(1f);
		Vector3 center = _bodyBox.GetCenter();
		((BoxShape3D)_bodyBoxShape.Shape).Size = size;
		_bodyBoxShape.Position = new Vector3(center.X, BodyLift + size.Y * 0.5f, center.Z);
	}

	private void UpdateBoxColor()
	{
		bool blocked = _held || (_stored && IsBoxBlockedHere);
		Color color = blocked ? BoxBlockedColor : BoxFreeColor;
		if (_bodyBoxShape.DebugColor != color)
			_bodyBoxShape.DebugColor = color;
	}

	// ---------------------------------------------------------------- medir el cuerpo

	// Cajas ya medidas (por archivo de modelo, variante y escala): volver a sacar al mismo no repite el trabajo.
	private static readonly Dictionary<string, Aabb> MeasuredBoxes = new();

	/// <summary>
	/// Caja del cuerpo tal como se ve en reposo: los vértices de sus mallas con la pose actual del esqueleto, sin el 1 %
	/// más extremo de cada lado (puntas de antenas o colas). Si no se puede leer la malla, la de los huesos con margen.
	/// </summary>
	private Aabb MeasureBodyBox(Aabb bones)
	{
		string key = $"{FollowerModelKey()}|{_viewScale.X:0.###}|{_view.Flying}";
		if (MeasuredBoxes.TryGetValue(key, out Aabb known))
			return known;
		return MeasuredBoxes[key] = _view.Flying ? MeasureFlyingBox(bones) : MeasurePoseBox(bones);
	}

	/// <summary>Caja de sus mallas en la pose de ahora mismo.</summary>
	private Aabb MeasurePoseBox(Aabb bones)
	{
		var xs = new List<float>();
		var ys = new List<float>();
		var zs = new List<float>();
		Transform3D toLocal = GlobalTransform.AffineInverse();
		foreach (Node node in _view.Model.FindChildren("*", "MeshInstance3D", true, false))
		{
			if (node is MeshInstance3D mesh && mesh.Mesh != null && IsShownInModel(mesh))
				CollectVertices(mesh, toLocal, xs, ys, zs);
		}
		Aabb box = bones.Grow(BodyPadding);
		if (xs.Count >= 30)
		{
			(float x0, float x1) = Range(xs);
			(float y0, float y1) = Range(ys);
			(float z0, float z1) = Range(zs);
			box = new Aabb(new Vector3(x0, y0, z0), new Vector3(x1 - x0, y1 - y0, z1 - z0));
		}
		return box;
	}

	private string FollowerModelKey() => $"{_species?.ResourceId}|{_view.Form}|{_view.Gender}";

	private static (float Min, float Max) Range(List<float> values)
	{
		values.Sort();
		int cut = values.Count / 100;
		return (values[cut], values[values.Count - 1 - cut]);
	}

	private static void CollectVertices(MeshInstance3D instance, Transform3D toLocal, List<float> xs, List<float> ys, List<float> zs)
	{
		Skeleton3D skeleton = instance.GetNodeOrNull<Skeleton3D>(instance.Skeleton);
		Skin skin = instance.Skin;
		Transform3D[] binds = null;
		if (skeleton != null && skin != null)
		{
			Transform3D toBody = toLocal * skeleton.GlobalTransform;
			binds = new Transform3D[skin.GetBindCount()];
			for (int i = 0; i < binds.Length; i++)
			{
				string name = skin.GetBindName(i);
				int bone = string.IsNullOrEmpty(name) ? skin.GetBindBone(i) : skeleton.FindBone(name);
				binds[i] = bone >= 0 ? toBody * skeleton.GetBoneGlobalPose(bone) * skin.GetBindPose(i) : toBody;
			}
		}
		Transform3D rigid = toLocal * instance.GlobalTransform;
		for (int s = 0; s < instance.Mesh.GetSurfaceCount(); s++)
		{
			Godot.Collections.Array arrays = instance.Mesh.SurfaceGetArrays(s);
			if (arrays.Count <= (int)Mesh.ArrayType.Weights)
				continue;
			Vector3[] vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
			int[] bones = arrays[(int)Mesh.ArrayType.Bones].AsInt32Array();
			float[] weights = arrays[(int)Mesh.ArrayType.Weights].AsFloat32Array();
			int per = vertices.Length > 0 && binds != null ? bones.Length / vertices.Length : 0;
			int stride = Mathf.Max(1, vertices.Length / 4000);	// de sobra para una caja
			for (int v = 0; v < vertices.Length; v += stride)
			{
				Vector3 p = Vector3.Zero;
				float total = 0f;
				for (int k = v * per; k < (v + 1) * per && k < weights.Length; k++)
				{
					if (weights[k] <= 0f || bones[k] < 0 || bones[k] >= binds.Length)
						continue;
					p += binds[bones[k]] * vertices[v] * weights[k];
					total += weights[k];
				}
				p = total > 0.01f ? p / total : rigid * vertices[v];
				xs.Add(p.X);
				ys.Add(p.Y);
				zs.Add(p.Z);
			}
		}
	}
}
