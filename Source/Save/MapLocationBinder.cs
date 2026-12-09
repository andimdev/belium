using System;
using System.Threading.Tasks;
using Belium.Save.Model;
using Belium.World.Movement;
using Belium.World.Streaming;
using Godot;

namespace Belium.Save;

/// <summary>
/// Pone al jugador donde dice la partida cuando su mapa entra al árbol, venga del SceneLoader o de una escena
/// ejecutada sola (F6). Se engancha a <c>SceneTree.NodeAdded</c>: el jugador entra al árbol antes de su _Ready,
/// así que se coloca antes de que MapZones3D calcule la zona, ZoneStreamer3D cargue lo cercano y la cámara se
/// ajuste: la CameraZone guardada está activa desde el primer frame, sin transición de cámara ni de música.
///
/// Reglas:
/// <list type="bullet">
/// <item>Solo actúa sobre un <see cref="OverworldPlayer3D"/> cuyo dueño (la raíz del mapa) tiene <c>map_id</c>
/// (MapZones3D) igual al de la partida. Otro mapa: se usa su aparición por defecto y se avisa en el log.</item>
/// <item>Si el SceneLoader trajo un <c>spawn_point</c> en el payload (puertas, en el futuro), manda ese.</item>
/// <item>El control se desactiva hasta comprobar que las zonas transmitidas bajo el jugador ya cargaron.</item>
/// </list>
/// </summary>
public sealed class MapLocationBinder
{
	private static readonly StringName MapIdProperty = "map_id";
	private static readonly StringName PlayerPathProperty = "player_path";
	private static readonly StringName ScenePayloadMeta = "scene_payload";
	private static readonly StringName ActiveZoneMethod = "get_active_camera_zone_id";
	private static readonly StringName ActiveSubregionMethod = "get_active_subregion_id";
	private const int MaxWaitFrames = 600;

	private readonly SceneTree _tree;
	private readonly Func<SaveFile> _currentSave;

	/// <summary>Se llama al terminar de colocar al jugador (ok = zona correcta y cargada).</summary>
	public event Action<Godot.Collections.Dictionary> Applied;

	/// <summary>Resultado de la última vez que entró un mapa con jugador (para pruebas y depuración).</summary>
	public Godot.Collections.Dictionary LastReport { get; private set; } = new();

	public MapLocationBinder(SceneTree tree, Func<SaveFile> currentSave)
	{
		_tree = tree;
		_currentSave = currentSave;
	}

	public void OnNodeAdded(Node node)
	{
		if (node is not OverworldPlayer3D player)
			return;
		Node mapRoot = player.Owner;
		if (mapRoot == null)
			return;
		Variant mapIdVariant = mapRoot.Get(MapIdProperty);
		if (mapIdVariant.VariantType == Variant.Type.Nil)
			return;
		string mapId = mapIdVariant.AsString();
		// Solo el jugador del mapa (MapZones3D.player_path), no otros personajes del mismo tipo.
		Variant playerPath = mapRoot.Get(PlayerPathProperty);
		if (playerPath.VariantType == Variant.Type.NodePath && mapRoot.GetNodeOrNull(playerPath.AsNodePath()) != player)
			return;

		var report = new Godot.Collections.Dictionary
		{
			["map_id"] = mapId,
			["applied"] = false,
			["ok"] = false,
		};
		LastReport = report;
		SaveFile save = _currentSave();
		if (save == null)
		{
			report["reason"] = "no_save";
			GD.PushWarning("Partida: no hay partida cargada; el jugador usa la aparición por defecto del mapa.");
			return;
		}
		Location location = save.Character.Location;
		string spawnPoint = ReadSpawnPoint(mapRoot);
		if (!string.IsNullOrEmpty(spawnPoint))
		{
			report["reason"] = "spawn_point";
			GD.Print($"[Partida] El mapa «{mapId}» llegó con spawn_point «{spawnPoint}»: no se aplica la posición guardada.");
			return;
		}
		if (location.MapId != mapId)
		{
			report["reason"] = "other_map";
			GD.Print($"[Partida] La partida está en «{location.MapId}» y se abrió «{mapId}»: se usa la aparición por defecto del mapa.");
			return;
		}

		var target = new Vector3((float)location.Position[0], (float)location.Position[1], (float)location.Position[2]);
		player.GlobalPosition = target;
		if (!player.SetFacing(location.Facing))
			GD.PushWarning($"Partida: orientación «{location.Facing}» desconocida; se deja la del mapa.");
		bool controlWasEnabled = player.ControlEnabled;
		player.ControlEnabled = false;
		report["applied"] = true;
		report["expected_zone"] = location.ZoneId;
		report["expected_subregion"] = location.SubregionId;
		report["position"] = target;
		GD.Print($"[Partida] «{mapId}»: jugador en ({target.X:0.##}, {target.Z:0.##}) mirando {location.Facing}, zona «{location.ZoneId}».");
		player.Connect(Node.SignalName.Ready, Callable.From(() => { _ = VerifyAsync(player, mapRoot, location, controlWasEnabled, report); }),
			(uint)GodotObject.ConnectFlags.OneShot);
	}

