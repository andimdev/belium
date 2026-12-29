using Belium.World.Movement;
using Godot;

namespace Belium.Pokemon.Overworld;

/// <summary>
/// El Pokémon seguidor salta los mismos desniveles que el jugador (Docs/saltar_desniveles.md). Pedido por Andi (28-12-2026):
/// <list type="number">
/// <item>Mientras el jugador salta, el Pokémon espera arriba, a su distancia de reposo del borde. Si el jugador se queda
/// quieto abajo, sigue esperando.</item>
/// <item>Cuando el jugador vuelve a andar, el Pokémon camina hasta el borde. Si aún no tiene sitio abajo (los grandes
/// necesitan que el jugador se aleje una casilla más), espera ahí.</item>
/// <item>Salta: <c>jump_up</c> desde que despega (start y loop), <c>jump_down</c> desde el punto más alto (start y loop) y
/// su <c>end</c> al tocar el suelo. Después sigue al jugador como siempre.</item>
/// </list>
/// Un desnivel del camino se reconoce con la misma regla que usa el jugador (<see cref="OverworldPlayer3D.IsLedgeDrop"/>),
/// así que funciona igual tras un teletransporte o al salir de la Poké Ball.
/// </summary>
public partial class PokemonFollower3D
{
	/// <summary>Despega del borde de un desnivel.</summary>
	[Signal] public delegate void LedgeJumpStartedEventHandler(Vector3 startPosition, Vector3 landingPosition);
	/// <summary>Toca el suelo tras saltar un desnivel.</summary>
	[Signal] public delegate void LedgeJumpLandedEventHandler(Vector3 landingPosition);

	private const string RiseRole = "jump_up";
	private const string FallRole = "jump_down";
	private const double RiseBlend = 0.08;
	private const double FallBlend = 0.12;
	private const double LandBlend = 0.06;
	private const float FallStartShare = 0.6f;	// parte de la caída en la que cabe el start de jump_down; el resto es loop
	private const float PoseLiftSpeed = 4.5f;	// m/s a los que, como mucho, un clip sube o baja el cuerpo por su cuenta
	private const float OwnLeapHeight = 1.2f;	// m: un clip que sube la cintura más que esto ya es un salto entero
	private const float TailLiftRange = 8f;	// m desde el borde a los que ya ninguna cola llega a la parte alta
	private const float TurnedEnoughToJump = 0.6f;	// parte del giro en el borde hecha al despegar (el resto, en el aire)

	/// <summary>Metros que sube el salto por encima del borde (los clips levantan además el cuerpo).</summary>
	[Export(PropertyHint.Range, "0.1,2,0.05")] public float LedgeJumpApex { get; set; } = 0.45f;
	/// <summary>
	/// Gravedad del salto (m/s²): más alta, salto más rápido. Con 0,45 m de altura y 0,5 de caída, 12,3 → 0,27 s subiendo y
	/// 0,39 cayendo: lo justo para que se vean el start y el loop de cada clip.
	/// </summary>
	[Export(PropertyHint.Range, "3,60,0.1")] public float LedgeJumpGravity { get; set; } = 12.3f;
	/// <summary>Segundos que se queda aterrizando (clip <c>end</c>) antes de echar a andar, si el jugador ya se fue.</summary>
	[Export(PropertyHint.Range, "0,1,0.05")] public float LedgeLandingSeconds { get; set; } = 0.25f;

	private bool _ledgeWaiting;	// el jugador saltó y aún no ha vuelto a andar
	private bool _ledgeJumping;
	private bool _ledgeFalling;
	private float _ledgeTime;
	private float _landingHold;
	private LedgeJumpArc _ledgeArc;
	// Borde y pie del salto en curso: posición y metros sobre el camino.
	private Vector3 _ledgeEdge;
	private Vector3 _ledgeLanding;
	private double _ledgeEdgeDistance;
	private double _ledgeLandingDistance;
	private float _ledgeYawFrom;
	private float _ledgeYawTo;
	// Altura del cuerpo dentro del modelo, suavizada durante el salto (ver SmoothPoseLift).
	private AnimationPlayer _poseMixer;
	private Skeleton3D _poseSkeleton;
	private int _poseBone = -1;
	private float _poseLift;
	private PokemonTailLift3D _tailLift;	// la cola se apoya en la parte alta en vez de atravesarla

