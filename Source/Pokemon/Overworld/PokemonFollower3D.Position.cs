using System.Collections.Generic;
using Belium.World.Movement;
using Godot;

namespace Belium.Pokemon.Overworld;

/// <summary>
/// Posición y mirada del seguidor (Docs/pokemon_3d.md, «Posición y mirada del seguidor»). Tres reglas de Andi (29-12-2026), en tierra y volando:
/// <list type="number">
/// <item>Si el jugador se queda <see cref="RepositionSeconds"/> cerca o encima de él, se aparta hasta su distancia de reposo por el lado en el
/// que ya está. Si ahí no cabe, por otro; y si no cabe en ninguno y lo está tocando, vuelve a la Poké Ball y sale donde quepa.</item>
/// <item>Si el jugador vuelve sobre sus pasos, espera <see cref="TurnBackSeconds"/> sin recorrer el camino viejo. Después lo olvida y lo sigue por
/// la ruta nueva, o arregla su posición si el jugador se detuvo.</item>
/// <item>Siempre mira hacia donde se mueve: el giro sale de la curva que recorre. Dobla las esquinas en arco; donde el arco no cabe, o al dar media
/// vuelta, gira en el sitio y entonces avanza. Cada <see cref="ReviewSeconds"/> revisa además si el camino le hace dar un rodeo.</item>
/// </list>
/// Con el control del jugador bloqueado (menú, diálogo) las cuentas se paran.
/// </summary>
public partial class PokemonFollower3D
{
	/// <summary>Segundos que lleva quieto el jugador, demasiado cerca, cuando el Pokémon arregla su posición.</summary>
	[Export(PropertyHint.Range, "0.1,5,0.05")] public float RepositionSeconds { get; set; } = 1f;
	/// <summary>Segundos que espera quieto cuando el jugador da media vuelta, antes de seguirlo hacia el otro lado.</summary>
	[Export(PropertyHint.Range, "0.1,5,0.05")] public float TurnBackSeconds { get; set; } = 1f;
	/// <summary>Segundos entre dos revisiones del camino mientras el jugador anda.</summary>
	[Export(PropertyHint.Range, "0.1,5,0.05")] public float ReviewSeconds { get; set; } = 1f;

	private const float NearMargin = 0.35f;	// m más cerca que su reposo que aún valen: sin esto se recolocaría por nada
	private const float OnTopDistance = 0.3f;	// m: más cerca que esto el jugador está encima y no hay un «lado en el que está»
	private const float DetourCells = 1f;	// casillas que tiene que ahorrar una ruta nueva para cambiar de camino
	private const float ArcCells = 0.5f;	// casillas antes y después de una esquina en las que dobla
	private const float ArcCloseDistance = 0.25f;	// m que le tienen que quedar para cerrar el arco si se para en plena esquina
	private const float MaxLookOffset = 25f;	// grados entre la mirada y el camino con los que aún avanza; con más, gira parado
	private const float MovingTurnRate = 900f;	// grados por segundo que puede girar andando
	private const float PivotTurnRate = 450f;	// grados por segundo que gira parado

	private double _standingTime;	// s que lleva quieto el jugador, sin contar los de control bloqueado
	private double _nextFixAt;
	private bool _turnBackWait;
	private double _turnBackTime;
	private double _turnBackDistance;	// hasta aquí llega mientras espera: el final de la esquina que esté doblando
	private double _reviewTime;
	private bool _retreating;
	private readonly List<Vector3> _retreatPath = new();
	private bool _faceWhenStopped;	// al pararse se orienta según el camino, hacia el jugador
	private bool _pivoting;	// girando en el sitio en este fotograma

	private readonly HashSet<Vector3I> _tightCorners = new();	// esquinas donde el arco no cabe
	private Vector3 _arcCorner = Vector3.Inf;	// esquina que está doblando
	private float _arcScale = 1f;	// 1 = arco entero, 0 = esquina en ángulo recto

	/// <summary>Quieto porque el jugador acaba de dar media vuelta.</summary>
	public bool IsWaitingTurnBack => _turnBackWait;
	/// <summary>Apartándose porque el jugador está demasiado cerca.</summary>
	public bool IsMakingRoom => _retreating;

