using System.Collections.Generic;
using System.Linq;
using Belium.Pokemon;
using Belium.Save.Model;
using Belium.UI.Boxes;
using Belium.UI.Pokemon;
using Godot;

namespace Belium.UI.Save;

/// <summary>
/// El equipo en fila, cada Pokémon centrado sobre un círculo igual para todos. Todos los PNG se dibujan enteros y al mismo
/// tamaño, aunque dentro unos Pokémon se vean más grandes que otros (Andi). Usa las miniaturas de las cajas, que el menú ya
/// precarga. Un huevo o un Pokémon sin imagen muestra su Poké Ball.
/// </summary>
public partial class SaveTeamRow : Control
{
	private const int PartySize = 6;
	/// <summary>Lado del PNG respecto al diámetro del círculo.</summary>
	private const float ImageScale = 1.06f;

	private readonly List<(PokemonInstance Pokemon, string Path)> _team = new();
	private Color _circle;

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Ignore;
		TextureFilter = TextureFilterEnum.LinearWithMipmaps;
		Resized += QueueRedraw;
	}

	public void SetTeam(IEnumerable<PokemonInstance> party, Color circle)
	{
		_circle = circle;
		_team.Clear();
		foreach (PokemonInstance p in party.Where(p => p != null).Take(PartySize))
		{
			string path = p.IsEgg ? "" : PokemonImageLibrary.FindPath(p.Species, p.Form, p.Gender, p.Shiny);
			BoxIconCache.Request(path);
			_team.Add((p, path));
		}
		QueueRedraw();
	}

	public override void _Process(double delta)
	{
		if (BoxIconCache.PendingCount > 0 && BoxIconCache.Pump())
			QueueRedraw();
	}

	/// <summary>Imagen de cada Pokémon del equipo, en su orden («» = su Poké Ball) (pruebas).</summary>
	public string[] GetImagePaths() => _team.Select(t => t.Path).ToArray();

	/// <summary>Cuántas de esas imágenes ya están dibujadas (pruebas).</summary>
	public int GetReadyCount() => _team.Count(t => BoxIconCache.Get(t.Path) != null);

	public override void _Draw()
	{
		float step = Size.X / PartySize;
		float diameter = Mathf.Floor(Mathf.Min(step - 6f, Size.Y - 6f));
		float side = diameter * ImageScale;
		for (int i = 0; i < _team.Count; i++)
		{
			var center = new Vector2(step * (i + 0.5f), Size.Y * 0.5f);
			DrawCircle(center, diameter * 0.5f, _circle, true, -1f, true);
			(PokemonInstance pokemon, string path) = _team[i];
			if (path.Length == 0)
				PartyTheme.DrawPokeBall(this, center, diameter * 0.26f, ballId: pokemon.Ball, ring: 0f);
			else if (BoxIconCache.Get(path) is { } icon)
			{
				Rect2 frame = BoxIconCache.GetFrame(path);
				DrawTextureRect(icon, new Rect2(center + (frame.Position - new Vector2(0.5f, 0.5f)) * side, frame.Size * side), false);
			}
		}
	}
}
