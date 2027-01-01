using System.Collections.Generic;
using Belium.Graphics;
using Godot;

namespace Belium.World.Water;

/// <summary>
/// Reflejo en el agua de un modelo 3D (hoy, el Pokémon seguidor), como el de los sprites
/// (<see cref="WaterReflectionCaster3D"/>, Docs/reflejo_agua.md) pero en la segunda ranura del shader del agua
/// (<c>global_reflect_actor2_*</c>).
/// <para>
/// Un modelo no es una tarjeta plana, así que se fotografía: en un mundo aparte (SubViewport con su propio World3D)
/// hay una copia del modelo con la misma pose, hueso a hueso, y una cámara puesta en el reflejo de la cámara del
/// juego bajo la superficie del agua. Lo que ve esa cámara es exactamente lo que se vería reflejado (el modelo desde
/// abajo). El shader del agua usa esa foto como una tarjeta vertical en el modelo, con las mismas olas que el sprite.
/// </para>
/// <para>
/// La copia se dibuja sin luces (solo luz ambiente blanca = sus colores tal cual): el agua ya ilumina el reflejo
/// con el sol, la luna y los faroles, igual que con Cynthia. Lejos del agua no se dibuja nada (la SubViewport se
/// apaga), así que no cuesta nada fuera del estanque.
/// </para>
/// Uso: hijo de cualquier nodo; <see cref="Source"/> = el nodo bajo el que está el modelo (p. ej. PokemonView3D).
/// Se usa como modelo el primer hijo de <see cref="Source"/> instanciado desde una escena (<c>scene_file_path</c>).
/// </summary>
[GlobalClass]
public partial class WaterReflectionModel3D : Node
{
	private static readonly StringName BaseParam = "global_reflect_actor2_base";
	private static readonly StringName QuadParam = "global_reflect_actor2_quad";
	private static readonly StringName TextureParam = "global_reflect_actor2_texture";

	/// <summary>Nodo bajo el que está el modelo (se puede asignar desde código).</summary>
	public Node3D Source { get; set; }
	/// <summary>Distancia horizontal (m) al agua a la que el reflejo ya está completo.</summary>
	[Export(PropertyHint.Range, "0.0,20.0,0.1,suffix:m")] public float NearDistance { get; set; } = 2.5f;
	/// <summary>Metros más allá de <see cref="NearDistance"/> en que el reflejo se apaga del todo.</summary>
	[Export(PropertyHint.Range, "0.1,20.0,0.1,suffix:m")] public float FadeDistance { get; set; } = 1.5f;
	[Export(PropertyHint.Range, "0.0,20.0,0.1,suffix:m")] public float MaxHeightAboveWater { get; set; } = 3.0f;
	[Export(PropertyHint.Range, "0.0,1.0,0.01")] public float Strength { get; set; } = 1.0f;
	/// <summary>Margen alrededor de los huesos (m): el grosor del cuerpo.</summary>
	[Export(PropertyHint.Range, "0.0,1.0,0.01,suffix:m")] public float Padding { get; set; } = 0.25f;

	/// <summary>Intensidad publicada en el último fotograma (0..1).</summary>
	public float CurrentStrength { get; private set; }
	/// <summary>Hay copia del modelo lista (pruebas).</summary>
	public bool HasMirrorModel => _clone != null;

	private SubViewport _viewport;
	private Camera3D _camera;
	private Node3D _clone;
	private Node3D _cloneOf;
	private readonly List<(Skeleton3D From, Skeleton3D To)> _skeletons = new();
	private readonly List<(Node3D From, Node3D To)> _nodes = new();
	private bool _published;
	private bool _live;

	public override void _Ready()
	{
		// Después de la cámara y del Pokémon (que se colocan en su _Process).
		ProcessPriority = 110;
		_viewport = new SubViewport
		{
			Name = "MirrorView",
			OwnWorld3D = true,
			TransparentBg = true,
			Msaa3D = Viewport.Msaa.Disabled,
			RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
			PositionalShadowAtlasSize = 0,
		};
		AddChild(_viewport);
		var env = new Godot.Environment
		{
			BackgroundMode = Godot.Environment.BGMode.ClearColor,
			AmbientLightSource = Godot.Environment.AmbientSource.Color,
			AmbientLightColor = Colors.White,
			AmbientLightEnergy = 1.0f,
			ReflectedLightSource = Godot.Environment.ReflectionSource.Disabled,
			TonemapMode = Godot.Environment.ToneMapper.Linear,
		};
		_viewport.AddChild(new WorldEnvironment { Environment = env });
		_camera = new Camera3D
		{
			Name = "MirrorCamera",
			Projection = Camera3D.ProjectionType.Frustum,
			KeepAspect = Camera3D.KeepAspectEnum.Height,
			Near = 0.05f,
			Far = 400f,
			Current = true,
		};
		_viewport.AddChild(_camera);
	}

