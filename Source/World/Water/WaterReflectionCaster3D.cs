using Godot;

namespace Belium.World.Water;

/// <summary>
/// Hace que un personaje en sprite se refleje en el agua (Docs/reflejo_agua.md). Va como hijo del personaje
/// (hoy, <c>Scenes/Character/player_3d.tscn</c>), junto a su <c>AnimatedSprite3D</c>.
/// <para>
/// Cada fotograma mira si los pies están cerca de un agua del grupo <see cref="WaterSurface3D.ReflectiveGroup"/>
/// (aguas con <c>ReflectsActors</c>; hoy solo el estanque de Hojaverde) y, si lo están, publica en los uniforms
/// globales <c>global_reflect_actor_*</c> dónde está el sprite, cuánto mide y qué cuadro de la hoja se ve. El shader
/// del agua (Shaders/Water/water_core.gdshaderinc) hace el resto: rebota el rayo de la cámara en las olas y dibuja
/// el sprite al revés donde el rayo lo toca, así que el reflejo solo aparece cuando el personaje está en la orilla
/// (o sobre el agua, para surf) y se ondula con el oleaje.
/// </para>
/// <para>
/// Lejos del agua publica intensidad 0 y el shader se salta el cálculo. Usa grupos, no NodePath, así que sigue
/// funcionando cuando el streaming carga o descarga la zona del agua.
/// </para>
/// Un solo personaje a la vez: los globales son una única ranura. Si un día se reflejan NPC también, el que tenga
/// más intensidad gana (<see cref="Priority"/> desempata).
/// </summary>
[GlobalClass]
public partial class WaterReflectionCaster3D : Node
{
	private static readonly StringName BaseParam = "global_reflect_actor_base";
	private static readonly StringName QuadParam = "global_reflect_actor_quad";
	private static readonly StringName RegionParam = "global_reflect_actor_region";
	private static readonly StringName TextureParam = "global_reflect_actor_texture";

	[Export(PropertyHint.NodePathValidTypes, "AnimatedSprite3D")] public NodePath SpritePath { get; set; } = new("../AnimatedSprite3D");
	/// <summary>Distancia horizontal (m) de los pies al agua a la que el reflejo ya está completo.</summary>
	[Export(PropertyHint.Range, "0.0,20.0,0.1,suffix:m")] public float NearDistance { get; set; } = 2.0f;
	/// <summary>Metros más allá de <see cref="NearDistance"/> en que el reflejo se apaga del todo.</summary>
	[Export(PropertyHint.Range, "0.1,20.0,0.1,suffix:m")] public float FadeDistance { get; set; } = 1.5f;
	/// <summary>Altura máxima (m) de los pies sobre la superficie para reflejarse (un puente alto no se refleja).</summary>
	[Export(PropertyHint.Range, "0.0,20.0,0.1,suffix:m")] public float MaxHeightAboveWater { get; set; } = 3.0f;
	/// <summary>Multiplica la intensidad (0 apaga el reflejo de este personaje).</summary>
	[Export(PropertyHint.Range, "0.0,1.0,0.01")] public float Strength { get; set; } = 1.0f;
	[Export] public int Priority { get; set; }

	/// <summary>Intensidad publicada en el último fotograma (0..1).</summary>
	public float CurrentStrength { get; private set; }

	private static WaterReflectionCaster3D _owner;
	private static ulong _ownerFrame;

	private AnimatedSprite3D _sprite;
	private Texture2D _publishedTexture;

	public override void _Ready()
	{
		_sprite = GetNodeOrNull<AnimatedSprite3D>(SpritePath ?? new NodePath());
		if (_sprite == null)
			GD.PushError($"{GetPath()}: WaterReflectionCaster3D necesita un AnimatedSprite3D en SpritePath.");
		// Después del _Process del personaje, que coloca el sprite (top_level) en su posición visual.
		ProcessPriority = 100;
	}

	public override void _ExitTree()
	{
		if (_owner == this)
		{
			RenderingServer.GlobalShaderParameterSet(BaseParam, Vector4.Zero);
			_owner = null;
		}
	}

