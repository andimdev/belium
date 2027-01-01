using Belium.Graphics;
using Belium.World.Environment;
using Godot;

namespace Belium.Integration.Sky3D;

/// <summary>
/// Con OpenGL, hace que el cielo, el sol y la luna de Sky3D iluminen el mapa como con Vulkan. El cielo de OpenGL da menos luz
/// (de noche y al atardecer, hasta diez veces menos): la que falta se pone con el color fijo del entorno. El sol y la luna se
/// bajan lo que OpenGL los aclara de más (<see cref="OpenGlOutput"/>). Con Vulkan no existe.
/// </summary>
public sealed class OpenGlSkyLight
{
	private static readonly StringName PropContribution = "sky_contribution";
	private static readonly StringName PropNightContribution = "night_sky_contribution";
	private static readonly StringName PropNightBoost = "night_ambient_boost";

	/// <summary>Parte del ambiente que sigue poniendo el cielo de OpenGL; el resto es el color fijo.</summary>
	private const float SkyShare = 0.2f;
	/// <summary>Brillo con el que se ajustan el sol y la luna: algo más que la hierba (0,05), para no quemar los árboles.</summary>
	private const float TypicalAlbedo = 0.07f;
	private static readonly Vector3 Luma = new(0.2126f, 0.7152f, 0.0722f);

	private readonly WorldEnvironment _sky;
	private readonly Godot.Environment _environment;
	private readonly SkyAmbientTable[] _vulkan, _openGl;	// despejado y cubierto
	private readonly Color _color;	// lo que trae la escena
	private readonly float _energy, _share, _dayShare, _nightShare;
	private Vector3 _ambient;

	private OpenGlSkyLight(WorldEnvironment sky, SkyAmbientTable[] vulkan, SkyAmbientTable[] openGl)
	{
		_sky = sky;
		_environment = sky.Environment;
		_vulkan = vulkan;
		_openGl = openGl;
		_color = _environment.AmbientLightColor;
		_energy = _environment.AmbientLightEnergy;
		_share = _environment.AmbientLightSkyContribution;
		_dayShare = (float)sky.Get(PropContribution).AsDouble();
		_nightShare = sky.Get(PropNightBoost).AsBool() ? Mathf.Min((float)sky.Get(PropNightContribution).AsDouble(), _dayShare) : _dayShare;
		sky.Set(PropContribution, SkyShare);	// Sky3D lo anima entre el día y la noche: así se queda quieto
	}

	/// <summary>null con Vulkan, o si el mapa no tiene medido su cielo en los dos motores.</summary>
	public static OpenGlSkyLight For(WorldEnvironment sky)
	{
		if (!OpenGlOutput.IsActive)
			return null;
		SkyAmbientTable[] vulkan = Load(GraphicsOptions.ForwardPlus), openGl = Load(GraphicsOptions.Compatibility);
		return vulkan[0] != null && openGl[0] != null ? new OpenGlSkyLight(sky, vulkan, openGl) : null;

		SkyAmbientTable[] Load(string renderer)
		{
			SkyAmbientTable clear = SkyAmbientTable.Load(sky.Environment, renderer);
			return new[] { clear, SkyAmbientTable.Load(sky.Environment, renderer, overcast: true) ?? clear };
		}
	}

	/// <param name="background">Energía del cielo con el clima de ahora.</param>
	/// <param name="cloud">0 casi sin nubes, 0,4 parcial, 1 cubierto.</param>
	/// <param name="gloom">Gris de las nubes, de 0 a 1.</param>
	public void Apply(float sunHeight, float background, float cloud, float gloom)
	{
		// Unas pocas nubes ya dan mucha luz. La tabla de cubierto se midió con 0,8 de nubes y 0,3 de gris.
		float overcast = cloud < 0.4f ? cloud * 1.5f : Mathf.Min(0.6f + (cloud - 0.4f), 1f);
		float cloudLight = (1f - 0.62f * gloom) / (1f - 0.62f * 0.3f);
		Color own = _color.SrgbToLinear() * _energy;
		float share = Mathf.Lerp(_nightShare, _dayShare, Mathf.SmoothStep(-0.04f, 0.04f, sunHeight));
		_ambient = new Vector3(own.R, own.G, own.B).Lerp(At(_vulkan) * background, share);
		float skyShare = _environment.AmbientLightSkyContribution;
		Vector3 missing = (_ambient - At(_openGl) * background * skyShare) / Mathf.Max(1f - skyShare, 0.05f);
		missing = missing.Max(Vector3.Zero);
		float energy = Mathf.Max(Mathf.Max(missing.X, missing.Y), Mathf.Max(missing.Z, 0.0001f));
		missing /= energy;
		_environment.AmbientLightEnergy = energy;
		_environment.AmbientLightColor = new Color(missing.X, missing.Y, missing.Z).LinearToSrgb();

		Vector3 At(SkyAmbientTable[] sky) => sky[0].At(sunHeight).Lerp(sky[1].At(sunHeight) * cloudLight, overcast);
	}

	/// <summary>Factor para la energía de un astro: <paramref name="energy"/> es la que tiene con Vulkan.</summary>
	public float ScaleOf(DirectionalLight3D star, float energy)
	{
		if (star == null)
			return 1f;
		Color color = star.LightColor.SrgbToLinear();
		float light = Luma.Dot(new Vector3(color.R, color.G, color.B)) * energy;
		return OpenGlOutput.AdditiveScale(Luma.Dot(_ambient) * TypicalAlbedo, light * TypicalAlbedo, OpenGlOutput.Curve(_sky));
	}

	public void Restore()
	{
		if (!GodotObject.IsInstanceValid(_environment))
			return;
		_environment.AmbientLightColor = _color;
		_environment.AmbientLightEnergy = _energy;
		_environment.AmbientLightSkyContribution = _share;
	}
}
