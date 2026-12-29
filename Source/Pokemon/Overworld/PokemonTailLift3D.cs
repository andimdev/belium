using System;
using System.Collections.Generic;
using Godot;

namespace Belium.Pokemon.Overworld;

/// <summary>
/// Apoya la cola sobre el terreno que tiene detrás en vez de atravesarlo: al caer de un desnivel, la de los Pokémon largos
/// (Charizard, Giratina, Milotic) aún queda por encima de la parte alta. Gira solo el primer hueso de la cola, lo justo
/// para que ninguno de los que cuelgan de él baje del suelo, después de la animación y sin cambiarla.
///
/// Es hijo del esqueleto que se ve. Lo crea y lo enciende el seguidor (<c>PokemonFollower3D.Ledge.cs</c>); apagado no
/// cuesta nada.
/// </summary>
public partial class PokemonTailLift3D : SkeletonModifier3D
{
	private const float Thickness = 0.12f;	// m que deja como mucho entre el centro de la cola y el suelo de arriba
	private const float MinimumLever = 0.15f;	// m: más cerca de la base, girar la cola no levanta nada
	private const float RaiseSpeed = 5f;	// rad/s
	private const float LowerSpeed = 1.5f;
	private static readonly float MaximumAngle = Mathf.DegToRad(20f);

	private readonly List<int> _bones = new();
	private int _root = -1;
	private Node3D _body;
	private Func<Vector3, float> _groundHeight;
	private float _angle;

	/// <summary>Radianes que levanta ahora la cola (pruebas).</summary>
	public float Angle => _angle;

	/// <summary>
	/// Crea el modificador en ese esqueleto, apagado; null si el Pokémon no tiene cola. <paramref name="body"/>: nodo con los
	/// pies en el suelo, mirando a +Z. <paramref name="groundHeight"/>: altura del suelo en un punto (no finita = hueco).
	/// </summary>
	public static PokemonTailLift3D Create(Skeleton3D skeleton, Node3D body, Func<Vector3, float> groundHeight)
	{
		int root = FindTail(skeleton);
		if (root < 0)
			return null;
		var lift = new PokemonTailLift3D { Name = "TailLift", Active = false, _root = root, _body = body, _groundHeight = groundHeight };
		var pending = new Stack<int>(skeleton.GetBoneChildren(root));
		while (pending.Count > 0)
		{
			int bone = pending.Pop();
			lift._bones.Add(bone);
			foreach (int child in skeleton.GetBoneChildren(bone))
				pending.Push(child);
		}
		if (lift._bones.Count == 0)
		{
			lift.Free();
			return null;
		}
		skeleton.AddChild(lift);
		return lift;
	}

	public void Start()
	{
		if (!Active)
			_angle = 0f;
		Active = true;
	}

	public void Stop()
	{
		_angle = 0f;
		Active = false;
	}

	public override void _ProcessModificationWithDelta(double delta)
	{
		Skeleton3D skeleton = GetSkeleton();
		if (skeleton == null || !IsInstanceValid(_body))
			return;
		Transform3D toWorld = skeleton.GlobalTransform;
		Transform3D pose = skeleton.GetBoneGlobalPose(_root);
		Vector3 back = -_body.GlobalBasis.Z.Normalized();
		float target = Mathf.Min(RequiredAngle(skeleton, toWorld, toWorld * pose.Origin, back), MaximumAngle);
		_angle = Mathf.MoveToward(_angle, target, (target > _angle ? RaiseSpeed : LowerSpeed) * (float)delta);
		if (_angle <= 0f)
			return;
		Vector3 axis = (toWorld.Basis.Inverse() * back.Cross(Vector3.Up)).Normalized();
		pose.Basis = new Basis(axis, _angle) * pose.Basis;
		skeleton.SetBoneGlobalPose(_root, pose);
	}

	/// <summary>Giro que deja cada hueso tan alto sobre el suelo que tiene debajo como lo estaría en llano.</summary>
	private float RequiredAngle(Skeleton3D skeleton, Transform3D toWorld, Vector3 pivot, Vector3 back)
	{
		float feet = _body.GlobalPosition.Y;
		float angle = 0f;
		foreach (int bone in _bones)
		{
			Vector3 point = toWorld * skeleton.GetBoneGlobalPose(bone).Origin;
			float lever = (point - pivot).Dot(back);
			if (lever < MinimumLever)
				continue;
			float ground = _groundHeight(point);
			if (!float.IsFinite(ground))
				continue;
			float missing = ground + Mathf.Min(point.Y - feet, Thickness) - point.Y;
			if (missing <= 0f)
				continue;
			float height = point.Y - pivot.Y;
			angle = Mathf.Max(angle, Mathf.Atan2(height + missing, lever) - Mathf.Atan2(height, lever));
		}
		return angle;
	}

	/// <summary>Primer hueso de la cola (<c>tail_01</c>, <c>tail_a_01</c>…), que cuelga del cuerpo y tiene más detrás; -1 si no hay.</summary>
	private static int FindTail(Skeleton3D skeleton)
	{
		for (int i = 0; i < skeleton.GetBoneCount(); i++)
		{
			int parent = skeleton.GetBoneParent(i);
			if (parent >= 0 && IsTail(skeleton, i) && !IsTail(skeleton, parent) && skeleton.GetBoneChildren(i).Length > 0)
				return i;
		}
		return -1;
	}

	private static bool IsTail(Skeleton3D skeleton, int bone)
		=> skeleton.GetBoneName(bone).ToString().StartsWith("tail", StringComparison.OrdinalIgnoreCase);
}
