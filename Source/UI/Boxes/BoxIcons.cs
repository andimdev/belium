using Godot;

namespace Belium.UI.Boxes;

/// <summary>
/// Iconos de los botones, el menú de ordenar y la búsqueda, dibujados como una familia: trazo de 3 px con puntas y esquinas
/// redondas, como los de Resources/Materials/Icons, dentro de un cuadro de unos 32 px.
/// </summary>
public static class BoxIcons
{
	private const float Width = 3f;

	/// <summary>Selección simple: una casilla con el cursor del ratón.</summary>
	public static void Single(CanvasItem ci, Vector2 c, Color ink, Color back)
	{
		Stroke(ci, ink, c + new Vector2(-1, 14), c + new Vector2(-14, 14), c + new Vector2(-14, -14), c + new Vector2(14, -14), c + new Vector2(14, -1));
		Vector2 tip = c + new Vector2(-3, -3);
		var arrow = new[]
		{
			tip, tip + new Vector2(5.5f, 19), tip + new Vector2(9.5f, 11.5f), tip + new Vector2(17.5f, 8.5f),
		};
		// Contorno del color del fondo: separa el cursor de la casilla.
		ci.DrawPolyline(new[] { arrow[0], arrow[1], arrow[2], arrow[3], arrow[0] }, back, 7f, true);
		ci.DrawColoredPolygon(arrow, ink);
		Stroke(ci, ink, 2f, arrow[0], arrow[1], arrow[2], arrow[3], arrow[0]);
	}

	/// <summary>Selección múltiple: cuatro casillas dentro de un marco discontinuo.</summary>
	public static void Multiple(CanvasItem ci, Vector2 c, Color ink)
	{
		const float side = 7f;
		foreach (Vector2 cell in new[] { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(-1, 1), new Vector2(1, 1) })
			ci.DrawStyleBox(Rounded(ink, 2), new Rect2(c + cell * 5.5f - new Vector2(side, side) * 0.5f, new Vector2(side, side)));
		Dashes(ci, new Rect2(c - new Vector2(16, 16), new Vector2(32, 32)), ink, Width, 6.5f);
	}

	/// <summary>Ordenar: líneas de menor a mayor y una flecha hacia abajo.</summary>
	public static void Sort(CanvasItem ci, Vector2 c, Color ink)
	{
		for (int i = 0; i < 4; i++)
		{
			float y = c.Y - 13f + i * 8.67f;
			Stroke(ci, ink, new Vector2(c.X - 15, y), new Vector2(c.X - 9 + i * 3.4f, y));
		}
		float x = c.X + 10f;
		Stroke(ci, ink, new Vector2(x, c.Y - 13), new Vector2(x, c.Y + 12.5f));
		Stroke(ci, ink, new Vector2(x - 6, c.Y + 7), new Vector2(x, c.Y + 13), new Vector2(x + 6, c.Y + 7));
	}

	public static void Search(CanvasItem ci, Vector2 c, Color ink)
	{
		Vector2 lens = c + new Vector2(-3, -3);
		ci.DrawArc(lens, 10.5f, 0, Mathf.Tau, 40, ink, Width, true);
		Stroke(ci, ink, lens + new Vector2(8, 8), c + new Vector2(14, 14));
	}

	/// <summary>Por ID: almohadilla.</summary>
	public static void Number(CanvasItem ci, Vector2 c, Color ink)
	{
		foreach (float d in new[] { -4.5f, 4.5f })
		{
			Stroke(ci, ink, c + new Vector2(d + 2f, -10), c + new Vector2(d - 2f, 10));
			Stroke(ci, ink, c + new Vector2(-10, d), c + new Vector2(10, d));
		}
	}

	/// <summary>Por nombre: etiqueta.</summary>
	public static void Tag(CanvasItem ci, Vector2 c, Color ink)
	{
		Stroke(ci, ink, c + new Vector2(-11, -8), c + new Vector2(4, -8), c + new Vector2(12, 0), c + new Vector2(4, 8),
			c + new Vector2(-11, 8), c + new Vector2(-11, -8));
		ci.DrawCircle(c + new Vector2(4, 0), 2.2f, ink);
	}

	/// <summary>Contorno de trazos redondeados; cada lado empieza y acaba en trazo para cerrar las esquinas.</summary>
	public static void Dashes(CanvasItem ci, Rect2 rect, Color color, float width, float dash)
	{
		Vector2 a = rect.Position;
		Vector2 b = new(rect.End.X, a.Y);
		Vector2 c = rect.End;
		Vector2 d = new(a.X, rect.End.Y);
		foreach ((Vector2 from, Vector2 to) in new[] { (a, b), (b, c), (d, c), (a, d) })
		{
			int parts = Mathf.Max(1, Mathf.RoundToInt(from.DistanceTo(to) / dash)) | 1;
			Vector2 step = (to - from) / parts;
			for (int i = 0; i < parts; i += 2)
				Stroke(ci, color, width, from + step * i, from + step * (i + 1));
		}
	}

	private static void Stroke(CanvasItem ci, Color ink, params Vector2[] points) => Stroke(ci, ink, Width, points);

	private static void Stroke(CanvasItem ci, Color ink, float width, params Vector2[] points)
	{
		ci.DrawPolyline(points, ink, width, true);
		// Algo menor que medio trazo: el suavizado del círculo lo ensancha y las puntas parecerían bolitas.
		foreach (Vector2 p in points)
			ci.DrawCircle(p, width * 0.5f - 0.45f, ink, true, -1f, true);
	}

	private static StyleBoxFlat Rounded(Color color, int radius)
	{
		var s = new StyleBoxFlat { BgColor = color, AntiAliasing = true };
		s.SetCornerRadiusAll(radius);
		return s;
	}
}
