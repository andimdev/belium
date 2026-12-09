using Godot;

namespace Belium.World.Fauna.Fireflies;

/// <summary>Cálculos de horario nocturno sobre un reloj de 24 h que cruza la medianoche.</summary>
public static class NightSchedule
{
	/// <summary>Horas transcurridas desde <paramref name="startHour"/> y duración total de la noche.</summary>
	public static (float Since, float Length) Clock(float hour, float startHour, float endHour) =>
		(Mathf.PosMod(hour - startHour, 24f), Mathf.PosMod(endHour - startHour, 24f));

	/// <summary>0 con luna llena alta, 1 sin luna.</summary>
	public static float MoonlessFactor(float moonLight01) => 1f - Mathf.SmoothStep(0.05f, 0.6f, moonLight01);
}
