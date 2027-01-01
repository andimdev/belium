using Godot;

namespace Belium.World.Streaming;

public enum ZoneLoadState
{
	Unloaded,
	Loading,
	/// <summary>Montada, pero todavía fuera del árbol: entra en el fotograma siguiente.</summary>
	Ready,
	Loaded,
	/// <summary>Lejos del jugador, escondida y parada (OpenGL no borra las zonas).</summary>
	Asleep,
}

/// <summary>Una subescena de zona que se carga y descarga: dónde va, de qué archivo sale y en qué estado está.</summary>
public sealed class StreamedZone
{
	public StreamedZone(StringName name, string scenePath, Node parent, Node anchor, Godot.Collections.Dictionary storedValues, ZoneBounds bounds)
	{
		Name = name;
		ScenePath = scenePath;
		Parent = parent;
		Anchor = anchor;
		StoredValues = storedValues;
		Bounds = bounds;
	}

	public StringName Name { get; }
	public string ScenePath { get; }
	/// <summary>Nodo bajo el que vive la zona (World).</summary>
	public Node Parent { get; }
	/// <summary>Marcador que ocupa el sitio de la zona en el árbol (el InstancePlaceholder renombrado).</summary>
	public Node Anchor { get; }
	/// <summary>Propiedades que la escena principal sobrescribe en la instancia (p. ej. transform).</summary>
	public Godot.Collections.Dictionary StoredValues { get; }
	public ZoneBounds Bounds { get; }

	public ZoneLoadState State { get; set; } = ZoneLoadState.Unloaded;
	public Node3D Instance { get; set; }
	/// <summary>La carga falló: no se reintenta en bucle.</summary>
	public bool Broken { get; set; }
	/// <summary>Última distancia horizontal medida (m), para depurar.</summary>
	public float LastDistance { get; set; } = float.MaxValue;
}
