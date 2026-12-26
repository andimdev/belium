using System;
using Belium.Integration.Terrain3D;
using Belium.World.Ground;
using Godot;

namespace Belium.World.Movement;

/// <summary>
/// Jugador del overworld 3D (cualquier personaje: el aspecto lo pone <c>Belium.Characters.CharacterVisual3D</c>
/// según la partida; escena <c>Scenes/Character/player_3d.tscn</c>): paso por casillas sobre Terrain3D, escalones de entrada y caminatas
/// guionizadas (puertas, cinemáticas). Traducido de Scripts/Overworld/player_character_3d.gd (09-12-2026)
/// con el mismo comportamiento.
///
/// Interpolación visual: el cuerpo se mueve en la física; el sprite (top_level) y la cámara se dibujan entre
/// las posiciones de los dos últimos ticks (<see cref="GetVisualPosition"/>). Tras un teletransporte llamar a
/// <see cref="ResetVisualInterpolation"/> y a <c>FixedFollowCamera3D.SnapNow()</c>.
///
/// Desde GDScript (nombres C#): señales <c>GridStepStarted</c>, <c>GridStepCompleted</c>, <c>StepBlocked</c>,
/// <c>ScriptedWalkFinished</c>; métodos <c>SetControlEnabled</c>, <c>WalkScripted</c> (no es corrutina: esperar
/// la señal <c>ScriptedWalkFinished</c>), <c>SetSpriteVisible</c>, <c>GetVisualPosition</c>,
/// <c>ResetVisualInterpolation</c>; propiedades <c>WalkSpeed</c>, <c>RunSpeed</c>, <c>ControlEnabled</c>…
///
/// Toque suave hacia el lado contrario al que mira: solo se gira, sin dar el paso. Si la tecla sigue pulsada al cumplir
/// <see cref="TapTurnSeconds"/>, camina o corre. Hacia donde ya mira o en cruz (90°), el paso es inmediato.
///
/// Bloqueo global (menú, diálogo, batalla): <see cref="PlayerControlLocks"/> / autoload <c>ControlJugador</c>.
/// Afecta a todos los jugadores a la vez y no toca <c>ControlEnabled</c>.
/// </summary>
[GlobalClass]
public partial class OverworldPlayer3D : CharacterBody3D, IVisualPositionSource
{
	[Signal] public delegate void GridStepStartedEventHandler(Vector3 startPosition, Vector3 targetPosition, Vector3 direction);
	[Signal] public delegate void GridStepCompletedEventHandler(Vector3 worldPosition, Vector3 direction);
	/// <summary>Se emite cuando un paso hacia <c>direction</c> queda bloqueado (colisión, relieve o hueco).</summary>
	[Signal] public delegate void StepBlockedEventHandler(Vector3 fromPosition, Vector3 direction);
	/// <summary>Se emite al terminar <see cref="WalkScripted"/>.</summary>
	[Signal] public delegate void ScriptedWalkFinishedEventHandler();

	/// <summary>Grupo de los personajes que se mueven por la cuadrícula 3D.</summary>
	public const string Group = "grid_movement_actor_3d";

	private static readonly StringName FacingDown = "down";
	private static readonly StringName FacingUp = "up";
	private static readonly StringName FacingLeft = "left";
	private static readonly StringName FacingRight = "right";

	[Export(PropertyHint.NodePathValidTypes, "MovementGrid3D")] public NodePath MovementGridPath { get; set; } = new();
	[Export(PropertyHint.NodePathValidTypes, "Camera3D")] public NodePath CameraPath { get; set; } = new();
	[Export(PropertyHint.NodePathValidTypes, "Terrain3D")] public NodePath TerrainPath { get; set; } = new();
	[Export(PropertyHint.Range, "0.1,10,0.1,or_greater")] public float FallbackCellSize { get; set; } = 1.0f;
	[Export(PropertyHint.Range, "0.1,20,0.1,or_greater")] public float WalkSpeed { get; set; } = 3.4f;
	[Export(PropertyHint.Range, "0.1,30,0.1,or_greater")] public float RunSpeed { get; set; } = 5.5f;
	/// <summary>
	/// Segundos que hay que mantener la dirección contraria a la que mira para dar el paso; si se suelta antes, solo se
	/// gira. Cuentan desde que se pulsó la tecla, también durante el paso anterior. 0 = sin giro previo.
	/// </summary>
	[Export(PropertyHint.Range, "0,0.5,0.01")] public float TapTurnSeconds { get; set; } = 0.15f;
	[Export] public bool ControlEnabled { get; set; } = true;
	[Export(PropertyHint.Range, "0,0.2,0.005")] public float GroundClearance { get; set; } = 0.025f;
	[Export(PropertyHint.Range, "0,60,1")] public float MaximumGroundSlopeDegrees { get; set; } = 40.0f;

