using Godot;

namespace Belium.Graphics;

/// <summary>
/// Opciones gráficas del equipo, fuera de la partida: la calidad en <c>user://opciones.cfg</c> y el motor gráfico en
/// <c>user://motor_grafico.cfg</c>.
/// <para>
/// El motor se elige antes de que arranque ningún código del juego: Godot lee ese segundo archivo al empezar porque project.godot lo
/// nombra en <c>application/config/project_settings_override</c>. Por eso va aparte y solo cambia al reiniciar. Sin el archivo
/// vale el de project.godot (Forward+ con Vulkan).
/// </para>
/// </summary>
public static class GraphicsOptions
{
	public const string ForwardPlus = "forward_plus";
	public const string Compatibility = "gl_compatibility";
	public const string RendererPath = "user://motor_grafico.cfg";

	private const string FilePath = "user://opciones.cfg";
	private const string Section = "graficos";
	private const string QualityKey = "calidad";
	private const string RendererSection = "rendering";
	private const string RendererKey = "renderer/rendering_method";

	public static string LoadQuality()
	{
		var file = new ConfigFile();
		return GraphicsQuality.Of(file.Load(FilePath) == Error.Ok ? file.GetValue(Section, QualityKey, "").AsString() : "").Id;
	}

	public static bool SaveQuality(string id)
	{
		var file = new ConfigFile();
		file.Load(FilePath);	// conserva las demás opciones
		file.SetValue(Section, QualityKey, id);
		return file.Save(FilePath) == Error.Ok;
	}

	/// <summary>El motor guardado, que es el del próximo arranque.</summary>
	public static string LoadRenderer()
	{
		var file = new ConfigFile();
		return file.Load(RendererPath) == Error.Ok && file.GetValue(RendererSection, RendererKey, "").AsString() == Compatibility
			? Compatibility
			: ForwardPlus;
	}

	public static bool SaveRenderer(string id)
	{
		if (id != Compatibility)
			return !FileAccess.FileExists(RendererPath) || DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(RendererPath)) == Error.Ok;
		var file = new ConfigFile();
		file.SetValue(RendererSection, RendererKey, Compatibility);
		return file.Save(RendererPath) == Error.Ok;
	}
}
