using System.Collections.Generic;
using Godot;

namespace Belium.Pokemon.Overworld;

/// <summary>
/// Colisiones del Pokémon seguidor sin colisiones propias (cada Pokémon tiene otra forma). Se pregunta a la física del
/// mapa si cabe su cuerpo: una caja con la planta y la altura de sus huesos en reposo (más un margen), girada como él,
/// con la máscara de colisión del jugador. No cuentan el terreno ni los escalones de entrada (se pisan).
/// <list type="bullet">
/// <item>Aparición: solo sale de la Poké Ball cuando el jugador lleva un momento quieto y hay un sitio libre (detrás,
/// a un lado, más atrás…). Mientras no lo hay, espera oculto.</item>
/// <item>Al pararse: si su sitio queda dentro de algo, camina a la casilla libre más cercana (a la derecha, a la
/// izquierda o más atrás) y se queda ahí. El camino del jugador se reescribe desde ese sitio, así que al volver a
/// caminar lo retoma desde ahí y recupera su distancia sin saltos ni desacoplarse.</item>
/// <item>Tras un teletransporte (puertas) se coloca en el sitio libre más cercano, sin animación.</item>
/// </list>
/// </summary>
public partial class PokemonFollower3D
{
	private const float BodyPadding = 0.08f;	// margen alrededor de los huesos (grosor del cuerpo)
	private const float BodyLift = 0.3f;	// la caja empieza a esta altura: el suelo y los bordillos no cuentan
	private const float MaxHeightStep = 0.75f;	// un sitio más alto o más bajo que esto respecto al jugador no vale
	private const double SummonIdleDelay = 0.3;
	private const double SpaceRetryInterval = 0.25;

	private Aabb _bodyBox = new(new Vector3(-0.3f, 0, -0.3f), new Vector3(0.6f, 0.8f, 0.6f));
	private bool _waitingForSpace;
	private double _playerIdle;
	private double _spaceRetryIn;

	private bool _placementRequested;
	private bool _placementInstant;
	private bool _restChecked;
	private double _restLagOverride;	// distancia de reposo mientras está apartado (metros sobre el camino)

	private bool _parkMoving;
	private Vector3 _parkFrom;
	private Vector3 _parkTo;
	private float _parkYaw;
	private float _parkT;
	private float _parkDuration = 0.3f;

	private BoxShape3D _probeShape;
	private PhysicsShapeQueryParameters3D _probe;

	/// <summary>Su cuerpo cabe donde está ahora (pruebas).</summary>
	public bool IsBodyClearNow() => _player == null || IsBodyFree(GlobalPosition, _yaw);

	/// <summary>Está caminando hacia un sitio libre porque el suyo quedó dentro de algo.</summary>
	public bool IsParking => _parkMoving;

	public override void _PhysicsProcess(double delta)
	{
		if (!_active || _player == null || _view.Model == null)
			return;
		_playerIdle = _player.IsStepping ? 0 : _playerIdle + delta;

		if (_waitingForSpace)
		{
			_spaceRetryIn -= delta;
			if (_playerIdle < SummonIdleDelay || _spaceRetryIn > 0)
				return;
			_spaceRetryIn = SpaceRetryInterval;
			Vector3 here = _player.GlobalPosition;
			if (FindFreeSpot(here, includeStraightBehind: true, out Vector3 spot, out float yaw))
			{
				_waitingForSpace = false;
				PlaceAt(spot, yaw);
				Summon();
			}
			return;
		}

		if (!_placementRequested || _player.IsStepping || _parkMoving || IsSummoning || _recalling)
			return;
		_placementRequested = false;
		_restChecked = true;
		if (IsBodyFree(GlobalPosition, _yaw))
			return;
		if (!FindFreeSpot(GlobalPosition, includeStraightBehind: _placementInstant, out Vector3 free, out float freeYaw))
			return;
		if (_placementInstant)
			PlaceAt(free, freeYaw);
		else
			StartParkMove(free, freeYaw);
		_placementInstant = false;
	}

	/// <summary>Revisar su sitio en el próximo tick de física (al llegar a su sitio de reposo o tras un salto).</summary>
	private void RequestPlacementCheck(bool instant)
	{
		_placementRequested = true;
		_placementInstant |= instant;
		_restChecked = true;
	}

	private void OnPlayerStartedWalking()
	{
		// Si estaba apartándose de una colisión, lo deja donde está y retoma el camino del jugador desde ahí: nunca
		// sigue caminando de lado mientras el jugador ya corre.
		if (_parkMoving)
		{
			_parkMoving = false;
			SpliceTrailFrom(GlobalPosition, playerOnly: true);
			_segmentKey = -1;
		}
		_restLagOverride = 0;
		_restChecked = false;
		_placementRequested = false;
	}

