using Godot;

namespace Belium.Weather;

/// <summary>Opciones del jugador que no dependen de la partida (<c>user://opciones.cfg</c>).</summary>
public static class WeatherOptions
{
	private const string FilePath = "user://opciones.cfg";
	private const string Section = "accesibilidad";
	private const string SoftFlashesKey = "destellos_suaves";

	/// <summary>Rayos casi sin luz, para personas fotosensibles. Por defecto desactivado: los normales ya son suaves.</summary>
	public static bool LoadSoftFlashes()
	{
		var file = new ConfigFile();
		return file.Load(FilePath) == Error.Ok && file.GetValue(Section, SoftFlashesKey, false).AsBool();
	}

	public static void SaveSoftFlashes(bool enabled)
	{
		var file = new ConfigFile();
		file.Load(FilePath);
		file.SetValue(Section, SoftFlashesKey, enabled);
		file.Save(FilePath);
	}
}