	/// <summary>
	/// El jugador lee el teclado: <see cref="ControlEnabled"/> y ningún bloqueo global activo
	/// (<see cref="PlayerControlLocks"/>: menú, diálogo, batalla…).
	/// </summary>
	public bool CanReadInput => ControlEnabled && !PlayerControlLocks.IsLocked;

	/// <summary>Hacia dónde mira el sprite: <c>down</c>, <c>up</c>, <c>left</c> o <c>right</c>.</summary>
	public StringName FacingDirection { get; private set; } = FacingDown;
	/// <summary>Hay un paso de casilla en curso.</summary>
	public bool IsStepping => _isStepping;
	/// <summary>El paso actual (o el último) es corriendo.</summary>
	public bool ActiveRunning => _activeRunning;
	public AnimatedSprite3D AnimatedSprite => _animatedSprite;
	/// <summary>
	/// Altura del sprite sobre la posición del cuerpo. Antes de _Ready se toma de la posición del
	/// <c>AnimatedSprite3D</c>; después (sprite en top_level) se cambia aquí (p. ej. al cambiar de personaje).
	/// </summary>
	public Vector3 SpriteOffset
	{
		get => _spriteOffset;
		set => _spriteOffset = value;
	}
	/// <summary>
	/// Casilla donde estará el jugador al terminar el paso actual (o donde está, si no se mueve). Es la que se
	/// guarda en la partida: guardar a mitad de paso no deja una posición entre dos casillas.
	/// </summary>
	public Vector3 LogicalPosition => _isStepping ? _stepTarget : GlobalPosition;

	/// <summary>Lado de una casilla en metros (la de <c>MovementGridPath</c> o <see cref="FallbackCellSize"/>).</summary>
	public float CellSize => GetCellSize();

	/// <summary>Dirección del mundo hacia la que mira el personaje (según <see cref="FacingDirection"/> y la cámara).</summary>
	public Vector3 GetFacingVector()
	{
		Vector3 right = ScreenRightDirection();
		Vector3 up = Vector3.Up.Cross(right);
		if (FacingDirection == FacingRight)
			return right;
		if (FacingDirection == FacingLeft)
			return -right;
		return FacingDirection == FacingUp ? up : -up;
	}

	private AnimatedSprite3D _animatedSprite;
	private MovementGrid3D _movementGrid;
	private Camera3D _viewCamera;
	private Terrain3DGateway _terrain;
	private bool _isStepping;
	private Vector3 _stepStart = Vector3.Zero;
	private Vector3 _stepTarget = Vector3.Zero;
	private Vector3 _stepDirection = Vector3.Zero;
	private float _activeSpeed;
	private bool _activeRunning;
	private bool _scriptedMotion;
	// Acciones de dirección y segundos que lleva pulsada cada una (0 en el tick en que se pulsa).
	private static readonly StringName[] MoveActions =
		{ OverworldInput.MoveLeft, OverworldInput.MoveRight, OverworldInput.MoveUp, OverworldInput.MoveDown };
	private readonly double[] _heldSeconds = new double[MoveActions.Length];
	private int _turnAction = -1;	// dirección que acaba de girar al jugador y aún no se sabe si es un toque; -1 = ninguna
	// Interpolación visual: posiciones del cuerpo en los dos últimos ticks de física.
	// El sprite y la cámara se dibujan entre ambas, así el movimiento es fluido
	// aunque la pantalla y la física no vayan acompasadas.
	private Vector3 _visualPrevious = Vector3.Zero;
	private Vector3 _visualCurrent = Vector3.Zero;
	private Vector3 _spriteOffset = Vector3.Zero;

