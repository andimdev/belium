using System.Collections.Generic;
using Godot;

namespace Belium.Pokemon.Appearance;

/// <summary>
/// Acompaña a las llamas de un Pokémon: humo ligero, pavesas y una luz tenue. Lleva el crepitar: cada chasquido, a
/// intervalos irregulares, aviva a la vez la llama (<c>crackle</c> de <c>pokemon_fire.gdshader</c>), suelta pavesas y sube la luz.
/// <para>
/// No hay que configurarlo por especie: <see cref="Attach"/> busca las mallas cuyo material usa ese shader y crea un
/// efecto por cada una (la cola de Charmander, cada llama de una crin…). Sin fuego no crea nada. Lo llaman
/// <see cref="PokemonView3D"/> y <see cref="Pokemon3D"/> al tener el modelo.
/// </para>
/// Es hermano del modelo y no hijo: así el reflejo en el agua, la salida de la Poké Ball y las medidas del cuerpo, que
/// recorren las mallas del modelo, no lo ven.
/// </summary>
public partial class PokemonFlame3D : Node3D
{
	private const string FireShader = "res://Shaders/Pokemon/pokemon_fire.gdshader";
	private const string ParticlesShader = "res://Shaders/Pokemon/pokemon_fire_particles.gdshader";
	private const string SmokeShader = "res://Shaders/Pokemon/pokemon_fire_smoke.gdshader";
	private const string EmberShader = "res://Shaders/Pokemon/pokemon_fire_ember.gdshader";

	private const int MaxAnchors = 8;	// igual que en pokemon_fire_particles.gdshader
	private const float TipV = 0.35f;	// V de la UV por debajo de la cual un vértice es de la punta
	private static readonly StringName AnchorsParam = "anchors";
	private static readonly StringName CrackleParam = "crackle";
	private const float TeleportDistance = 2f;	// salto (m) en un fotograma que cuenta como teletransporte
	private const float LightEnergy = 0.14f;
	private const float SmokeOpacity = 0.3f;	// la de pokemon_fire_smoke.gdshader
	private const float CoolEmberEnergy = 1.6f;	// la de una llama roja es 4
	private const float MinHeight = 0.02f;
	private const float MaxHeight = 0.8f;	// una crin entera no debe echar humo como una hoguera

	/// <summary>Punto de la malla que sigue a su hueso.</summary>
	private readonly record struct Anchor(int Bone, Vector3 Local);

	private MeshInstance3D _flame;
	private Skeleton3D _skeleton;
	private readonly List<Anchor> _anchors = new();
	private readonly Vector3[] _points = new Vector3[MaxAnchors];
	private float _meshHeight = 0.2f;
	private float _height = -1f;
	private float _seed;
	private float _time;
	private float _untilPop = 0.4f;
	private float _emberTime;
	private bool _wasActive;

	/// <summary>Chasquido en curso, de 1 a 0.</summary>
	public float Crackle { get; private set; }
	private float _glow;	// Crackle suavizado, para la luz
	/// <summary>Chasquidos desde que existe (pruebas).</summary>
	public int PopCount { get; private set; }
	/// <summary>Echa humo ahora: la llama se ve y el Pokémon no está saliendo de su Poké Ball ni volviendo.</summary>
	public bool IsBurning => _wasActive;

	/// <summary>
	/// Peso de la luz tenue de la llama (0-1). <see cref="PokemonLight3D"/> la apaga mientras alumbra ella.
	/// </summary>
	public float GlowWeight { get; set; } = 1f;

	private GpuParticles3D _smoke;
	private GpuParticles3D _embers;
	private ShaderMaterial _smokeMove;
	private ShaderMaterial _embersMove;
	private OmniLight3D _light;

