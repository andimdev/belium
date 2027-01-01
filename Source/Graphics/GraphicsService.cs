using System;
using System.Collections.Generic;
using Belium.Graphics.Preparation;
using Belium.World.Streaming;
using Godot;

namespace Belium.Graphics;

/// <summary>
/// Autoload <c>Graficos</c>: aplica la calidad elegida (<see cref="GraphicsQuality"/>) al arrancar, al cambiarla en el submenú de
/// Opciones y a los nodos que van entrando con los mapas: luces direccionales (Sky3D) y la hierba de Terrain3D. Quien sigue la
/// calidad por su cuenta escucha <see cref="QualityChanged"/> (Scripts/World/cloud_shadows_3d.gd).
/// <para>
/// También cambia el motor gráfico, que solo se puede elegir al arrancar (<see cref="RestartWith"/>).
/// </para>
/// </summary>
public partial class GraphicsService : Node
{
	[Signal] public delegate void QualityChangedEventHandler(string id);
	/// <summary>Solo en OpenGL: el mapa que entró ya está listo y se ve (<see cref="Preparation.MapPreparation"/>).</summary>
	[Signal] public delegate void MapPreparedEventHandler();

	/// <summary>Meta con el valor que traía el mapa, para volver a él.</summary>
	private static readonly StringName OriginalReach = "graphics_original_reach";
	private static readonly StringName MeshList = "mesh_list";
	private static readonly StringName GrassRange = "lod0_range";
	private const string SunShadow16Bits = "rendering/lights_and_shadows/directional_shadow/16_bits";
	/// <summary>Argumento del juego (detrás de «--») con el motor que se está probando: ver <see cref="RestartWith"/>.</summary>
	private const string TrialArgument = "--motor=";
	/// <summary>Con un mapa en pantalla este tiempo, el motor que se está probando funciona en este equipo.</summary>
	private const double TrialSeconds = 5.0;

	private MapPreparation _preparation;
	private ZoneStreamer3D _zones;
	private readonly HashSet<(bool, bool)> _preparedShaders = new();	// en el mapa de ahora: GraphicsQuality.ShaderVariant
	private string _trial;	// motor pedido al reiniciar que aún no se ha guardado; null si no hay ninguno
	private string _requested;	// motor con el que se quiso arrancar

	// Antes que la escena principal, como Partida: así llega a los nodos del primer mapa antes de su _Ready.
	public override void _EnterTree()
	{
		ProcessMode = ProcessModeEnum.Always;
		GetTree().NodeAdded += OnNodeAdded;
		_trial = Array.Find(OS.GetCmdlineUserArgs(), a => a.StartsWith(TrialArgument))?[TrialArgument.Length..];
		_requested = _trial ?? GraphicsOptions.LoadRenderer();
		GraphicsQuality.Current = GraphicsQuality.Of(GraphicsOptions.LoadQuality());
		ApplyEngine();
	}

	public override void _ExitTree()
	{
		GetTree().NodeAdded -= OnNodeAdded;
		ConfirmTrial();	// se cerró bien: también vale si no se llegó a entrar en un mapa
	}

	public string GetQuality() => GraphicsQuality.Current.Id;

	public bool IsPreparingMap() => _preparation != null;

	public bool HasCloudShadows() => GraphicsQuality.Current.CloudShadows;

	/// <summary>Cambia la calidad ahora mismo; <see cref="SaveQuality"/> la recuerda.</summary>
	public void SetQuality(string id)
	{
		GraphicsQuality quality = GraphicsQuality.Of(id);
		if (quality == GraphicsQuality.Current)
			return;
		GraphicsQuality.Current = quality;
		ApplyEngine();
		ApplyTo(GetTree().Root);
		if (IsInstanceValid(_zones) && !_preparedShaders.Contains(quality.ShaderVariant))
			Prepare();
		EmitSignal(SignalName.QualityChanged, quality.Id);
	}

	/// <summary>El motor con el que se está viendo el juego: <c>forward_plus</c> o <c>gl_compatibility</c>.</summary>
	public string GetActiveRenderer() => RenderingServer.GetCurrentRenderingMethod();

	/// <summary>Este equipo no pudo arrancar con Vulkan y Godot pasó solo a OpenGL.</summary>
	public bool IsVulkanMissing() => _requested == GraphicsOptions.ForwardPlus && GetActiveRenderer() == GraphicsOptions.Compatibility;

	/// <summary>Recuerda la calidad en uso.</summary>
	public bool SaveQuality()
	{
		if (GraphicsOptions.SaveQuality(GetQuality()))
			return true;
		GD.PushError("Gráficos: no se pudo guardar la calidad en user://.");
		return false;
	}