	public override void _Ready()
	{
		_animatedSprite = GetNode<AnimatedSprite3D>("AnimatedSprite3D");
		AddToGroup(Group);
		OverworldInput.EnsureDefaultActions();
		_movementGrid = GetNodeOrNull<MovementGrid3D>(MovementGridPath ?? new NodePath());
		_viewCamera = GetNodeOrNull<Camera3D>(CameraPath ?? new NodePath());
		Node terrainNode = GetNodeOrNull(TerrainPath ?? new NodePath());
		_terrain = terrainNode != null && terrainNode.IsClass("Terrain3D")
			? new Terrain3DGateway(this, TerrainPath)
			: null;
		SnapToGrid();
		UpdateIdleAnimation();
		// El sprite se coloca a mano en _Process (ver GetVisualPosition).
		_spriteOffset = _animatedSprite.Position;
		_animatedSprite.TopLevel = true;
		ResetVisualInterpolation();
	}

	public override void _Process(double delta)
	{
		_animatedSprite.GlobalPosition = GetVisualPosition() + _spriteOffset;
	}

	/// <summary>
	/// Posición del cuerpo para dibujar este fotograma: entre los dos últimos ticks de física.
	/// La lee también la cámara (FixedFollowCamera3D).
	/// </summary>
	public Vector3 GetVisualPosition()
	{
		return _visualPrevious.Lerp(_visualCurrent, (float)Engine.GetPhysicsInterpolationFraction());
	}

	/// <summary>Llamar tras un salto de posición (teletransporte) para que no se dibuje el trayecto intermedio.</summary>
	public void ResetVisualInterpolation()
	{
		_visualPrevious = GlobalPosition;
		_visualCurrent = GlobalPosition;
	}

	public override void _PhysicsProcess(double delta)
	{
		PhysicsTick((float)delta);
		_visualPrevious = _visualCurrent;
		_visualCurrent = GlobalPosition;
	}

	private void PhysicsTick(float delta)
	{
		TrackHeldActions(delta);
		if (_isStepping)
		{
			AdvanceStep(delta);
			return;
		}

		if (_scriptedMotion)
			return;

		if (!CanReadInput)
		{
			_turnAction = -1;
			Velocity = Vector3.Zero;
			UpdateIdleAnimation();
			return;
		}

		if (!TryStartRequestedStep())
		{
			Velocity = Vector3.Zero;
			UpdateIdleAnimation();
		}
	}

	/// <summary>
	/// Atiende la dirección pulsada: empieza el paso, o solo gira al jugador si es la contraria a la que mira y aún puede
	/// ser un toque suave. False si no hay que dar ningún paso por ahora.
	/// </summary>
	private bool TryStartRequestedStep()
	{
		int action = ReadMoveAction();
		if (action < 0)
		{
			_turnAction = -1;
			return false;
		}
		Vector3 direction = ActionDirection(action);
		if (direction.Dot(GetFacingVector()) < -0.5f)
		{
			UpdateFacingFromDirection(direction);
			_turnAction = action;
		}
		else if (_turnAction != action)
		{
			_turnAction = -1;	// hacia donde ya mira o en cruz: paso inmediato
		}
		if (_turnAction == action && _heldSeconds[action] < TapTurnSeconds - 0.0001)
			return false;
		_turnAction = -1;
		StartStep(direction, Input.IsActionPressed(OverworldInput.Run));
		return true;
	}

	private void TrackHeldActions(double delta)
	{
		for (int i = 0; i < MoveActions.Length; i++)
		{
			bool held = Input.IsActionPressed(MoveActions[i]) && !Input.IsActionJustPressed(MoveActions[i]);
			_heldSeconds[i] = held ? _heldSeconds[i] + delta : 0;
		}
	}

	public void SetControlEnabled(bool enabled)
	{
		ControlEnabled = enabled;
		if (!enabled)
			_turnAction = -1;
		if (!ControlEnabled && !_isStepping)
		{
			Velocity = Vector3.Zero;
			UpdateIdleAnimation();
		}
	}

