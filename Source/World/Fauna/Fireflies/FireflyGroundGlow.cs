using System.Collections.Generic;
using Godot;

namespace Belium.World.Fauna.Fireflies;

/// <summary>Decal emisivo bajo cada luciérnaga (solo afecta a las capas indicadas: terreno, camino, agua).</summary>
public sealed class FireflyGroundGlow
{
	private readonly List<Decal> _decals = new();
	private readonly GradientTexture2D _texture = new()
	{
		Width = 64,
		Height = 64,
		Fill = GradientTexture2D.FillEnum.Radial,
		FillFrom = new Vector2(0.5f, 0.5f),
		FillTo = new Vector2(1f, 0.5f),
	};

	public float Energy = 1.1f;
	public float Radius = 1.1f;
	public float Spread = 0.55f;

	public IReadOnlyList<Decal> Decals => _decals;

	/// <summary>La emisión del decal usa el RGB (no el alfa): el color va horneado y se apaga a negro.</summary>
	public void SetColor(Color c)
	{
		var colors = new[] { c, c * 0.55f, c * 0.14f, Colors.Black };
		for (int k = 0; k < colors.Length; k++)
			colors[k].A = 1f;
		_texture.Gradient = new Gradient { Offsets = new[] { 0f, 0.25f, 0.6f, 1f }, Colors = colors };
	}

	public void Create(Node parent, int count, uint layers)
	{
		_decals.Clear();
		for (int i = 0; i < count; i++)
		{
			var d = new Decal
			{
				Name = $"_FireflyGlow{i}",
				TopLevel = true,
				TextureEmission = _texture,
				Modulate = Colors.White,
				AlbedoMix = 0f,
				NormalFade = 0.35f,
				UpperFade = 0.6f,
				LowerFade = 0.6f,
				CullMask = layers,
				DistanceFadeEnabled = true,
				DistanceFadeBegin = 45f,
				DistanceFadeLength = 15f,
				SortingOffset = 1f,
				Visible = false,
			};
			parent.AddChild(d, false, Node.InternalMode.Front);
			_decals.Add(d);
		}
	}

	public void Clear() => _decals.Clear();

	public void SetVisible(bool on)
	{
		foreach (var d in _decals)
			d.Visible = on;
	}

	public void Update(int i, Vector3 p, float ground, float brightness)
	{
		if (i >= _decals.Count)
			return;
		var d = _decals[i];
		float h = Mathf.Max(p.Y - ground, 0f);
		float r = Radius + h * Spread;
		// Más cerca del suelo = más intenso; la luz se reparte al subir.
		float e = Energy * brightness * (1f / (1f + h * 0.6f));
		if (e < 0.004f)
		{
			if (d.Visible)
				d.Visible = false;
			return;
		}
		if (!d.Visible)
			d.Visible = true;
		d.Size = new Vector3(r * 2f, 3f, r * 2f);
		d.GlobalPosition = new Vector3(p.X, ground + 0.4f, p.Z);
		d.EmissionEnergy = e;
	}

	public void Hide(int i)
	{
		if (i < _decals.Count && _decals[i].Visible)
			_decals[i].Visible = false;
	}
}