	private async Task VerifyAsync(OverworldPlayer3D player, Node mapRoot, Location location, bool enableControl,
		Godot.Collections.Dictionary report)
	{
		ZoneStreamer3D streamer = FindStreamer(mapRoot);
		int frames = 0;
		// ZoneStreamer3D hace su primera pasada al final del frame en que entra el mapa.
		do
		{
			await _tree.ToSignal(_tree, SceneTree.SignalName.ProcessFrame);
			frames++;
			if (!GodotObject.IsInstanceValid(player) || !player.IsInsideTree())
				return;
		}
		while (frames < MaxWaitFrames && (frames < 2 || (streamer != null && !streamer.AreZonesAtPointLoaded(player.GlobalPosition))));

		bool zonesLoaded = streamer == null || streamer.AreZonesAtPointLoaded(player.GlobalPosition);
		string zone = mapRoot.HasMethod(ActiveZoneMethod) ? mapRoot.Call(ActiveZoneMethod).AsString() : "";
		string subregion = mapRoot.HasMethod(ActiveSubregionMethod) ? mapRoot.Call(ActiveSubregionMethod).AsString() : "";
		bool zoneMatches = zone == location.ZoneId && subregion == location.SubregionId;
		report["actual_zone"] = zone;
		report["actual_subregion"] = subregion;
		report["final_position"] = player.GlobalPosition;
		report["zones_loaded"] = zonesLoaded;
		report["wait_frames"] = frames;
		report["ok"] = zonesLoaded && zoneMatches;
		if (!zonesLoaded)
			GD.PushError($"Partida: la zona bajo el jugador no terminó de cargar tras {frames} frames.");
		if (!zoneMatches)
			GD.PushWarning($"Partida: se guardó en zona «{location.ZoneId}/{location.SubregionId}» y el jugador quedó en «{zone}/{subregion}».");
		if (enableControl)
			player.SetControlEnabled(true);
		Applied?.Invoke(report);
	}

	private static string ReadSpawnPoint(Node mapRoot)
	{
		if (!mapRoot.HasMeta(ScenePayloadMeta))
			return "";
		Variant payload = mapRoot.GetMeta(ScenePayloadMeta);
		if (payload.VariantType != Variant.Type.Dictionary)
			return "";
		var dict = payload.AsGodotDictionary();
		return dict.TryGetValue("spawn_point", out Variant spawn) ? spawn.AsString() : "";
	}

	private static ZoneStreamer3D FindStreamer(Node root)
	{
		foreach (Node child in root.GetChildren())
		{
			if (child is ZoneStreamer3D streamer)
				return streamer;
			// Las zonas (InstancePlaceholder o subescenas cargadas) no contienen el streamer.
			ZoneStreamer3D found = FindStreamer(child);
			if (found != null)
				return found;
		}
		return null;
	}
}
