using System.Collections.Generic;
using Belium.Pokemon;
using Godot;

namespace Belium.UI.Boxes;

/// <summary>
/// Retiene los últimos modelos 3D vistos en las cajas para volver a ellos sin leer el disco, y suelta los demás para no
/// llenar la VRAM. Una carga empezada no se puede cancelar: se recoge al terminar, aunque el cursor ya esté en otro sitio.
/// </summary>
public partial class BoxModelKeeper : Node
{
	public const int Limit = 4;
	/// <summary>Modelos soltados antes de recuperar su VRAM mientras se siguen recorriendo cajas.</summary>
	private const int SweepEvery = 16;

	private readonly List<string> _recent = new();	// el último visto, al final
	private readonly List<string> _loading = new();
	private bool _finishing;
	private int _released;

	/// <summary>Modelos retenidos ahora (pruebas).</summary>
	public int HeldCount => _recent.Count;

	public override void _Ready() => ProcessMode = ProcessModeEnum.Always;

	/// <summary>Pide un modelo y lo pone como el más reciente.</summary>
	public void Use(string path)
	{
		if (path.Length == 0)
			return;
		if (!_recent.Remove(path))
		{
			PokemonModelCache.Acquire(path);
			if (PokemonModelCache.Request(path))
				_loading.Add(path);
		}
		_recent.Add(path);
		Trim(Limit);
	}

	/// <summary>
	/// Suelta todo al cerrar el submenú. Pasa a la raíz, espera sin parar el juego a lo que quede cargando y se borra.
	/// </summary>
	public void Finish()
	{
		_finishing = true;
		Trim(0);
		if (IsInsideTree())
			Reparent(GetTree().Root);
	}

	public override void _Process(double delta)
	{
		for (int i = 0; i < _loading.Count; i++)
		{
			if (PokemonModelCache.Poll(_loading[i]) == PokemonModelCache.Status.Loading)
				continue;
			_loading.RemoveAt(i);
			Trim(_finishing ? 0 : Limit);
			break;
		}
		if (!_finishing || _loading.Count > 0)
			return;
		ReleasedModelSweeper.Sweep(GetTree());
		QueueFree();
	}

	private void Trim(int limit)
	{
		for (int i = 0; i < _recent.Count && _recent.Count > limit;)
		{
			if (_loading.Contains(_recent[i]))
			{
				i++;
				continue;
			}
			PokemonModelCache.Release(_recent[i]);
			_recent.RemoveAt(i);
			_released++;
		}
		if (_released >= SweepEvery && !_finishing)
		{
			_released = 0;
			ReleasedModelSweeper.Sweep(GetTree());
		}
	}
}
