using System.Collections.Generic;
using Godot;

namespace Belium.Characters;

/// <summary>
/// Lado Godot del catálogo: lee <c>characters.json</c> una vez, carga las hojas y construye un
/// <see cref="SpriteFrames"/> por personaje (compartido por todos los nodos que lo usen; no se modifica).
/// </summary>
public static class CharacterLibrary
{
	public const string Directory = "res://Resources/Character";
	public const string CatalogPath = Directory + "/characters.json";

	private static CharacterCatalog _catalog;
	private static readonly Dictionary<string, SpriteFrames> FramesByCharacter = new();
	private static readonly HashSet<string> WarnedFallback = new();

	/// <summary>El catálogo leído y validado. Lanza <see cref="CharacterCatalogException"/> si no se puede usar.</summary>
	public static CharacterCatalog Catalog => _catalog ??= LoadCatalog(CatalogPath);

	public static CharacterCatalog LoadCatalog(string path)
	{
		using var file = FileAccess.Open(path, FileAccess.ModeFlags.Read);
		if (file == null)
			throw new CharacterCatalogException($"no se pudo abrir {path} ({FileAccess.GetOpenError()}).");
		return CharacterCatalog.Parse(file.GetAsText());
	}

	/// <summary>Nombre visible de un personaje, o "" si no está en el catálogo.</summary>
	public static string DisplayName(string characterId) =>
		characterId != null && Catalog.Characters.TryGetValue(characterId, out CharacterDefinition def) ? def.DisplayName : "";

	/// <summary>Olvida lo cargado (pruebas, o tras editar el JSON con el juego abierto).</summary>
	public static void ClearCache()
	{
		_catalog = null;
		FramesByCharacter.Clear();
		WarnedFallback.Clear();
	}

	/// <summary>
	/// Lo necesario para dibujar a <paramref name="characterId"/>. Si no tiene hoja (o no se puede cargar) usa el
	/// respaldo del catálogo y avisa una vez en el log.
	/// </summary>
	public static ResolvedCharacter Resolve(string characterId)
	{
		CharacterCatalog catalog = Catalog;
		CharacterDefinition def = catalog.Resolve(characterId, out bool usedFallback);
		Texture2D texture = usedFallback ? null : LoadSheet(def);
		if (texture == null && !usedFallback)
		{
			usedFallback = true;
			def = catalog.Characters[catalog.FallbackCharacter];
		}
		if (usedFallback)
		{
			texture = LoadSheet(def);
			if (WarnedFallback.Add(characterId ?? ""))
			{
				string reason = catalog.Characters.ContainsKey(characterId ?? "")
					? "aún no tiene spritesheet"
					: "no está en el catálogo";
				GD.PushWarning($"Personajes: «{characterId}» {reason}; se usan los sprites de «{def.Id}».");
			}
		}
		if (texture == null)
			throw new CharacterCatalogException($"no se pudo cargar la hoja del respaldo «{def.Id}» ({def.Spritesheet}).");
		if (!FramesByCharacter.TryGetValue(def.Id, out SpriteFrames frames))
		{
			frames = BuildFrames(catalog, def, texture);
			FramesByCharacter[def.Id] = frames;
		}
		return new ResolvedCharacter(characterId ?? "", def, texture, frames, usedFallback);
	}

	private static Texture2D LoadSheet(CharacterDefinition def)
	{
		if (!def.HasSpritesheet)
			return null;
		string path = $"{Directory}/{def.Spritesheet}";
		if (!ResourceLoader.Exists(path))
		{
			GD.PushError($"Personajes: no existe {path} («{def.Id}»).");
			return null;
		}
		return ResourceLoader.Load<Texture2D>(path);
	}

	/// <summary>Animaciones base en las 4 direcciones (<c>idle_down</c>…) más las extra del personaje.</summary>
	public static SpriteFrames BuildFrames(CharacterCatalog catalog, CharacterDefinition def, Texture2D texture)
	{
		int w = def.FrameSize[0];
		int h = def.FrameSize[1];
		int columnsInSheet = texture.GetWidth() / w;
		int rowsInSheet = texture.GetHeight() / h;
		var atlases = new Dictionary<(int, int), AtlasTexture>();
		AtlasTexture Cell(int column, int row, string animation)
		{
			if (column >= columnsInSheet || row >= rowsInSheet)
				throw new CharacterCatalogException(
					$"{def.Id}: «{animation}» usa el cuadro ({column}, {row}) y la hoja {def.Spritesheet} tiene {columnsInSheet}×{rowsInSheet} cuadros de {w}×{h}.");
			if (!atlases.TryGetValue((column, row), out AtlasTexture atlas))
			{
				atlas = new AtlasTexture { Atlas = texture, Region = new Rect2(column * w, row * h, w, h) };
				atlases[(column, row)] = atlas;
			}
			return atlas;
		}

		var frames = new SpriteFrames();
		frames.RemoveAnimation("default");
		foreach ((string name, BaseAnimation anim) in catalog.BaseAnimations.Animations)
		{
			foreach (string direction in CharacterCatalog.Directions)
			{
				string animation = $"{name}_{direction}";
				int row = catalog.RowFor(def, direction);
				frames.AddAnimation(animation);
				frames.SetAnimationSpeed(animation, anim.Speed);
				frames.SetAnimationLoopMode(animation, anim.Loop ? SpriteFrames.LoopMode.Linear : SpriteFrames.LoopMode.None);
				foreach (int column in anim.Columns)
					frames.AddFrame(animation, Cell(column, row, animation));
			}
		}
		foreach ((string name, ExtraAnimation extra) in def.ExtraAnimations)
		{
			frames.AddAnimation(name);
			frames.SetAnimationSpeed(name, extra.Speed);
			frames.SetAnimationLoopMode(name, extra.Loop ? SpriteFrames.LoopMode.Linear : SpriteFrames.LoopMode.None);
			foreach (int[] cell in extra.Frames)
				frames.AddFrame(name, Cell(cell[0], cell[1], name));
		}
		return frames;
	}
}

/// <summary>Resultado de <see cref="CharacterLibrary.Resolve"/>.</summary>
public sealed record ResolvedCharacter(
	string RequestedId,
	CharacterDefinition Definition,
	Texture2D Texture,
	SpriteFrames Frames,
	bool UsedFallback)
{
	/// <summary>Personaje cuyos sprites se ven (el pedido o el respaldo).</summary>
	public string AppliedId => Definition.Id;
}
