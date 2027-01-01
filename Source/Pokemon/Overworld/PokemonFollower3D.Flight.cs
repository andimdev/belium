using Belium.Pokemon.Species;
using Belium.Save;
using Belium.World.Movement;
using Godot;

namespace Belium.Pokemon.Overworld;

/// <summary>
/// Seguir al jugador volando (Docs/seguidor_volador.md). Pedido por Andi (29-12-2026), solo para las especies con clips de tierra y de
/// vuelo (<see cref="PokemonVisualData.CanFly"/>):
/// <list type="number">
/// <item>Todos caminan hasta que se elija otra cosa. Tras el rugido de la interacción emite <see cref="FlightQuestionRequested"/> y
/// UIRoot pregunta con el sistema de diálogos; la respuesta vuelve por <see cref="AnswerFlightQuestion"/>.</item>
/// <item>«Sí» a volar: <c>jump_up</c> mientras sube y después el <c>wait</c> de vuelo. «Sí» a caminar: <c>jump_down</c> mientras baja, su
/// <c>end</c> al tocar el suelo y el <c>wait</c> de tierra. El jugador espera quieto y nadie cambia de casilla.</item>
/// <item>Vale para toda su línea evolutiva y se guarda en la partida (<see cref="SaveService.SetSpeciesFlying"/>).</item>
/// <item>Con «Pokémon voladores: Siempre» en Opciones van todos volando y no se pregunta; lo elegido para cada línea se conserva.</item>
/// </list>
/// El nodo sigue siempre en el suelo: camino, colisiones, hierba y distancia al jugador van como en tierra. Solo sube el modelo, y
/// con él su sombra, su luz, su llama y su reflejo.
/// </summary>
public partial class PokemonFollower3D
{
	/// <summary>
	/// Terminó de rugir y puede elegir. <paramref name="displayName"/>: mote o nombre de la especie; <paramref name="toFly"/>: se pregunta
	/// si empieza a volar (si no, a caminar). Quien la atiende responde siempre con <see cref="AnswerFlightQuestion"/>.
	/// </summary>
	[Signal] public delegate void FlightQuestionRequestedEventHandler(string displayName, bool toFly);
	/// <summary>Acabó de despegar (<paramref name="flying"/>) o de posarse.</summary>
	[Signal] public delegate void FlightChangedEventHandler(bool flying);

	private static readonly StringName FlightLock = "follower_flight";
	private const double TakeOffBlend = 0.12;
	private const double DescentBlend = 0.2;
	private const double HoverBlend = 0.35;
	private const float LandingTimeout = 3f;	// s: por si un clip de aterrizaje no terminara
	private const float FlightFootSink = 0.15f;	// m que pueden hundirse un instante los pies para que el cuerpo no suba a tirones
	private const float AirborneHeight = 0.15f;	// m a partir de los que ya no pisa la hierba
	private const float TerrainSmoothTime = 0.22f;	// s que tarda en seguir los cambios de altura del suelo
	private const float TerrainLookAhead = 0.7f;	// m por delante que mira para subir antes de llegar
	private const int FlyingBoxSamples = 6;
	private const float TakeOffMaxStep = 0.3f;	// m por fotograma (a 60 fps), sin contar la mezcla con wait: si el impulso sube más de golpe, se reparte
	private const float TakeOffSmoothStep = 0.12f;	// m por fotograma con los que se reparte
	private const float SlowestTakeOff = 0.2f;
	private const int LeapSamplesPerFrame = 10;

	/// <summary>Segundos que tarda en subir hasta su altura de vuelo.</summary>
	[Export(PropertyHint.Range, "0.2,3,0.05")] public float TakeOffSeconds { get; set; } = 0.9f;
	/// <summary>Segundos que tarda en bajar hasta el suelo, sin contar el aterrizaje.</summary>
	[Export(PropertyHint.Range, "0.2,3,0.05")] public float DescentSeconds { get; set; } = 0.8f;

