using Belium.World.Movement;
using Godot;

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
/// (Traducido de Scripts/Overworld/fixed_follow_camera_3d.gd, 09-12-2026.)
/// </summary>
[GlobalClass]
public partial class FixedFollowCamera3D : Node3D
{
	// Objetivos en GDScript que también exponen la posición visual.
	private static readonly StringName MethodGetVisualPositionGd = "get_visual_position";

	[Export(PropertyHint.NodePathValidTypes, "Node3D")] public NodePath TargetPath { get; set; } = new();
	[Export] public Vector3 FocusOffset { get; set; } = new(0.0f, 0.85f, 0.0f);
	[Export(PropertyHint.Range, "0.1,30,0.1,or_greater")] public float FollowSmoothing { get; set; } = 8.0f;
	[Export] public bool SnapOnReady { get; set; } = true;

	private Node3D _target;

	public override void _Ready()
	{
		_target = GetNodeOrNull<Node3D>(TargetPath ?? new NodePath());
		if (_target != null && SnapOnReady)
			SnapNow();
	}

	public override void _Process(double delta)
	{
		if (!IsInstanceValid(_target))
			return;
		float weight = (float)(1.0 - System.Math.Exp(-FollowSmoothing * delta));
		GlobalPosition = GlobalPosition.Lerp(DesiredPosition(), weight);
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
}