	/// <summary>Crea el efecto de cada llama de <paramref name="model"/> como hijo de <paramref name="owner"/>.</summary>
	public static List<PokemonFlame3D> Attach(Node3D owner, Node3D model)
	{
		var created = new List<PokemonFlame3D>();
		if (Engine.IsEditorHint())
			return created;
		foreach (Node node in model.FindChildren("*", "MeshInstance3D", true, false))
		{
			if (node is not MeshInstance3D mesh)
				continue;
			for (int s = 0; s < mesh.Mesh.GetSurfaceCount(); s++)
			{
				if (mesh.GetActiveMaterial(s) is not ShaderMaterial { Shader: { } shader } material || shader.ResourcePath != FireShader)
					continue;
				var effect = new PokemonFlame3D { Name = $"Fire{created.Count}", TopLevel = true };
				if (!effect.Setup(mesh, s, material))
				{
					effect.Free();
					continue;
				}
				owner.AddChild(effect);
				created.Add(effect);
			}
		}
		return created;
	}

	private bool Setup(MeshInstance3D mesh, int surface, ShaderMaterial fire)
	{
		_flame = mesh;
		_skeleton = mesh.GetNodeOrNull<Skeleton3D>(mesh.Skeleton);
		var arrays = mesh.Mesh.SurfaceGetArrays(surface);
		Vector3[] vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
		if (vertices.Length == 0)
			return false;
		Vector2[] uvs = arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
		int[] bones = arrays[(int)Mesh.ArrayType.Bones].AsInt32Array();
		float[] weights = arrays[(int)Mesh.ArrayType.Weights].AsFloat32Array();

		float uvRow = NormalizeUvRow(uvs);
		var box = new Aabb(vertices[0], Vector3.Zero);
		foreach (Vector3 v in vertices)
			box = box.Expand(v);
		_meshHeight = Mathf.Max(box.Size.Y, 0.001f);

		foreach (int i in PickSpread(TipVertices(vertices, uvs, box), vertices))
			_anchors.Add(MakeAnchor(i, vertices, bones, weights));

		_seed = GD.Randf() * 200f;
		mesh.SetInstanceShaderParameter("flame_size", _meshHeight);
		mesh.SetInstanceShaderParameter("flame_seed", _seed);
		mesh.SetInstanceShaderParameter("flame_uv_row", uvRow);

		Color inner = ReadColor(fire, "inner_color", new Color(1f, 0.48f, 0.23f));
		Color outer = ReadColor(fire, "outer_color", new Color(1f, 0.13f, 0.05f));
		CreateSmoke(outer, ReadFloat(fire, "smoke_amount", 1f));
		CreateEmbers(inner, outer);
		_light = new OmniLight3D
		{
			Name = "Glow",
			LightColor = inner,
			ShadowEnabled = false,
			LightSpecular = 0.2f,
			LightVolumetricFogEnergy = 0f,
			OmniAttenuation = 1.4f,
			DistanceFadeEnabled = true,
			DistanceFadeBegin = 25f,
			DistanceFadeLength = 8f,
		};
		AddChild(_light);
		return true;
	}

	/// <summary>
	/// Deja V entre 0 y 1 y devuelve la fila que restó. pm0006 trae la llama en V de -2 a -1; sin esto el shader la separa
	/// de la cola y el humo sale de otro sitio.
	/// </summary>
	private static float NormalizeUvRow(Vector2[] uvs)
	{
		if (uvs.Length == 0)
			return 0f;
		float min = float.MaxValue;
		foreach (Vector2 uv in uvs)
			min = Mathf.Min(min, uv.Y);
		float row = Mathf.Floor(min + 0.01f);	// margen: algunas mallas empiezan en -0,000001
		for (int i = 0; i < uvs.Length; i++)
			uvs[i].Y -= row;
		return row;
	}

	/// <summary>Vértices de la punta de la llama; si la UV no lo dice, la parte más alta.</summary>
	private static List<int> TipVertices(Vector3[] vertices, Vector2[] uvs, Aabb box)
	{
		var tip = new List<int>();
		for (int i = 0; i < uvs.Length; i++)
			if (uvs[i].Y < TipV)
				tip.Add(i);
		if (tip.Count > 0)
			return tip;
		float top = box.Position.Y + box.Size.Y * 0.7f;
		for (int i = 0; i < vertices.Length; i++)
			if (vertices[i].Y >= top)
				tip.Add(i);
		return tip;
	}