	private bool _flying;	// de qué manera sigue (o empieza a seguir, mientras despega o baja)
	private bool _flightChanging;
	private bool _flightTouchedDown;
	private float _flightTime;
	private float _crouchSeconds;	// lo que tarda jump_up en despegar los pies
	private float _takeOffSpeed = 1f;	// velocidad del start de jump_up al despegar (ver MeasureTakeOffSpeed)
	private float _flyLift;	// metros que sube el modelo: 0 en tierra, la altura de vuelo en el aire
	private float _terrainLag;	// lo que aún no ha seguido de un cambio de altura del suelo
	private float _smoothGround = float.NaN;
	private float _smoothGroundSpeed;
	private bool _askAfterRoar;
	private bool _flightOptionChanged;
	private bool _flightQuestionOpen;
	private float _roleBlendLeft;	// s que faltan para que termine la mezcla entre dos roles
	private BodyMeasures _groundBody;
	private BodyMeasures _flyingBody;

	/// <summary>Lo que cambia entre ir por tierra y volar.</summary>
	private readonly record struct BodyMeasures(Aabb Box, float Radius, float CenterHeight, float WalkClipSpeed, float RunClipSpeed,
		PokemonFollowerReach Reach);

	/// <summary>Sigue al jugador volando.</summary>
	public bool IsFlying => _flying;
	/// <summary>Está despegando o bajando.</summary>
	public bool IsChangingFlight => _flightChanging;
	/// <summary>Se ha emitido la pregunta y aún no hay respuesta.</summary>
	public bool IsFlightQuestionOpen => _flightQuestionOpen;
	/// <summary>Metros que está ahora el modelo por encima de su sitio en tierra.</summary>
	public float FlightHeight => _flyLift + _terrainLag;
	/// <summary>Su especie tiene los dos juegos de clips: puede caminar y volar.</summary>
	public bool CanChooseFlight => _species?.Visual.CanFly ?? false;

	private bool IsFlightBusy => _flightQuestionOpen || _flightChanging;
	private bool IsAirborne => _flyLift > AirborneHeight;
	private float FlyHeight => _species?.Visual.OverworldFlyHeight ?? 0f;
	// Volando, cada clip lleva el cuerpo a una altura distinta: ni el giro (una capa sobre walk o run) corta la mezcla entre dos roles, ni
	// un cambio de rol corta el giro. En tierra apenas se nota y sigue como estaba.
	private bool IsBlendingInFlight => _flying && _roleBlendLeft > 0f;
	private bool IsTurningInFlight => _flying && _turning && _turnBlended && _view.IsOverlayPlaying;
	/// <summary>Posición del modelo dentro del seguidor, con la altura de vuelo.</summary>
	private Vector3 BodyPosition => _viewPosition + Vector3.Up * FlightHeight;
	private SaveService FlightSave => GetNodeOrNull<SaveService>("/root/Partida");
	/// <summary>Con el jugador quieto y sin nada más a medias.</summary>
	private bool CanStartFlight => IsActive && CanChooseFlight && _player is { IsStepping: false } && !IsSummoning && !_recalling && !IsLedgeBusy
		&& !PlayerControlLocks.IsLocked;

	// ---------------------------------------------------------------- «Pokémon voladores» de las Opciones

	private void WatchFlightOption()
	{
		if (FlightSave is { } save)
			save.OptionChanged += OnOptionChanged;
	}

	private void UnwatchFlightOption()
	{
		if (FlightSave is { } save)
			save.OptionChanged -= OnOptionChanged;
	}

	private void OnOptionChanged(string id, string value) => _flightOptionChanged |= id == GameOptionCatalog.FlyingPokemon;

	/// <summary>Tras cambiar el ajuste despega o baja en cuanto se sale del menú y está en <c>wait</c>: dormido, al despertar.</summary>
	private void UpdateFlightOption()
	{
		if (!_flightOptionChanged || IsFlightBusy || _askAfterRoar || _view.CurrentAction != "wait" || !CanStartFlight)
			return;
		_flightOptionChanged = false;
		if (FlightSave.IsSpeciesFlying(_species.SpeciesId) != _flying)
			StartFlightChange();
	}

	// ---------------------------------------------------------------- la pregunta

