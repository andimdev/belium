using Godot;

namespace Belium.World.Ground;

/// <summary>Qué colisiones son suelo que se pisa y no un obstáculo: el terreno (Terrain3D) y los escalones de entrada.</summary>
public static class WalkableGround
{
	private const int MaxParents = 5;

	public static bool IsWalkable(Node collider) => IsTerrain(collider) || HasAncestor(collider, node => node.IsInGroup("elevated_ground_3d"));

	/// <summary>
	/// Es el relieve de Terrain3D. Según su modo de colisión, quien choca es el propio nodo o un <c>StaticBody3D</c> hijo.
	/// </summary>
	public static bool IsTerrain(Node collider) => HasAncestor(collider, node => node.IsClass("Terrain3D"));

	private static bool HasAncestor(Node node, System.Predicate<Node> matches)
	{
		for (int i = 0; node != null && i < MaxParents; i++, node = node.GetParent())
		{
			if (matches(node))
				return true;
		}
		return false;
	}
}
