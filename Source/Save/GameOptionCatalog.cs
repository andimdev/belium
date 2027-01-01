using System;
using System.Linq;
using Belium.Save.Model;

namespace Belium.Save;

/// <summary>Un ajuste de la partida: su id en el JSON, sus valores (el primero es el de por defecto) y dónde se guarda.</summary>
public sealed record GameOption(string Id, string[] Values, Func<GameOptions, string> Get, Action<GameOptions, string> Set)
{
	public string Default => Values[0];
}

/// <summary>Los ajustes de <see cref="GameOptions"/> y sus valores posibles. Los nombres que ve el jugador están en la interfaz.</summary>
public static class GameOptionCatalog
{
	public const string TextSpeed = "text_speed";
	public const string BattleStyle = "battle_style";
	public const string SendToBoxes = "send_to_boxes";
	public const string Nicknames = "nicknames";
	public const string FlyingPokemon = "flying_pokemon";
	public const string MusicAlbum = "music_album";

	public const string FlyingAlways = "always";

	public static readonly GameOption[] All =
	{
		new(TextSpeed, new[] { "normal", "slow", "fast" }, o => o.TextSpeed, (o, v) => o.TextSpeed = v),
		new(BattleStyle, new[] { "switch", "set" }, o => o.BattleStyle, (o, v) => o.BattleStyle = v),
		new(SendToBoxes, new[] { "manual", "automatic" }, o => o.SendToBoxes, (o, v) => o.SendToBoxes = v),
		new(Nicknames, new[] { "give", "skip" }, o => o.Nicknames, (o, v) => o.Nicknames = v),
		new(FlyingPokemon, new[] { "individual", FlyingAlways }, o => o.FlyingPokemon, (o, v) => o.FlyingPokemon = v),
		new(MusicAlbum, new[] { "sinnohvation", "brilliant_diamond_shining_pearl", "platinum" }, o => o.MusicAlbum, (o, v) => o.MusicAlbum = v),
	};

	public static GameOption Find(string id) => Array.Find(All, o => o.Id == id);

	/// <summary>Pone el valor por defecto en los ajustes que falten (partidas anteriores) o que el juego no conozca.</summary>
	public static void Normalize(GameOptions options)
	{
		foreach (GameOption option in All)
			if (!option.Values.Contains(option.Get(options)))
				option.Set(options, option.Default);
	}

	/// <summary>Cuántas veces más rápido que <c>normal</c> aparece el texto de los diálogos.</summary>
	public static float TextSpeedFactor(string value) => value switch
	{
		"slow" => 0.55f,
		"fast" => 2.2f,
		_ => 1f,
	};
}