	public override void _ExitTree() => Release();

	public override void _Process(double delta)
	{
		CurrentStrength = 0f;
		Node3D model = FindModel();
		// Lado de la foto en píxeles (cuadrada), según la calidad elegida en Opciones; 0 = sin reflejo.
		int pixels = GraphicsQuality.Current.PokemonReflectionSize;
		if (model == null || !model.IsVisibleInTree() || Strength <= 0f || pixels <= 0)
		{
			Release();
			return;
		}
		Camera3D gameCamera = GetViewport()?.GetCamera3D();
		Vector3 feet = Source.GlobalPosition;
		CurrentStrength = Strength * NearWaterFactor(feet, out float waterY);
		if (CurrentStrength <= 0.001f || gameCamera == null)
		{
			Release();
			return;
		}
		if (model != _cloneOf)
			BuildClone(model);
		if (_clone == null)
		{
			Release();
			return;
		}
		SyncClone(model);
		if (!PlaceCamera(gameCamera, waterY, out Vector3 cardBase, out float card))
		{
			Release();
			return;
		}
		if (!_published)
		{
			RenderingServer.GlobalShaderParameterSet(TextureParam, _viewport.GetTexture().GetRid());
			_published = true;
		}
		if (_viewport.Size.X != pixels)
			_viewport.Size = new Vector2I(pixels, pixels);
		_viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
		RenderingServer.GlobalShaderParameterSet(QuadParam, new Vector4(card, card, 0f, 0f));
		RenderingServer.GlobalShaderParameterSet(BaseParam, new Vector4(cardBase.X, cardBase.Y, cardBase.Z, CurrentStrength));
		_live = true;
	}

	private void Release()
	{
		CurrentStrength = 0f;
		if (!_live)
			return;
		_live = false;
		if (_viewport != null)
			_viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
		RenderingServer.GlobalShaderParameterSet(BaseParam, Vector4.Zero);
	}

	private Node3D FindModel()
	{
		if (Source == null || !IsInstanceValid(Source))
			return null;
		foreach (Node child in Source.GetChildren())
		{
			if (child is Node3D n && !string.IsNullOrEmpty(n.SceneFilePath))
				return n;
		}
		return null;
	}

	// ---------------------------------------------------------------- copia del modelo

	private void BuildClone(Node3D model)
	{
		if (_clone != null)
		{
			_clone.QueueFree();
			_clone = null;
		}
		_skeletons.Clear();
		_nodes.Clear();
		_cloneOf = model;
		if (ResourceLoader.Load(model.SceneFilePath) is not PackedScene scene || scene.Instantiate() is not Node3D clone)
			return;
		// La pose la copia este nodo: fuera los AnimationPlayer de la copia.
		foreach (Node n in clone.FindChildren("*", "AnimationPlayer", true, false))
			n.Free();
		foreach (Node n in clone.FindChildren("*", "GeometryInstance3D", true, false))
		{
			if (n is GeometryInstance3D g)
				g.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
		}
		_viewport.AddChild(clone);
		_clone = clone;
		Pair(model, clone);
	}

	/// <summary>Empareja nodos por su ruta relativa (misma escena: mismos nombres).</summary>
	private void Pair(Node3D model, Node3D clone)
	{
		foreach (Node n in model.FindChildren("*", "Node3D", true, false))
		{
			if (n is not Node3D from)
				continue;
			if (clone.GetNodeOrNull(model.GetPathTo(from)) is not Node3D to)
				continue;
			if (from is Skeleton3D sf && to is Skeleton3D st && sf.GetBoneCount() == st.GetBoneCount())
				_skeletons.Add((sf, st));
			_nodes.Add((from, to));
		}
	}

	private void SyncClone(Node3D model)
	{
		_clone.GlobalTransform = model.GlobalTransform;
		foreach ((Node3D from, Node3D to) in _nodes)
		{
			if (to.Visible != from.Visible)
				to.Visible = from.Visible;
			// Materiales puestos en ejecución sobre el modelo (p. ej. la paleta shiny de PokemonView3D).
			if (from is MeshInstance3D mf && to is MeshInstance3D mt)
			{
				int n = Mathf.Min(mf.GetSurfaceOverrideMaterialCount(), mt.GetSurfaceOverrideMaterialCount());
				for (int i = 0; i < n; i++)
				{
					Material m = mf.GetSurfaceOverrideMaterial(i);
					if (mt.GetSurfaceOverrideMaterial(i) != m)
						mt.SetSurfaceOverrideMaterial(i, m);
				}
			}
		}
		foreach ((Skeleton3D from, Skeleton3D to) in _skeletons)
		{
			if (!from.IsVisibleInTree())
				continue;
			int count = from.GetBoneCount();
			for (int i = 0; i < count; i++)
			{
				to.SetBonePosePosition(i, from.GetBonePosePosition(i));
				to.SetBonePoseRotation(i, from.GetBonePoseRotation(i));
				to.SetBonePoseScale(i, from.GetBonePoseScale(i));
			}
		}
	}

