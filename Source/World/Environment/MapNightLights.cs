using Godot;

namespace Belium.World.Environment;

/// <summary>
/// Dice si las luces nocturnas del mapa (ventanas y faroles) están encendidas. No tiene horario propio: pregunta al
/// <c>GlbLayerController</c> de una zona cargada, que es quien las enciende y apaga según el reloj de Sky3D. Quien lo use
/// cambia en el mismo fotograma que ellas y con el mismo fundido.
/// </summary>
public sealed class MapNightLights
{
	private static readonly StringName ControllerGroup = "glb_layers";	// GlbLayerController.GROUP_NAME
	private static readonly StringName AutomaticProperty = "automatic_window_lights";
	private static readonly StringName FadeProperty = "window_lights_fade_seconds";
	private static readonly StringName IsLayerEnabled = "is_layer_enabled";
	private const string NightLayer = "night_lights";
	private const double SearchInterval = 0.5;

	private Node _controller;
	private double _searchIn;

	/// <summary>Las luces del mapa están encendidas. Sin mapa con horario (menús, escenas de prueba) es false.</summary>
	public bool On { get; private set; }

	/// <summary>Ya se encontró un mapa con luces automáticas alguna vez.</summary>
	public bool Known { get; private set; }

	/// <summary>Segundos del fundido de las luces del mapa.</summary>
	public float FadeSeconds { get; private set; } = 1f;

	/// <summary>Llamar cada fotograma. Entre una zona que se descarga y la siguiente conserva el último estado.</summary>
	public void Update(SceneTree tree, double delta)
	{
		if (!GodotObject.IsInstanceValid(_controller) || !_controller.IsInsideTree())
		{
			_controller = null;
			_searchIn -= delta;
			if (_searchIn > 0)
				return;
			_searchIn = SearchInterval;
			foreach (Node node in tree.GetNodesInGroup(ControllerGroup))
			{
				if (!node.Get(AutomaticProperty).AsBool())
					continue;	// árboles, interiores: capas manuales
				_controller = node;
				FadeSeconds = node.Get(FadeProperty).AsSingle();
				break;
			}
			if (_controller == null)
				return;
			_searchIn = 0;
		}
		On = _controller.Call(IsLayerEnabled, NightLayer).AsBool();
		Known = true;
	}
}