	private float Cell => _player.CellSize;
	/// <summary>No toca recolocarlo: la interfaz, el rugido, el vuelo, un salto o la Poké Ball mandan.</summary>
	private bool IsPositionBusy => PlayerControlLocks.IsLocked || !_player.ControlEnabled || IsFlightBusy || IsCryBlocked || _askAfterRoar
		|| IsSummoning || _recalling || IsLedgeBusy;

	private void ResetPositionFix()
	{
		_turnBackWait = false;
		_retreating = false;
		_faceWhenStopped = false;
		_reviewTime = 0;
		_tightCorners.Clear();
		_arcCorner = Vector3.Inf;
		_arcScale = 1f;
	}

	// ---------------------------------------------------------------- cuándo

	/// <summary>El jugador empieza un paso: ¿vuelve hacia el Pokémon?</summary>
	private void WatchPlayerStep(Vector3 direction)
	{
		_standingTime = 0;
		_nextFixAt = RepositionSeconds;
		RecheckLastCorner(direction);
		if (IsRidingHidden || _recalling || _ledgeJumping)
			return;
		if (_retreating)
			LeaveRetreat();
		if (_turnBackWait || _player.IsLedgeJumping || NextLedge() >= 0 || !TurnsBack(direction))
			return;
		_turnBackWait = true;
		_turnBackTime = 0;
		_turnBackDistance = _followDistance;
		if (CornerAt(_followDistance) is { } corner && System.Math.Abs(_followDistance - corner.At) < corner.Radius * _arcScale)
			_turnBackDistance = corner.At + corner.Radius;
	}

	/// <summary>
	/// El paso deshace el último tramo del camino. También si va en U por el carril de al lado, cuando hay una ruta más corta y libre: en
	/// una esquina normal nunca.
	/// </summary>
	private bool TurnsBack(Vector3 direction)
	{
		for (int i = _trail.Count - 2; i >= PathSegmentAt(_followDistance); i--)
		{
			if (_trailDistance[i + 1] - System.Math.Max(_trailDistance[i], _followDistance) < 0.05)
				continue;
			if (Flat(_trail[i + 1] - _trail[i]).Normalized().Dot(direction) > -0.5f)
				continue;
			return i == _trail.Count - 2 || (IsPlayerApproaching() && FindShortcut(GlobalPosition, _stepStart, PathEndDistance() - _followDistance) != null);
		}
		return false;
	}

	private bool IsPlayerApproaching() => Flat(_stepTarget - _stepStart).Normalized().Dot(Flat(GlobalPosition - _stepTarget)) > 0.1f;

	/// <summary>Lleva las cuentas y decide: apartarse, cambiar de ruta o nada.</summary>
	private void WatchPosition(float delta, bool walking)
	{
		if (IsRidingHidden)
		{
			_turnBackWait = false;
			_retreating = false;
			return;
		}
		if (IsPositionBusy)
			return;
		if (walking)
		{
			_turnBackTime += delta;
			_reviewTime += delta;
			if (NextLedge() >= 0)
				_turnBackWait = false;	// en los desniveles manda PokemonFollower3D.Ledge.cs
			else if (_turnBackWait ? _turnBackTime >= TurnBackSeconds && !IsPlayerApproaching() : _reviewTime >= ReviewSeconds && !IsPlayerApproaching())
				TakeNewRoute(_turnBackWait);
			return;
		}
		_reviewTime = 0;
		if (_retreating || _player.IsStepping)
			return;
		_standingTime += delta;
		if (_standingTime < _nextFixAt)
			return;
		_nextFixAt = _standingTime + RepositionSeconds;
		if (NextLedge() >= 0)
			return;
		if (IsTooClose())
		{
			if (IsSleeping)
			{
				WakeUp();
				_nextFixAt = _standingTime;
				return;
			}
			if (StartRetreat())
				_turnBackWait = false;
			else if (TouchesPlayer(GlobalPosition, _yaw, _player.GlobalPosition))
			{
				_comeOutElsewhere = CanRecall();
				StoreInBall();
			}
			else if (_turnBackWait)
				TakeNewRoute(true);	// sin sitio pero sin tocarlo: se queda donde está
		}
		else if (_turnBackWait)
		{
			TakeNewRoute(true);
		}
	}

