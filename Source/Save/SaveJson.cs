using System;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Belium.Save.Model;

namespace Belium.Save;

/// <summary>
/// JSON de la partida: snake_case, indentado, nulos incluidos (una plaza de caja vacía es <c>null</c>).
/// <see cref="Normalize"/> completa lo que falte (32 cajas × 30 plazas, listas vacías) y <see cref="Validate"/>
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
		c.FlyingLines = (c.FlyingLines ?? new()).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct().ToList();
		c.Boxes ??= new();
		for (int i = c.Boxes.Count; i < SaveFile.BoxCount; i++)
			c.Boxes.Add(new PcBox { Name = $"Caja {i + 1}" });
		foreach (var box in c.Boxes)
		{
			box.Slots ??= new();
			while (box.Slots.Count < SaveFile.BoxSlots)
				box.Slots.Add(null);
		}
		FitBoxes(c);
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
		NormalizeMedals(c);
		s.Story ??= new StoryProgress();
		s.Story.Events ??= new();
		s.Story.Flags ??= new();
		s.Story.VisitedZones ??= new();
		s.Story.Dialogues ??= new();
		s.Options ??= new GameOptions();
		GameOptionCatalog.Normalize(s.Options);
		foreach (var p in c.Party.Concat(c.Daycare.Slots).Concat(c.Boxes.SelectMany(b => b.Slots)))
			if (p != null)
				NormalizePokemon(p);
	}

	/// <summary>
	/// Las partidas anteriores tenían 36 cajas de 30 plazas o 32 de 36. Lo que sobra se quita y sus Pokémon pasan a los
	/// primeros huecos libres: antes los de las cajas abiertas y luego los demás. Los que ya cabían no se mueven. Si no
	/// caben todos, lanza <see cref="SaveBoxesFullException"/> sin cambiar nada: nunca se pierden.
	/// </summary>
	private static void FitBoxes(CharacterState c)
	{
		var kept = c.Boxes.Take(SaveFile.BoxCount).ToList();
		var extra = kept.SelectMany(b => b.Slots.Skip(SaveFile.BoxSlots))
			.Concat(c.Boxes.Skip(SaveFile.BoxCount).SelectMany(b => b.Slots))
			.Where(p => p != null).ToList();
		int free = kept.Sum(b => b.Slots.Take(SaveFile.BoxSlots).Count(p => p == null));
		if (extra.Count > free)
			throw new SaveBoxesFullException($"{extra.Count} Pokémon no caben en las cajas: solo quedan {free} plazas libres "
				+ $"({SaveFile.BoxCount} cajas de {SaveFile.BoxSlots}).");

		foreach (var box in kept.Where(b => b.Slots.Count > SaveFile.BoxSlots))
			box.Slots.RemoveRange(SaveFile.BoxSlots, box.Slots.Count - SaveFile.BoxSlots);
		c.Boxes.RemoveRange(kept.Count, c.Boxes.Count - kept.Count);
		// Las cajas abiertas son las primeras: recorrerlas en orden ya las llena antes que las cerradas.
		foreach (var p in extra)
		{
			var target = kept.First(b => b.Slots.Contains(null));
			target.Slots[target.Slots.IndexOf(null)] = p;
		}
	}

	/// <summary>
	/// Seguidor vacío o que ya no está en el equipo → el primero del equipo que no sea huevo (o "" si no hay).
	/// Un seguidor debilitado se conserva: deja de seguir, pero no se sustituye.
	/// </summary>
	internal static void NormalizeFollower(CharacterState c)
	{
		c.Follower ??= "";
		if (c.Follower.Length > 0 && c.Party.Any(p => p != null && p.Uid == c.Follower))
			return;
		c.Follower = c.Party.FirstOrDefault(p => p != null && !p.IsEgg)?.Uid ?? "";
	}

	/// <summary>
	/// Las 8 medallas, en su orden: las partidas anteriores no las traen. Una que el juego no conozca se conserva al
	/// final, para no perderla.
	/// </summary>
	private static void NormalizeMedals(CharacterState c)
	{
		var saved = (c.Medals ?? new()).Where(b => b != null).ToList();
		foreach (var medal in saved)
		{
			medal.Team ??= new();
			medal.Team.RemoveAll(m => m == null);
		}
		c.Medals = GymMedals.All.Select(b => saved.Find(s => s.Id == b.Id) ?? new MedalState { Id = b.Id })
			.Concat(saved.Where(s => !GymMedals.IsMedal(s.Id))).ToList();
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
		Require(c.Prestige >= 0, $"character.prestige negativo: {c.Prestige}.");
		foreach (var medal in c.Medals)
			ValidateMedal(medal);
		foreach (var p in c.Party.Concat(c.Daycare.Slots).Concat(c.Boxes.SelectMany(b => b.Slots)))
			if (p != null)
				ValidatePokemon(p);
	}

	private static void ValidateMedal(MedalState b)
	{
		string who = $"Medalla «{b.Id}»";
		Require(b.Points >= 0, $"{who}: points negativo.");
		Require(b.Team.Count <= 6, $"{who}: el equipo tiene {b.Team.Count} Pokémon (máx. 6).");
		Require(b.Team.All(m => !string.IsNullOrEmpty(m.Species) && m.Level is >= 1 and <= 100),
			$"{who}: un Pokémon del equipo no tiene especie o su nivel está fuera de 1-100.");
		Require(!b.Obtained || b.ObtainedAt != null, $"{who}: obtenida sin fecha (obtained_at).");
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

/// <summary>
/// La partida está sana, pero sus Pokémon no caben en las cajas actuales. No es un archivo corrupto: no se regenera ni se
/// escribe nada.
/// </summary>
public sealed class SaveBoxesFullException : Exception
{
	public SaveBoxesFullException(string message) : base(message) { }
}
