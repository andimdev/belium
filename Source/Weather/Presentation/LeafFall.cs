using System;
using System.Collections.Generic;
using Godot;

namespace Belium.Weather.Presentation;

/// <summary>
/// Hojas secas de otoño: nacen en las copas cercanas al jugador, caen planeando con el viento y se quedan un momento en el
/// suelo. C# elige de qué árbol y cuándo; el movimiento lo calcula Shaders/Weather/autumn_leaf.gdshader.
/// </summary>
public sealed class LeafFall
{
	private const string ShaderPath = "res://Shaders/Weather/autumn_leaf.gdshader";
	private const int RenderPriority = 0;
	private const int Slots = 480;
	private const float LongestLife = 9f;
	private const float Radius = 15f;
	private const float RefreshSeconds = 0.5f;
	private const float LeavesPerSecond = 48f;
	private const float ClockWrap = 600f;
	private const float DriftPerWind = 1.5f;

	private static readonly StringName PClock = "clock";
	private static readonly StringName PDrift = "drift";

	private readonly Random _random = new();
	private readonly List<TreeSpot> _near = new();
	private ShaderMaterial _material;
	private MultiMeshInstance3D _node;
	private Vector2 _drift;
	private float _clock = 20f;
	private float _lastSpawn = -100f;
	private float _refresh;
	private float _owed;
	private int _next;

	public void AddTo(Node parent)
	{
		_material = WeatherMeshes.Material(ShaderPath, RenderPriority);
		_node = WeatherMeshes.Instances("AutumnLeaves", Slots, customData: true, _material);
		_node.Multimesh.VisibleInstanceCount = -1;
		_node.Visible = false;
		parent.AddChild(_node);
		Clear();
	}

	/// <param name="trees">Árboles de los que caen hojas, o null si no es otoño.</param>
	public void Update(IReadOnlyList<TreeSpot> trees, in WeatherView view, float delta)
	{
		_clock += delta;
		if (_clock > ClockWrap)
			Clear();
		_drift += new Vector2(view.Wind.X, view.Wind.Z) * (DriftPerWind * delta);
		if (trees != null)
			Spawn(trees, view, delta);
		_node.Visible = _clock - _lastSpawn < LongestLife;
		if (!_node.Visible)
			return;
		_material.SetShaderParameter(PClock, _clock);
		_material.SetShaderParameter(PDrift, _drift);
	}

	private void Spawn(IReadOnlyList<TreeSpot> trees, in WeatherView view, float delta)
	{
		_refresh -= delta;
		if (_refresh <= 0f)
		{
			_refresh = RefreshSeconds;
			_near.Clear();
			Vector3 center = view.Focus + view.Forward * 6f;
			foreach (TreeSpot tree in trees)
				if (new Vector2(tree.Base.X - center.X, tree.Base.Z - center.Z).LengthSquared() < Radius * Radius)
					_near.Add(tree);
		}
		if (_near.Count == 0)
			return;
		float wind = Mathf.Clamp(view.Wind.Length(), 0f, 3f);
		_owed = Math.Min(_owed + LeavesPerSecond * (0.35f + 0.65f * wind) * _near.Count / (_near.Count + 6f) * delta, 12f);
		for (; _owed >= 1f; _owed -= 1f)
			Drop(_near[_random.Next(_near.Count)]);
	}

	private void Drop(TreeSpot tree)
	{
		float angle = _random.NextSingle() * Mathf.Tau;
		float distance = Mathf.Lerp(1.1f, 1.9f, _random.NextSingle()) * tree.Scale;
		float height = Mathf.Lerp(1.6f, 3.2f, _random.NextSingle()) * tree.Scale;
		Vector3 place = tree.Base + new Vector3(Mathf.Cos(angle) * distance, 0f, Mathf.Sin(angle) * distance);
		// La base guarda datos para el shader: desvío acumulado al nacer y altura de la que cae.
		var data = new Basis(new Vector3(_drift.X, _drift.Y, height), Vector3.Up, Vector3.Back);
		_node.Multimesh.SetInstanceTransform(_next, new Transform3D(data, place));
		_node.Multimesh.SetInstanceCustomData(_next, new Color(
			_clock, _random.NextSingle(), Mathf.Lerp(0.22f, 0.36f, _random.NextSingle()), _random.NextSingle()));
		_next = (_next + 1) % Slots;
		_lastSpawn = _clock;
	}

	private void Clear()
	{
		_clock = 20f;
		_lastSpawn = -100f;
		_drift = Vector2.Zero;
		for (int i = 0; i < Slots; i++)
			_node.Multimesh.SetInstanceCustomData(i, new Color(-100f, 0f, 0f));
	}
}