	private bool IsTooClose()
	{
		return GridDistance(GlobalPosition, _player.GlobalPosition) < _restCells * Cell - NearMargin;
	}

	private static float GridDistance(Vector3 a, Vector3 b) => Mathf.Abs(a.X - b.X) + Mathf.Abs(a.Z - b.Z);

	// ---------------------------------------------------------------- ruta nueva

	/// <summary>
	/// Cambia el camino que le queda por el más corto desde donde está: sin las idas y vueltas del jugador, o directo si hay paso.
	/// Sin <paramref name="always"/> solo si ahorra algo.
	/// </summary>
	private void TakeNewRoute(bool always)
	{
		_reviewTime = 0;
		_turnBackWait = false;
		double left = PathDistanceAt(_trail.Count - 1) - _followDistance;
		List<Vector3> route = RemainingRoute();
		double length = Length(route);
		if (FindShortcut(GlobalPosition, _trail[^1], length) is { } shortcut)
		{
			route = shortcut;
			length = Length(route);
		}
		if (!always && length > left - DetourCells * Cell + 0.01)
			return;
		_trail.Clear();
		_trailDistance.Clear();
		_trail.Add(route[0]);
		_trailDistance.Add(0);
		for (int i = 1; i < route.Count; i++)
			AddTrailPoint(route[i]);
		RestartOnTrail();
		_restLagOverride = 0;
	}

	/// <summary>El camino es nuevo y empieza donde está el Pokémon.</summary>
	private void RestartOnTrail()
	{
		_followDistance = 0;
		ResetSweep(0);
		ResetPositionFix();
		_held = false;
		_heldSteps = 0;
		_segmentKey = -1;
		_faceWhenStopped = true;
	}

	/// <summary>Lo que le queda de camino, sin bucles: si el jugador volvió a pasar por un sitio, lo de en medio sobra.</summary>
	private List<Vector3> RemainingRoute()
	{
		Vector3 here = GlobalPosition;
		var route = new List<Vector3> { here };
		for (int i = 0; i < _trail.Count; i++)
		{
			if (_trailDistance[i] > _followDistance + 1e-3)
				route.Add(_trail[i]);
		}
		if (route.Count == 1)
			route.Add(_trail[^1]);
		// El último tramo que pasa por donde está él.
		for (int i = route.Count - 2; i >= 1; i--)
		{
			if (DistanceToLeg(here, route[i], route[i + 1]) > OnTopDistance)
				continue;
			route.RemoveRange(1, i);
			break;
		}
		for (int i = 1; i < route.Count; i++)
		{
			for (int j = route.Count - 1; j > i; j--)
			{
				if (Flat(route[j] - route[i]).Length() > 0.05f)
					continue;
				route.RemoveRange(i + 1, j - i);
				break;
			}
		}
		return route;
	}

	private static double Length(List<Vector3> route)
	{
		double length = 0;
		for (int i = 1; i < route.Count; i++)
			length += Flat(route[i] - route[i - 1]).Length();
		return length;
	}

	private static float DistanceToLeg(Vector3 point, Vector3 a, Vector3 b)
	{
		Vector3 leg = Flat(b - a);
		float t = leg.LengthSquared() > 1e-6f ? Mathf.Clamp(Flat(point - a).Dot(leg) / leg.LengthSquared(), 0f, 1f) : 0f;
		return Flat(point - a.Lerp(b, t)).Length();
	}

	/// <summary>Ruta con una esquina como mucho, si ahorra al menos <see cref="DetourCells"/> frente a <paramref name="length"/> y cabe por ella. Si no, null.</summary>
	private List<Vector3> FindShortcut(Vector3 from, Vector3 to, double length)
	{
		if (GridDistance(from, to) > length - DetourCells * Cell + 0.01)
			return null;
		foreach (List<Vector3> route in Elbows(from, to))
		{
			if (IsRouteFree(route))
				return route;
		}
		return null;
	}

