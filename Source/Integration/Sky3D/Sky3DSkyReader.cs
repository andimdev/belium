using Belium.World.Environment;
using Godot;

namespace Belium.Integration.Sky3D;

/// <summary>
/// Lee la hora y la luz de luna de un nodo Sky3D (addon GDScript) sin depender de sus tipos.
/// La luz de luna sale de la energía real de MoonLight, que Sky3D ya multiplica por la altura y la fase.
/// </summary>
public sealed class Sky3DSkyReader : ISkyStateProvider
{
	private static readonly StringName PropTod = "tod";
	private static readonly StringName PropMoon = "moon";
	private static readonly StringName PropSky = "sky";
	private static readonly StringName PropCurrentTime = "current_time";
	private static readonly StringName PropMoonLightEnergy = "moon_light_energy";
	private static readonly StringName PropMoonEnergy = "moon_energy";

	private readonly Node _owner;
	private readonly NodePath _skyPath;
	private Node _sky;
	private Node _tod;
	private DirectionalLight3D _moon;

	public Sky3DSkyReader(Node owner, NodePath skyPath)
	{
		_owner = owner;
		_skyPath = skyPath;
	}

	public SkyState Read()
	{
		if (!GodotObject.IsInstanceValid(_sky))
		{
			_sky = _owner.GetNodeOrNull(_skyPath);
			_tod = null;
			_moon = null;
		}
		if (_sky == null)
			return new SkyState(false, 0f, 0f);

		if (!GodotObject.IsInstanceValid(_tod))
			_tod = _sky.Get(PropTod).AsGodotObject() as Node ?? _sky.GetNodeOrNull("TimeOfDay");
		if (!GodotObject.IsInstanceValid(_moon))
			_moon = _sky.Get(PropMoon).AsGodotObject() as DirectionalLight3D ?? _sky.GetNodeOrNull<DirectionalLight3D>("MoonLight");

		float hour = _tod != null
			? (float)_tod.Get(PropCurrentTime).AsDouble()
			: (float)_sky.Get(PropCurrentTime).AsDouble();

		float moonLight = 0f;
		if (_moon != null && _moon.IsVisibleInTree())
		{
			float maxEnergy = 0.3f;
			var dome = _sky.Get(PropSky).AsGodotObject();
			Variant v;
			if (dome != null && (v = dome.Get(PropMoonLightEnergy)).VariantType != Variant.Type.Nil)
				maxEnergy = (float)v.AsDouble();
			else if ((v = _sky.Get(PropMoonEnergy)).VariantType != Variant.Type.Nil)
				maxEnergy = (float)v.AsDouble();
			moonLight = Mathf.Clamp(_moon.LightEnergy / Mathf.Max(maxEnergy, 0.001f), 0f, 1f);
		}
		return new SkyState(true, hour, moonLight);
	}
}
