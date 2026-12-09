using System.Collections.Generic;
using Godot;

namespace Belium.World.Streaming;

/// <summary>
/// Cajas (BoxShape3D) que delimitan una zona, en coordenadas globales. Sirve para medir a qué distancia
/// horizontal está un punto de la zona: 0 si está dentro (o justo encima o debajo de una caja).
/// Clase normal, sin nodos: se puede probar sin escena.
/// </summary>
public sealed class ZoneBounds
{
	private readonly List<(Transform3D Inverse, Transform3D Global, Vector3 Half)> _boxes = new();

	public int BoxCount => _boxes.Count;

	public void AddBox(Transform3D global, Vector3 size) =>
		_boxes.Add((global.AffineInverse(), global, size * 0.5f));

	/// <summary>
	/// Junta las cajas de un Area3D y de todas sus Area3D descendientes (subregiones como Verity Lakefront).
	/// Solo CollisionShape3D con BoxShape3D y sin desactivar, igual que MapZones3D.
	/// </summary>
	public static ZoneBounds FromArea(Area3D area)
	{
		var bounds = new ZoneBounds();
		if (area != null)
			bounds.Collect(area);
		return bounds;
	}

	private void Collect(Node node)
	{
		foreach (var child in node.GetChildren())
		{
			if (child is CollisionShape3D { Disabled: false, Shape: BoxShape3D box } cs)
				AddBox(cs.GlobalTransform, box.Size);
			else if (child is Area3D)
				Collect(child);
		}
	}

	/// <summary>Distancia horizontal (XZ) del punto a la caja más cercana. float.MaxValue si no hay cajas.</summary>
	public float HorizontalDistance(Vector3 point)
	{
		float best = float.MaxValue;
		foreach (var (inverse, global, half) in _boxes)
		{
			var local = inverse * point;
			var clamped = new Vector3(
				Mathf.Clamp(local.X, -half.X, half.X),
				Mathf.Clamp(local.Y, -half.Y, half.Y),
				Mathf.Clamp(local.Z, -half.Z, half.Z));
			var offset = global * clamped - point;
			float d = new Vector2(offset.X, offset.Z).Length();
			if (d < best)
				best = d;
		}
		return best;
	}
}
