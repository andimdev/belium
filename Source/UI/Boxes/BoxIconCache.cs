using System.Collections.Generic;
using Godot;

namespace Belium.UI.Boxes;

/// <summary>
/// Miniaturas de los Pokémon de las cajas. Cada PNG (250×250, importado sin mipmaps) se carga en segundo plano, se recorta
/// a lo visible para poder centrarlo y se reduce con mipmaps: dibujado directamente a su tamaño saldría dentado.
/// <see cref="Pump"/> prepara como mucho una por llamada (unos 3 ms): se llama una vez por fotograma.
/// </summary>
public static class BoxIconCache
{
	/// <summary>Lado mayor de la miniatura: de sobra para pantallas con el juego ampliado.</summary>
	private const int IconPixels = 120;

	/// <summary>El renderizador simulado de headless no admite cargas en otro hilo (errores de RID): ahí se carga en el principal.</summary>
	private static readonly bool InBackground = DisplayServer.GetName() != "headless";

	private static readonly Dictionary<string, Texture2D> Icons = new();
	private static readonly Dictionary<string, Rect2> Frames = new();
	private static readonly List<string> Loading = new();
	private static readonly HashSet<string> Unwanted = new();

	public static int PendingCount => Loading.Count;

	/// <summary>Miniatura ya preparada, o null.</summary>
	public static Texture2D Get(string path) => Icons.GetValueOrDefault(path);

	/// <summary>
	/// Qué parte del PNG original ocupa la miniatura (recortada a lo visible), en un cuadrado de lado 1: sirve para dibujar
	/// todos los PNG al mismo tamaño, con su margen.
	/// </summary>
	public static Rect2 GetFrame(string path) => Frames.TryGetValue(path, out Rect2 frame) ? frame : new Rect2(0, 0, 1, 1);

	public static void Request(string path)
	{
		if (path.Length == 0 || Icons.ContainsKey(path))
			return;
		Unwanted.Remove(path);
		if (!Loading.Contains(path) && (!InBackground || ResourceLoader.LoadThreadedRequest(path, "Texture2D") == Error.Ok))
			Loading.Add(path);
	}

	/// <summary>Prepara la siguiente miniatura cargada. True si hay una nueva para dibujar.</summary>
	public static bool Pump()
	{
		for (int i = 0; i < Loading.Count; i++)
		{
			string path = Loading[i];
			if (InBackground && ResourceLoader.LoadThreadedGetStatus(path) == ResourceLoader.ThreadLoadStatus.InProgress)
				continue;
			Loading.RemoveAt(i);
			var source = (InBackground ? ResourceLoader.LoadThreadedGet(path) : ResourceLoader.Load(path)) as Texture2D;
			if (Unwanted.Remove(path) || source == null)
				return false;
			Icons[path] = Fit(source, IconPixels, out Rect2 frame);
			Frames[path] = frame;
			return true;
		}
		return false;
	}

	/// <summary>Suelta las miniaturas que no estén en <paramref name="keep"/> (null: todas).</summary>
	public static void Trim(ICollection<string> keep = null)
	{
		foreach (string path in new List<string>(Icons.Keys))
		{
			if (keep == null || !keep.Contains(path))
				Icons.Remove(path);
		}
		// Una carga empezada no se puede cancelar: se recoge al terminar y se descarta.
		foreach (string path in Loading)
		{
			if (keep == null || !keep.Contains(path))
				Unwanted.Add(path);
		}
	}

	/// <summary>Lo suelta todo y espera a las cargas pendientes (al cerrar el juego).</summary>
	public static void Shutdown()
	{
		if (InBackground)
		{
			foreach (string path in Loading)
				ResourceLoader.LoadThreadedGet(path);
		}
		Loading.Clear();
		Unwanted.Clear();
		Icons.Clear();
	}

	/// <summary>Copia de la imagen recortada a lo visible, con su lado mayor de <paramref name="pixels"/> y con mipmaps.</summary>
	public static Texture2D Fit(Texture2D source, int pixels) => Fit(source, pixels, out _);

	private static Texture2D Fit(Texture2D source, int pixels, out Rect2 frame)
	{
		frame = new Rect2(0, 0, 1, 1);
		using Image full = source.GetImage();
		if (full == null)
			return source;
		if (full.IsCompressed())
			full.Decompress();
		Rect2I visible = full.GetUsedRect();
		if (visible.Size.X <= 0 || visible.Size.Y <= 0)
			return source;
		Vector2 canvas = full.GetSize();
		float side = Mathf.Max(canvas.X, canvas.Y);
		frame = new Rect2((visible.Position + (new Vector2(side, side) - canvas) * 0.5f) / side, (Vector2)visible.Size / side);
		using Image icon = full.GetRegion(visible);
		float scale = pixels / (float)Mathf.Max(visible.Size.X, visible.Size.Y);
		icon.Resize(Mathf.Max(1, Mathf.RoundToInt(visible.Size.X * scale)), Mathf.Max(1, Mathf.RoundToInt(visible.Size.Y * scale)),
			Image.Interpolation.Lanczos);
		icon.GenerateMipmaps();
		return ImageTexture.CreateFromImage(icon);
	}
}
