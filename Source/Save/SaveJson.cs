using System;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Belium.Save.Model;

namespace Belium.Save;

/// <summary>
/// JSON de la partida: snake_case, indentado, nulos incluidos (una plaza de caja vacía es <c>null</c>).
/// <see cref="Normalize"/> completa lo que falte (32 cajas × 36 plazas, listas vacías) y <see cref="Validate"/>
/// rechaza lo que no puede ser; un error de validación se trata igual que un archivo corrupto.
/// </summary>
public static class SaveJson
{
	public static readonly JsonSerializerOptions Options = new()
	{
		PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
		WriteIndented = true,
		DefaultIgnoreCondition = JsonIgnoreCondition.Never,
		ReadCommentHandling = JsonCommentHandling.Skip,
		AllowTrailingCommas = true,
		Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
	};

	public static byte[] ToUtf8(SaveFile save) => JsonSerializer.SerializeToUtf8Bytes(save, Options);

	public static string ToText(SaveFile save) => Encoding.UTF8.GetString(ToUtf8(save));

	/// <summary>Lee, normaliza y valida. Lanza <see cref="SaveCorruptException"/> si algo no cuadra.</summary>
	public static SaveFile Parse(ReadOnlySpan<byte> utf8) => Parse(utf8, validate: true);

	/// <summary>
	/// Lee y normaliza; con <paramref name="validate"/> false no valida (la semilla, que aún no tiene IDs de
	/// entrenador: <see cref="SaveFactory"/> los genera y valida después).
	/// </summary>
	public static SaveFile Parse(ReadOnlySpan<byte> utf8, bool validate)
	{
		SaveFile save;
		try
		{
			save = JsonSerializer.Deserialize<SaveFile>(utf8, Options);
		}
		catch (JsonException e)
		{
			throw new SaveCorruptException($"JSON no válido: {e.Message}", e);
		}
		if (save == null)
			throw new SaveCorruptException("JSON vacío.");
		Normalize(save);
		if (validate)
			Validate(save);
		return save;
	}

	public static SaveFile Parse(string text, bool validate = true) => Parse(Encoding.UTF8.GetBytes(text), validate);

	/// <summary>Completa campos ausentes sin cambiar los presentes.</summary>
	public static void Normalize(SaveFile s)
	{
		s.World ??= new WorldState();
		s.World.Calendar ??= new CalendarState();
		s.World.Weather ??= new WeatherState();
		s.World.Weather.Fronts ??= new();
		s.World.Weather.Fronts.RemoveAll(f => f == null || string.IsNullOrEmpty(f.Weather) || f.Zones == null
			|| f.Epicenter is not { Length: 2 });
		s.Character ??= new CharacterState();
		var c = s.Character;
		c.Location ??= new Location();
		if (c.Location.Position == null || c.Location.Position.Length != 3)
			c.Location.Position = new double[] { 0, 0, 0 };
		c.Party ??= new();
		NormalizeFollower(c);
		c.Boxes ??= new();
		for (int i = c.Boxes.Count; i < SaveFile.BoxCount; i++)
			c.Boxes.Add(new PcBox { Name = $"Caja {i + 1}" });
		foreach (var box in c.Boxes)
		{
			box.Slots ??= new();
			while (box.Slots.Count < SaveFile.BoxSlots)
				box.Slots.Add(null);
		}
		RemoveExtraBoxes(c);
		c.Daycare ??= new DaycareState();
		c.Daycare.Slots ??= new();
		c.Bag ??= new BagState();
		c.Bag.Medicine ??= new();
		c.Bag.Balls ??= new();
		c.Bag.KeyItems ??= new();
		c.Bag.Consumables ??= new();
		c.Pokedex ??= new PokedexState();
		c.Pokedex.Seen ??= new();
		c.Pokedex.Caught ??= new();
		c.Badges ??= new();
		s.Story ??= new StoryProgress();
		s.Story.Events ??= new();
		s.Story.Flags ??= new();
		s.Story.VisitedZones ??= new();
		s.Story.Dialogues ??= new();
		foreach (var p in c.Party.Concat(c.Daycare.Slots).Concat(c.Boxes.SelectMany(b => b.Slots)))
			if (p != null)
				NormalizePokemon(p);
	}

	/// <summary>
	/// Las partidas anteriores al 27-12-2026 tenían 36 cajas de 30 plazas. Las que sobran se quitan y sus Pokémon pasan a
	/// los primeros huecos libres. Si no caben, la caja se queda y <see cref="Validate"/> rechaza la partida: nunca se pierden.
	/// </summary>
	private static void RemoveExtraBoxes(CharacterState c)
	{
		while (c.Boxes.Count > SaveFile.BoxCount)
		{
			var extra = c.Boxes[^1];
			for (int i = 0; i < extra.Slots.Count; i++)
			{
				if (extra.Slots[i] == null)
					continue;
				var target = c.Boxes.Take(SaveFile.BoxCount).FirstOrDefault(b => b.Slots.Contains(null));
				if (target == null)
					return;
				target.Slots[target.Slots.IndexOf(null)] = extra.Slots[i];
				extra.Slots[i] = null;
			}
			c.Boxes.RemoveAt(c.Boxes.Count - 1);
		}
	}