	/// <summary>Pregunta en cuanto acaba el rugido y vuelve a <c>wait</c>. Si entretanto se abrió otra interfaz, no pregunta.</summary>
	private void UpdateFlightQuestion()
	{
		if (!_askAfterRoar || _roaring || _roarOnWake || _view.CurrentAction != "wait")
			return;
		_askAfterRoar = false;
		if (!CanStartFlight || (FlightSave?.AreFlyersAlwaysFlying() ?? false))
			return;
		_flightQuestionOpen = true;
		EmitSignal(SignalName.FlightQuestionRequested, FollowerDisplayName(), !_flying);
	}

	/// <summary>
	/// Respuesta a <see cref="FlightQuestionRequested"/>. Con <paramref name="accepted"/> lo apunta en la partida y despega o baja, con el
	/// jugador quieto hasta que termina. Devuelve true si ha empezado a cambiar; false si dijo que no o el seguidor ya es otro.
	/// </summary>
	public bool AnswerFlightQuestion(bool accepted)
	{
		if (!_flightQuestionOpen)
			return false;
		_flightQuestionOpen = false;
		SaveService save = FlightSave;
		if (!accepted || save == null || !IsActive || !CanChooseFlight || _recalling || IsLedgeBusy || save.GetFollower() != FollowerUid
			|| !save.SetSpeciesFlying(_species.SpeciesId, !_flying))
			return false;
		StartFlightChange();
		return true;
	}

	/// <summary>Olvida la pregunta, hecha o por hacer.</summary>
	private void CancelFlightQuestion()
	{
		_askAfterRoar = false;
		_flightQuestionOpen = false;
	}

	private string FollowerDisplayName()
	{
		string nickname = FindFollower()?.Nickname ?? "";
		return nickname.Length > 0 ? nickname : _species?.DisplayName ?? "";
	}

	// ---------------------------------------------------------------- despegar y bajar

	private void StartFlightChange()
	{
		_flying = !_flying;
		_flightChanging = true;
		_flightTouchedDown = false;
		_flightTime = 0f;
		_turning = false;
		_turnBlended = false;
		if (IsInstanceValid(_tailLift))
			_tailLift.Stop();
		PlayerControlLocks.Set(FlightLock, true);
		StartPoseSmoothing();
		_view.Flying = _flying;
		string start = _view.FindClip(_species.Visual.GetRole(RiseRole)?.Start ?? "");
		_crouchSeconds = _flying && start.Length > 0 ? (float)_view.Animations.GetAnimation(start).Length * 0.5f / _takeOffSpeed : 0f;
		if (PlayLedgeRole(_flying ? RiseRole : FallRole, _flying ? TakeOffBlend : DescentBlend) && _flying)
			_view.AnimationSpeed = _takeOffSpeed;
	}

	private void AdvanceFlightChange(float delta)
	{
		_flightTime += delta;
		FollowTerrainInFlight(delta);
		float t = Mathf.Clamp((_flightTime - _crouchSeconds) / Mathf.Max(_flying ? TakeOffSeconds : DescentSeconds, 0.05f), 0f, 1f);
		if (_flying)
		{
			_flyLift = FlyHeight * (1f - (1f - t) * (1f - t));	// sube con el impulso y llega frenando
			if (_view.CurrentActionPhase != "Start")
				_view.AnimationSpeed = 1f;
			if (t >= 1f)
				FinishFlightChange();
		}
		else if (!_flightTouchedDown)
		{
			_flyLift = FlyHeight * (1f - t * t);	// cae cada vez más deprisa, como en un salto
			if (t >= 1f)
			{
				_flightTouchedDown = true;
				_view.EndActionBlended(LandBlend);
			}
		}
		else if (_view.CurrentAction != FallRole || _flightTime > DescentSeconds + LandingTimeout)
		{
			FinishFlightChange();
		}
	}