	/// <summary>Las dos maneras de ir por la cuadrícula con una sola esquina, casilla a casilla; la recta si están en línea.</summary>
	private IEnumerable<List<Vector3>> Elbows(Vector3 from, Vector3 to)
	{
		Vector3 offset = Flat(to - from);
		if (Mathf.Min(Mathf.Abs(offset.X), Mathf.Abs(offset.Z)) < OnTopDistance)
		{
			yield return Cells(from, to);
			yield break;
		}
		bool longX = Mathf.Abs(offset.X) >= Mathf.Abs(offset.Z);
		foreach (bool alongX in new[] { longX, !longX })
			yield return Cells(from, from + (alongX ? new Vector3(offset.X, 0, 0) : new Vector3(0, 0, offset.Z)), to);
	}

	private List<Vector3> Cells(params Vector3[] corners)
	{
		var route = new List<Vector3> { corners[0] };
		for (int c = 1; c < corners.Length; c++)
		{
			Vector3 start = route[^1];
			int count = Mathf.Max(1, Mathf.RoundToInt(Flat(corners[c] - start).Length() / Cell));
			for (int i = 1; i <= count; i++)
			{
				Vector3 point = start.Lerp(corners[c], i / (float)count);
				Vector3 ground = _player.GroundPosition(point);
				route.Add(ground.IsFinite() ? ground : Vector3.Inf);
			}
		}
		return route;
	}

	/// <summary>Su cuerpo pasa por toda la ruta y no hay desniveles ni huecos.</summary>
	private bool IsRouteFree(List<Vector3> route)
	{
		for (int i = 1; i < route.Count; i++)
		{
			if (!route[i].IsFinite() || Mathf.Abs(route[i].Y - route[i - 1].Y) > MaxHeightStep
				|| _player.IsLedgeDrop(route[i - 1], route[i]) || _player.IsLedgeDrop(route[i], route[i - 1]) || !IsLegFree(route[i - 1], route[i]))
				return false;
		}
		return true;
	}

	// ---------------------------------------------------------------- apartarse

	private bool StartRetreat()
	{
		Vector3 player = _player.GlobalPosition;
		Vector3 offset = Flat(GlobalPosition - player);
		bool onTop = offset.Length() < OnTopDistance;
		Vector3 away = onTop ? -_player.GetFacingVector() : GridDirection(offset);
		Vector3 side = Vector3.Up.Cross(away);
		if (side.Dot(offset) < 0)
			side = -side;
		float rest = _restCells * Cell;
		var spots = new List<Vector3>
		{
			away * rest, away * rest + side * Cell, away * rest - side * Cell,
			side * rest, side * rest + away * Cell, -side * rest, -side * rest + away * Cell,
		};
		if (onTop)
			spots.Add(-away * rest);
		float clearance = onTop ? 0f : Mathf.Min(offset.Length(), 0.9f * Cell) - 0.05f;
		foreach (Vector3 spot in spots)
		{
			Vector3 end = _player.GroundPosition(player + spot);
			float yaw = YawOf(-GridDirection(spot));
			if (!end.IsFinite() || Mathf.Abs(end.Y - player.Y) > MaxHeightStep || !IsBodyFree(end, yaw) || TouchesPlayer(end, yaw, player))
				continue;
			foreach (List<Vector3> route in Elbows(GlobalPosition, end))
			{
				if (PassesNear(route, player, clearance) || !IsRouteFree(route))
					continue;
				_retreatPath.Clear();
				_retreatPath.AddRange(route.GetRange(1, route.Count - 1));
				_retreating = true;
				_segmentKey = -1;
				return true;
			}
		}
		return false;
	}

	private static bool PassesNear(List<Vector3> route, Vector3 player, float clearance)
	{
		for (int i = 1; i < route.Count; i++)
		{
			if (route[i].IsFinite() && DistanceToLeg(player, route[i - 1], route[i]) < clearance)
				return true;
		}
		return false;
	}