	/// <summary>
	/// Orienta el sprite (<c>down</c>, <c>up</c>, <c>left</c> o <c>right</c>). Se puede llamar antes de _Ready
	/// (al cargar la partida); un valor desconocido se ignora y devuelve false.
	/// </summary>
	public bool SetFacing(StringName facing)
	{
		if (facing != FacingDown && facing != FacingUp && facing != FacingLeft && facing != FacingRight)
			return false;
		FacingDirection = facing;
		_turnAction = -1;
		if (_animatedSprite != null && !_isStepping && !_scriptedMotion)
			UpdateIdleAnimation();
		return true;
	}

	/// <summary>Muestra u oculta el sprite (p. ej. al cruzar una puerta).</summary>
	public void SetSpriteVisible(bool visible)
	{
		_animatedSprite.Visible = visible;
	}

	/// <summary>
	/// Camina hasta <paramref name="target"/> por movimiento guionado: no pasa por la física, así que atraviesa
	/// colisiones. Pensado para puertas y cinemáticas; el llamador debe haber desactivado el control
	/// (<see cref="SetControlEnabled"/>(false)). Al terminar emite <see cref="SignalName.ScriptedWalkFinished"/>.
	/// GDScript: <c>player.call(&amp;"WalkScripted", destino, segundos)</c> y luego
	/// <c>await Signal(player, &amp;"ScriptedWalkFinished")</c>.
	/// </summary>
	public void WalkScripted(Vector3 target, float duration)
	{
		_scriptedMotion = true;
		_turnAction = -1;
		Vector3 direction = target - GlobalPosition;
		direction.Y = 0.0f;
		if (direction != Vector3.Zero)
			UpdateFacingFromDirection(direction.Normalized());
		_activeRunning = false;
		PlayMovementAnimation();
		// La altura sigue al suelo (terreno + escalones de entrada), así sube los escalones al entrar.
		Vector3 start = GlobalPosition;
		Tween tween = CreateTween();
		// En la física, igual que el paso normal, para que la interpolación visual lo dibuje fluido.
		tween.SetProcessMode(Tween.TweenProcessMode.Physics);
		tween.TweenMethod(
			Callable.From<float>(progress =>
			{
				Vector3 point = start.Lerp(target, progress);
				Vector3 grounded = GroundPosition(point);
				if (grounded.IsFinite())
					point.Y = grounded.Y;
				GlobalPosition = point;
			}),
			0.0f, 1.0f, Mathf.Max(duration, 0.01f));
		tween.Finished += () =>
		{
			_scriptedMotion = false;
			UpdateIdleAnimation();
			EmitSignal(SignalName.ScriptedWalkFinished);
		};
	}

	private void StartStep(Vector3 direction, bool running)
	{
		_stepStart = GlobalPosition;
		_stepDirection = direction.Normalized();
		_activeRunning = running;
		_activeSpeed = running ? RunSpeed : WalkSpeed;
		float cellSize = GetCellSize();
		Vector3 proposedTarget = GlobalPosition + _stepDirection * cellSize;
		_stepTarget = GroundPosition(SnapPosition(proposedTarget));
		UpdateFacingFromDirection(_stepDirection);
		if (!_stepTarget.IsFinite())
		{
			UpdateIdleAnimation();
			return;
		}

		if (_movementGrid != null && !_movementGrid.ContainsWorldPosition(_stepTarget))
		{
			UpdateIdleAnimation();
			return;
		}

		if (!CanTraverseStep(GlobalPosition, _stepTarget))
		{
			EmitSignal(SignalName.StepBlocked, GlobalPosition, _stepDirection);
			UpdateIdleAnimation();
			return;
		}

		_isStepping = true;
		PlayMovementAnimation();
		EmitSignal(SignalName.GridStepStarted, _stepStart, _stepTarget, _stepDirection);
	}

	private void AdvanceStep(float delta)
	{
		MoveAlongStep(_activeSpeed * delta, delta);
	}