	private void FinishFlightChange()
	{
		_flightChanging = false;
		_flyLift = _flying ? FlyHeight : 0f;
		if (_view.CurrentAction != "wait")
			_view.PlayActionBlended("wait", _flying ? HoverBlend : MoveBlend);
		_appliedRole = "wait";
		_view.AnimationSpeed = 1f;
		UseBody(_flying ? _flyingBody : _groundBody);
		// Si de la otra manera descansa más cerca, no se acerca hasta que el jugador ande. Si descansa más lejos (volando necesita más sitio),
		// se aparta al segundo, como siempre que está demasiado cerca (WatchPosition).
		_restLagOverride = PlayerPathDistance() - _followDistance;
		_standingTime = 0;
		_nextFixAt = RepositionSeconds;
		ResetSweep(_followDistance);
		ResetInactivity();
		PlayerControlLocks.Set(FlightLock, false);
		EmitSignal(SignalName.FlightChanged, _flying);
	}

	/// <summary>Si el mapa se cierra a mitad del despegue, el jugador del siguiente no queda bloqueado.</summary>
	private void ReleaseFlightLock()
	{
		if (_flightChanging)
			PlayerControlLocks.Set(FlightLock, false);
	}

	/// <summary>Teletransporte o cambio de modelo: olvida la pregunta y acaba de golpe lo que estuviera a medias.</summary>
	private void SettleFlight()
	{
		CancelFlightQuestion();
		_smoothGround = float.NaN;
		_terrainLag = 0f;
		bool changing = _flightChanging;
		if (changing)
			FinishFlightChange();
		if (_summon.IsPlaying)
			_summon.MoveBase(BodyPosition);
		else if (changing || _flying)
			_view.Position = BodyPosition;
	}

	// ---------------------------------------------------------------- en el aire

	/// <summary>
	/// Coloca el modelo a su altura sobre el suelo. Los escalones y desniveles los sigue suavemente, y empieza a subir un poco antes
	/// de llegar para no rozarlos.
	/// </summary>
	private void FollowTerrainInFlight(float delta)
	{
		if (!_flying && !_flightChanging)
			return;
		float ground = GlobalPosition.Y;
		Vector3 ahead = _player.GroundPosition(PathPoint(_followDistance + TerrainLookAhead, out _));
		float target = ahead.IsFinite() ? Mathf.Max(ground, ahead.Y) : ground;
		if (!float.IsFinite(_smoothGround))
		{
			_smoothGround = ground;
			_smoothGroundSpeed = 0f;
		}
		// Muelle con amortiguación crítica: sin tirones ni rebotes, y estable con cualquier delta.
		float omega = 2f / TerrainSmoothTime;
		float damping = 1f + 2f * delta * omega;
		float pull = delta * omega * omega;
		float scale = 1f / (damping + delta * pull);
		float height = (damping * _smoothGround + delta * _smoothGroundSpeed + delta * pull * target) * scale;
		_smoothGroundSpeed = (_smoothGroundSpeed + pull * (target - _smoothGround)) * scale;
		_smoothGround = height;
		// Al posarse, el retraso se acaba con la altura: los pies terminan justo en el suelo.
		_terrainLag = (_smoothGround - ground) * (FlyHeight > 0f ? Mathf.Min(_flyLift / FlyHeight, 1f) : 0f);
		if (_summon.IsPlaying)
			_summon.MoveBase(BodyPosition);
		else if (_poseMixer == null)
			_view.Position = BodyPosition;	// si no, lo pone SmoothPoseLift
	}

	// ---------------------------------------------------------------- partida y medidas

	/// <summary>Al elegir seguidor o cargar la partida: si su línea vuela, sale ya volando. Se carga en tierra para medirlo.</summary>
	private void LoadFlight(string speciesId)
	{
		CancelFlightQuestion();
		_flightOptionChanged = false;
		_flying = CanChooseFlight && (FlightSave?.IsSpeciesFlying(speciesId) ?? false);
		_view.Flying = false;
		_flyLift = _flying ? FlyHeight : 0f;
		_terrainLag = 0f;
		_smoothGround = float.NaN;
	}

	/// <summary>
	/// Recién medido en tierra: lo mide también volando (aún no se ve) y lo deja como toque. Los que no pueden elegir, sin cambios.
	/// </summary>
	private void MeasureFlight()
	{
		_takeOffSpeed = 1f;
		if (!CanChooseFlight)
			return;
		_groundBody = CurrentBody();
		_view.Flying = true;
		PoseForMeasuring(0.0);
		MeasureClipSpeeds();
		MeasureSize();
		_flyingBody = CurrentBody();
		_takeOffSpeed = MeasureTakeOffSpeed();
		_view.Flying = _flying;
		PoseForMeasuring(0.0);
		UseBody(_flying ? _flyingBody : _groundBody);
	}

