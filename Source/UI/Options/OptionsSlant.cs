using Godot;

namespace Belium.UI.Options;

/// <summary>
/// La diagonal de la pantalla de Opciones: la del borde de la banda roja izquierda del menú (Scripts/menu_background.gd). Las filas
/// la siguen al bajar y todos los cortes inclinados tienen su misma pendiente.
/// </summary>
internal static class OptionsSlant
{
	private const float BandTop = 0.27f;
	private const float BandBottom = 0.055f;

	/// <summary>Píxeles que se desplaza en horizontal por cada píxel hacia abajo (negativo: hacia la izquierda).</summary>
	public static float Slope(Vector2 screen) => (BandBottom - BandTop) * screen.X / Mathf.Max(screen.Y, 1f);

	/// <summary>Borde de la banda a la altura <paramref name="y"/>.</summary>
	public static float BandEdge(Vector2 screen, float y) => BandTop * screen.X + Slope(screen) * y;

	/// <summary>Paralelogramo con los lados en la diagonal. <paramref name="rect"/> es lo que ocupa a media altura.</summary>
	public static Vector2[] Shape(Rect2 rect, float slope)
	{
		float half = slope * rect.Size.Y * 0.5f;
		return new Vector2[]
		{
			new(rect.Position.X - half, rect.Position.Y), new(rect.End.X - half, rect.Position.Y),
			new(rect.End.X + half, rect.End.Y), new(rect.Position.X + half, rect.End.Y),
		};
	}

	/// <summary>Dibuja <see cref="Shape"/> con los bordes suavizados: los de Godot salen dentados.</summary>
	public static void DrawShape(CanvasItem ci, Rect2 rect, float slope, Color color)
	{
		Vector2[] p = Shape(rect, slope);
		ci.DrawColoredPolygon(p, color);
		ci.DrawLine(p[0], p[3], color, 1.4f, true);
		ci.DrawLine(p[1], p[2], color, 1.4f, true);
	}
}