	/// <summary>Hasta <see cref="MaxAnchors"/> vértices lo más separados posible (una crin tiene muchas puntas).</summary>
	private static List<int> PickSpread(List<int> candidates, Vector3[] vertices)
	{
		var picked = new List<int> { candidates[0] };
		while (picked.Count < Mathf.Min(MaxAnchors, candidates.Count))
		{
			int best = candidates[0];
			float bestDistance = -1f;
			foreach (int c in candidates)
			{
				float nearest = float.MaxValue;
				foreach (int p in picked)
					nearest = Mathf.Min(nearest, vertices[c].DistanceSquaredTo(vertices[p]));
				if (nearest > bestDistance)
				{
					bestDistance = nearest;
					best = c;
				}
			}
			if (bestDistance <= 1e-8f)
				break;
			picked.Add(best);
		}
		return picked;
	}

	private Anchor MakeAnchor(int vertex, Vector3[] vertices, int[] bones, float[] weights)
	{
		Skin skin = _flame.Skin;
		if (_skeleton == null || skin == null || bones.Length == 0)
			return new Anchor(-1, vertices[vertex]);
		int per = bones.Length / vertices.Length;
		int slot = vertex * per;
		for (int k = 1; k < per; k++)
			if (weights[vertex * per + k] > weights[slot])
				slot = vertex * per + k;
		int bind = bones[slot];
		int bone = skin.GetBindBone(bind);
		if (bone < 0)
			bone = _skeleton.FindBone(skin.GetBindName(bind));
		return new Anchor(bone, bone < 0 ? vertices[vertex] : skin.GetBindPose(bind) * vertices[vertex]);
	}

	private static Color ReadColor(ShaderMaterial material, string name, Color fallback)
	{
		Variant value = material.GetShaderParameter(name);
		return value.VariantType == Variant.Type.Color ? value.AsColor() : fallback;
	}

	private static float ReadFloat(ShaderMaterial material, string name, float fallback)
	{
		Variant value = material.GetShaderParameter(name);
		return value.VariantType is Variant.Type.Float or Variant.Type.Int ? value.AsSingle() : fallback;
	}

	private void CreateSmoke(Color outer, float amount)
	{
		var draw = new ShaderMaterial { Shader = ResourceLoader.Load<Shader>(SmokeShader) };
		draw.SetShaderParameter("fire_glow", outer);
		if (amount < 1f)
			draw.SetShaderParameter("opacity", SmokeOpacity * amount);
		_smoke = NewParticles("Smoke", 14, 1.7, draw);
		_smokeMove = (ShaderMaterial)_smoke.ProcessMaterial;
	}

	private void CreateEmbers(Color inner, Color outer)
	{
		var draw = new ShaderMaterial { Shader = ResourceLoader.Load<Shader>(EmberShader) };
		draw.SetShaderParameter("hot_color", inner);
		draw.SetShaderParameter("cold_color", outer);
		if (outer.B > outer.R)	// azul: con el brillo de las rojas se verían blancas
			draw.SetShaderParameter("energy", CoolEmberEnergy);
		_embers = NewParticles("Embers", 30, 0.75, draw);
		_embers.Emitting = false;	// solo en los chasquidos
		ShaderMaterial move = _embersMove = (ShaderMaterial)_embers.ProcessMaterial;
		move.SetShaderParameter("spawn_radius", 0.18f);
		move.SetShaderParameter("rise", 2.6f);
		move.SetShaderParameter("side_speed", 1.6f);
		move.SetShaderParameter("size_start", 0.13f);
		move.SetShaderParameter("size_end", 0.05f);
		move.SetShaderParameter("turbulence", 1.4f);
	}

	private GpuParticles3D NewParticles(string name, int amount, double lifetime, ShaderMaterial draw)
	{
		var particles = new GpuParticles3D
		{
			Name = name,
			Amount = amount,
			Lifetime = lifetime,
			Randomness = 0.6f,
			LocalCoords = false,
			ProcessMaterial = new ShaderMaterial { Shader = ResourceLoader.Load<Shader>(ParticlesShader) },
			DrawPass1 = new QuadMesh { Size = Vector2.One, Material = draw },
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		};
		AddChild(particles);
		return particles;
	}

	public override void _Ready()
	{
		ProcessPriority = 105;	// después de la animación y de que el seguidor coloque el modelo
		Follow(0f);
	}

	public override void _Process(double delta) => Follow((float)delta);

