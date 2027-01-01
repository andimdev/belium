namespace Belium.Save.Model;

/// <summary>
/// Ajustes de la partida que se eligen en el submenú de Opciones (categorías Juego y Música). Los valores posibles y los de
/// por defecto están en <see cref="GameOptionCatalog"/>. Los gráficos no van aquí: dependen del equipo, no de la partida.
/// </summary>
public sealed record GameOptions
{
	/// <summary><c>slow</c>, <c>normal</c> o <c>fast</c>.</summary>
	public string TextSpeed { get; set; }
	/// <summary><c>switch</c> o <c>set</c>. Aún sin uso: lo leerá el sistema de batallas.</summary>
	public string BattleStyle { get; set; }
	/// <summary><c>manual</c> o <c>automatic</c>. Aún sin uso: lo leerá la captura.</summary>
	public string SendToBoxes { get; set; }
	/// <summary><c>give</c> o <c>skip</c>. Aún sin uso: lo leerá la captura.</summary>
	public string Nicknames { get; set; }
	/// <summary><c>individual</c> (según <see cref="CharacterState.FlyingLines"/>) o <c>always</c>.</summary>
	public string FlyingPokemon { get; set; }
	/// <summary>Álbum con el que suena el juego. Por ahora solo se recuerda.</summary>
	public string MusicAlbum { get; set; }
}
