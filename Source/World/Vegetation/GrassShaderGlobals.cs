using Godot;

namespace Belium.World.Vegetation;

/// <summary>
/// Uniforms globales que lee Shaders/grass_wind.gdshader (declarados en [shader_globals] de project.godot).
/// </summary>
public static class GrassShaderGlobals
{
	public const int StepSlots = 12;

	private static readonly StringName Actor = "global_grass_actor";
	private static readonly StringName Actor2 = "global_grass_actor_2";
	private static readonly StringName Clock = "global_grass_clock";
	private static readonly StringName[] Steps = BuildStepNames();

	private static StringName[] BuildStepNames()
	{
		var names = new StringName[StepSlots];
		for (int i = 0; i < StepSlots; i++)
			names[i] = $"global_grass_step_{i}";
		return names;
	}

	public static void SetClock(float clock) => RenderingServer.GlobalShaderParameterSet(Clock, clock);

	/// <summary>Posición del personaje y radio en que la hierba se abre (w).</summary>
	public static void SetActor(Vector3 position, float radius) =>
		RenderingServer.GlobalShaderParameterSet(Actor, new Vector4(position.X, position.Y, position.Z, radius));

	/// <summary>Segundo actor (el Pokémon seguidor): posición y radio; radio 0 = no hay.</summary>
	public static void SetSecondActor(Vector3 position, float radius) =>
		RenderingServer.GlobalShaderParameterSet(Actor2, new Vector4(position.X, position.Y, position.Z, radius));

	/// <summary>Pisada en la ranura <paramref name="slot"/>: posición y hora (reloj de hierba) del paso.</summary>
	public static void SetStep(int slot, Vector3 position, float time) =>
		RenderingServer.GlobalShaderParameterSet(Steps[slot], new Vector4(position.X, position.Y, position.Z, time));

	public static void Reset()
	{
		RenderingServer.GlobalShaderParameterSet(Actor, new Vector4(0, -10000, 0, 0));
		RenderingServer.GlobalShaderParameterSet(Actor2, new Vector4(0, -10000, 0, 0));
		foreach (var step in Steps)
			RenderingServer.GlobalShaderParameterSet(step, new Vector4(0, -10000, 0, -1000));
	}
}