	/// <summary>Está en el aire, saltando un desnivel.</summary>
	public bool IsLedgeJumping => _ledgeJumping;
	/// <summary>Espera arriba de un desnivel a que el jugador, que ya saltó, vuelva a andar.</summary>
	public bool IsWaitingOnLedge => _ledgeWaiting && !IsRidingHidden && !_ledgeJumping && _trail.Count > 0 && NextLedge() >= 0;
	public bool GrassAirborne => _ledgeJumping || IsAirborne;
	/// <summary>Saltando o terminando de apoyarse, o despegando o bajando de vuelo: no se cambia de seguidor ni vuelve a la Poké Ball.</summary>
	private bool IsLedgeBusy => _ledgeJumping || _flightChanging || _poseMixer != null;

	// ---------------------------------------------------------------- desniveles del camino

	/// <summary>Primer desnivel que le queda por saltar (índice del punto del borde en el camino) o -1.</summary>
	private int NextLedge()
	{
		if (_flying)
			return -1;	// los pasa por encima
		int last = PathPointCount - 2;
		for (int i = PathSegmentAt(_followDistance); i >= 0 && i <= last; i++)
		{
			if (PathDistanceAt(i) >= _followDistance - 1e-3 && _player.IsLedgeDrop(PathPointAt(i), PathPointAt(i + 1)))
				return i;
		}
		return -1;
	}

	/// <summary>El camino pasa ahora mismo por la cara de un desnivel (solo va así guardado en la Poké Ball).</summary>
	private bool IsOnLedgeFace()
	{
		int i = PathSegmentAt(_followDistance);
		return PathPointCount > 1
			&& _followDistance > PathDistanceAt(i) + 0.02 && _followDistance < PathDistanceAt(i + 1) - 0.02
			&& _player.IsLedgeDrop(PathPointAt(i), PathPointAt(i + 1));
	}

	/// <summary>
	/// Un camino hecho casilla a casilla (al salir de la Poké Ball, tras un teletransporte) baja los desniveles como los
	/// habría saltado el jugador: del borde a donde cae, sin punto en medio. Si antes hay una esquina, salta solo al pie.
	/// </summary>
	private void JoinLedgeJumps()
	{
		for (int i = 0; i < _trail.Count - 2; i++)
		{
			if (!_player.IsLedgeDrop(_trail[i], _trail[i + 1]))
				continue;
			Vector3 landing = _player.LedgeLanding(_trail[i], _trail[i + 1]);
			int j = i + 1;
			while (j < _trail.Count && Flat(_trail[j] - landing).Length() > 0.05f
				&& Flat(_trail[j] - _trail[i]).Normalized().Dot(Flat(landing - _trail[i]).Normalized()) > 0.99f)
				j++;
			if (j == i + 1 || j >= _trail.Count || Flat(_trail[j] - landing).Length() > 0.05f)
				continue;
			_trail.RemoveRange(i + 1, j - i - 1);
			_trailDistance.RemoveRange(i + 1, j - i - 1);
		}
	}

	/// <summary>El jugador da un paso: si es un salto, el Pokémon espera arriba; si es cualquier otro, ya puede ir al borde.</summary>
	private void OnLedgeStepStarted() => _ledgeWaiting = _player.IsLedgeJumping;

	// ---------------------------------------------------------------- hasta el borde

	/// <summary>
	/// Hasta dónde puede avanzar este fotograma teniendo en cuenta el próximo desnivel: <paramref name="limit"/> si no hay
	/// ninguno. <paramref name="ownPace"/>: hay uno, así que no va pegado al jugador sino a su propio paso hasta donde le toca
	/// esperar: a su distancia de reposo del borde mientras el jugador salta, y en el borde cuando vuelve a andar.
	/// </summary>
	private double LimitAtLedge(double limit, out bool ownPace)
	{
		ownPace = false;
		if (_landingHold > 0)
			return _followDistance;
		int ledge = NextLedge();
		if (ledge < 0)
			return limit;
		ownPace = true;
		double spot = PathDistanceAt(ledge);
		if (_ledgeWaiting)
			spot -= _restCells * (double)_player.CellSize;
		return System.Math.Min(spot, System.Math.Max(_sweepDistance, _followDistance));
	}

