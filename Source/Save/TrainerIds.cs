using System;
using System.Security.Cryptography;

namespace Belium.Save;

/// <summary>
/// IDs de entrenador (Docs/sistema_guardado.md §3): <c>trainer_id</c> de 8 dígitos (10000000–99999999) y
/// <c>secret_trainer_id</c> de 256 bits en hexadecimal (64 caracteres en minúscula). Los genera el juego al crear
/// la partida con <see cref="RandomNumberGenerator"/>; nunca vienen fijos en la semilla.
/// </summary>
public static class TrainerIds
{
	public const int MinTrainerId = 10_000_000;
	public const int MaxTrainerId = 99_999_999;
	public const int SecretBytes = 32;
	public const int SecretHexLength = SecretBytes * 2;

	public static int NewTrainerId() => RandomNumberGenerator.GetInt32(MinTrainerId, MaxTrainerId + 1);

	public static string NewSecretTrainerId() =>
		Convert.ToHexString(RandomNumberGenerator.GetBytes(SecretBytes)).ToLowerInvariant();

	public static bool IsValidTrainerId(int id) => id is >= MinTrainerId and <= MaxTrainerId;

	public static bool IsValidSecret(string secret)
	{
		if (secret == null || secret.Length != SecretHexLength)
			return false;
		foreach (char ch in secret)
			if (ch is not (>= '0' and <= '9' or >= 'a' and <= 'f'))
				return false;
		return true;
	}
}
