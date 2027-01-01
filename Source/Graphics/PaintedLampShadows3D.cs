using System.Collections.Generic;
using Belium.Pokemon.Overworld;
using Belium.World.Movement;
using Godot;

namespace Belium.Graphics;

/// <summary>
/// Sombras de un farol en OpenGL: la del poste y las del jugador y su Pokémon, pintadas en el suelo.
/// <para>
/// En ese motor cada luz con sombra se suma sobre el color ya terminado (rayas y colores quemados) y vuelve a dibujar todo lo que
/// alumbra. <see cref="GraphicsService"/> les quita la sombra a los faroles y pone uno de estos junto a cada uno.
/// </para>
/// El poste se busca en <c>Props</c> de la misma zona, con el mismo nombre que el nodo de sus luces (<c>Lights/Lamp1</c> y
/// <c>Props/Lamp1</c>); sin él, el farol solo pinta las sombras de los personajes.
/// </summary>
public partial class PaintedLampShadows3D : Node3D
{
	private const string NodeName = "PaintedShadows";
	private const string ShaderPath = "res://Shaders/painted_shadow.gdshader";
	private const float AboveGround = 0.03f;
	private const float PostStrength = 0.75f;
	private const float PostWidth = 0.34f;
	private const float ActorStrength = 0.42f;
	/// <summary>Altura (m) que se cuenta de un personaje: la sombra de la cabeza sale ya muy difusa.</summary>
	private const float ActorHeight = 1.1f;

	private static readonly StringName Strength = "strength";
	private static readonly StringName Tail = "tail";
	private static ShaderMaterial _material;

	private readonly List<MeshInstance3D> _actorShadows = new();
	private SpotLight3D _lamp;
	private MeshInstance3D _postShadow;
	private float _fullEnergy;

	/// <summary>Pinta las sombras del farol al que pertenece <paramref name="lamp"/>; si tiene varias luces, basta una.</summary>
	public static void Attach(SpotLight3D lamp, float fullEnergy)
	{
		Node parent = lamp.GetParent();
		if (parent == null || parent.HasNode(NodeName))
			return;
		parent.AddChild(new PaintedLampShadows3D { Name = NodeName, TopLevel = true, _lamp = lamp, _fullEnergy = fullEnergy });
	}

	public override void _Ready()
	{
		GlobalTransform = Transform3D.Identity;
		_material ??= new ShaderMaterial { Shader = GD.Load<Shader>(ShaderPath), RenderPriority = -1 };
		Node3D post = GetNodeOrNull<Node3D>($"../../../Props/{GetParent().Name}");
		if (post == null)
			return;
		_postShadow = NewShadow(tail: 1f);
		// La sombra sale del pie del poste, hacia el lado contrario a la luz, y se acaba donde deja de alumbrar.
		Vector3 away = Flat(post.GlobalPosition - _lamp.GlobalPosition);
		float length = Reach(post.GlobalPosition.Y) - away.Length();
		if (length > 0.2f)
			Place(_postShadow, post.GlobalPosition + away.Normalized() * (length * 0.5f), away, PostWidth, length);
	}

	public override void _Process(double delta)
	{
		float light = _lamp.IsVisibleInTree() && GraphicsQuality.Current.LampShadowSize > 0 ? _lamp.LightEnergy / _fullEnergy : 0f;
		Show(_postShadow, light * PostStrength);
		int used = 0;
		if (light > 0.01f)
		{
			if (GetTree().GetFirstNodeInGroup(OverworldPlayer3D.Group) is OverworldPlayer3D { Visible: true } player)
				PaintActor(used++, player.GetVisualPosition(), 0.38f, light);
			if (GetTree().GetFirstNodeInGroup(PokemonFollower3D.Group) is PokemonFollower3D { IsActive: true } pokemon)
				PaintActor(used++, pokemon.GlobalPosition, pokemon.GrassRadius * 0.8f, light);
		}
		for (; used < _actorShadows.Count; used++)
			_actorShadows[used].Visible = false;
	}

	private void PaintActor(int index, Vector3 feet, float radius, float light)
	{
		if (index == _actorShadows.Count)
			_actorShadows.Add(NewShadow(tail: 0f));
		MeshInstance3D shadow = _actorShadows[index];
		Vector3 away = Flat(feet - _lamp.GlobalPosition);
		float distance = away.Length();
		float above = _lamp.GlobalPosition.Y - feet.Y;
		float inside = above > ActorHeight ? 1f - Mathf.SmoothStep(0.6f, 1f, distance / Mathf.Max(Reach(feet.Y), 0.01f)) : 0f;
		Show(shadow, light * ActorStrength * inside);
		if (!shadow.Visible)
			return;
		float stretch = distance * ActorHeight / (above - ActorHeight);	// lo que se alarga por la altura de la luz
		Vector3 direction = distance > 0.01f ? away / distance : Vector3.Back;
		Place(shadow, feet + direction * (stretch * 0.5f), direction, radius * 2.4f, radius * 2f + stretch);
	}

	/// <summary>Radio (m) del círculo que alumbra el farol en un suelo a esa altura.</summary>
	private float Reach(float groundHeight)
	{
		float above = Mathf.Max(_lamp.GlobalPosition.Y - groundHeight, 0f);
		float byAngle = above * Mathf.Tan(Mathf.DegToRad(Mathf.Min(_lamp.SpotAngle, 80f)));
		float byRange = Mathf.Sqrt(Mathf.Max(_lamp.SpotRange * _lamp.SpotRange - above * above, 0f));
		return Mathf.Min(byAngle, byRange);
	}

	private MeshInstance3D NewShadow(float tail)
	{
		var shadow = new MeshInstance3D
		{
			Mesh = new PlaneMesh { Size = Vector2.One },
			MaterialOverride = _material,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			Visible = false,
		};
		shadow.SetInstanceShaderParameter(Tail, tail);
		AddChild(shadow);
		return shadow;
	}

	private static void Show(MeshInstance3D shadow, float strength)
	{
		if (shadow == null)
			return;
		shadow.Visible = strength > 0.01f;
		if (shadow.Visible)
			shadow.SetInstanceShaderParameter(Strength, strength);
	}

	/// <param name="away">Hacia dónde cae la sombra: el +Z del plano.</param>
	private static void Place(MeshInstance3D shadow, Vector3 center, Vector3 away, float width, float length)
	{
		Vector3 z = away.Normalized();
		Vector3 x = Vector3.Up.Cross(z);
		shadow.GlobalTransform = new Transform3D(new Basis(x * width, Vector3.Up, z * length), center + Vector3.Up * AboveGround);
	}

	private static Vector3 Flat(Vector3 v) => new(v.X, 0f, v.Z);
}