	private void Follow(float delta)
	{
		// Ni la forma oculta de un modelo con varias, ni el Pokémon guardado, saliendo o volviendo a su Poké Ball (que le
		// pone un material_overlay y lo encoge) echan humo.
		bool active = IsInstanceValid(_flame) && _flame.IsInsideTree() && _flame.IsVisibleInTree() && _flame.MaterialOverlay == null;
		if (active != _wasActive || _height < 0f)
			_smoke.Visible = _embers.Visible = _light.Visible = active;
		if (!active)
		{
			_wasActive = false;
			return;
		}

		Vector3 center = Vector3.Zero;
		for (int i = 0; i < _anchors.Count; i++)
		{
			Anchor anchor = _anchors[i];
			_points[i] = anchor.Bone >= 0
				? _skeleton.GlobalTransform * (_skeleton.GetBoneGlobalPose(anchor.Bone) * anchor.Local)
				: _flame.GlobalTransform * anchor.Local;
			center += _points[i];
		}
		for (int i = _anchors.Count; i < MaxAnchors; i++)
			_points[i] = _points[0];
		center /= _anchors.Count;
		bool jumped = !_wasActive || center.DistanceTo(GlobalPosition) > TeleportDistance;
		GlobalTransform = new Transform3D(Basis.Identity, center);

		float scale = (_skeleton != null ? _skeleton.GlobalBasis : _flame.GlobalBasis).Scale.Y;
		SetHeight(Mathf.Clamp(_meshHeight * scale, MinHeight, MaxHeight));
		_smokeMove.SetShaderParameter(AnchorsParam, _points);
		_embersMove.SetShaderParameter(AnchorsParam, _points);
		if (jumped)
		{
			_smoke.Restart();	// sin restos del sitio anterior
			_embers.Restart();
			_embers.Emitting = false;
			_emberTime = 0f;
		}
		_wasActive = true;
		UpdateCrackle(delta);
	}

	/// <summary>Chasquidos cada 0,15-1,2 s; a veces uno débil, a veces uno fuerte.</summary>
	private void UpdateCrackle(float delta)
	{
		_time += delta;
		_untilPop -= delta;
		if (_untilPop <= 0f)
		{
			_untilPop = 0.15f + 1.05f * GD.Randf() * GD.Randf() + 0.1f * GD.Randf();
			float strength = 0.45f + 0.55f * GD.Randf();
			Crackle = Mathf.Max(Crackle, strength);
			_emberTime = 0.12f * strength;
			PopCount++;
		}
		else
		{
			Crackle *= Mathf.Exp(-delta / 0.11f);
		}
		_emberTime -= delta;
		bool sparks = _emberTime > 0f;
		if (_embers.Emitting != sparks)
			_embers.Emitting = sparks;
		_flame.SetInstanceShaderParameter(CrackleParam, Crackle);

		float t = _time + _seed;
		// La llama crepita, pero lo que alumbra alrededor solo respira, como PokemonLight3D.
		_glow = Mathf.Lerp(_glow, Crackle, 1f - Mathf.Exp(-delta / 0.45f));
		_light.LightEnergy = LightEnergy * (0.95f + 0.02f * Mathf.Sin(t * 1.3f) + 0.08f * _glow) * GlowWeight;
	}

	/// <summary>Ajusta todo al alto de la llama en el mundo (cambia al crecer el Pokémon o con la escala del mapa).</summary>
	private void SetHeight(float height)
	{
		if (_height > 0f && Mathf.Abs(height - _height) < 0.03f * height)
			return;
		_height = height;
		float reach = 1.5f + height * 6f;
		SizeParticles(_smoke, _smokeMove, height, reach);
		SizeParticles(_embers, _embersMove, height, reach);
		_light.OmniRange = 0.5f + height * 5f;
		_light.Position = Vector3.Up * height * 0.2f;
	}

	private void SizeParticles(GpuParticles3D particles, ShaderMaterial move, float height, float reach)
	{
		move.SetShaderParameter("flame_height", height);
		move.SetShaderParameter("anchor_count", _anchors.Count);
		particles.VisibilityAabb = new Aabb(new Vector3(-reach, -reach, -reach), Vector3.One * reach * 2f);
	}
}
