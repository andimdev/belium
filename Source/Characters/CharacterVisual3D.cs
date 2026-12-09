using System;
using Belium.Save;
using Belium.World.Movement;
using Godot;

namespace Belium.Characters;

/// <summary>
/// Aspecto de un personaje en el overworld 3D (jugador o NPC), según <c>Resources/Character/characters.json</c>.
/// Va como hijo del cuerpo (<c>CharacterBody3D</c>), junto a su <c>AnimatedSprite3D</c> y su
/// <c>CollisionShape3D</c>, y en su _Ready (antes que el del cuerpo) les pone:
/// <list type="bullet">
/// <item>el <see cref="SpriteFrames"/> del personaje (animaciones base <c>idle/walk/run_&lt;dirección&gt;</c> y las
/// extra), construido en tiempo de ejecución;</item>
/// <item>el material de sprite iluminado (<c>character_sprite_lit.gdshader</c>) con la hoja del personaje: se
/// duplica el <c>material_override</c> del sprite (así sus parámetros se ajustan en la escena) o se crea uno;</item>
/// <item><c>pixel_size</c>, la altura del sprite (pies en el suelo) y una cápsula de colisión propia.</item>
/// </list>
/// Con <see cref="UseSavedPlayerCharacter"/> toma <c>player_character</c> de la partida (autoload <c>Partida</c>) y
/// sigue sus cambios (time lapse); si no, usa <see cref="CharacterId"/> (NPC). Un personaje sin hoja usa la del
/// respaldo y avisa en el log. GDScript: <c>visual.call(&amp;"SetCharacter", &amp;"cyrus")</c>.
/// </summary>
[GlobalClass]
public partial class CharacterVisual3D : Node
{
	/// <summary>Tras aplicar un personaje: el pedido y el que se ve (distinto si se usó el respaldo).</summary>
	[Signal] public delegate void CharacterAppliedEventHandler(string requestedId, string appliedId, bool usedFallback);

	private static readonly StringName SpriteTextureParameter = "sprite_texture";
	private const string SpriteShaderPath = "res://Shaders/character_sprite_lit.gdshader";
	private const string SaveServicePath = "/root/Partida";

	/// <summary>Personaje a mostrar (NPC), o el que se usa si no hay partida cuando se sigue la partida.</summary>
	[Export] public string CharacterId { get; set; } = "";
	/// <summary>Toma el personaje de la partida (<c>player_character</c>): para el jugador.</summary>
	[Export] public bool UseSavedPlayerCharacter { get; set; }
	[Export(PropertyHint.NodePathValidTypes, "AnimatedSprite3D")] public NodePath SpritePath { get; set; } = new("../AnimatedSprite3D");
	[Export(PropertyHint.NodePathValidTypes, "CollisionShape3D")] public NodePath CollisionPath { get; set; } = new("../CollisionShape3D");

	/// <summary>Personaje pedido la última vez.</summary>
	public string RequestedCharacterId { get; private set; } = "";
	/// <summary>Personaje cuyos sprites se ven.</summary>
	public string AppliedCharacterId { get; private set; } = "";
	public bool UsingFallback { get; private set; }

	private AnimatedSprite3D _sprite;
	private CollisionShape3D _collision;
	private ShaderMaterial _material;
	private SaveService _saveService;

	public override void _Ready()
	{
		_sprite = GetNodeOrNull<AnimatedSprite3D>(SpritePath ?? new NodePath());
		_collision = GetNodeOrNull<CollisionShape3D>(CollisionPath ?? new NodePath());
		if (_sprite == null)
		{
			GD.PushError($"{GetPath()}: CharacterVisual3D necesita un AnimatedSprite3D en SpritePath.");
			return;
		}
		string id = CharacterId;
		if (UseSavedPlayerCharacter)
		{
			_saveService = GetNodeOrNull<SaveService>(SaveServicePath);
			string saved = _saveService?.GetPlayerCharacter() ?? "";
			if (!string.IsNullOrEmpty(saved))
				id = saved;
			else
				GD.PushWarning($"{GetPath()}: no hay partida cargada; se muestra «{CharacterId}».");
			if (_saveService != null)
				_saveService.PlayerCharacterChanged += OnSavedPlayerCharacterChanged;
		}
		SetCharacter(id);
	}

	public override void _ExitTree()
	{
		if (_saveService != null && IsInstanceValid(_saveService))
			_saveService.PlayerCharacterChanged -= OnSavedPlayerCharacterChanged;
		_saveService = null;
	}

	private void OnSavedPlayerCharacterChanged(string characterId) => SetCharacter(characterId);

	/// <summary>Aplica el aspecto de <paramref name="characterId"/>. Devuelve false si el catálogo no se pudo usar.</summary>
	public bool SetCharacter(string characterId)
	{
		if (_sprite == null)
			return false;
		ResolvedCharacter resolved;
		try
		{
			resolved = CharacterLibrary.Resolve(characterId);
		}
		catch (Exception e) when (e is CharacterCatalogException or InvalidOperationException)
		{
			GD.PushError($"{GetPath()}: {e.Message}");
			return false;
		}
		RequestedCharacterId = resolved.RequestedId;
		AppliedCharacterId = resolved.AppliedId;
		UsingFallback = resolved.UsedFallback;
		CharacterDefinition def = resolved.Definition;

		StringName animation = _sprite.Animation;
		_sprite.SpriteFrames = resolved.Frames;
		_sprite.PixelSize = (float)def.PixelSize;
		_sprite.Play(resolved.Frames.HasAnimation(animation) ? animation : (StringName)"idle_down");
		ApplyMaterial(resolved.Texture);
		ApplySpriteOffset(new Vector3(0.0f, (float)def.SpriteOffsetY, 0.0f));
		ApplyCollision(def.Collision);
		EmitSignal(SignalName.CharacterApplied, RequestedCharacterId, AppliedCharacterId, UsingFallback);
		return true;
	}

	private void ApplyMaterial(Texture2D texture)
	{
		if (_material == null)
		{
			// Copia propia: varios personajes pueden compartir el material de la escena.
			_material = _sprite.MaterialOverride is ShaderMaterial template
				? (ShaderMaterial)template.Duplicate()
				: new ShaderMaterial { Shader = ResourceLoader.Load<Shader>(SpriteShaderPath) };
			_sprite.MaterialOverride = _material;
		}
		_material.SetShaderParameter(SpriteTextureParameter, texture);
	}

	private void ApplySpriteOffset(Vector3 offset)
	{
		// El jugador saca el sprite del árbol de transformaciones (top_level) en su _Ready y lo coloca a mano.
		if (GetParent() is OverworldPlayer3D player && player.IsNodeReady())
			player.SpriteOffset = offset;
		else
			_sprite.Position = offset;
	}

	private void ApplyCollision(CollisionCapsule capsule)
	{
		if (_collision == null)
			return;
		_collision.Shape = new CapsuleShape3D { Radius = (float)capsule.Radius, Height = (float)capsule.Height };
		_collision.Position = new Vector3(0.0f, (float)(capsule.Height / 2.0), 0.0f);
	}
}