	public override void _Process(double delta)
	{
		CurrentStrength = 0f;
		if (_sprite == null || !_sprite.IsVisibleInTree() || Strength <= 0f)
		{
			ReleaseIfOwner();
			return;
		}
		Texture2D frame = _sprite.SpriteFrames?.GetFrameTexture(_sprite.Animation, _sprite.Frame);
		if (frame == null)
		{
			ReleaseIfOwner();
			return;
		}

		Vector3 feet = FeetPosition(frame, out float width, out float height, out float sideOffset);
		CurrentStrength = Strength * NearWaterFactor(feet);
		if (CurrentStrength <= 0.001f)
		{
			ReleaseIfOwner();
			return;
		}

		// Varios personajes: gana el de más intensidad en este fotograma.
		ulong frameId = Engine.GetProcessFrames();
		if (_owner != null && _owner != this && IsInstanceValid(_owner) && _ownerFrame == frameId
			&& (_owner.CurrentStrength > CurrentStrength
				|| (Mathf.IsEqualApprox(_owner.CurrentStrength, CurrentStrength) && _owner.Priority >= Priority)))
			return;
		_owner = this;
		_ownerFrame = frameId;

		Texture2D sheet = frame;
		Rect2 region = new(Vector2.Zero, frame.GetSize());
		if (frame is AtlasTexture atlas && atlas.Atlas != null)
		{
			sheet = atlas.Atlas;
			region = atlas.Region;
		}
		Vector2 sheetSize = sheet.GetSize();
		if (sheetSize.X <= 0f || sheetSize.Y <= 0f)
			return;
		if (sheet != _publishedTexture)
		{
			RenderingServer.GlobalShaderParameterSet(TextureParam, sheet.GetRid());
			_publishedTexture = sheet;
		}
		RenderingServer.GlobalShaderParameterSet(RegionParam, new Vector4(
			region.Position.X / sheetSize.X, region.Position.Y / sheetSize.Y,
			region.End.X / sheetSize.X, region.End.Y / sheetSize.Y));
		RenderingServer.GlobalShaderParameterSet(QuadParam, new Vector4(width, height, sideOffset, _sprite.FlipH ? 1f : 0f));
		RenderingServer.GlobalShaderParameterSet(BaseParam, new Vector4(feet.X, feet.Y, feet.Z, CurrentStrength));
	}

	private void ReleaseIfOwner()
	{
		if (_owner != this)
			return;
		RenderingServer.GlobalShaderParameterSet(BaseParam, Vector4.Zero);
		_owner = null;
	}

	/// <summary>Centro inferior del cuadro en el mundo, y su tamaño, como lo dibuja el AnimatedSprite3D.</summary>
	private Vector3 FeetPosition(Texture2D frame, out float width, out float height, out float sideOffset)
	{
		Basis basis = _sprite.GlobalTransform.Basis;
		float sx = basis.X.Length();
		float sy = basis.Y.Length();
		float ps = _sprite.PixelSize;
		Vector2 size = frame.GetSize();
		width = size.X * ps * sx;
		height = size.Y * ps * sy;
		Vector2 offset = _sprite.Offset;
		float bottom = offset.Y * ps * sy - (_sprite.Centered ? height * 0.5f : 0f);
		sideOffset = offset.X * ps * sx + (_sprite.Centered ? 0f : width * 0.5f);
		Vector3 p = _sprite.GlobalPosition;
		return new Vector3(p.X, p.Y + bottom, p.Z);
	}

	/// <summary>1 si los pies están a <see cref="NearDistance"/> o menos de un agua que refleja; 0 lejos.</summary>
	private float NearWaterFactor(Vector3 feet)
	{
		float best = 0f;
		foreach (Node node in GetTree().GetNodesInGroup(WaterSurface3D.ReflectiveGroup))
		{
			if (node is not VisualInstance3D water || !water.IsVisibleInTree())
				continue;
			Aabb box = water.GlobalTransform * water.GetAabb();
			float top = box.End.Y;
			if (feet.Y < box.Position.Y - 0.5f || feet.Y > top + MaxHeightAboveWater)
				continue;
			float dx = Mathf.Max(Mathf.Max(box.Position.X - feet.X, feet.X - box.End.X), 0f);
			float dz = Mathf.Max(Mathf.Max(box.Position.Z - feet.Z, feet.Z - box.End.Z), 0f);
			float d = Mathf.Sqrt(dx * dx + dz * dz);
			float f = 1f - Mathf.Clamp((d - NearDistance) / Mathf.Max(FadeDistance, 0.01f), 0f, 1f);
			best = Mathf.Max(best, f);
		}
		return best;
	}
}