	/// <summary>
	/// Parado en el borde. Se gira hacia la caída y salta en cuanto puede. Devuelve true si ha despegado;
	/// <paramref name="blocked"/>: abajo no cabe.
	/// </summary>
	private bool TryJumpFromEdge(bool running, out bool blocked)
	{
		blocked = false;
		int ledge = NextLedge();
		if (_ledgeWaiting || ledge < 0 || PathDistanceAt(ledge) > _followDistance + 1e-3)
			return false;
		double landingDistance = PathDistanceAt(ledge + 1);
		blocked = _sweepBlocked && _sweepDistance < landingDistance - 1e-3;
		Vector3 edge = _player.GroundPosition(PathPointAt(ledge));
		Vector3 landing = _player.GroundPosition(PathPointAt(ledge + 1));
		if (!edge.IsFinite() || !landing.IsFinite())
			return false;
		float yaw = YawOf(GridDirection(Flat(landing - edge)));
		if (Mathf.Abs(Mathf.AngleDifference(_yaw, yaw)) > 0.02f)
		{
			StartTurnClip(GridDirection(Flat(landing - edge)), running);
			_yaw = Mathf.RotateToward(_yaw, yaw, Mathf.DegToRad(PivotTurnRate) * (float)GetProcessDeltaTime());
			_pivoting = true;
		}
		if (Mathf.Abs(Mathf.AngleDifference(_yaw, yaw)) > Mathf.DegToRad(90f * (1f - TurnedEnoughToJump)))
			return false;
		if (_sweepDistance < landingDistance - 1e-3 || _summon.IsPlaying || _recalling || !HasRoomBelow(landing, landingDistance, yaw))
			return false;
		StartLedgeJump(edge, landing, _followDistance, landingDistance, yaw);
		return true;
	}

	/// <summary>Al caer, aunque el jugador se pare al final de este paso, quedará al menos a su distancia de reposo y sin tocarlo.</summary>
	private bool HasRoomBelow(Vector3 landing, double landingDistance, float yaw)
	{
		if (PathEndDistance() - landingDistance < _restCells * (double)_player.CellSize - 1e-3)
			return false;
		return !TouchesPlayer(landing, yaw, PathPointAt(PathPointCount - 1));
	}

	// ---------------------------------------------------------------- el salto

	private void StartLedgeJump(Vector3 edge, Vector3 landing, double edgeDistance, double landingDistance, float yaw)
	{
		_ledgeJumping = true;
		_ledgeFalling = false;
		_ledgeTime = 0f;
		_ledgeEdge = edge;
		_ledgeLanding = landing;
		_ledgeEdgeDistance = edgeDistance;
		_ledgeLandingDistance = landingDistance;
		_ledgeYawFrom = _yaw;
		_ledgeYawTo = yaw;
		_ledgeArc = new LedgeJumpArc(edge.Y - landing.Y, LedgeJumpApex, LedgeJumpGravity);
		_turning = false;
		_turnBlended = false;
		StartPoseSmoothing();
		StartTailLift();
		// Sin animaciones de salto (Togepi, Togetic): salta igual, moviendo las patas.
		if (!PlayLedgeRole(RiseRole, RiseBlend) && _appliedRole is not ("walk" or "run"))
			PlayRole("walk");
		EmitSignal(SignalName.LedgeJumpStarted, edge, landing);
	}

	private void AdvanceLedgeJump(float delta)
	{
		_ledgeTime += delta;
		float progress = Mathf.Min(_ledgeTime / _ledgeArc.Duration, 1f);
		_followDistance = Mathf.Lerp(_ledgeEdgeDistance, _ledgeLandingDistance, (double)progress);
		Vector3 position = _ledgeEdge.Lerp(_ledgeLanding, progress);
		position.Y = _ledgeEdge.Y + _ledgeArc.HeightAt(_ledgeTime);
		GlobalPosition = position;
		_yaw = Mathf.LerpAngle(_ledgeYawFrom, _ledgeYawTo, Mathf.SmoothStep(0f, 1f, Mathf.Min(progress * 2f, 1f)));
		Rotation = new Vector3(0, _yaw, 0);

		if (!_ledgeFalling && _ledgeTime >= _ledgeArc.RiseTime)
		{
			_ledgeFalling = true;
			if (PlayLedgeRole(FallRole, FallBlend))
				_view.AnimationSpeed = FallStartSpeed();
		}
		else if (_ledgeFalling && _view.CurrentAction == FallRole && _view.CurrentActionPhase == "Loop")
		{
			_view.AnimationSpeed = 1f;
		}
		if (progress >= 1f)
			LandFromLedge();
	}

