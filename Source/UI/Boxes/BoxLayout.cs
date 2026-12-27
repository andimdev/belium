using Godot;

namespace Belium.UI.Boxes;

/// <summary>
/// Medidas de la caja en pantalla. Para cambiar la cuadrícula basta con <see cref="Columns"/> y <see cref="Rows"/>:
/// las casillas se reparten solas dentro de la zona útil del fondo. La partida guarda las mismas casillas
/// por caja (SaveFile.BoxSlots): si cambia una, hay que cambiar la otra y adaptar las partidas (SaveJson.FitBoxes).
/// </summary>
public static class BoxLayout
{
	public const int Columns = 6;
	public const int Rows = 5;
	public const int SlotCount = Columns * Rows;

	/// <summary>Lado mayor de la imagen de un Pokémon en su casilla, en píxeles de interfaz (pedido de Andi).</summary>
	public const float PokemonIconSize = 60f;

	/// <summary>Tamaño de los fondos (Resources/Img/box/box_XX.png).</summary>
	public static readonly Vector2 BackgroundSize = new(582, 492);
	/// <summary>Tamaño de las tiras del nombre (Resources/Img/box/box_XX_mini.png).</summary>
	public static readonly Vector2 NamePlateSize = new(380, 50);

	// Zona que ocupan las casillas en el fondo, en píxeles de la imagen: con 6×5 coincide con la cuadrícula que ya
	// trae dibujada box_01.png.
	private static readonly Rect2 GridArea = new(17, 18, 548, 456);
	private const float Gap = 4f;

	public static string BackgroundPath(int box) => $"res://Resources/Img/box/box_{box + 1:00}.png";
	public static string NamePlatePath(int box) => $"res://Resources/Img/box/box_{box + 1:00}_mini.png";

	/// <summary>Rectángulo de una casilla en píxeles del fondo sin escalar.</summary>
	public static Rect2 SlotRect(int slot)
	{
		Vector2 pitch = (GridArea.Size + new Vector2(Gap, Gap)) / new Vector2(Columns, Rows);
		var cell = new Vector2(slot % Columns, slot / Columns);
		return new Rect2(GridArea.Position + cell * pitch, pitch - new Vector2(Gap, Gap));
	}

	/// <summary>Casilla que hay en un punto del fondo sin escalar (-1 si no hay ninguna). Los huecos entre casillas cuentan.</summary>
	public static int SlotAt(Vector2 point)
	{
		Vector2 p = point - GridArea.Position;
		if (p.X < 0 || p.Y < 0 || p.X >= GridArea.Size.X || p.Y >= GridArea.Size.Y)
			return -1;
		int column = Mathf.Min((int)(p.X / (GridArea.Size.X + Gap) * Columns), Columns - 1);
		int row = Mathf.Min((int)(p.Y / (GridArea.Size.Y + Gap) * Rows), Rows - 1);
		return row * Columns + column;
	}
}
