using System.Collections.Generic;
using System.Linq;
using Belium.Graphics;
using Godot;

namespace Belium.World.Streaming;

/// <summary>
/// Carga y descarga las subescenas de zona (Maps/WorldMaps/*.tscn) según la distancia del jugador a las cajas de
/// su CameraZone.
/// <list type="bullet">
/// <item>Las zonas que se transmiten son las instancias marcadas «Load As Placeholder» bajo <see cref="ZonesParentPath"/>.
/// En el editor se ven completas; al jugar Godot deja un InstancePlaceholder y este nodo decide cuándo cargarlas.</item>
/// <item>Cada una se empareja con el Area3D de CameraZones que tenga el mismo nombre (sus subregiones cuentan como
/// parte de la zona). Una zona sin CameraZone se carga al empezar y no se descarga.</item>
/// <item>A <see cref="LoadDistance"/> m o menos se pide en segundo plano (ResourceLoader.LoadThreadedRequest); se
/// descarga al pasar de <see cref="UnloadDistance"/> m. La diferencia evita que entre y salga en el borde.</item>
/// <item>Si el jugador ya está dentro de una zona que no terminó de cargar, se termina en el acto (no hay huecos).</item>
/// <item>En OpenGL no se descargan: se ocultan y se paran, y al volver a acercarse aparecen sin coste. Ese motor prepara texturas,
/// mallas y shaders en el hilo que dibuja, y repetirlo en cada vuelta pegaba el juego. Se cargan todas al entrar al mapa
/// (<see cref="Belium.Graphics.Preparation.MapPreparation"/>).</item>
/// </list>
/// Otros sistemas no deben guardar NodePath a nodos de una zona: que usen grupos o escuchen
/// <see cref="ZoneLoadedEventHandler"/> / <see cref="ZoneUnloadedEventHandler"/>.
/// </summary>
public partial class ZoneStreamer3D : Node
{
	private const string AnchorSuffix = " (sin cargar)";

	[Signal] public delegate void ZoneLoadedEventHandler(StringName zoneName, Node3D root);
	[Signal] public delegate void ZoneUnloadedEventHandler(StringName zoneName);
	/// <summary>Solo en OpenGL: la zona sigue cargada, pero se esconde o vuelve a verse.</summary>
	[Signal] public delegate void ZoneAsleepEventHandler(StringName zoneName, bool asleep);

	[Export] public bool Enabled { get; set; } = true;
	[Export(PropertyHint.NodePathValidTypes, "Node3D")] public NodePath PlayerPath { get; set; } = new("../../Player3D");
	/// <summary>Nodo cuyos hijos son las zonas (World).</summary>
	[Export] public NodePath ZonesParentPath { get; set; } = new("../..");
	/// <summary>Carpeta con los Area3D de las zonas (grupo camera_regions).</summary>
	[Export] public NodePath CameraZonesPath { get; set; } = new("../../CameraZones");
	/// <summary>Distancia horizontal (m) a la caja de la zona a la que empieza a cargarse.</summary>
	[Export(PropertyHint.Range, "0,200,0.5,suffix:m")] public float LoadDistance { get; set; } = 35f;
	/// <summary>Distancia (m) a la que se descarga. Mayor o igual que LoadDistance: el margen evita parpadeos.</summary>
	[Export(PropertyHint.Range, "0,250,0.5,suffix:m")] public float UnloadDistance { get; set; } = 40f;
	/// <summary>Cada cuántos segundos se mide la distancia.</summary>
	[Export(PropertyHint.Range, "0.0,1.0,0.01,suffix:s")] public float CheckInterval { get; set; } = 0.1f;
	/// <summary>Escribe en la consola cada carga y descarga.</summary>
	[Export] public bool LogChanges { get; set; }

	private readonly List<StreamedZone> _zones = new();
	private Node3D _player;
	private float _timer;
	private bool _started;
	private readonly bool _keepsZones = OpenGlOutput.IsActive;

	/// <summary>Mientras sea true, todas las zonas se cargan y quedan a la vista, estén donde estén.</summary>
	public bool HoldAll { get; set; }
	/// <summary>No queda ninguna zona por cargar (las que fallaron no cuentan).</summary>
	public bool AllLoaded => _started && _zones.All(IsSettled);
	public float LoadedFraction => _zones.Count == 0 ? 1f : _zones.Count(IsSettled) / (float)_zones.Count;
	public Vector3 PlayerPosition => IsInstanceValid(_player) ? _player.GlobalPosition : Vector3.Zero;

	public IReadOnlyList<StreamedZone> Zones => _zones;
	/// <summary>Ya hizo la primera pasada (la que carga en el acto lo cercano al entrar al mapa).</summary>
	public bool Started => _started;