	private void LandFromLedge()
	{
		_ledgeJumping = false;
		_followDistance = _ledgeLandingDistance;
		_yaw = _ledgeYawTo;
		_segmentKey = YawKey(_yaw);
		if (_view.CurrentAction == FallRole)
		{
			_view.AnimationSpeed = 1f;
			_view.EndActionBlended(LandBlend);
			_landingHold = LedgeLandingSeconds;
		}
		EmitSignal(SignalName.LedgeJumpLanded, _ledgeLanding);
	}

	/// <summary>Deja el salto a medias (teletransporte, cambio de modelo): quien llama lo recoloca.</summary>
	private void CancelLedgeJump()
	{
		_landingHold = 0f;
		StopPoseSmoothing();
		if (IsInstanceValid(_tailLift))
			_tailLift.Stop();
		_ledgeWaiting = true;	// si el camino nuevo baja un desnivel, espera al siguiente paso del jugador
		if (!_ledgeJumping)
			return;
		_ledgeJumping = false;
		PlayRole("wait");
	}

	private void StartTailLift()
	{
		Skeleton3D skeleton = VisibleSkeleton();
		if (skeleton == null)
			return;
		if (!IsInstanceValid(_tailLift) || _tailLift.GetParent() != skeleton)
			_tailLift = PokemonTailLift3D.Create(skeleton, this, point => _player?.GroundPosition(point, false).Y ?? float.NaN);
		_tailLift?.Start();
	}

	/// <summary>Tras el salto, la cola sigue apoyada arriba hasta que se aleja del desnivel.</summary>
	private void StopTailLiftWhenFar()
	{
		if (IsInstanceValid(_tailLift) && _tailLift.Active && Flat(GlobalPosition - _ledgeEdge).Length() > TailLiftRange)
			_tailLift.Stop();
	}

	// ---------------------------------------------------------------- altura de la pose

	/// <summary>
	/// Los clips de salto levantan también el cuerpo dentro del modelo, y algunos de golpe: el start de jump_up de Charizard
	/// sube medio metro de un fotograma al siguiente, y su end lo baja igual. Mientras dura el salto se limita esa velocidad
	/// moviendo el modelo; la pose no se toca. Va tras cada mezcla del AnimationPlayer: en _Process se vería un fotograma tarde.
	/// </summary>
	private void StartPoseSmoothing()
	{
		StopPoseSmoothing();
		_poseSkeleton = VisibleSkeleton();
		if (_view.Animations == null || _poseSkeleton == null)
			return;
		_poseBone = FindBodyBone(_poseSkeleton);
		// Milotic se lanza como un muelle, casi 2 m: es su salto, y frenarlo lo estropea.
		// Al despegar o bajar de vuelo sí: ahí el salto solo acompaña.
		if (_poseBone < 0 || !_flightChanging && ClipLift("jump_up") > OwnLeapHeight)
			return;
		_poseLift = MeasurePoseLift();
		_poseMixer = _view.Animations;
		_poseMixer.MixerApplied += SmoothPoseLift;
	}

	private void StopPoseSmoothing()
	{
		if (_poseMixer == null)
			return;
		if (IsInstanceValid(_poseMixer))
			_poseMixer.MixerApplied -= SmoothPoseLift;
		_poseMixer = null;
		_poseSkeleton = null;
		_view.Position = BodyPosition;
	}

	private void SmoothPoseLift()
	{
		if (!IsInstanceValid(_poseSkeleton))
		{
			StopPoseSmoothing();
			return;
		}
		float lift = MeasurePoseLift();
		_poseLift = Mathf.MoveToward(_poseLift, lift, PoseLiftSpeed * (float)GetProcessDeltaTime());
		// Bajar el modelo nunca mete el cuerpo bajo el suelo (al despegar o bajar, como mucho un instante las puntas de los pies).
		float clearance = MeasureLowestPoint() + (_flightChanging ? FlightHeight + FlightFootSink : 0f);
		_poseLift = Mathf.Max(_poseLift, lift - Mathf.Max(clearance, 0f));
		if (!_ledgeJumping && !_flightChanging && _landingHold <= 0f && Mathf.IsEqualApprox(_poseLift, lift))
		{
			StopPoseSmoothing();
			return;
		}
		_view.Position = BodyPosition + Vector3.Up * (_poseLift - lift);
	}

