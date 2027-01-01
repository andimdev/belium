using System;
using System.Globalization;
using Belium.UI.Pokemon;
using Godot;

namespace Belium.UI.Save;

/// <summary>Textos de la pantalla de Guardado y su dibujo con la fuente de los menús.</summary>
public static class SaveText
{
	/// <summary>Una línea centrada en vertical dentro de <paramref name="rect"/>; se encoge si no cabe de ancho.</summary>
	public static void Draw(CanvasItem ci, Rect2 rect, string text, int size, Color color,
		HorizontalAlignment align = HorizontalAlignment.Left, int outline = 0, Color? outlineColor = null)
	{
		Font font = PartyTheme.Font;
		while (size > 14 && font.GetStringSize(text, HorizontalAlignment.Left, -1, size).X > rect.Size.X)
			size--;
		var at = new Vector2(rect.Position.X, rect.Position.Y + (rect.Size.Y + font.GetAscent(size) - font.GetDescent(size)) * 0.5f);
		if (outline > 0)
			ci.DrawStringOutline(font, at, text, align, rect.Size.X, size, outline, outlineColor ?? PartyTheme.Outline);
		ci.DrawString(font, at, text, align, rect.Size.X, size, color);
	}

	/// <summary>Borde suavizado de un polígono: los de Godot salen dentados.</summary>
	public static void SoftEdge(CanvasItem ci, Vector2 from, Vector2 to, Color color) => ci.DrawLine(from, to, color, 1.6f, true);

	/// <summary>«Dom, 14 de invierno · 09:40 · 4° C», con el mismo formato que la tarjeta de tiempo del menú.</summary>
	public static string Moment(Godot.Collections.Dictionary status)
	{
		if (!status.ContainsKey("day"))
			return "—";
		string day = status["weekday_name"].AsString();
		string text = $"{day[..Math.Min(3, day.Length)]}, {status["day"].AsInt32()} de {status["season_name"].AsString().ToLowerInvariant()}"
			+ $" · {status["hour"].AsInt32():00}:{status["minute"].AsInt32():00}";
		return status.ContainsKey("temperature") ? $"{text} · {status["temperature"].AsInt32()}° C" : text;
	}

	/// <summary>«5 h 28 min».</summary>
	public static string PlayTime(long seconds)
	{
		long minutes = Math.Max(seconds, 0) / 60;
		return minutes < 60 ? $"{minutes} min" : $"{minutes / 60} h {minutes % 60:00} min";
	}

	/// <summary>Fecha real del último guardado, en la hora del equipo: «30/12/2026  21:50».</summary>
	public static string LastSaved(string updatedAtUtc) =>
		DateTime.TryParse(updatedAtUtc, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
			out DateTime utc)
			? $"Último guardado: {utc.ToLocalTime().ToString("dd/MM/yyyy  HH:mm", CultureInfo.InvariantCulture)}"
			: "";
}