	/// <summary>Un fotograma apartándose, al paso de caminar.</summary>
	private void AdvanceRetreat(float delta)
	{
		float step = _player.WalkSpeed * delta;
		Vector3 position = GlobalPosition;
		while (_retreatPath.Count > 0 && Flat(_retreatPath[0] - position).Length() < 0.005f)
			_retreatPath.RemoveAt(0);
		if (_retreatPath.Count == 0)
		{
			LeaveRetreat();
			_restLagOverride = _trailDistance[^1];	// aunque quede en diagonal, ahí se queda
			_faceWhenStopped = true;
			return;
		}
		Vector3 leg = Flat(_retreatPath[0] - position);
		Vector3 heading = leg;
		StartTurnClip(heading, false);
		if (TurnTowards(YawOf(heading), delta))
		{
			position += leg.LimitLength(step);
			Vector3 grounded = _player.GroundPosition(position);
			if (grounded.IsFinite())
				position.Y = grounded.Y;
			GlobalPosition = position;
		}
		FollowTerrainInFlight(delta);
		_running = false;
		Rotation = new Vector3(0, _yaw, 0);
		Animate(true, false);
	}

	/// <summary>Termina o se interrumpe: el camino va de donde está ahora a la casilla del jugador.</summary>
	private void LeaveRetreat()
	{
		StartTrailAt(GlobalPosition);
		RestartOnTrail();
		_restLagOverride = 0;
	}

	// ---------------------------------------------------------------- la mirada

	/// <summary>
	/// Gira hacia <paramref name="yaw"/>. True si ya mira lo bastante hacia ahí para avanzar; si no, este fotograma gira parado.
	/// </summary>
	private bool TurnTowards(float yaw, float delta)
	{
		float off = Mathf.Abs(Mathf.AngleDifference(_yaw, yaw));
		bool ready = off <= Mathf.DegToRad(MaxLookOffset);
		_yaw = Mathf.RotateToward(_yaw, yaw, Mathf.DegToRad(ready ? MovingTurnRate : PivotTurnRate) * delta);
		_pivoting |= !ready;
		return ready;
	}

	/// <summary>Parado: acaba de orientarse según el camino si su cuerpo cabe así.</summary>
	private void FaceAlongPath(float delta)
	{
		if (!_faceWhenStopped)
			return;
		PathPose(_followDistance, _arcScale, out Vector3 heading);
		float yaw = heading.LengthSquared() > 1e-6f ? YawOf(heading) : _yaw;
		if (Mathf.Abs(Mathf.AngleDifference(_yaw, yaw)) < 0.01f || !IsBodyFree(GlobalPosition, yaw))
		{
			_faceWhenStopped = false;
			return;
		}
		if (!_settlesEarly)
			StartTurnClip(heading, false);
		_yaw = Mathf.RotateToward(_yaw, yaw, Mathf.DegToRad(PivotTurnRate) * delta);
		_pivoting = true;
	}

	// ---------------------------------------------------------------- las esquinas

	private readonly record struct PathCorner(Vector3 Point, double At, float Radius, Vector3 In, Vector3 Out);

	/// <summary>Esquina que se dobla a esa distancia del camino, o null.</summary>
	private PathCorner? CornerAt(double distance)
	{
		int segment = PathPointCount < 3 ? 0 : PathSegmentAt(distance);
		for (int i = Mathf.Max(segment, 1); i <= segment + 1 && i < PathPointCount - 1; i++)
		{
			float radius = CornerRadius(i, out Vector3 into, out Vector3 outOf);
			if (radius > 0f && System.Math.Abs(distance - PathDistanceAt(i)) < radius)
				return new PathCorner(PathPointAt(i), PathDistanceAt(i), radius, into, outOf);
		}
		return null;
	}

