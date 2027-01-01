using System;
using System.Threading.Tasks;
using Belium.Pokemon;
using Belium.Pokemon.Overworld;
using Belium.World.Streaming;
using Godot;

namespace Belium.Graphics.Preparation;

/// <summary>
/// Pantalla de carga de un mapa por zonas en OpenGL, encima de la transición de SceneLoader. En ese motor las texturas, las mallas y
/// los shaders se preparan en el mismo hilo que dibuja, la primera vez que hacen falta: al cruzar a otra zona o al salir un Pokémon
/// de su Poké Ball el juego se pegaba. Aquí se hace todo de una vez, con el juego en pausa:
/// <list type="number">
/// <item>carga todas las zonas (después ZoneStreamer3D las oculta al alejarse, no las borra);</item>
/// <item>carga el modelo del Pokémon que va a salir;</item>
/// <item>dibuja una vez cada material (<see cref="ShaderWarmup"/>).</item>
/// </list>
/// La primera vez en cada equipo tarda más: el controlador compila los shaders. Después los lee del disco. Lo crea
/// <see cref="GraphicsService"/> cuando entra el mapa.
/// </summary>
public partial class MapPreparation : Node
{
	/// <summary>Si algo no termina de cargar, se entra al mapa sin ello.</summary>
	private const ulong MaxLoadMilliseconds = 60_000;
	private const float ZonesShare = 0.35f;
	private const int HiddenMapFrames = 4;

	private ZoneStreamer3D _zones;
	private PreparationScreen _screen;
	private PokemonView3D _pokemon;

	/// <summary>Terminó y el juego ya corre.</summary>
	public event Action Finished;

	public static MapPreparation For(ZoneStreamer3D zones) =>
		new() { Name = "MapPreparation", ProcessMode = ProcessModeEnum.Always, _zones = zones };

	public override void _Ready()
	{
		_screen = new PreparationScreen();
		AddChild(_screen);
		_ = Run();
	}

	private async Task Run()
	{
		SceneTree tree = GetTree();
		bool wasPaused = tree.Paused;
		bool was2D = tree.Root.Disable3D;
		ProcessModeEnum zonesMode = _zones.ProcessMode;
		tree.Root.GuiDisableInput = true;
		tree.Root.Disable3D = true;	// no se ve: solo cuenta la vista de las muestras
		try
		{
			// MapLocationBinder pone al jugador en su sitio y ZoneStreamer3D carga lo cercano: hace falta que el juego corra.
			while (IsInstanceValid(_zones) && !_zones.Started)
				await NextFrame();
			await NextFrame();
			await NextFrame();
			tree.Paused = true;
			_zones.ProcessMode = ProcessModeEnum.Always;
			_zones.HoldAll = true;
			StartPokemon();
			await WaitFor(() => _zones.AllLoaded, () => _zones.LoadedFraction * ZonesShare);
			await WaitFor(() => _pokemon is not { IsLoading: true }, () => ZonesShare);
			await NextFrame();	// los nodos recién puestos terminan de montarse
			using (var warmup = new ShaderWarmup(this, _zones.PlayerPosition, _pokemon))
				while (warmup.Step())
				{
					_screen.Progress = Mathf.Lerp(ZonesShare, 1f, warmup.Progress);
					await NextFrame();
				}
			// Las primeras imágenes del mapa de verdad, todavía tapadas: montan la sombra del sol y lo poco que no salió en las muestras.
			tree.Root.Disable3D = was2D;
			for (int i = 0; i < HiddenMapFrames; i++)
				await NextFrame();
		}
		catch (Exception e)
		{
			GD.PushError($"MapPreparation: {e}");
		}
		finally
		{
			if (IsInstanceValid(_zones))
			{
				_zones.HoldAll = false;
				_zones.ProcessMode = zonesMode;
			}
			tree.Paused = wasPaused;
			tree.Root.GuiDisableInput = false;
			tree.Root.Disable3D = was2D;
		}
		Finished?.Invoke();
		await _screen.FadeOut();
		await ReleasePokemon();
		QueueFree();
	}

	/// <summary>Carga el modelo del seguidor fuera de la vista: así, al salir de su Poké Ball ya está todo en la memoria.</summary>
	private void StartPokemon()
	{
		if (GetTree().GetFirstNodeInGroup(PokemonFollower3D.Group) is not PokemonFollower3D follower)
			return;
		_pokemon = follower.NewPreview();
		if (_pokemon != null)
			AddChild(_pokemon);
	}

	/// <summary>Su modelo se suelta cuando el seguidor ya tiene el suyo: antes, Godot lo borraría y habría que cargarlo otra vez.</summary>
	private async Task ReleasePokemon()
	{
		if (_pokemon == null)
			return;
		_pokemon.Visible = false;
		ulong limit = Time.GetTicksMsec() + MaxLoadMilliseconds;
		while (Time.GetTicksMsec() < limit
			&& GetTree().GetFirstNodeInGroup(PokemonFollower3D.Group) is PokemonFollower3D { View.Model: null })
			await NextFrame();
	}

	private async Task WaitFor(Func<bool> done, Func<float> progress)
	{
		ulong limit = Time.GetTicksMsec() + MaxLoadMilliseconds;
		while (!done() && Time.GetTicksMsec() < limit)
		{
			_screen.Progress = progress();
			await NextFrame();
		}
	}

	private SignalAwaiter NextFrame() => ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
}