	/// <summary>
	/// Seguidor vacío o que ya no está en el equipo → el primero del equipo que no sea huevo (o "" si no hay).
	/// Un seguidor debilitado se conserva: deja de seguir, pero no se sustituye.
	/// </summary>
	private static void NormalizeFollower(CharacterState c)
	{
		c.Follower ??= "";
		if (c.Follower.Length > 0 && c.Party.Any(p => p != null && p.Uid == c.Follower))
			return;
		c.Follower = c.Party.FirstOrDefault(p => p != null && !p.IsEgg)?.Uid ?? "";
	}

	private static void NormalizePokemon(PokemonInstance p)
	{
		if (p.Ivs == null || p.Ivs.Length != 6) p.Ivs = new int[6];
		if (p.Evs == null || p.Evs.Length != 6) p.Evs = new int[6];
		p.Moves ??= new();
		p.Met ??= new MetInfo();
		p.OriginalTrainer ??= new OriginalTrainer();
		p.Emblems ??= new();
	}

	public static void Validate(SaveFile s)
	{
		Require(s.FormatVersion >= 1 && s.FormatVersion <= SaveFile.CurrentFormatVersion,
			$"format_version {s.FormatVersion} no soportada (máx. {SaveFile.CurrentFormatVersion}).");
		Require(PlayableCharacters.IsStory(s.StoryId), $"story_id «{s.StoryId}» desconocido.");
		Require(PlayableCharacters.IsCharacter(s.PlayerCharacter), $"player_character «{s.PlayerCharacter}» desconocido.");
		Require(PlayableCharacters.BelongsTo(s.PlayerCharacter, s.StoryId),
			$"player_character «{s.PlayerCharacter}» no pertenece a la historia «{s.StoryId}».");
		Require(s.PlayTimeSeconds >= 0, "play_time_seconds negativo.");
		var c = s.Character;
		Require(TrainerIds.IsValidTrainerId(c.TrainerId), $"character.trainer_id {c.TrainerId} no tiene 8 dígitos.");
		Require(TrainerIds.IsValidSecret(c.SecretTrainerId), "character.secret_trainer_id no son 64 caracteres hex en minúscula.");
		Require(c.Money is >= 0 and <= SaveFile.MaxMoney, $"money fuera de rango: {c.Money}.");
		Require(c.Hp is >= 0 and <= CharacterState.MaxHp, $"character.hp fuera de 0-{CharacterState.MaxHp}: {c.Hp}.");
		Require(!string.IsNullOrEmpty(c.Location.MapId), "character.location.map_id vacío.");
		Require(c.Location.Position.All(double.IsFinite), "character.location.position no es finita.");
		Require(c.Party.Count <= 6, $"party tiene {c.Party.Count} Pokémon (máx. 6).");
		Require(c.Party.All(p => p != null), "party contiene una plaza vacía.");
		Require(c.Boxes.Count == SaveFile.BoxCount, $"Hay {c.Boxes.Count} cajas (deben ser {SaveFile.BoxCount}).");
		Require(c.UnlockedBoxes is >= 1 and <= SaveFile.BoxCount, $"unlocked_boxes fuera de 1-{SaveFile.BoxCount}: {c.UnlockedBoxes}.");
		Require(c.Boxes.All(b => b.Slots.Count == SaveFile.BoxSlots), $"Una caja no tiene {SaveFile.BoxSlots} plazas.");
		foreach (var p in c.Party.Concat(c.Daycare.Slots).Concat(c.Boxes.SelectMany(b => b.Slots)))
			if (p != null)
				ValidatePokemon(p);
	}

	private static void ValidatePokemon(PokemonInstance p)
	{
		string who = $"Pokémon {p.Uid} ({p.Species})";
		Require(!string.IsNullOrEmpty(p.Species), $"{who}: species vacío.");
		Require(p.Level is >= 1 and <= 100, $"{who}: level {p.Level} fuera de rango.");
		Require(p.Ivs.All(v => v is >= 0 and <= 31), $"{who}: IV fuera de 0-31.");
		Require(p.Evs.All(v => v is >= 0 and <= 252) && p.Evs.Sum() <= 510, $"{who}: EVs fuera de rango.");
		Require(p.Moves.Count <= 4, $"{who}: más de 4 movimientos.");
		Require(p.Friendship is >= 0 and <= 255, $"{who}: friendship fuera de 0-255.");
		Require(p.Hp >= 0, $"{who}: hp negativo.");
		Require(TrainerIds.IsValidTrainerId(p.OriginalTrainer.TrainerId), $"{who}: original_trainer.trainer_id no tiene 8 dígitos.");
		Require(TrainerIds.IsValidSecret(p.OriginalTrainer.SecretTrainerId), $"{who}: original_trainer.secret_trainer_id no es válido.");
	}

	private static void Require(bool condition, string message)
	{
		if (!condition)
			throw new SaveCorruptException(message);
	}
}

/// <summary>La partida no se puede leer: firma rota, datos dañados o contenido imposible.</summary>
public sealed class SaveCorruptException : Exception
{
	public SaveCorruptException(string message, Exception inner = null) : base(message, inner) { }
}
