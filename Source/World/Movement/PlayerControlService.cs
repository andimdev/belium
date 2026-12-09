using Godot;

namespace Belium.World.Movement;

/// <summary>
/// Autoload <c>ControlJugador</c>: puerta de GDScript a <see cref="PlayerControlLocks"/>.
/// <code>
/// var control := get_node("/root/ControlJugador")
/// control.call(&amp;"SetLocked", &amp;"menu", true)   # bloquea a todos los jugadores activos
/// control.call(&amp;"SetLocked", &amp;"menu", false)  # suelta solo el motivo «menu»
/// control.call(&amp;"IsLocked")                      # ¿hay algún motivo activo?
/// </code>
/// Señal <c>LockedChanged(bool locked)</c> al pasar de libre a bloqueado o al revés.
/// </summary>
public partial class PlayerControlService : Node
{
	[Signal] public delegate void LockedChangedEventHandler(bool locked);

	public override void _EnterTree()
	{
		PlayerControlLocks.LockedChanged += OnLockedChanged;
	}

	public override void _ExitTree()
	{
		PlayerControlLocks.LockedChanged -= OnLockedChanged;
	}

	public void SetLocked(StringName reason, bool locked) => PlayerControlLocks.Set(reason, locked);

	public bool IsLocked() => PlayerControlLocks.IsLocked;

	public bool IsLockedBy(StringName reason) => PlayerControlLocks.IsLockedBy(reason);

	public Godot.Collections.Array<StringName> GetReasons() => new(PlayerControlLocks.GetReasons());

	public void ClearAll() => PlayerControlLocks.Clear();

	private void OnLockedChanged(bool locked) => EmitSignal(SignalName.LockedChanged, locked);
}