	/// <summary>
	/// Avanza <paramref name="travelDistance"/> metros hacia el destino del paso. Si sobra recorrido al llegar y
	/// el jugador sigue pulsando, el sobrante se gasta en el paso siguiente dentro del mismo tick: así la
	/// velocidad es constante entre casillas (antes se perdía parte de un tick en cada casilla y se notaba un
	/// tirón).
	/// </summary>
	private void MoveAlongStep(float travelDistance, float delta)
	{
		Vector3 remaining = _stepTarget - GlobalPosition;
		remaining.Y = 0.0f;
		float distanceRemaining = remaining.Length();
		bool reachesTarget = distanceRemaining <= travelDistance + 0.0005f;
		Vector3 nextPosition = reachesTarget
			? _stepTarget
			: GroundPosition(GlobalPosition + remaining.Normalized() * travelDistance);
		if (!nextPosition.IsFinite())
		{
			GlobalPosition = _stepStart;
			FinishStep(false);
			return;
		}
		Vector3 motion = nextPosition - GlobalPosition;
		Velocity = motion / delta;
		KinematicCollision3D collision = MoveAndCollide(motion);
		if (collision != null)
		{
			GlobalPosition = _stepStart;
			FinishStep(false);
		}
		else if (reachesTarget)
		{
			GlobalPosition = _stepTarget;
			float leftover = travelDistance - distanceRemaining;
			FinishStep();
			if (_isStepping && leftover > 0.0005f)
			{
				MoveAlongStep(leftover, delta);
				if (_isStepping)
					Velocity = _stepDirection * _activeSpeed;
			}
		}
	}

	private void FinishStep(bool completed = true)
	{
		_isStepping = false;
		Velocity = Vector3.Zero;
		if (completed)
			EmitSignal(SignalName.GridStepCompleted, GlobalPosition, _stepDirection);

		// StartStep ya deja la animación que toca, también si el paso queda bloqueado.
		if (CanReadInput && completed && TryStartRequestedStep())
			return;
		UpdateIdleAnimation();
	}

	/// <summary>Dirección pedida (índice en <see cref="MoveActions"/>): manda la recién pulsada. -1 si no hay ninguna.</summary>
	private static int ReadMoveAction()
	{
		for (int i = 0; i < MoveActions.Length; i++)
		{
			if (Input.IsActionJustPressed(MoveActions[i]))
				return i;
		}

		float horizontal = Input.GetAxis(OverworldInput.MoveLeft, OverworldInput.MoveRight);
		float vertical = Input.GetAxis(OverworldInput.MoveUp, OverworldInput.MoveDown);
		if (Mathf.IsZeroApprox(horizontal) && Mathf.IsZeroApprox(vertical))
			return -1;
		if (Mathf.Abs(horizontal) >= Mathf.Abs(vertical))
			return horizontal < 0 ? 0 : 1;
		return vertical < 0 ? 2 : 3;
	}

	/// <summary>Dirección del mundo de una acción. La grilla conserva sus ejes: la cámara decide cuál toca a cada tecla.</summary>
	private Vector3 ActionDirection(int action)
	{
		Vector3 screenRight = ScreenRightDirection();
		Vector3 screenUp = Vector3.Up.Cross(screenRight);
		return action switch
		{
			0 => -screenRight,
			1 => screenRight,
			2 => screenUp,
			_ => -screenUp,
		};
	}

	/// <summary>Eje del mundo que corresponde a «derecha» en pantalla según la cámara.</summary>
	public Vector3 ScreenRightDirection()
	{
		Camera3D camera = IsInstanceValid(_viewCamera) ? _viewCamera : GetViewport().GetCamera3D();
		if (camera == null)
		{
			// Conserva la orientación del mapa de prueba original cuando no hay cámara.
			return Vector3.Left;
		}
		Vector3 right = camera.GlobalBasis.X;
		if (Mathf.Abs(right.X) >= Mathf.Abs(right.Z))
			return right.X >= 0.0f ? Vector3.Right : Vector3.Left;
		return right.Z >= 0.0f ? Vector3.Back : Vector3.Forward;
	}

	private void UpdateFacingFromDirection(Vector3 direction)
	{
		Vector3 screenRight = ScreenRightDirection();
		float horizontal = direction.Dot(screenRight);
		float vertical = direction.Dot(Vector3.Up.Cross(screenRight));
		if (Mathf.Abs(horizontal) > Mathf.Abs(vertical))
			FacingDirection = horizontal > 0.0f ? FacingRight : FacingLeft;
		else
			FacingDirection = vertical > 0.0f ? FacingUp : FacingDown;
	}