	/// <summary>Metros antes y después de ese punto en los que dobla. 0: no hay esquina, es media vuelta, está en un desnivel o no cabe.</summary>
	private float CornerRadius(int i, out Vector3 into, out Vector3 outOf)
	{
		into = Flat(PathPointAt(i) - PathPointAt(i - 1));
		outOf = Flat(PathPointAt(i + 1) - PathPointAt(i));
		float shortest = Mathf.Min(into.Length(), outOf.Length());
		if (shortest < 0.05f)
			return 0f;
		into = into.Normalized();
		outOf = outOf.Normalized();
		float dot = into.Dot(outOf);
		if (dot > 0.99f || dot < -0.5f || _tightCorners.Contains(CornerKey(PathPointAt(i))))
			return 0f;
		if (!_flying && (_player.IsLedgeDrop(PathPointAt(i - 1), PathPointAt(i)) || _player.IsLedgeDrop(PathPointAt(i), PathPointAt(i + 1))))
			return 0f;
		return Mathf.Min(ArcCells * Cell, shortest * 0.5f);
	}

	private static Vector3I CornerKey(Vector3 point) => new(Mathf.RoundToInt(point.X * 10f), 0, Mathf.RoundToInt(point.Z * 10f));

	/// <summary>
	/// Dónde está y hacia dónde se mueve a esa distancia: la recta, o la curva de la esquina. <paramref name="scale"/>: cuánto se abre.
	/// </summary>
	private Vector3 PathPose(double distance, float scale, out Vector3 heading)
	{
		Vector3 position = PathPoint(distance, out heading);
		if (CornerAt(distance) is not { } corner)
			return position;
		float radius = corner.Radius * scale;
		float from = (float)(distance - corner.At);
		if (Mathf.Abs(from) >= radius)
			return position;
		float t = (from + radius) / (2f * radius);
		Vector3 start = corner.Point - corner.In * radius;
		Vector3 end = corner.Point + corner.Out * radius;
		heading = corner.In.Lerp(corner.Out, t);
		Vector3 curve = start.Lerp(corner.Point, t).Lerp(corner.Point.Lerp(end, t), t);
		return new Vector3(curve.X, position.Y, curve.Z);
	}

	/// <summary>Si va a pararse en plena esquina, el arco se cierra: descansa en el centro de la casilla, mirando al jugador.</summary>
	private void UpdateArc(double from, double limit, bool walking)
	{
		if (CornerAt(_followDistance) is not { } corner)
		{
			_arcCorner = Vector3.Inf;
			_arcScale = 1f;
			return;
		}
		bool stops = !walking && System.Math.Abs(limit - corner.At) < corner.Radius - 0.01;
		if (corner.Point != _arcCorner)
		{
			_arcCorner = corner.Point;
			bool inside = _followDistance - (corner.At - corner.Radius) > 0.3;	// la esquina apareció con él ya dentro
			_arcScale = stops || inside ? 0f : 1f;
		}
		else if (stops && from < limit - 1e-6 && (_arcScale < 1f || limit - from > ArcCloseDistance))
		{
			// Al ritmo al que llega: nunca se desliza estando parado. Si ya casi está, se queda en la curva (a menos de 0,2 m del centro).
			_arcScale *= (float)((limit - _followDistance) / (limit - from));
		}
	}

	/// <summary>No se salta una esquina en ángulo recto de un fotograma a otro: primero llega, gira y sigue.</summary>
	private double StopAtSharpCorner(double from, double to)
	{
		for (int i = Mathf.Max(PathSegmentAt(from), 0) + 1; i < PathPointCount - 1 && PathDistanceAt(i) < to; i++)
		{
			if (PathDistanceAt(i) <= from + 1e-6)
				continue;
			float radius = CornerRadius(i, out Vector3 into, out Vector3 outOf);
			if (PathPointAt(i) == _arcCorner)
				radius *= _arcScale;
			if (radius < 0.05f && into.Dot(outOf) < 0.9f)
				return PathDistanceAt(i);
		}
		return to;
	}

	/// <summary>Con el paso nuevo, el último punto del camino puede ser una esquina: la caja se vuelve a probar desde donde empieza a doblar.</summary>
	private void RecheckLastCorner(Vector3 direction)
	{
		if (_trail.Count < 2 || Flat(_trail[^1] - _trail[^2]).Normalized().Dot(direction) > 0.99f)
			return;
		_sweepDistance = System.Math.Min(_sweepDistance, System.Math.Max(_trailDistance[^1] - ArcCells * Cell, _followDistance));
	}
}