	/// <summary>
	/// Todas las zonas transmitidas cuyas cajas contienen <paramref name="point"/> (en planta) están cargadas.
	/// Al cargar la partida se espera a esto antes de devolver el control al jugador.
	/// </summary>
	public bool AreZonesAtPointLoaded(Vector3 point)
	{
		if (!_started)
			return false;
		foreach (var z in _zones)
		{
			if (z.Bounds.BoxCount == 0 || z.Bounds.HorizontalDistance(point) > 0.001f)
				continue;
			if (z.State != ZoneLoadState.Loaded)
				return false;
		}
		return true;
	}

	public bool IsZoneLoaded(StringName zoneName)
	{
		foreach (var z in _zones)
			if (z.Name == zoneName)
				return z.State == ZoneLoadState.Loaded;
		return false;
	}

	public override void _Ready()
	{
		if (Engine.IsEditorHint())
		{
			SetProcess(false);
			return;
		}
		_player = GetNodeOrNull<Node3D>(PlayerPath ?? new NodePath());
		if (_player == null)
			GD.PushWarning("ZoneStreamer3D: no se encontró el jugador; se cargan todas las zonas.");
		CollectZones();
		SetProcess(false);
		// El padre (World) está terminando de prepararse: añadir hijos ahora falla. Primera pasada al final del frame.
		CallDeferred(MethodName.Start);
	}

	public override void _ExitTree()
	{
		// Una carga en segundo plano pendiente se recoge para no dejarla huérfana en el ResourceLoader.
		foreach (var z in _zones)
		{
			if (z.State == ZoneLoadState.Loading)
				ResourceLoader.LoadThreadedGet(z.ScenePath)?.Dispose();
			else if (z.State == ZoneLoadState.Ready)
				z.Instance.Free();
		}
	}

	private void CollectZones()
	{
		var parent = GetNodeOrNull(ZonesParentPath ?? new NodePath());
		if (parent == null)
		{
			GD.PushWarning("ZoneStreamer3D: no se encontró el nodo de zonas (ZonesParentPath).");
			return;
		}
		var cameraZones = GetNodeOrNull(CameraZonesPath ?? new NodePath());
		foreach (var child in parent.GetChildren())
		{
			if (child is not InstancePlaceholder placeholder)
				continue;
			var name = placeholder.Name;
			var area = cameraZones?.GetNodeOrNull<Area3D>(name.ToString());
			var bounds = ZoneBounds.FromArea(area);
			if (bounds.BoxCount == 0)
				GD.PushWarning($"ZoneStreamer3D: la zona «{name}» no tiene CameraZone con cajas; queda siempre cargada.");
			var stored = placeholder.GetStoredValues();
			// El marcador conserva el sitio en el árbol; el nombre queda libre para la zona real.
			placeholder.Name = name + AnchorSuffix;
			_zones.Add(new StreamedZone(name, placeholder.GetInstancePath(), parent, placeholder, stored, bounds));
		}
	}

	private void Start()
	{
		_started = true;
		// Al entrar al mapa se carga en el acto todo lo que esté cerca: nada aparece de golpe en el primer frame.
		Evaluate(initial: true);
		SetProcess(true);
	}

	public override void _Process(double delta)
	{
		if (!_started || !Enabled)
			return;
		_timer += (float)delta;
		bool loading = false;
		foreach (var z in _zones)
			loading |= z.State is ZoneLoadState.Loading or ZoneLoadState.Ready;
		if (_timer < CheckInterval && !loading)
			return;
		_timer = 0f;
		Evaluate(initial: false);
	}