	private void PlayMovementAnimation()
	{
		string prefix = _activeRunning ? "run_" : "walk_";
		var animationName = new StringName(prefix + FacingDirection);
		if (_animatedSprite.SpriteFrames?.HasAnimation(animationName) == true)
			_animatedSprite.Play(animationName);
	}

	private void UpdateIdleAnimation()
	{
		var animationName = new StringName("idle_" + FacingDirection);
		if (_animatedSprite.SpriteFrames?.HasAnimation(animationName) == true)
			_animatedSprite.Play(animationName);
	}

	private void SnapToGrid()
	{
		Vector3 grounded = GroundPosition(SnapPosition(GlobalPosition));
		if (grounded.IsFinite())
		{
			GlobalPosition = grounded;
			// Es un salto, no un movimiento: que la interpolación no lo dibuje.
			ResetVisualInterpolation();
		}
		else
		{
			ControlEnabled = false;
			GD.PushWarning($"{Name}: coloca al personaje sobre una región de Terrain3D sin agujeros.");
		}
	}

	/// <summary>
	/// Posición apoyada en el suelo. Con <paramref name="includeSteps"/> suma los escalones de entrada
	/// (<see cref="EntranceSteps3D"/>, grupo <c>elevated_ground_3d</c>); sin él, solo el terreno.
	/// Devuelve <see cref="Vector3.Inf"/> sobre un hueco del terreno.
	/// </summary>
	public Vector3 GroundPosition(Vector3 worldPosition, bool includeSteps = true)
	{
		if (_terrain == null)
			return worldPosition;
		float height = _terrain.GetSurfaceHeight(worldPosition);
		if (!float.IsFinite(height))
			return Vector3.Inf;
		if (includeSteps)
			height = EntranceSteps3D.ResolveHeight(GetTree(), worldPosition, height);
		worldPosition.Y = height + GroundClearance;
		return worldPosition;
	}

	/// <summary>Revisa todo el paso, también los agujeros y el relieve entre sus extremos.</summary>
	public bool CanTraverseStep(Vector3 start, Vector3 target)
	{
		double flatDistance = new Vector2(target.X - start.X, target.Z - start.Z).Length();
		double sampleSpacing = Math.Min(GetCellSize() * 0.2, 0.2);
		int samples = Math.Max(1, (int)Math.Ceiling(flatDistance / sampleSpacing));
		double maxSlope = Math.Tan(Mathf.DegToRad((double)MaximumGroundSlopeDegrees));
		Vector3 previous = start;
		Vector3 previousTerrain = GroundPosition(start, false);
		for (int index = 1; index <= samples; index++)
		{
			Vector3 point = start.Lerp(target, (float)((double)index / samples));
			Vector3 next = GroundPosition(point);
			if (!next.IsFinite())
				return false;
			Vector3 motion = next - previous;
			float horizontalDistance = new Vector2(motion.X, motion.Z).Length();
			// La pendiente se mide solo con el terreno: los escalones de entrada son empinados a propósito y no
			// deben bloquear el paso.
			Vector3 nextTerrain = GroundPosition(point, false);
			float terrainRise = Mathf.Abs(nextTerrain.Y - previousTerrain.Y);
			previousTerrain = nextTerrain;
			if (_terrain != null && terrainRise > horizontalDistance * maxSlope)
				return false;
			Transform3D probe = GlobalTransform;
			probe.Origin = previous;
			if (TestMove(probe, motion))
				return false;
			previous = next;
		}
		return true;
	}

	private Vector3 SnapPosition(Vector3 worldPosition)
	{
		if (_movementGrid != null)
			return _movementGrid.SnapWorldPosition(worldPosition);
		Vector3 snapped = worldPosition;
		snapped.X = (float)Mathf.Snapped((double)worldPosition.X, FallbackCellSize);
		snapped.Z = (float)Mathf.Snapped((double)worldPosition.Z, FallbackCellSize);
		return snapped;
	}

	private float GetCellSize()
	{
		if (_movementGrid != null)
			return _movementGrid.CellSize;
		return FallbackCellSize;
	}
}
