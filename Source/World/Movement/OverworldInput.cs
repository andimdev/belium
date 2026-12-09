using Godot;

namespace Belium.World.Movement;

/// <summary>Acciones de movimiento del overworld y sus teclas por defecto.</summary>
public static class OverworldInput
{
	public static readonly StringName MoveLeft = "move_left";
	public static readonly StringName MoveRight = "move_right";
	public static readonly StringName MoveUp = "move_up";
	public static readonly StringName MoveDown = "move_down";
	public static readonly StringName Run = "run";

	private static readonly (StringName Action, Key[] Keys)[] Bindings =
	{
		(MoveLeft, new[] { Key.A, Key.Left }),
		(MoveRight, new[] { Key.D, Key.Right }),
		(MoveUp, new[] { Key.W, Key.Up }),
		(MoveDown, new[] { Key.S, Key.Down }),
		(Run, new[] { Key.Shift }),
	};

	/// <summary>Crea las acciones que falten y les añade las teclas físicas por defecto (sin duplicar).</summary>
	public static void EnsureDefaultActions()
	{
		foreach (var (action, keys) in Bindings)
		{
			if (!InputMap.HasAction(action))
				InputMap.AddAction(action);
			foreach (Key keycode in keys)
			{
				if (ActionHasKey(action, keycode))
					continue;
				InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = keycode });
			}
		}
	}

	private static bool ActionHasKey(StringName action, Key keycode)
	{
		foreach (InputEvent inputEvent in InputMap.ActionGetEvents(action))
		{
			if (inputEvent is InputEventKey key && key.PhysicalKeycode == keycode)
				return true;
		}
		return false;
	}
}