	/// <summary>
	/// Cierra el juego y lo vuelve a abrir con ese motor. Quien llama ya ha guardado la partida.
	/// <para>
	/// El motor nuevo no se guarda hasta que el juego funciona con él (<see cref="ConfirmTrial"/>): en un equipo donde se cierra al
	/// arrancar, abrirlo otra vez a mano vuelve al de antes, que es el único desde el que se llega a las Opciones.
	/// </para>
	/// </summary>
	public void RestartWith(string renderer)
	{
		var arguments = new List<string>();
		if (OS.HasFeature("editor"))	// lanzado desde el editor, el programa es el propio editor: hay que decirle qué proyecto abrir
			arguments.AddRange(new[] { "--path", ProjectSettings.GlobalizePath("res://") });
		arguments.AddRange(new[] { "--rendering-method", renderer, "--", TrialArgument + renderer });
		OS.SetRestartOnExit(true, arguments.ToArray());
		GetTree().Quit();
	}

	/// <summary>Guarda el motor que se estaba probando: el que de verdad se está usando, por si Godot tuvo que pasar a OpenGL.</summary>
	private void ConfirmTrial()
	{
		if (_trial == null)
			return;
		_trial = null;
		if (!GraphicsOptions.SaveRenderer(GetActiveRenderer()))
			GD.PushError("Gráficos: no se pudo guardar el renderizador en user://.");
	}

	private void ApplyEngine()
	{
		GraphicsQuality quality = GraphicsQuality.Current;
		Viewport view = GetTree().Root;
		view.Msaa3D = quality.Msaa;
		view.Scaling3DScale = quality.Scale3D;
		view.PositionalShadowAtlasSize = quality.LampShadowSize;
		view.AnisotropicFilteringLevel = quality.Anisotropy;
		RenderingServer.DirectionalShadowAtlasSetSize(quality.SunShadowSize, ProjectSettings.GetSetting(SunShadow16Bits, true).AsBool());
		RenderingServer.DirectionalSoftShadowFilterSetQuality(quality.SoftShadows);
		RenderingServer.PositionalSoftShadowFilterSetQuality(quality.SoftShadows);
	}

	private void OnNodeAdded(Node node)
	{
		Apply(node);
		if (!OpenGlOutput.IsActive || node is not ZoneStreamer3D zones)
			return;
		_zones = zones;
		_preparedShaders.Clear();
		Prepare();
	}

	private void Apply(Node node)
	{
		if (node is DirectionalLight3D sun)
			ApplySunShadow(sun);
		else if (OpenGlOutput.IsActive && node is WorldEnvironment map)
			OpenGlOutput.Follow(map);
		else if (OpenGlOutput.IsActive && node is SpotLight3D { ShadowEnabled: true } lamp)
			PaintShadows(lamp);
		else if (node.IsClass("Terrain3D"))
		{
			ApplyGrass(node);
			if (_trial != null)
				GetTree().CreateTimer(TrialSeconds).Timeout += ConfirmTrial;
		}
	}

	/// <summary>Ver <see cref="PaintedLampShadows3D"/>.</summary>
	private static void PaintShadows(SpotLight3D lamp)
	{
		lamp.ShadowEnabled = false;
		float fullEnergy = lamp.LightEnergy;	// la del mapa: de día, GlbLayerController la baja a 0 al empezar
		Callable.From(() => PaintedLampShadows3D.Attach(lamp, fullEnergy)).CallDeferred();	// su padre aún está recibiendo a los hijos
	}

	private void Prepare()
	{
		if (_preparation != null)
			return;
		_preparedShaders.Add(GraphicsQuality.Current.ShaderVariant);
		_preparation = MapPreparation.For(_zones);
		_preparation.Finished += () =>
		{
			_preparation = null;
			EmitSignal(SignalName.MapPrepared);
		};
		AddChild(_preparation);
	}

	private void ApplyTo(Node node)
	{
		Apply(node);
		foreach (Node child in node.GetChildren(true))
			ApplyTo(child);
	}

	private static void ApplySunShadow(DirectionalLight3D sun)
	{
		sun.DirectionalShadowMaxDistance = Original(sun, sun.DirectionalShadowMaxDistance) * GraphicsQuality.Current.SunShadowReach;
		// Con dos tramos, todo lo que hace sombra se dibuja dos veces, y el sol necesita otros shaders que la luna: el juego se pegaba
		// al amanecer. En OpenGL el sol va en un solo tramo, como la luna.
		if (OpenGlOutput.IsActive)
			sun.DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal;
	}

	/// <summary>Terrain3D no tiene tipos en C#: sus mallas de hierba se leen por el nombre de sus propiedades.</summary>
	private static void ApplyGrass(Node terrain)
	{
		if (terrain.Get("assets").AsGodotObject() is not Resource assets)
			return;
		foreach (Resource mesh in assets.Get(MeshList).AsGodotArray<Resource>())
			mesh?.Set(GrassRange, Original(mesh, mesh.Get(GrassRange).AsSingle()) * GraphicsQuality.Current.GrassReach);
	}

	private static float Original(GodotObject target, float now)
	{
		if (!target.HasMeta(OriginalReach))
			target.SetMeta(OriginalReach, now);
		return target.GetMeta(OriginalReach).AsSingle();
	}
}