	/// <summary>Altura (m) de la cintura sobre el origen del modelo, en la pose actual.</summary>
	private float MeasurePoseLift()
	{
		Transform3D toModel = _view.GlobalTransform.AffineInverse() * _poseSkeleton.GlobalTransform;
		return (toModel * _poseSkeleton.GetBoneGlobalPose(_poseBone).Origin).Y * _view.Scale.Y;
	}

	/// <summary>Cuánto (m) sube y baja la cintura dentro del start de ese rol. 0 si no lo tiene.</summary>
	private float ClipLift(string role)
	{
		string clip = _view.FindClip(_species?.Visual.GetRole(role)?.Start ?? "");
		if (clip.Length == 0)
			return 0f;
		Animation animation = _view.Animations.GetAnimation(clip);
		string bone = _poseSkeleton.GetBoneName(_poseBone);
		float lowest = float.MaxValue;
		float highest = float.MinValue;
		for (int track = 0; track < animation.GetTrackCount(); track++)
		{
			NodePath path = animation.TrackGetPath(track);
			if (animation.TrackGetType(track) != Animation.TrackType.Position3D || path.GetSubNameCount() == 0 || path.GetSubName(0) != bone)
				continue;
			for (int key = 0; key < animation.TrackGetKeyCount(track); key++)
			{
				float height = animation.TrackGetKeyValue(track, key).AsVector3().Y;
				lowest = Mathf.Min(lowest, height);
				highest = Mathf.Max(highest, height);
			}
		}
		return highest > lowest ? (highest - lowest) * ModelWorldScale() : 0f;
	}

	/// <summary>Altura (m) del hueso más bajo del cuerpo sobre el origen del modelo, en la pose actual.</summary>
	private float MeasureLowestPoint()
	{
		Transform3D toModel = _view.GlobalTransform.AffineInverse() * _poseSkeleton.GlobalTransform;
		float lowest = float.MaxValue;
		// Por debajo de la cintura en la lista: los anteriores son la raíz y los nodos de las mallas, siempre a 0.
		for (int i = _poseBone; i < _poseSkeleton.GetBoneCount(); i++)
			lowest = Mathf.Min(lowest, (toModel * _poseSkeleton.GetBoneGlobalPose(i).Origin).Y);
		return lowest * _view.Scale.Y;
	}

	/// <summary>Hueso del que cuelga todo el cuerpo: el primer hijo de <c>origin</c> (la cintura). -1 si no lo hay.</summary>
	private static int FindBodyBone(Skeleton3D skeleton)
	{
		for (int i = 0; i < skeleton.GetBoneCount(); i++)
		{
			int parent = skeleton.GetBoneParent(i);
			if (parent >= 0 && string.Equals(skeleton.GetBoneName(parent), "origin", System.StringComparison.OrdinalIgnoreCase))
				return i;
		}
		return -1;
	}

	private bool PlayLedgeRole(string role, double blend)
	{
		if (!_view.HasAction(role) || !_view.PlayActionBlended(role, blend))
			return false;
		_appliedRole = role;
		_view.AnimationSpeed = 1f;
		return true;
	}

	/// <summary>El start de jump_down dura más que la caída desde un desnivel: se acelera para que quepan él y algo de loop.</summary>
	private float FallStartSpeed()
	{
		string start = _species?.Visual.GetRole(FallRole)?.Start;
		double length = start == null ? 0 : _view.GetClipLength(start);
		return (float)Mathf.Clamp(length / (_ledgeArc.FallTime * FallStartShare), 1.0, 3.0);
	}

	/// <summary>Dirección de casilla (0-3) de un giro.</summary>
	private static int YawKey(float yaw) => Mathf.RoundToInt(Mathf.PosMod(Mathf.RadToDeg(yaw), 360f) / 90f) % 4;
}