	private void Evaluate(bool initial)
	{
		bool hasPlayer = IsInstanceValid(_player) && _player.IsInsideTree();
		var point = hasPlayer ? _player.GlobalPosition : Vector3.Zero;
		bool instantiatedThisFrame = false;

		foreach (var z in _zones)
		{
			if (z.Broken)
				continue;
			float d = !hasPlayer || z.Bounds.BoxCount == 0 ? 0f : z.Bounds.HorizontalDistance(point);
			z.LastDistance = d;
			bool inside = d <= 0.001f;
			bool keep = z.State == ZoneLoadState.Unloaded ? d <= LoadDistance : d <= Mathf.Max(UnloadDistance, LoadDistance);
			if (!Enabled || HoldAll)
				keep = true;

			switch (z.State)
			{
				case ZoneLoadState.Unloaded when keep:
					if (initial || inside)
					{
						Instantiate(z, ResourceLoader.Load<PackedScene>(z.ScenePath));
						Enter(z);
					}
					else
						Request(z);
					break;

				case ZoneLoadState.Loading:
					var status = ResourceLoader.LoadThreadedGetStatus(z.ScenePath);
					if (status is ResourceLoader.ThreadLoadStatus.Failed or ResourceLoader.ThreadLoadStatus.InvalidResource)
					{
						Fail(z, status.ToString());
					}
					else if (!keep)
					{
						// Ya no hace falta: se descarta en cuanto termine, sin instanciarla.
						if (status == ResourceLoader.ThreadLoadStatus.Loaded)
						{
							ResourceLoader.LoadThreadedGet(z.ScenePath)?.Dispose();
							z.State = ZoneLoadState.Unloaded;
							Log($"«{z.Name}» descartada antes de terminar ({d:0.0} m)");
						}
					}
					else if (inside || initial || (status == ResourceLoader.ThreadLoadStatus.Loaded && !instantiatedThisFrame))
					{
						// LoadThreadedGet espera si aún no terminó: solo pasa si el jugador ya está dentro.
						Instantiate(z, ResourceLoader.LoadThreadedGet(z.ScenePath) as PackedScene);
						instantiatedThisFrame = true;
						if (inside || initial)
							Enter(z);
					}
					break;

				case ZoneLoadState.Ready when keep:
					if (inside || !instantiatedThisFrame)
						Enter(z);
					instantiatedThisFrame = true;
					break;

				case ZoneLoadState.Ready:
					z.Instance.Free();
					z.Instance = null;
					z.State = ZoneLoadState.Unloaded;
					break;

				case ZoneLoadState.Loaded when !keep && _keepsZones:
					SetAsleep(z, true);
					break;

				case ZoneLoadState.Loaded when !keep:
					Unload(z, d);
					break;

				case ZoneLoadState.Asleep when keep:
					SetAsleep(z, false);
					break;
			}
		}
	}

	private void Request(StreamedZone z)
	{
		var err = ResourceLoader.LoadThreadedRequest(z.ScenePath, "PackedScene");
		if (err != Error.Ok)
		{
			Fail(z, err.ToString());
			return;
		}
		z.State = ZoneLoadState.Loading;
		Log($"cargando «{z.Name}» en segundo plano ({z.LastDistance:0.0} m)");
	}

	/// <summary>Monta la zona sin ponerla en el árbol. Montarla y ponerla cuestan parecido: cada cosa va en su fotograma.</summary>
	private void Instantiate(StreamedZone z, PackedScene scene)
	{
		if (scene == null)
		{
			Fail(z, "la escena no cargó");
			return;
		}
		var node = scene.Instantiate<Node3D>();
		// Soltar la referencia de C#: así, al descargar la zona, sus texturas y mallas se liberan de verdad.
		scene.Dispose();
		node.Name = z.Name;
		foreach (var (key, value) in z.StoredValues)
			node.Set(key.AsStringName(), value);
		z.Instance = node;
		z.State = ZoneLoadState.Ready;
	}

	private void Enter(StreamedZone z)
	{
		if (z.State != ZoneLoadState.Ready)
			return;	// no cargó
		Node3D node = z.Instance;
		z.Parent.AddChild(node);
		if (IsInstanceValid(z.Anchor) && z.Anchor.GetParent() == z.Parent)
			z.Parent.MoveChild(node, z.Anchor.GetIndex() + 1);
		z.State = ZoneLoadState.Loaded;
		Log($"«{z.Name}» cargada ({z.LastDistance:0.0} m)");
		EmitSignal(SignalName.ZoneLoaded, z.Name, node);
	}

	private void SetAsleep(StreamedZone z, bool asleep)
	{
		z.Instance.Visible = !asleep;
		z.Instance.ProcessMode = asleep ? ProcessModeEnum.Disabled : ProcessModeEnum.Inherit;
		z.State = asleep ? ZoneLoadState.Asleep : ZoneLoadState.Loaded;
		Log($"«{z.Name}» {(asleep ? "escondida" : "a la vista")} ({z.LastDistance:0.0} m)");
		EmitSignal(SignalName.ZoneAsleep, z.Name, asleep);
	}

	private static bool IsSettled(StreamedZone z) => z.Broken || z.State is ZoneLoadState.Loaded or ZoneLoadState.Asleep;

	private void Unload(StreamedZone z, float distance)
	{
		if (IsInstanceValid(z.Instance))
		{
			z.Parent.RemoveChild(z.Instance);
			z.Instance.QueueFree();
		}
		z.Instance = null;
		z.State = ZoneLoadState.Unloaded;
		Log($"«{z.Name}» descargada ({distance:0.0} m)");
		EmitSignal(SignalName.ZoneUnloaded, z.Name);
	}

	private void Fail(StreamedZone z, string reason)
	{
		z.Broken = true;
		z.State = ZoneLoadState.Unloaded;
		GD.PushError($"ZoneStreamer3D: no se pudo cargar «{z.Name}» ({z.ScenePath}): {reason}");
	}

	private void Log(string message)
	{
		if (LogChanges)
			GD.Print($"[Zonas] {message}");
	}
}
