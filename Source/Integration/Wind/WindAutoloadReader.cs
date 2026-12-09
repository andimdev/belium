using Belium.World.Environment;
using Godot;

namespace Belium.Integration.Wind;

/// <summary>Lee el viento del autoload GDScript <c>Viento</c> (Scripts/World/wind_manager.gd).</summary>
public sealed class WindAutoloadReader : IWindProvider
{
	private static readonly StringName MethodGetWindVector = "get_wind_vector";
	private readonly Node _owner;
	private Node _wind;

	public WindAutoloadReader(Node owner) => _owner = owner;

	public Vector3 GetWindVector()
	{
		if (!GodotObject.IsInstanceValid(_wind))
			_wind = _owner.GetNodeOrNull("/root/Viento");
		if (_wind == null || !_wind.HasMethod(MethodGetWindVector))
			return Vector3.Zero;
		return _wind.Call(MethodGetWindVector).AsVector3();
	}
}
