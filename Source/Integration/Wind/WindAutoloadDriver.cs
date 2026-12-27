using Godot;

namespace Belium.Integration.Wind;

/// <summary>Lleva el viento del autoload GDScript <c>Viento</c>: 0 brisa nocturna, 1 moderada, 2 tormenta.</summary>
public sealed class WindAutoloadDriver
{
	private static readonly StringName MethodSetLevel = "set_level";
	private static readonly StringName PropertyLineVisibility = "line_visibility";
	private const float Step = 0.02f;

	private readonly Node _owner;
	private Node _wind;
	private float _level = -1f;
	private float _lines = 1f;

	public WindAutoloadDriver(Node owner) => _owner = owner;

	public void SetLevel(float level, bool instant = false)
	{
		if (!instant && Mathf.Abs(level - _level) < Step)
			return;
		if (!TryFindWind())
			return;
		_level = level;
		_wind.Call(MethodSetLevel, level, instant);
	}

	/// <summary>Cuánto se ven las líneas de viento (0-1), sin cambiar el viento.</summary>
	public void SetLineVisibility(float visibility)
	{
		visibility = Mathf.Clamp(visibility, 0f, 1f);
		bool atEnd = visibility is 0f or 1f;
		if (visibility == _lines || (!atEnd && Mathf.Abs(visibility - _lines) < Step) || !TryFindWind())
			return;
		_lines = visibility;
		_wind.Set(PropertyLineVisibility, visibility);
	}

	private bool TryFindWind()
	{
		if (!GodotObject.IsInstanceValid(_wind))
			_wind = _owner.GetNodeOrNull("/root/Viento");
		return _wind != null;
	}
}
