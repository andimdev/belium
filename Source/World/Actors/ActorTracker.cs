using System.Collections.Generic;
using Godot;

namespace Belium.World.Actors;

/// <summary>Posición (pies), velocidad y radio de un personaje en un fotograma.</summary>
public readonly record struct ActorSample(Vector3 Position, Vector3 Velocity, float Radius);

/// <summary>
/// Sigue a los personajes con colisión de la escena: todos los <see cref="CharacterBody3D"/> (Cynthia, NPCs)
/// y cualquier nodo 3D del grupo <see cref="ExtraGroup"/>. No recorre el árbol cada fotograma: se apunta a las
/// señales NodeAdded/NodeRemoved del SceneTree. La velocidad se mide por diferencia de posición, así sirve
/// también para el movimiento por tween (caminatas guionizadas).
/// </summary>
public sealed class ActorTracker
{
	/// <summary>Grupo opcional para nodos que no son CharacterBody3D (por ejemplo, un Pokémon que camina).</summary>
	public const string ExtraGroup = "ambient_actors";

	private readonly List<Node3D> _nodes = new();
	private readonly List<Vector3> _last = new();
	private readonly List<ActorSample> _samples = new();
	private SceneTree _tree;
	private float _defaultRadius = 0.4f;

	public IReadOnlyList<ActorSample> Samples => _samples;

	public void Attach(Node owner, float defaultRadius = 0.4f)
	{
		Detach();
		_defaultRadius = defaultRadius;
		_tree = owner.GetTree();
		if (_tree == null)
			return;
		Scan(_tree.Root);
		_tree.NodeAdded += OnNodeAdded;
		_tree.NodeRemoved += OnNodeRemoved;
	}

	public void Detach()
	{
		if (_tree != null && GodotObject.IsInstanceValid(_tree))
		{
			_tree.NodeAdded -= OnNodeAdded;
			_tree.NodeRemoved -= OnNodeRemoved;
		}
		_tree = null;
		_nodes.Clear();
		_last.Clear();
		_samples.Clear();
	}

	/// <summary>Actualiza posiciones y velocidades. Llamar una vez por fotograma.</summary>
	public void Update(float dt)
	{
		_samples.Clear();
		float inv = dt > 0f ? 1f / dt : 0f;
		for (int i = _nodes.Count - 1; i >= 0; i--)
		{
			var n = _nodes[i];
			if (!GodotObject.IsInstanceValid(n))
			{
				_nodes.RemoveAt(i);
				_last.RemoveAt(i);
			}
		}
		for (int i = 0; i < _nodes.Count; i++)
		{
			var n = _nodes[i];
			if (!n.IsVisibleInTree())
				continue;
			var p = n.GlobalPosition;
			var v = (p - _last[i]) * inv;
			// Un salto grande es un teletransporte o un cambio de escena, no velocidad.
			if (v.LengthSquared() > 400f)
				v = Vector3.Zero;
			_last[i] = p;
			_samples.Add(new ActorSample(p, v, _defaultRadius));
		}
	}

	private void Scan(Node node)
	{
		Consider(node);
		foreach (var child in node.GetChildren())
			Scan(child);
	}

	private void OnNodeAdded(Node node) => Consider(node);

	private void OnNodeRemoved(Node node)
	{
		int i = _nodes.IndexOf(node as Node3D);
		if (i >= 0)
		{
			_nodes.RemoveAt(i);
			_last.RemoveAt(i);
		}
	}

	private void Consider(Node node)
	{
		if (node is not Node3D n3 || _nodes.Contains(n3))
			return;
		if (node is CharacterBody3D || node.IsInGroup(ExtraGroup))
		{
			_nodes.Add(n3);
			_last.Add(n3.IsInsideTree() ? n3.GlobalPosition : Vector3.Zero);
		}
	}
}
