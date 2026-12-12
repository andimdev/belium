using System.Collections.Generic;
using Godot;

namespace Belium.Pokemon;

/// <summary>
/// Carga escenas de modelos de Pokémon (<c>.glb</c>, <c>.gltf</c>, <c>.tscn</c>…) en segundo plano y las guarda por
/// ruta, para que diez Milotic en pantalla lean el disco una sola vez. Cada <see cref="PokemonView3D"/> instancia su
/// propia copia de la escena; lo compartido son mallas, texturas y animaciones.
///
/// Uso: llamar a <see cref="Request"/> y luego <see cref="Poll"/> cada frame hasta que deje de devolver
/// <see cref="Status.Loading"/>.
///
/// Memoria: quien use una ruta la retiene con <see cref="Acquire"/> y la suelta con <see cref="Release"/>
/// (PokemonView3D lo hace solo; el submenú retiene el equipo mientras está abierto). Cuando nadie la usa, la caché la
/// olvida y Godot libera mallas y texturas de la VRAM en cuanto se borran las instancias.
/// </summary>
public static class PokemonModelCache
{
	public enum Status { Loading, Ready, Failed }

	private static readonly Dictionary<string, PackedScene> Loaded = new();
	private static readonly HashSet<string> Pending = new();
	private static readonly HashSet<string> Broken = new();
	private static readonly Dictionary<string, int> Users = new();

	/// <summary>Rutas guardadas ahora mismo (pruebas y diagnóstico).</summary>
	public static int LoadedCount => Loaded.Count;

	/// <summary>True si la ruta está guardada en la caché.</summary>
	public static bool IsCached(string path) => !string.IsNullOrEmpty(path) && Loaded.ContainsKey(path);

	/// <summary>Usuarios que retienen la ruta ahora mismo.</summary>
	public static int UserCount(string path) => !string.IsNullOrEmpty(path) && Users.TryGetValue(path, out int n) ? n : 0;

	/// <summary>Retiene la ruta: no se olvida mientras alguien la retenga.</summary>
	public static void Acquire(string path)
	{
		if (string.IsNullOrEmpty(path))
			return;
		Users[path] = UserCount(path) + 1;
	}

	/// <summary>Suelta la ruta. Si ya nadie la retiene, la caché la olvida (su VRAM se libera con las instancias).</summary>
	public static void Release(string path)
	{
		if (string.IsNullOrEmpty(path) || !Users.TryGetValue(path, out int n))
			return;
		if (n > 1)
		{
			Users[path] = n - 1;
			return;
		}
		Users.Remove(path);
		Loaded.Remove(path);
	}

	/// <summary>Escena ya cargada, o null.</summary>
	public static PackedScene Get(string path) =>
		!string.IsNullOrEmpty(path) && Loaded.TryGetValue(path, out PackedScene scene) ? scene : null;

	/// <summary>Empieza a cargar <paramref name="path"/> si hace falta. Devuelve false si la ruta no existe.</summary>
	public static bool Request(string path)
	{
		if (string.IsNullOrEmpty(path) || !ResourceLoader.Exists(path))
			return false;
		if (Loaded.ContainsKey(path) || Pending.Contains(path))
			return true;

		Broken.Remove(path);
		Error err = ResourceLoader.LoadThreadedRequest(path, "PackedScene");
		if (err != Error.Ok)
		{
			GD.PushWarning($"PokemonModelCache: no se pudo pedir {path} ({err}).");
			Broken.Add(path);
			return false;
		}
		Pending.Add(path);
		return true;
	}

	/// <summary>Estado de una ruta pedida con <see cref="Request"/>.</summary>
	public static Status Poll(string path)
	{
		if (Loaded.ContainsKey(path))
			return Status.Ready;
		if (Broken.Contains(path) || !Pending.Contains(path))
			return Status.Failed;

		switch (ResourceLoader.LoadThreadedGetStatus(path))
		{
			case ResourceLoader.ThreadLoadStatus.InProgress:
				return Status.Loading;
			case ResourceLoader.ThreadLoadStatus.Loaded:
				Pending.Remove(path);
				if (ResourceLoader.LoadThreadedGet(path) is PackedScene scene)
				{
					PrepareAnimations(scene);
					Loaded[path] = scene;
					return Status.Ready;
				}
				break;
			default:
				Pending.Remove(path);
				break;
		}
		GD.PushWarning($"PokemonModelCache: {path} no se pudo cargar como escena.");
		Broken.Add(path);
		return Status.Failed;
	}

	/// <summary>Carga en el momento (sin hilo). Para el editor y para quien no pueda esperar.</summary>
	public static PackedScene LoadNow(string path)
	{
		if (Loaded.TryGetValue(path, out PackedScene cached))
			return cached;
		if (string.IsNullOrEmpty(path) || !ResourceLoader.Exists(path))
			return null;
		if (Pending.Contains(path))
		{
			Pending.Remove(path);
			if (ResourceLoader.LoadThreadedGet(path) is PackedScene threaded)
				return Store(path, threaded);
			return null;
		}
		return ResourceLoader.Load(path) is PackedScene scene ? Store(path, scene) : null;
	}

	/// <summary>Olvida una escena (p. ej. al reimportar el glb). Las instancias vivas no se ven afectadas.</summary>
	public static void Forget(string path) => Loaded.Remove(path);

	private static PackedScene Store(string path, PackedScene scene)
	{
		PrepareAnimations(scene);
		if (UserCount(path) > 0)
			Loaded[path] = scene;
		return scene;
	}

	/// <summary>
	/// Los clips cuyo nombre termina en <c>_loop</c> (con o sin <c>.gfbanm</c>) se marcan como bucle; el glTF no
	/// guarda ese dato. Se hace una vez por escena: las animaciones son recursos compartidos.
	/// </summary>
	private static void PrepareAnimations(PackedScene scene)
	{
		Node probe = scene.Instantiate();
		var player = PokemonView3D.FindAnimationPlayer(probe);
		if (player != null)
		{
			foreach (StringName name in player.GetAnimationList())
			{
				Animation anim = player.GetAnimation(name);
				if (anim != null && PokemonView3D.CleanClipName(name).EndsWith("_loop"))
					anim.LoopMode = Animation.LoopModeEnum.Linear;
			}
		}
		probe.Free();
	}
}
