using Belium.Graphics;
using Godot;

namespace Belium.World.Environment;

/// <summary>
/// Luz ambiente que da el cielo de un mapa según la altura del sol (<see cref="Path"/>, la generan
/// <c>Tools/Pokemon/bake_sky_ambient.gd</c> y <c>Tools/Graphics/bake_opengl_sky.gd</c>). Cada motor gráfico tiene la suya: en OpenGL
/// el cielo no puede pasar de blanco y da bastante menos luz que en Vulkan.
/// </summary>
public sealed class SkyAmbientTable
{
	private const string Path = "res://Resources/Materials/3D/Shared/sky_ambient.json";

	private readonly Vector3[] _rows;	// de sol en el nadir (-1) a sol en el cenit (+1), a pasos iguales

	private SkyAmbientTable(Vector3[] rows) => _rows = rows;

	/// <summary>Tabla de la escena donde vive el entorno con ese motor gráfico, o null si no tiene.</summary>
	/// <param name="overcast">Cielo cubierto de nubes, en vez de despejado.</param>
	public static SkyAmbientTable Load(Godot.Environment environment, string renderer, bool overcast = false)
	{
		string scene = environment.ResourcePath.Split("::")[0];
		if (scene.Length == 0 || !FileAccess.FileExists(Path))
			return null;
		string tags = (renderer == GraphicsOptions.Compatibility, overcast) switch
		{
			(true, true) => $" ({renderer}, cubierto)",
			(true, false) => $" ({renderer})",
			(false, true) => " (cubierto)",
			_ => "",
		};
		Variant parsed = Json.ParseString(FileAccess.GetFileAsString(Path));
		if (parsed.VariantType != Variant.Type.Dictionary || !parsed.AsGodotDictionary().TryGetValue(scene + tags, out Variant found))
			return null;
		Godot.Collections.Array list = found.AsGodotArray();
		if (list.Count < 2)
			return null;
		var rows = new Vector3[list.Count];
		for (int i = 0; i < rows.Length; i++)
		{
			Godot.Collections.Array c = list[i].AsGodotArray();
			rows[i] = new Vector3(c[0].AsSingle(), c[1].AsSingle(), c[2].AsSingle());
		}
		return new SkyAmbientTable(rows);
	}

	/// <summary>Luz lineal (puede pasar de 1), sin la energía del fondo del entorno.</summary>
	public Vector3 At(float sunHeight)
	{
		float at = (Mathf.Clamp(sunHeight, -1f, 1f) + 1f) * 0.5f * (_rows.Length - 1);
		int i = Mathf.Min((int)at, _rows.Length - 2);
		return _rows[i].Lerp(_rows[i + 1], at - i);
	}
}
