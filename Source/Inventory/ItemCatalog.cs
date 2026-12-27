using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;

namespace Belium.Inventory;

/// <summary>Un objeto de <c>Resources/Pokemon/utils/items.json</c>. Solo lo que se usa hoy; añadir campos cuando hagan falta.</summary>
/// <param name="Id">Clave del json (<c>ultra_ball</c>), la misma que usa la partida.</param>
/// <param name="IconPath">Imagen del objeto, a partir de <c>source</c>.</param>
public sealed record Item(string Id, string DisplayName, string IconPath);

/// <summary>Lee <c>utils/items.json</c> una vez. Un objeto desconocido da null, nunca una excepción.</summary>
public static class ItemCatalog
{
	public const string ItemsPath = "res://Resources/Pokemon/utils/items.json";
	private const string IconDirectory = "res://Resources/Materials/items";

	private static Dictionary<string, Item> _items;

	public static Item Get(string id) => id != null && Items.TryGetValue(id, out Item item) ? item : null;

	private static Dictionary<string, Item> Items => _items ??= Load();

	private static Dictionary<string, Item> Load()
	{
		var items = new Dictionary<string, Item>();
		if (!FileAccess.FileExists(ItemsPath))
		{
			GD.PushWarning($"ItemCatalog: no existe {ItemsPath}.");
			return items;
		}
		try
		{
			using JsonDocument document = JsonDocument.Parse(FileAccess.GetFileAsString(ItemsPath));
			foreach (JsonProperty entry in document.RootElement.EnumerateObject())
				items[entry.Name] = new Item(entry.Name, Text(entry.Value, "name") ?? entry.Name, $"{IconDirectory}/{Text(entry.Value, "source")}.png");
		}
		catch (Exception e) when (e is JsonException or InvalidOperationException)
		{
			GD.PushWarning($"ItemCatalog: {ItemsPath} no se pudo leer ({e.Message}).");
		}
		return items;
	}

	private static string Text(JsonElement item, string field) =>
		item.TryGetProperty(field, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
