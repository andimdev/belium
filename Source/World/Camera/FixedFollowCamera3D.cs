using Belium.World.Movement;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

namespace Belium.World.Camera;

/// <summary>
/// Sigue únicamente la traslación del personaje. La orientación permanece fija, por lo que la cámara nunca
/// orbita ni hereda giros del actor.
///
/// Fluidez (09-12-2026): el jugador se mueve en la física (60 ticks/s), pero la pantalla dibuja a su propio
/// ritmo. La cámara se mueve en <c>_Process</c> y sigue la posición VISUAL del jugador
/// (<see cref="IVisualPositionSource.GetVisualPosition"/>, interpolada entre los dos últimos ticks), así no da
/// «tumbos» aunque un fotograma reciba 0 o 2 ticks. No usa la interpolación de física del motor (con ella la
/// cámara se descolocaba en algunos casos).
///
/// La posición y el FOV de la Camera3D se leen del perfil de la CameraZone
/// activa. El cambio se interpola con smoothstep para que entrar en una zona
/// no provoque un salto; las subregiones no participan porque MapZones3D solo
/// cambia el perfil cuando cambia la zona principal.
/// (Traducido de Scripts/Overworld/fixed_follow_camera_3d.gd, 09-12-2026.)
/// </summary>
[GlobalClass]
public partial class FixedFollowCamera3D : Node3D
{
	// Objetivos en GDScript que también exponen la posición visual.
	private static readonly StringName MethodGetVisualPositionGd = "get_visual_position";

	[Export(PropertyHint.NodePathValidTypes, "Node3D")] public NodePath TargetPath { get; set; } = new();
	[Export(PropertyHint.NodePathValidTypes, "Camera3D")] public NodePath CameraPath { get; set; } = new("Camera3D");
	[Export(PropertyHint.NodePathValidTypes, "Node")] public NodePath ZoneControllerPath { get; set; } = new("..");
	[Export] public Vector3 FocusOffset { get; set; } = new(0.0f, 0.85f, 0.0f);
	[Export(PropertyHint.Range, "0.1,30,0.1,or_greater")] public float FollowSmoothing { get; set; } = 9.5f;
	[Export] public bool SnapOnReady { get; set; } = true;

	private Node3D _target;
	private Camera3D _camera;
	private Node _zoneController;
	private string _activeZoneId = string.Empty;
	private Vector3 _profileStartOffset;
	private Vector3 _profileTargetOffset;
	private float _profileStartFov;
	private float _profileTargetFov;
	private float _profileTransitionDuration = 1.35f;
	private float _profileTransitionElapsed;
	private bool _profileInitialized;

	public override void _Ready()
	{
		_target = GetNodeOrNull<Node3D>(TargetPath ?? new NodePath());
		_camera = GetNodeOrNull<Camera3D>(CameraPath ?? new NodePath());
		_zoneController = GetNodeOrNull<Node>(ZoneControllerPath ?? new NodePath());
		// El rig está fuera del jugador: no hereda sus giros ni sus pequeños
		// cambios de física. El orden de proceso queda después del movimiento.
		ProcessPriority = 10;
		if (_target != null && SnapOnReady)
			SnapNow();
	}

	public override void _Process(double delta)
	{
		if (!IsInstanceValid(_target))
			return;
		float weight = (float)(1.0 - System.Math.Exp(-FollowSmoothing * delta));
		GlobalPosition = GlobalPosition.Lerp(DesiredPosition(), weight);
		UpdateCameraProfile((float)delta);
	}

	/// <summary>
	/// Coloca la cámara sobre el objetivo sin suavizado. Llamarla tras teletransportar al jugador
	/// (cargar partida, salir de una casa). GDScript: <c>rig.call(&amp;"SnapNow")</c>.
	/// </summary>
	public void SnapNow()
	{
		if (IsInstanceValid(_target))
			GlobalPosition = DesiredPosition();
	}

	private Vector3 DesiredPosition()
	{
		if (_target is IVisualPositionSource source)
			return source.GetVisualPosition() + FocusOffset;
		if (_target.HasMethod(MethodGetVisualPositionGd))
			return _target.Call(MethodGetVisualPositionGd).AsVector3() + FocusOffset;
		return _target.GlobalPosition + FocusOffset;
	}

	private void UpdateCameraProfile(float delta)
	{
		if (!IsInstanceValid(_camera) || !IsInstanceValid(_zoneController))
			return;
		if (!_zoneController.HasMethod("get_active_camera_zone_id") ||
			!_zoneController.HasMethod("get_active_camera_profile"))
			return;

		string zoneId = _zoneController.Call("get_active_camera_zone_id").AsString();
		if (string.IsNullOrEmpty(zoneId))
			return;
		if (zoneId != _activeZoneId)
		{
			Variant profileValue = _zoneController.Call("get_active_camera_profile");
			if (profileValue.VariantType != Variant.Type.Dictionary)
				return;
			GDictionary profile = profileValue.AsGodotDictionary();
			Vector3 targetOffset = ReadVector3(profile, "camera_offset", new Vector3(-12.0f, 12.0f, 0.0f));
			float targetFov = ReadFloat(profile, "camera_fov", 42.0f);
			float duration = Mathf.Max(0.1f, ReadFloat(profile, "camera_transition_seconds", 1.35f));

			_activeZoneId = zoneId;
			if (!_profileInitialized)
			{
				_camera.Position = targetOffset;
				_camera.Fov = targetFov;
				AimAtRigFocus();
				_profileStartOffset = targetOffset;
				_profileTargetOffset = targetOffset;
				_profileStartFov = targetFov;
				_profileTargetFov = targetFov;
				_profileTransitionDuration = duration;
				_profileTransitionElapsed = duration;
				_profileInitialized = true;
				return;
			}

			_profileStartOffset = _camera.Position;
			_profileTargetOffset = targetOffset;
			_profileStartFov = _camera.Fov;
			_profileTargetFov = targetFov;
			_profileTransitionDuration = duration;
			_profileTransitionElapsed = 0.0f;
		}

		if (_profileTransitionElapsed >= _profileTransitionDuration)
			return;
		_profileTransitionElapsed = Mathf.Min(_profileTransitionElapsed + delta, _profileTransitionDuration);
		float linear = _profileTransitionElapsed / _profileTransitionDuration;
		float smooth = linear * linear * (3.0f - 2.0f * linear);
		_camera.Position = _profileStartOffset.Lerp(_profileTargetOffset, smooth);
		_camera.Fov = Mathf.Lerp(_profileStartFov, _profileTargetFov, smooth);
		AimAtRigFocus();
	}

	private void AimAtRigFocus()
	{
		// LookAt recibe una posición GLOBAL. El rig ya está colocado sobre la
		// posición visual de Cynthia + FocusOffset, así que ese punto conserva la
		// orientación original y evita mirar por accidente al origen del mapa.
		// Solo cambia el ángulo vertical por el desplazamiento del perfil; nunca
		// gira con Cynthia ni con el Pokémon seguidor.
		_camera.LookAt(GlobalPosition, Vector3.Up);
	}

	private static Vector3 ReadVector3(GDictionary profile, string key, Vector3 fallback)
	{
		if (!profile.TryGetValue(key, out Variant value) || value.VariantType != Variant.Type.Vector3)
			return fallback;
		return value.AsVector3();
	}

	private static float ReadFloat(GDictionary profile, string key, float fallback)
	{
		if (!profile.TryGetValue(key, out Variant value))
			return fallback;
		return (float)value.AsDouble();
	}
}