	/// <summary>
	/// Velocidad del impulso (start de jump_up). Es 1 salvo que ni SmoothPoseLift pueda evitar un tirón: la cola de Mewtwo se queda junto
	/// al suelo mientras el cuerpo sube 77 cm en dos fotogramas, y retrasar el cuerpo la enterraría. Entonces va más despacio.
	/// </summary>
	private float MeasureTakeOffSpeed()
	{
		string start = _view.FindClip(_species.Visual.GetRole(RiseRole)?.Start ?? "");
		Skeleton3D skeleton = VisibleSkeleton();
		int bone = skeleton == null ? -1 : FindBodyBone(skeleton);
		if (start.Length == 0 || bone < 0 || !_view.PlayActionBlended(RiseRole, 0) || _view.Animations is not { } animations)
			return 1f;
		_poseSkeleton = skeleton;
		_poseBone = bone;
		double length = animations.GetAnimation(start).Length;
		int count = Mathf.CeilToInt(length * 60.0 * LeapSamplesPerFrame) + 1;
		var lifts = new float[count];
		var floors = new float[count];	// lo más bajo que puede quedar el cuerpo sin enterrar nada
		for (int i = 0; i < count; i++)
		{
			animations.Seek(Mathf.Min(i / (60.0 * LeapSamplesPerFrame), length), true);
			lifts[i] = MeasurePoseLift();
			floors[i] = lifts[i] - Mathf.Max(MeasureLowestPoint() + FlightFootSink, 0f);
		}
		_poseSkeleton = null;
		if (LargestLeapStep(lifts, floors, LeapSamplesPerFrame) <= TakeOffMaxStep)
			return 1f;
		for (int stride = LeapSamplesPerFrame - 1; stride > SlowestTakeOff * LeapSamplesPerFrame; stride--)
		{
			if (LargestLeapStep(lifts, floors, stride) <= TakeOffSmoothStep)
				return stride / (float)LeapSamplesPerFrame;
		}
		return SlowestTakeOff;
	}

	/// <summary>Lo que más sube el cuerpo en un fotograma, ya suavizado, si el clip avanza <paramref name="stride"/> muestras en cada uno.</summary>
	private static float LargestLeapStep(float[] lifts, float[] floors, int stride)
	{
		float height = lifts[0];
		float largest = 0f;
		int last = lifts.Length - 1;
		for (int i = 0; i < last;)
		{
			i = Mathf.Min(i + stride, last);
			float next = Mathf.Max(Mathf.MoveToward(height, lifts[i], PoseLiftSpeed / 60f), floors[i]);
			largest = Mathf.Max(largest, next - height);
			height = next;
		}
		return largest;
	}

	private void PoseForMeasuring(double share)
	{
		_view.PlayActionBlended("wait", 0);
		if (_view.Animations is { } animations)
			animations.Seek(animations.CurrentAnimationLength * share, true);
	}

	/// <summary>Caja del cuerpo volando: la de un aleteo entero, que las alas ocupan más que en cualquiera de sus poses.</summary>
	private Aabb MeasureFlyingBox(Aabb bones)
	{
		Aabb? box = null;
		for (int i = 0; i < FlyingBoxSamples; i++)
		{
			PoseForMeasuring(i / (double)FlyingBoxSamples);
			Aabb pose = MeasurePoseBox(bones);
			box = box?.Merge(pose) ?? pose;
		}
		return box ?? bones;
	}

	private BodyMeasures CurrentBody() => new(_bodyBox, _radius, _centerHeight, _walkClipSpeed, _runClipSpeed, _reach);

	private void UseBody(BodyMeasures body)
	{
		_bodyBox = body.Box;
		_radius = body.Radius;
		_centerHeight = body.CenterHeight;
		_walkClipSpeed = body.WalkClipSpeed;
		_runClipSpeed = body.RunClipSpeed;
		UpdateBodyBox();
		SetCells(body.Reach, _player?.CellSize ?? 1f);
	}
}
