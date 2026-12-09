using System;
using System.Collections.Generic;
using Godot;

namespace Belium.World.Fauna.Fireflies;

/// <summary>
/// OmniLight3D sin sombra para las luciérnagas más cercanas al jugador. Cada 0.3 s se reasignan las ranuras;
/// una luz que pierde su luciérnaga se apaga con fundido antes de reutilizarse.
/// </summary>
public sealed class FireflyLightPool
{
	private readonly List<OmniLight3D> _lights = new();
	private int[] _slotIdx = Array.Empty<int>(); // >=0 luciérnaga; -1 libre; <=-2 apagándose (-(idx+2))
	private float[] _slotFade = Array.Empty<float>();
	private float _timer;
	private (float Dist, int Index)[] _candidates = Array.Empty<(float, int)>();
	private readonly HashSet<int> _keep = new();
	private readonly HashSet<int> _used = new();

	public float Energy = 0.9f;
	public float Range = 3.2f;

	public IReadOnlyList<OmniLight3D> Lights => _lights;

	public void Create(Node parent, int count, Color color)
	{
		_lights.Clear();
		_slotIdx = new int[count];
		_slotFade = new float[count];
		for (int s = 0; s < count; s++)
		{
			var l = new OmniLight3D
			{
				Name = $"_FireflyLight{s}",
				TopLevel = true,
				LightColor = color,
				LightEnergy = 0f,
				LightSpecular = 0.15f,
				OmniRange = Range,
				OmniAttenuation = 1.6f,
				ShadowEnabled = false,
				DistanceFadeEnabled = true,
				DistanceFadeBegin = 30f,
				DistanceFadeLength = 10f,
				Visible = false,
			};
			parent.AddChild(l, false, Node.InternalMode.Front);
			_lights.Add(l);
			_slotIdx[s] = -1;
			_slotFade[s] = 0f;
		}
	}

	public void Clear() => _lights.Clear();

	public void SetColor(Color c)
	{
		foreach (var l in _lights)
			l.LightColor = c;
	}

	public void SetVisible(bool on)
	{
		foreach (var l in _lights)
			l.Visible = on;
	}

	public void Update(float delta, Vector3 center, FireflySwarm.Firefly[] flies)
	{
		if (_lights.Count == 0)
			return;
		int n = flies.Length;
		_timer -= delta;
		if (_timer <= 0f)
		{
			_timer = 0.3f;
			Reassign(center, flies);
		}

		for (int s = 0; s < _lights.Count; s++)
		{
			var l = _lights[s];
			int idx = _slotIdx[s];
			float target = idx >= 0 ? 1f : 0f;
			_slotFade[s] = Mathf.MoveToward(_slotFade[s], target, delta * 2.5f);
			int fi = idx >= 0 ? idx : (idx <= -2 ? -idx - 2 : -1);
			if (idx <= -2 && _slotFade[s] <= 0f)
			{
				_slotIdx[s] = -1;
				fi = -1;
			}
			if (fi < 0 || fi >= n || _slotFade[s] <= 0f)
			{
				if (l.Visible)
					l.Visible = false;
				continue;
			}
			if (!l.Visible)
				l.Visible = true;
			l.GlobalPosition = flies[fi].Pos;
			l.OmniRange = Range;
			l.LightEnergy = Energy * flies[fi].Brightness * _slotFade[s];
		}
	}

	private void Reassign(Vector3 center, FireflySwarm.Firefly[] flies)
	{
		if (_candidates.Length < flies.Length)
			_candidates = new (float, int)[flies.Length];
		int count = 0;
		for (int i = 0; i < flies.Length; i++)
			if (flies[i].Presence > 0.2f)
				_candidates[count++] = ((flies[i].Pos - center).LengthSquared(), i);
		Array.Sort(_candidates, 0, count, Comparer<(float Dist, int Index)>.Create((a, b) => a.Dist.CompareTo(b.Dist)));

		_keep.Clear();
		int limit = Math.Min(count, _lights.Count + 2);
		for (int k = 0; k < limit; k++)
			_keep.Add(_candidates[k].Index);

		_used.Clear();
		for (int s = 0; s < _lights.Count; s++)
		{
			int idx = _slotIdx[s];
			if (idx >= 0 && !_keep.Contains(idx))
				_slotIdx[s] = -(idx + 2); // marcado para apagarse
			else if (idx >= 0)
				_used.Add(idx);
		}
		int pick = Math.Min(count, _lights.Count);
		for (int s = 0; s < _lights.Count; s++)
		{
			if (_slotIdx[s] != -1)
				continue;
			for (int k = 0; k < pick; k++)
			{
				int ci = _candidates[k].Index;
				if (_used.Add(ci))
				{
					_slotIdx[s] = ci;
					break;
				}
			}
		}
	}
}
