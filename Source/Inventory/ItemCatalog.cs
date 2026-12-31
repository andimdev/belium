using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;

namespace Belium.Inventory;

/// <summary>Un objeto de <c>Resources/Pokemon/utils/items.json</c>. Solo lo que se usa hoy; añadir campos cuando hagan falta.</summary>
/// <param name="Id">Clave del json (<c>ultra_ball</c>), la misma que usa la partida.</param>
/// <param name="IconPath">Imagen del objeto, a partir de <c>source</c>.</param>
public sealed record Item(string Id, string DisplayName, string IconPath);

/// <summary>
/// Lee <c>utils/items.json</c> una vez. Un objeto desconocido da null, nunca una excepción.
/// Los objetos pueden ir en grupos (<c>balls</c>, <c>mega_stone</c>… sin lista fija) o sueltos en el primer nivel.
/// El id es único en todo el archivo: si se repite, se avisa y vale el primero.
/// Clase de Godot solo para que las pruebas en GDScript puedan llamar a <see cref="Summary"/>.
/// </summary>
public partial class ItemCatalog : RefCounted
{
	public const string ItemsPath = "res://Resources/Pokemon/utils/items.json";
	private const string IconDirectory = "res://Resources/Materials/items";

	private static Dictionary<string, Item> _items;

	public static Item Get(string id) => id != null && Items.TryGetValue(id, out Item item) ? item : null;

	/// <summary>id → [nombre, imagen]. Sin texto usa el catálogo del juego; con texto lee ese json (pruebas).</summary>
	public static Godot.Collections.Dictionary Summary(string json)
	{
		var summary = new Godot.Collections.Dictionary();
		foreach (Item item in (string.IsNullOrEmpty(json) ? Items : Parse(json)).Values)
			summary[item.Id] = new Godot.Collections.Array { item.DisplayName, item.IconPath };
		return summary;
	}

	private static Dictionary<string, Item> Items => _items ??= Load();

	private static Dictionary<string, Item> Load()
	{
		if (FileAccess.FileExists(ItemsPath))
			return Parse(FileAccess.GetFileAsString(ItemsPath));
		GD.PushWarning($"ItemCatalog: no existe {ItemsPath}.");
		return new Dictionary<string, Item>();
	}

	private static Dictionary<string, Item> Parse(string json)
	{
		var items = new Dictionary<string, Item>();
		try
		{
			using JsonDocument document = JsonDocument.Parse(json);
			foreach (JsonProperty entry in document.RootElement.EnumerateObject())
			{
				if (IsItem(entry.Value))
					Add(items, entry);
				else if (entry.Value.ValueKind == JsonValueKind.Object)
					foreach (JsonProperty member in entry.Value.EnumerateObject())
						if (IsItem(member.Value))
							Add(items, member);
			}
		}
		catch (Exception e) when (e is JsonException or InvalidOperationException)
		{
			GD.PushWarning($"ItemCatalog: {ItemsPath} no se pudo leer ({e.Message}).");
		}
		return items;
	}

	/// <summary>Un objeto tiene <c>name</c> o <c>source</c> de texto; un grupo solo contiene objetos.</summary>
	private static bool IsItem(JsonElement value) =>
		value.ValueKind == JsonValueKind.Object && (Text(value, "name") ?? Text(value, "source")) != null;

	private static void Add(Dictionary<string, Item> items, JsonProperty entry)
	{
		var item = new Item(entry.Name, Text(entry.Value, "name") ?? entry.Name, $"{IconDirectory}/{Text(entry.Value, "source")}.png");
		if (!items.TryAdd(entry.Name, item))
			GD.PushWarning($"ItemCatalog: el objeto «{entry.Name}» está repetido en items.json; se usa el primero.");
	}

	private static string Text(JsonElement item, string field) =>
		item.TryGetProperty(field, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
