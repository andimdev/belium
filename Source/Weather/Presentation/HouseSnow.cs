using System.Collections.Generic;
using Godot;

namespace Belium.Weather.Presentation;

/// <summary>
/// Nieve de las casas de una zona: la capa «Snow» que ya trae cada modelo, con su propio material. Se ve todo el invierno,
/// nieve o no, y en las demás estaciones solo mientras nieva en la zona (Andi, 2026-12-27). Entra y sale con un fundido corto.
/// </summary>
public sealed class HouseSnow
{
	private const float FadeSeconds = 3f;

	private readonly List<GeometryInstance3D> _layers;
	/// <summary>Lo que se ve de la capa, de 0 a 1; negativo hasta la primera vez, que no lleva fundido.</summary>
	private float _shown = -1f;

	public HouseSnow(List<GeometryInstance3D> layers) => _layers = layers;

	/// <param name="covered">Es invierno o está nevando en la zona.</param>
	/// <param name="delta">Segundos desde la última vez; infinito para aplicarlo sin fundido.</param>
	public void Update(bool covered, float delta)
	{
		float target = covered ? 1f : 0f;
		if (_shown == target)
			return;
		_shown = _shown < 0f ? target : Mathf.MoveToward(_shown, target, delta / FadeSeconds);
		foreach (GeometryInstance3D layer in _layers)
		{
			if (!GodotObject.IsInstanceValid(layer))
				continue;
			layer.Visible = _shown > 0f;
			layer.Transparency = 1f - _shown;
		}
	}
}
