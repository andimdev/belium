using System.Collections.Generic;
using Belium.World.Environment;
using Godot;

namespace Belium.Pokemon.Appearance;

/// <summary>
/// Le dice a <c>pokemon_layered.gdshader</c> cuánta luz ambiente hay donde está el Pokémon (<c>scene_ambient</c>), para que
/// el cielo no le lave el color, y el ajuste de su especie al PNG de HOME (<c>color_fit.json</c>, lo calcula
/// <c>Tools/Pokemon/fit_pokemon_color.py</c>). Ver Docs/pokemon_3d.md, «Color fiel al PNG». Lo crean solos <see cref="PokemonView3D"/> y
/// <see cref="Pokemon3D"/>; vale para el mapa, el submenú o el combate porque mira el entorno de su propio mundo.
/// </summary>
public partial class PokemonColorFit : Node
{
	private static readonly StringName Parameter = "scene_ambient";
	private static readonly StringName[] FitParameters = { "fit_1", "fit_2", "fit_3" };
	private const string FitPath = "res://Resources/Pokemon/3D/color_fit.json";
	/// <summary>Croma extra donde el entorno usa ACES (el mapa), para verse como en el submenú.</summary>
	private const float AcesChroma = 1.08f;
	private const float SmoothSeconds = 1.0f;
	private static Godot.Collections.Dictionary _fits;

	private readonly List<MeshInstance3D> _meshes = new();
	private Node3D _owner;
	private Vector3 _shown;

	/// <summary>Luz ambiente que está usando el shader (pruebas).</summary>
	public Vector3 SceneAmbient => _shown;

	/// <summary>Veces que se ha leído el cielo de la GPU en este entorno (pruebas; cada una para el fotograma).</summary>
	public int SkyReads => AmbientLightProbe.For(_owner)?.MeasureCount ?? 0;

	/// <summary>Lo que más ha tardado en saber la luz ambiente desde la última vez que se preguntó, en ms (pruebas).</summary>
	public double TakeSlowestMs()
	{
		AmbientLightProbe probe = AmbientLightProbe.For(_owner);
		double slowest = probe?.SlowestMs ?? 0.0;
		probe?.ResetSlowest();
		return slowest;
	}

	/// <summary>Lo pone como hijo de <paramref name="owner"/> para las mallas de <paramref name="model"/>.</summary>
	public static PokemonColorFit Attach(Node3D owner, Node model)
	{
		if (Engine.IsEditorHint())
			return null;
		var fit = new PokemonColorFit { Name = "ColorFit", _owner = owner };
		foreach (Node node in model.FindChildren("*", nameof(MeshInstance3D), true, false))
			fit._meshes.Add((MeshInstance3D)node);
		owner.AddChild(fit, false, InternalMode.Back);	// interno: no cuenta entre los hijos del Pokémon
		return fit;
	}

	public override void _Ready() => Refresh(0);

	/// <summary>
	/// Ajuste de la especie: <paramref name="modelId"/> es el nombre del glb (<c>pm0006</c>, <c>pm0003_51</c>). Sin entrada en
	/// <c>color_fit.json</c> se usa el realce general del shader.
	/// </summary>
	public void SetVariant(string modelId, bool shiny)
	{
		_fits ??= PokemonDataFile.Load(FitPath);
		string key = shiny ? modelId + "_shiny" : modelId;
		Godot.Collections.Array tones = _fits.TryGetValue(key, out Variant found) && found.VariantType == Variant.Type.Array
			? found.AsGodotArray() : new Godot.Collections.Array();
		for (int i = 0; i < FitParameters.Length; i++)
		{
			Vector4 fit = Vector4.Zero;
			if (i < tones.Count)
			{
				var tone = tones[i].AsGodotDictionary();
				fit = new Vector4(Mathf.DegToRad(tone["hue"].AsSingle()), Mathf.DegToRad(tone["turn"].AsSingle()),
					tone["chroma"].AsSingle(), tone["light"].AsSingle());
			}
			foreach (MeshInstance3D mesh in _meshes)
				if (IsInstanceValid(mesh))
					mesh.SetInstanceShaderParameter(FitParameters[i], fit);
		}
	}

	public override void _Process(double delta) => Refresh(delta);

	private void Refresh(double delta)
	{
		AmbientLightProbe probe = AmbientLightProbe.For(_owner);
		if (probe == null)
			return;
		probe.Update(GetTree());
		Vector3 target = probe.Ambient;
		if (target == _shown)
			return;
		// La primera medida entra de golpe; las siguientes, poco a poco.
		bool snap = _shown == Vector3.Zero || _shown.DistanceTo(target) < 0.002f;
		_shown = snap ? target : _shown.Lerp(target, 1f - Mathf.Exp(-(float)delta / SmoothSeconds));
		foreach (MeshInstance3D mesh in _meshes)
			if (IsInstanceValid(mesh))
				mesh.SetInstanceShaderParameter(Parameter, new Vector4(_shown.X, _shown.Y, _shown.Z, probe.UsesAces ? AcesChroma : 1f));
	}
}
