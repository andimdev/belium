using System.Collections.Generic;
using Belium.Pokemon;
using Belium.Pokemon.Species;
using Belium.Save;
using Belium.Save.Model;
using Godot;

namespace Belium.UI.Boxes;

/// <summary>
/// Carga en segundo plano los modelos 3D del equipo y las miniaturas de la primera caja mientras el menú está abierto, para que el submenú de cajas (y el
/// de Pokémon) los encuentre listos. UIRoot llama a <see cref="Begin"/> al abrir el menú y a <see cref="End"/> al
/// cerrarlo: entonces los suelta y su VRAM se libera, salvo la del que siga en uso (el seguidor).
/// </summary>
public partial class PartyModelPreloader : Node
{
	private readonly List<string> _held = new();
	private readonly List<string> _loading = new();
	private bool _active;

	/// <summary>Modelos que retiene ahora (pruebas).</summary>
	public int HeldCount => _held.Count;

	/// <summary>Todos los modelos pedidos han terminado de cargar.</summary>
	public bool IsReady => _loading.Count == 0 && BoxIconCache.PendingCount == 0;

	public override void _Ready()
	{
		ProcessMode = ProcessModeEnum.Always;
		SetProcess(_loading.Count > 0);
	}

	/// <summary>Carga los modelos del equipo; si ya estaban, solo los de los nuevos, y suelta los de quienes ya no están.</summary>
	public void Begin()
	{
		_active = true;
		SaveFile save = GetNodeOrNull<SaveService>("/root/Partida")?.Current;
		if (save == null)
			return;
		var wanted = new HashSet<string>();
		foreach (PokemonInstance p in save.Character.Party)
		{
			if (p == null || p.IsEgg)
				continue;
			string path = PokemonSpeciesCatalog.GetForm(p.Species, p.Form)?.Visual.ModelPath ?? "";
			if (path.Length > 0)
				wanted.Add(path);
			if (path.Length == 0 || _held.Contains(path))
				continue;
			PokemonModelCache.Acquire(path);
			_held.Add(path);
			if (PokemonModelCache.Request(path))
				_loading.Add(path);
		}
		ReleaseUnused(wanted);
		if (save.Character.Boxes.Count > 0)
		{
			foreach (BoxPage.Entry entry in BoxPage.Read(save.Character.Boxes[0]))
				BoxIconCache.Request(entry?.IconPath ?? "");
		}
		SetProcess(!IsReady);
	}

	public void End()
	{
		_active = false;
		BoxIconCache.Trim();
		SetProcess(!IsReady);
		ReleaseUnused(Follower());
		ReleasedModelSweeper.Sweep(GetTree());
	}

	public override void _Process(double delta)
	{
		// Uno por fotograma: al terminar cada carga la caché prepara sus animaciones en el hilo principal.
		for (int i = 0; i < _loading.Count; i++)
		{
			if (PokemonModelCache.Poll(_loading[i]) == PokemonModelCache.Status.Loading)
				continue;
			_loading.RemoveAt(i);
			break;
		}
		BoxIconCache.Pump();
		if (!_active)
			ReleaseUnused(Follower());
		SetProcess(!IsReady);
	}

	/// <summary>
	/// El modelo del seguidor elegido. Se retiene hasta la próxima vez que se abra el menú: si acaba de cambiar con «Seguir», sale de
	/// su Poké Ball al cerrarlo, y soltarlo aquí obligaba a leerlo otra vez del disco.
	/// </summary>
	private HashSet<string> Follower()
	{
		SaveFile save = GetNodeOrNull<SaveService>("/root/Partida")?.Current;
		PokemonInstance follower = save?.Character.Party.Find(p => p != null && p.Uid == save.Character.Follower);
		string path = follower == null ? null : PokemonSpeciesCatalog.GetForm(follower.Species, follower.Form)?.Visual.ModelPath;
		return string.IsNullOrEmpty(path) ? null : new HashSet<string> { path };
	}

	public override void _ExitTree()
	{
		foreach (string path in _held)
			PokemonModelCache.Release(path);
		_held.Clear();
		_loading.Clear();
		BoxIconCache.Shutdown();
	}

	/// <summary>
	/// Suelta los modelos ya cargados. Los que siguen cargando se sueltan al terminar: una carga empezada no se puede
	/// cancelar y, si nadie la recoge, Godot la guarda en memoria.
	/// </summary>
	/// <param name="keep">Los que siguen haciendo falta.</param>
	private void ReleaseUnused(HashSet<string> keep = null)
	{
		for (int i = _held.Count - 1; i >= 0; i--)
		{
			if (_loading.Contains(_held[i]) || keep?.Contains(_held[i]) == true)
				continue;
			PokemonModelCache.Release(_held[i]);
			_held.RemoveAt(i);
		}
	}
}
