using Godot;

namespace Belium.World.Environment;

/// <summary>Estado del cielo que necesitan los sistemas del mundo (hora y luz de luna).</summary>
public readonly record struct SkyState(bool Available, float Hour, float MoonLight01);

/// <summary>Fuente de la hora del juego y de la luna (hoy: Sky3D).</summary>
public interface ISkyStateProvider
{
	SkyState Read();
}

/// <summary>Altura del suelo en un punto XZ del mundo.</summary>
public interface ITerrainHeightProvider
{
	bool TryGetHeight(Vector3 worldPosition, out float height);
}

/// <summary>Viento global (hoy: autoload GDScript Viento).</summary>
public interface IWindProvider
{
	Vector3 GetWindVector();
}