	// ---------------------------------------------------------------- sitios libres

	/// <summary>
	/// Busca un sitio donde quepa su cuerpo, en este orden: a la derecha o a la izquierda de donde está, más atrás en
	/// su línea, y alrededor del jugador (detrás, a los lados, en diagonal, más atrás; delante como último recurso).
	/// Siempre a casillas enteras del jugador y al menos a la distancia de reposo, para no echársele encima.
	/// </summary>
	private bool FindFreeSpot(Vector3 from, bool includeStraightBehind, out Vector3 spot, out float yaw)
	{
		spot = from;
		yaw = _yaw;
		Vector3 player = _player.GlobalPosition;
		float cell = _player.CellSize;
		Vector3 facing = _player.GetFacingVector();
		Vector3 side = Vector3.Up.Cross(facing).Normalized();
		int n = _restCells;

		var candidates = new List<Vector3>();
		if (includeStraightBehind)
			candidates.Add(player - facing * n * cell);
		// A los lados y detrás de donde está (sobre su línea hacia el jugador).
		Vector3 toPlayer = Flat(player - from);
		Vector3 line = toPlayer.LengthSquared() > 0.01f ? toPlayer.Normalized() : facing;
		Vector3 perp = Vector3.Up.Cross(line).Normalized();
		candidates.Add(from + perp * cell);
		candidates.Add(from - perp * cell);
		candidates.Add(from - line * cell);
		candidates.Add(from + perp * cell - line * cell);
		candidates.Add(from - perp * cell - line * cell);
		// Alrededor del jugador.
		candidates.Add(player - facing * n * cell);
		candidates.Add(player + side * n * cell);
		candidates.Add(player - side * n * cell);
		candidates.Add(player - facing * n * cell + side * cell);
		candidates.Add(player - facing * n * cell - side * cell);
		candidates.Add(player - facing * (n + 1) * cell);
		candidates.Add(player + side * n * cell - facing * cell);
		candidates.Add(player - side * n * cell - facing * cell);
		candidates.Add(player - facing * (n + 1) * cell + side * cell);
		candidates.Add(player - facing * (n + 1) * cell - side * cell);
		candidates.Add(player + facing * n * cell);

		var seen = new HashSet<Vector2I>();
		foreach (Vector3 raw in candidates)
		{
			// A casillas enteras del jugador.
			Vector3 offset = Flat(raw - player);
			var key = new Vector2I(Mathf.RoundToInt(offset.X / cell), Mathf.RoundToInt(offset.Z / cell));
			if (!seen.Add(key))
				continue;
			Vector3 candidate = player + new Vector3(key.X * cell, 0, key.Y * cell);
			if (Flat(candidate - player).Length() < n * cell - 0.05f)
				continue;
			Vector3 ground = _player.GroundPosition(candidate);
			if (!ground.IsFinite() || Mathf.Abs(ground.Y - player.Y) > MaxHeightStep)
				continue;
			// Camino hasta ahí: el centro del trayecto debe estar libre (con el núcleo del cuerpo).
			Vector3 start = includeStraightBehind ? player : from;
			Vector3 middle = start.Lerp(ground, 0.5f);
			foreach (float tryYaw in CandidateYaws(ground, player, facing, side))
			{
				if (!IsBodyFree(ground, tryYaw))
					continue;
				Vector3 travel = Flat(ground - start);
				float travelYaw = travel.LengthSquared() > 0.01f ? YawOf(travel) : tryYaw;
				if (!IsBodyFree(middle, travelYaw, 0.5f))
					continue;
				spot = ground;
				yaw = tryYaw;
				return true;
			}
		}
		return false;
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
	/// True si su cuerpo cabe con los pies en <paramref name="ground"/> mirando a <paramref name="yaw"/>:
	/// <paramref name="scale"/> &lt; 1 prueba solo el núcleo (para el trayecto).
	/// </summary>
	private bool IsBodyFree(Vector3 ground, float yaw, float scale = 1f)
	{
		World3D world = GetWorld3D();
		if (world == null || _player == null)
			return true;
		_probeShape ??= new BoxShape3D();
		_probe ??= new PhysicsShapeQueryParameters3D { CollideWithAreas = false, CollideWithBodies = true };

		Aabb b = _bodyBox;
		float halfX = (b.Size.X * 0.5f + BodyPadding) * scale;
		float halfZ = (b.Size.Z * 0.5f + BodyPadding) * scale;
		float bottom = BodyLift;
		float top = Mathf.Clamp(b.End.Y, bottom + 0.3f, 1.8f);
		float halfY = (top - bottom) * 0.5f;
		Vector3 center = b.GetCenter() * scale;
		var basis = new Basis(Vector3.Up, yaw);
		Vector3 origin = ground + basis * new Vector3(center.X, 0, center.Z) + Vector3.Up * (bottom + halfY);

		_probeShape.Size = new Vector3(halfX * 2f, halfY * 2f, halfZ * 2f);
		_probe.Shape = _probeShape;
		_probe.Transform = new Transform3D(basis, origin);
		_probe.CollisionMask = _player.CollisionMask;
		_probe.Exclude = new Godot.Collections.Array<Rid> { _player.GetRid() };

		var hits = world.DirectSpaceState.IntersectShape(_probe, 16);
		foreach (Godot.Collections.Dictionary hit in hits)
		{
			if (hit.TryGetValue("collider", out Variant value) && value.AsGodotObject() is Node node && !IsWalkableCollider(node))
				return false;
		}
		return true;
	}

	/// <summary>Lo que se pisa no bloquea: el terreno (Terrain3D) y los escalones de entrada.</summary>
	private static bool IsWalkableCollider(Node node)
	{
		for (int i = 0; node != null && i < 5; i++, node = node.GetParent())
		{
			if (node.IsClass("Terrain3D") || node.IsInGroup("elevated_ground_3d"))
				return true;
		}
		return false;
	}

	// ---------------------------------------------------------------- moverse a un sitio libre

	/// <summary>Lo pone ahí (sin animación) y el camino del jugador empieza en ese sitio.</summary>
	private void PlaceAt(Vector3 spot, float yaw)
	{
		_parkMoving = false;
		GlobalPosition = spot;
		SpliceTrailFrom(spot, playerOnly: true);
		_yaw = yaw;
		_turning = false;
		_segmentKey = -1;
		Rotation = new Vector3(0, _yaw, 0);
	}

	private void StartParkMove(Vector3 spot, float yaw)
	{
		_parkFrom = GlobalPosition;
		_parkTo = spot;
		_parkYaw = yaw;
		_parkT = 0;
		_parkDuration = Mathf.Max(Flat(spot - _parkFrom).Length() / Mathf.Max(_player.WalkSpeed, 0.1f), 0.25f);
		_parkMoving = true;
	}

	/// <summary>Posición mientras se aparta; al llegar reescribe el camino y se gira como le cabe.</summary>
	private Vector3 ParkMovePosition(float delta)
	{
		_parkT = Mathf.Min(_parkT + delta / _parkDuration, 1f);
		Vector3 p = _parkFrom.Lerp(_parkTo, Mathf.SmoothStep(0f, 1f, _parkT));
		if (_parkT >= 1f)
		{
			_parkMoving = false;
			SpliceTrailFrom(_parkTo);
			_segmentKey = -1;
			StartTurnIfNeeded(_parkYaw);
			p = _parkTo;
		}
		return p;
	}

	/// <summary>
	/// El camino pasa a empezar en <paramref name="start"/> y seguir por lo que el jugador recorrió por delante del
	/// Pokémon (hasta su casilla actual). Con el jugador quieto, esa es su nueva distancia de reposo.
	/// <paramref name="playerOnly"/>: directo a la casilla del jugador (al aparecer o tras un salto, el camino anterior
	/// es inventado y puede cruzar paredes).
	/// </summary>
	private void SpliceTrailFrom(Vector3 start, bool playerOnly = false)
	{
		var ahead = new List<Vector3>();
		for (int i = 0; i < _trail.Count && !playerOnly; i++)
		{
			if (_trailDistance[i] > _followDistance + 0.001)
				ahead.Add(_trail[i]);
		}
		if (ahead.Count == 0)
			ahead.Add(_player.IsStepping ? _stepStart : _player.GlobalPosition);
		_trail.Clear();
		_trailDistance.Clear();
		_trail.Add(start);
		_trailDistance.Add(0);
		foreach (Vector3 p in ahead)
		{
			_trailDistance.Add(_trailDistance[^1] + Flat(p - _trail[^1]).Length());
			_trail.Add(p);
		}
		_followDistance = 0;
		_linkEndDistance = _trailDistance.Count > 1 ? _trailDistance[1] : 0;
		_restLagOverride = _player.IsStepping ? 0 : PlayerPathDistance();
		_restChecked = true;
	}
}
