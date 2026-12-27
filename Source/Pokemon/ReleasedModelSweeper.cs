using System;
using Godot;

namespace Belium.Pokemon;

/// <summary>
/// Devuelve la VRAM de los modelos que ya nadie usa. C# retiene los recursos de Godot hasta que pasa su recolector, que no
/// ve la memoria de vídeo y puede tardar minutos. Hacen falta varias pasadas separadas: al caer la escena quedan libres sus
/// materiales, y al caer estos, sus texturas.
///
/// Cada pasada espera a que terminen los finalizadores (3-60 ms): si corrieran a la vez que el hilo principal, Godot puede
/// fallar al crear nodos («Handle is not initialized»). Por eso solo se usa al cerrar menús o cada muchos modelos.
/// </summary>
public partial class ReleasedModelSweeper : Node
{
	private const int Passes = 3;
	private const int FramesBetween = 10;

	private static ReleasedModelSweeper _active;

	private int _passes;
	private int _frames;

	/// <summary>Empieza las pasadas, o las alarga si ya hay unas en marcha.</summary>
	public static void Sweep(SceneTree tree)
	{
		if (!IsInstanceValid(_active) || _active.IsQueuedForDeletion())
		{
			_active = new ReleasedModelSweeper { Name = "ReleasedModelSweeper", ProcessMode = ProcessModeEnum.Always };
			tree.Root.CallDeferred(Node.MethodName.AddChild, _active);
		}
		_active._passes = Passes;
	}

	public override void _Process(double delta)
	{
		if (++_frames < FramesBetween)
			return;
		_frames = 0;
		GC.Collect();
		GC.WaitForPendingFinalizers();
		if (--_passes > 0)
			return;
		_active = null;
		QueueFree();
	}
}
