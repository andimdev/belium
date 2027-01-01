using System.Collections.Generic;
using Belium.Graphics;
using Belium.Weather.State;
using Godot;

namespace Belium.Weather.Presentation;

/// <summary>
/// Lo que cae: lluvia, nieve, granizo y arena. Cada tipo es un MultiMesh de tamaño fijo cuyas partículas calcula el shader
/// (Shaders/Weather/precipitation.gdshader) dentro de una caja que acompaña a la vista: están ancladas al mundo, al salir por
/// un lado entran por el otro y solo se dibujan las que caen en pantalla más 1 m.
/// </summary>
public sealed class PrecipitationField
{
	private const string ShaderPath = "res://Shaders/Weather/precipitation.gdshader";
	private const int RenderPriority = 110;
	/// <summary>El shader mueve cada partícula a 7/8, 8/8 o 9/8 de la velocidad: el recorrido se repite cada 8 cajas.</summary>
	private const float TravelWrap = 8f;
	private const float Below = 3f;
	private const float AheadOfFocus = 6f;

	private static readonly StringName PCenter = "box_center";
	private static readonly StringName PBoxSize = "box_size";
	private static readonly StringName PTravel = "travel";
	private static readonly StringName PDirection = "fall_direction";
	private static readonly StringName PLength = "streak_length";
	private static readonly StringName PWidth = "width";
	private static readonly StringName PShape = "shape";
	private static readonly StringName PSway = "sway";
	private static readonly StringName PTime = "clock";
	private static readonly StringName PColor = "tint";

	private enum Shape { Streak, Flake, Ball, Grain }

	/// <summary>Un tipo de partícula y cómo responde a su intensidad.</summary>
	private sealed class Kind
	{
		public string Name;
		public Shape Shape;
		public int Count;
		/// <summary>Caja donde caen, en metros. La arena va más junta y baja que lo que cae del cielo.</summary>
		public Vector3 Box = new(40f, 18f, 40f);
		/// <summary>Velocidad de caída (m/s) con intensidad 0 y 1.</summary>
		public Vector2 Fall;
		/// <summary>Metros por segundo que se desvía por cada unidad de viento.</summary>
		public float WindDrift;
		public Vector2 Length;
		public float Width;
		public float Sway;
		public Color Tint;
		/// <summary>Luz mínima de noche. La arena clara no la iluminan los faroles y, sin esto, se vería negra sobre el suelo.</summary>
		public Color NightLight = Colors.Black;
		public Vector2 Opacity;
		public ShaderMaterial Material;
		public MultiMeshInstance3D Node;
		public Vector3 Travel;
	}

	private readonly List<Kind> _kinds = new()
	{
		new Kind
		{
			Name = "Rain", Shape = Shape.Streak, Count = 14000, Fall = new(9f, 14f), WindDrift = 1.6f, Length = new(0.45f, 1f),
			Width = 0.022f, Tint = new Color(0.86f, 0.92f, 1f), Opacity = new(0.42f, 0.58f),
		},
		new Kind
		{
			Name = "Snow", Shape = Shape.Flake, Count = 12000, Fall = new(0.9f, 2.6f), WindDrift = 1.5f, Length = new(0.1f, 0.1f),
			Width = 0.095f, Sway = 0.35f, Tint = new Color(1.12f, 1.14f, 1.18f), Opacity = new(0.85f, 0.95f),
		},
		new Kind
		{
			Name = "Hail", Shape = Shape.Ball, Count = 2600, Fall = new(9f, 11f), WindDrift = 0.8f, Length = new(0.055f, 0.055f),
			Width = 0.075f, Tint = new Color(1.1f, 1.13f, 1.18f), Opacity = new(0.9f, 0.95f),
		},
		new Kind
		{
			Name = "Sand", Shape = Shape.Grain, Count = 70000, Box = new(34f, 11f, 34f), Fall = new(0.25f, 0.5f), WindDrift = 3.2f, Length = new(1.3f, 1.6f),
			Width = 0.026f, Sway = 0.55f, Tint = new Color(1.12f, 0.86f, 0.56f), NightLight = new Color(0.8f, 0.8f, 0.84f), Opacity = new(0.7f, 0.95f),
		},
	};

	private float _clock;

	public void AddTo(Node parent)
	{
		foreach (Kind kind in _kinds)
		{
			kind.Material = WeatherMeshes.Material(ShaderPath, RenderPriority);
			kind.Material.SetShaderParameter(PBoxSize, kind.Box);
			kind.Material.SetShaderParameter(PShape, (int)kind.Shape);
			kind.Material.SetShaderParameter(PWidth, kind.Width);
			kind.Material.SetShaderParameter(PSway, kind.Sway);
			kind.Node = WeatherMeshes.Instances(kind.Name, kind.Count, customData: false, kind.Material);
			kind.Node.Visible = false;
			parent.AddChild(kind.Node);
		}
	}

	public void Update(in WeatherSample sample, in WeatherView view, float delta)
	{
		_clock = Mathf.PosMod(_clock + delta, 1000f);
		Update(_kinds[0], sample.Rain, view, delta);
		Update(_kinds[1], sample.Snow, view, delta);
		Update(_kinds[2], sample.Hail, view, delta);
		Update(_kinds[3], sample.Sand, view, delta);
	}

	private void Update(Kind kind, float intensity, in WeatherView view, float delta)
	{
		int count = Mathf.RoundToInt(kind.Count * intensity * GraphicsQuality.Current.Precipitation);
		kind.Node.Visible = count > 0;
		if (count == 0)
			return;
		kind.Node.Multimesh.VisibleInstanceCount = count;
		Vector3 center = view.Focus + view.Forward * AheadOfFocus + Vector3.Up * (kind.Box.Y / 2f - Below);
		Vector3 velocity = Vector3.Down * Mathf.Lerp(kind.Fall.X, kind.Fall.Y, intensity) + view.Wind * kind.WindDrift;
		kind.Travel += velocity * delta;
		kind.Travel = new Vector3(
			Mathf.PosMod(kind.Travel.X, kind.Box.X * TravelWrap),
			Mathf.PosMod(kind.Travel.Y, kind.Box.Y * TravelWrap),
			Mathf.PosMod(kind.Travel.Z, kind.Box.Z * TravelWrap));
		Color light = view.ParticleLight;
		Color color = new Color(Mathf.Max(light.R, kind.NightLight.R), Mathf.Max(light.G, kind.NightLight.G), Mathf.Max(light.B, kind.NightLight.B)) * kind.Tint;
		color.A = Mathf.Lerp(kind.Opacity.X, kind.Opacity.Y, intensity);
		kind.Material.SetShaderParameter(PCenter, center);
		kind.Material.SetShaderParameter(PTravel, kind.Travel);
		kind.Material.SetShaderParameter(PDirection, velocity.Normalized());
		kind.Material.SetShaderParameter(PLength, Mathf.Lerp(kind.Length.X, kind.Length.Y, intensity));
		kind.Material.SetShaderParameter(PTime, _clock);
		kind.Material.SetShaderParameter(PColor, color);
	}
}
