using System;
using System.Globalization;
using System.Linq;
using Belium.Save.Model;

namespace Belium.Save;

/// <summary>Crea partidas nuevas a partir de la semilla (<c>res://Resources/Save/partida_inicial.json</c>).</summary>
public static class SaveFactory
{
	/// <summary>
	/// Convierte el texto de la semilla en una partida nueva: fechas de ahora, tiempo de juego 0, <c>trainer_id</c>
	/// y <c>secret_trainer_id</c> nuevos al azar (aunque la semilla trajera alguno) y esos mismos IDs como
	/// <c>original_trainer</c> de los Pokémon de la semilla. Valida el resultado.
	/// </summary>
	public static SaveFile FromSeed(string seedJson, string gameVersion, DateTime nowUtc)
	{
		SaveFile save = SaveJson.Parse(seedJson, validate: false);
		string now = FormatUtc(nowUtc);
		save.CreatedAtUtc = now;
		save.UpdatedAtUtc = now;
		save.PlayTimeSeconds = 0;
		if (!string.IsNullOrEmpty(gameVersion))
			save.GameVersion = gameVersion;
		var character = save.Character;
		character.TrainerId = TrainerIds.NewTrainerId();
		character.SecretTrainerId = TrainerIds.NewSecretTrainerId();
		foreach (var p in character.Party.Concat(character.Daycare.Slots).Concat(character.Boxes.SelectMany(b => b.Slots)))
		{
			if (p == null)
				continue;
			p.OriginalTrainer.TrainerId = character.TrainerId;
			p.OriginalTrainer.SecretTrainerId = character.SecretTrainerId;
		}
		SaveJson.Validate(save);
		return save;
	}

	public static string FormatUtc(DateTime utc) =>
		utc.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
}