	// ---------------------------------------------------------------- cámara del reflejo

	/// <summary>
	/// Cámara en el reflejo de la del juego (bajo el agua), con la misma orientación horizontal que el plano de las
	/// tarjetas del shader, y un encuadre desplazado (frustum) que abarca el modelo. Devuelve la tarjeta que le
	/// corresponde en el plano del modelo: su centro inferior y su lado (cuadrada).
	/// </summary>
	private bool PlaceCamera(Camera3D game, float waterY, out Vector3 cardBase, out float card)
	{
		cardBase = Vector3.Zero;
		card = 0f;
		Vector3 c = game.GlobalPosition;
		var mirror = new Vector3(c.X, 2f * waterY - c.Y, c.Z);
		Vector3 side = Vector3.Up.Cross(game.GlobalBasis.Z);
		if (side.LengthSquared() < 1e-6f)
			side = game.GlobalBasis.X;
		side = side.Normalized();
		Vector3 back = side.Cross(Vector3.Up).Normalized();
		Vector3 forward = -back;

		float depth = (Source.GlobalPosition - mirror).Dot(forward);
		if (depth < 0.3f)
			return false;

		// Encuadre: caja de los huesos en el mundo, crecida por el margen (el grosor del cuerpo) y siempre hasta el
		// suelo, proyectada por sus 8 esquinas desde la cámara del reflejo. Proyectar solo los huesos recortaba la
		// malla que sobresale hacia la cámara (la espiral de Milotic tocaba el borde de la foto).
		var box = new Aabb(Source.GlobalPosition, Vector3.Zero);
		foreach ((Skeleton3D from, Skeleton3D _) in _skeletons)
		{
			if (!from.IsVisibleInTree())
				continue;
			Transform3D xf = from.GlobalTransform;
			for (int i = 0; i < from.GetBoneCount(); i++)
				box = box.Expand(xf * from.GetBoneGlobalPose(i).Origin);
		}
		float pad = Padding * Mathf.Max(_clone.GlobalTransform.Basis.Scale.X, 0.1f) + 0.1f;
		box = box.Grow(pad);
		float ground = Source.GlobalPosition.Y - 0.05f;
		if (box.Position.Y > ground)
		{
			box.Size = new Vector3(box.Size.X, box.End.Y - ground, box.Size.Z);
			box.Position = new Vector3(box.Position.X, ground, box.Position.Z);
		}
		float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
		for (int i = 0; i < 8; i++)
		{
			Vector3 rel = box.GetEndpoint(i) - mirror;
			float z = Mathf.Max(rel.Dot(forward), 0.1f);
			float x = rel.Dot(side) / z * depth;
			float y = rel.Y / z * depth;
			minX = Mathf.Min(minX, x); maxX = Mathf.Max(maxX, x);
			minY = Mathf.Min(minY, y); maxY = Mathf.Max(maxY, y);
		}
		card = Mathf.Max(maxX - minX, maxY - minY);
		float cx = (minX + maxX) * 0.5f;
		float cy = (minY + maxY) * 0.5f;

		_camera.GlobalTransform = new Transform3D(new Basis(side, Vector3.Up, back), mirror);
		float near = _camera.Near;
		_camera.Size = card * near / depth;
		_camera.FrustumOffset = new Vector2(cx, cy) * (near / depth);
		cardBase = mirror + forward * depth + side * cx + Vector3.Up * (cy - card * 0.5f);
		return true;
	}

	// ---------------------------------------------------------------- agua cercana

	/// <summary>1 cerca de un agua que refleja (grupo reflective_water), 0 lejos; y la altura de su superficie.</summary>
	private float NearWaterFactor(Vector3 feet, out float waterY)
	{
		float best = 0f;
		waterY = feet.Y;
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
			if (f > best)
			{
				best = f;
				waterY = SurfaceHeight(water, box);
			}
		}
		return best;
	}

	/// <summary>Altura de la superficie en reposo: el origen del agua si es un plano, si no el techo de su caja.</summary>
	private static float SurfaceHeight(VisualInstance3D water, Aabb worldBox)
	{
		Aabb local = water.GetAabb();
		return local.Size.Y < 0.05f ? worldBox.GetCenter().Y : worldBox.End.Y;
	}
}
