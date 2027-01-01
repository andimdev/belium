using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Belium.Pokemon.Species;
using Belium.Save.Model;
using Belium.World.Movement;
using Godot;

namespace Belium.Save;

/// <summary>
/// Autoload <c>Partida</c>: la partida activa en memoria y su archivo (<c>user://Saved/partida.dat</c>).
/// <list type="bullet">
/// <item>Al entrar al árbol (antes que la escena principal) carga el .dat; si no existe lo crea desde la partida incluida
/// (<see cref="BundledSavePath"/>, solo en una build exportada) o desde la semilla; si está corrupto, error en consola y
/// se regenera desde la semilla (TEMPORAL hasta tener la pantalla de «partida corrupta / nueva partida»).
/// Así también una escena ejecutada sola (F6) arranca con la partida.</item>
/// <item>Cuando entra al árbol un mapa con jugador, <see cref="MapLocationBinder"/> lo coloca en la posición,
/// orientación y CameraZone guardadas.</item>
/// <item>Cuenta el tiempo de juego desde que el jugador aparece en un mapa; no se detiene en menús.</item>
/// </list>
/// Desde GDScript (nombres C#): <c>Partida.call(&amp;"SaveFromMap", mapa)</c>, <c>HasActiveGame</c>,
/// <c>GetContinueSummary</c>, <c>GetLocationSummary</c>, <c>GetPartySummary</c>, <c>GetPlayTimeSeconds</c>,
/// <c>GetPlayerCharacter</c>, <c>GetStoryId</c>, <c>GetTrainerIds</c>, <c>SetPlayerCharacter</c> (time lapse; señal
/// <c>PlayerCharacterChanged</c>),
/// <c>StartNewGameFromSeed</c>, <c>LoadOrCreate</c>; ajustes: <c>GetOption</c>, <c>SetOption</c>, <c>SaveOptions</c>; historia (diálogos y NPC, vía la fachada <c>SaveManager</c>):
/// <c>GetStoryFlag</c>, <c>SetStoryFlag</c>, <c>GetStoryDialogues</c>, <c>SetStoryDialogues</c>, <c>MarkZoneVisited</c>,
/// <c>GetChapterId</c>; conversor: <c>ConvertJsonToDat</c>, <c>ConvertDatToJson</c>.
/// <para>Los cambios de historia solo viven en memoria hasta Guardar (<c>SaveFromMap</c>/<c>WriteCurrent</c>):
/// el juego escribe <c>partida.dat</c> y, solo en desarrollo (<see cref="JsonMirrorEnabled"/>), su espejo
/// <c>partida.json</c>.</para>
/// </summary>
public partial class SaveService : Node
{
	/// <summary>Resultado de colocar al jugador al entrar un mapa (Dictionary: ok, applied, actual_zone…).</summary>
	[Signal] public delegate void LocationAppliedEventHandler(Godot.Collections.Dictionary report);
	[Signal] public delegate void GameSavedEventHandler(string path);
	/// <summary>
	/// Cambió <c>player_character</c> de la partida en memoria: time lapse (<see cref="SetPlayerCharacter"/>), otra
	/// partida cargada o partida nueva. Lo escucha <c>CharacterVisual3D</c> del jugador para cambiar los sprites.
	/// </summary>
	[Signal] public delegate void PlayerCharacterChangedEventHandler(string characterId);
	/// <summary>Cambió un ajuste de la partida (<see cref="SetOption"/>).</summary>
	[Signal] public delegate void OptionChangedEventHandler(string id, string value);

	public const string DefaultDirectory = "user://Saved";
	public const string SeedPath = "res://Resources/Save/partida_inicial.json";
	/// <summary>
	/// Copia de la partida de Andi que viaja en la build (<c>include_filter</c> de export_presets.cfg): con ella empieza
	/// quien abre el juego sin <c>partida.dat</c>. Es una foto: se actualiza a mano antes de exportar.
	/// </summary>
	public const string BundledSavePath = "res://Resources/Save/partida_incluida.dat";

	/// <summary>
	/// Espejo legible <c>partida.json</c> junto al .dat: solo en la fase de desarrollo, es decir, cuando el juego
	/// corre con el binario del editor (Play/F5/F6 desde el editor o <c>godot --headless</c> con ese binario).
	/// Una build exportada (release o debug) no tiene la característica <c>editor</c> y nunca lo escribe.
	/// </summary>
	public static bool JsonMirrorEnabled => OS.HasFeature("editor");

	/// <summary>
	/// Si sin <c>.dat</c> se empieza con <see cref="BundledSavePath"/>. Por defecto solo en una build exportada; en
	/// desarrollo se sigue usando la semilla. Las pruebas lo activan.
	/// </summary>
	public bool UseBundledSave { get; set; } = !OS.HasFeature("editor");

	private SaveStore _store;
	private SaveFile _current;
	private MapLocationBinder _binder;
	private double _sessionSeconds;
	private bool _sessionActive;

	/// <summary><c>loaded</c>, <c>created</c> (no había .dat), <c>created_from_bundled</c>, <c>corrupt_regenerated</c> o <c>error</c>.</summary>
	public string LastLoadStatus { get; private set; } = "";
	public string LastError { get; private set; } = "";
	public SaveFile Current => _current;

	// En _EnterTree y no en _Ready: al ejecutar una escena sola (F6) o el juego, la raíz entra al árbol con los
	// autoloads y la escena principal a la vez, y todos reciben ENTER_TREE antes de cualquier _Ready. Este
	// autoload va antes que la escena, así que aquí llega a tiempo de ver entrar al jugador.
	public override void _EnterTree()
	{
		if (_binder != null)
			return;
		ProcessMode = ProcessModeEnum.Always;
		_store = new SaveStore(ProjectSettings.GlobalizePath(DefaultDirectory), JsonMirrorEnabled);
		_binder = new MapLocationBinder(GetTree(), () => _current);
		_binder.Applied += report =>
		{
			_sessionActive = true;
			EmitSignal(SignalName.LocationApplied, report);
		};
		GetTree().NodeAdded += _binder.OnNodeAdded;
		// El conversor de Tools/Save no debe crear ni regenerar archivos (pisaría el .json que se está editando).
		if (OS.GetCmdlineArgs().Any(a => a.EndsWith("save_convert.gd")))
		{
			LastLoadStatus = "skipped";
			return;
		}
		LoadOrCreate();
	}

	public override void _ExitTree()
	{
		if (_binder != null)
			GetTree().NodeAdded -= _binder.OnNodeAdded;
		_binder = null;
	}

	public override void _Process(double delta)
	{
		if (_sessionActive)
			_sessionSeconds += delta;
	}

	// ---------------------------------------------------------------- carga

	/// <summary>Carga el .dat de la carpeta actual o lo genera desde la partida incluida o la semilla. Devuelve <see cref="LastLoadStatus"/>.</summary>
	public string LoadOrCreate()
	{
		string before = _current?.PlayerCharacter;
		string status = LoadOrCreateCore();
		UpdateFlyingLines();
		NotifyPlayerCharacterIfChanged(before);
		return status;
	}

	private void NotifyPlayerCharacterIfChanged(string before)
	{
		string now = _current?.PlayerCharacter;
		if (!string.IsNullOrEmpty(now) && now != before)
			EmitSignal(SignalName.PlayerCharacterChanged, now);
	}

	private string LoadOrCreateCore()
	{
		ResetSession();
		LastError = "";
		if (_store.DatExists)
		{
			try
			{
				_current = _store.ReadDat();
				LastLoadStatus = "loaded";
				GD.Print($"[Partida] Cargada {_store.DatPath} ({_current.PlayerCharacter}, {_current.Character.Party.Count} Pokémon).");
				return LastLoadStatus;
			}
			catch (SaveBoxesFullException e)
			{
				// La partida está bien: no se sustituye por la semilla ni se escribe nada.
				_current = null;
				LastError = e.Message;
				LastLoadStatus = "error";
				GD.PushError($"Partida: no se puede cargar {_store.DatPath}: {e.Message} El archivo no se ha tocado.");
				return LastLoadStatus;
			}
			catch (Exception e) when (e is SaveCorruptException or IOException)
			{
				LastError = e.Message;
				// TODO(guardado v1): mostrar la pantalla de «partida corrupta / nueva partida» en vez de regenerar.
				GD.PushError($"Partida: {_store.DatPath} está corrupta ({e.Message}). Se regenera desde la semilla (temporal).");
				return CreateFromSeedAndWrite("corrupt_regenerated");
			}
		}
		if (UseBundledSave && TryCreateFromBundled())
			return LastLoadStatus;
		return CreateFromSeedAndWrite("created");
	}

	/// <summary>Primera vez del jugador: escribe su <c>partida.dat</c> con la partida incluida. False si falta o no es válida.</summary>
	private bool TryCreateFromBundled()
	{
		if (!Godot.FileAccess.FileExists(BundledSavePath))
			return false;
		try
		{
			SaveFile save = SaveStore.ReadDatBytes(Godot.FileAccess.GetFileAsBytes(BundledSavePath));
			_store.Write(save);
			_current = save;
			LastLoadStatus = "created_from_bundled";
			GD.Print($"[Partida] Creada desde la partida incluida en {_store.DatPath}.");
			return true;
		}
		catch (Exception e)
		{
			GD.PushError($"Partida: no se pudo usar {BundledSavePath}: {e.Message} Se usa la semilla.");
			return false;
		}
	}

	private string CreateFromSeedAndWrite(string status)
	{
		try
		{
			_current = CreateFromSeed();
			_store.Write(_current);
			LastLoadStatus = status;
			GD.Print($"[Partida] Creada desde la semilla en {_store.DatPath}.");
		}
		catch (Exception e)
		{
			_current = null;
			LastLoadStatus = "error";
			LastError = e.Message;
			GD.PushError($"Partida: no se pudo crear la partida desde la semilla: {e.Message}");
		}
		return LastLoadStatus;
	}

	private static SaveFile CreateFromSeed()
	{
		using var file = Godot.FileAccess.Open(SeedPath, Godot.FileAccess.ModeFlags.Read);
		if (file == null)
			throw new IOException($"No se pudo abrir {SeedPath} ({Godot.FileAccess.GetOpenError()}).");
		string version = ProjectSettings.GetSetting("application/config/version", "").AsString();
		return SaveFactory.FromSeed(file.GetAsText(), version, DateTime.UtcNow);
	}

	/// <summary>
	/// Partida nueva desde la semilla, solo en memoria: el .dat existente no se toca hasta que el jugador guarde.
	/// TODO: pantalla de elección de personaje y confirmación de borrado permanente (§7).
	/// </summary>
	public bool StartNewGameFromSeed()
	{
		try
		{
			string before = _current?.PlayerCharacter;
			GameOptions options = _current?.Options;
			_current = CreateFromSeed();
			if (options != null)
				_current.Options = options with { };	// lo elegido en las Opciones del menú de inicio
			ResetSession();
			NotifyPlayerCharacterIfChanged(before);
			return true;
		}
		catch (Exception e)
		{
			LastError = e.Message;
			GD.PushError($"Partida: no se pudo crear la partida nueva: {e.Message}");
			return false;
		}
	}

	// ---------------------------------------------------------------- guardado

	/// <summary>
	/// Guarda la partida con la posición actual del jugador en <paramref name="mapRoot"/> (raíz MapZones3D; null =
	/// escena actual): mapa, zona, subzona, casilla, orientación y tiempo de juego.
	/// </summary>
	public bool SaveFromMap(Node mapRoot)
	{
		if (_current == null)
		{
			GD.PushError("Partida: no hay partida cargada que guardar.");
			return false;
		}
		mapRoot ??= GetTree().CurrentScene;
		if (mapRoot == null || mapRoot.Get("map_id").VariantType == Variant.Type.Nil)
		{
			GD.PushError("Partida: SaveFromMap necesita la raíz de un mapa (MapZones3D).");
			return false;
		}
		Variant playerPath = mapRoot.Get("player_path");
		var player = playerPath.VariantType == Variant.Type.NodePath
			? mapRoot.GetNodeOrNull<OverworldPlayer3D>(playerPath.AsNodePath())
			: null;
		if (player == null)
		{
			GD.PushError("Partida: el mapa no tiene jugador (player_path).");
			return false;
		}

		var location = _current.Character.Location;
		location.MapId = mapRoot.Get("map_id").AsString();
		location.ZoneId = mapRoot.HasMethod("get_active_camera_zone_id") ? mapRoot.Call("get_active_camera_zone_id").AsString() : "";
		location.SubregionId = mapRoot.HasMethod("get_active_subregion_id") ? mapRoot.Call("get_active_subregion_id").AsString() : "";
		Vector3 p = player.LogicalPosition;
		location.Position = new[] { Math.Round(p.X, 3), Math.Round(p.Y, 3), Math.Round(p.Z, 3) };
		location.Facing = player.FacingDirection.ToString();
		if (!string.IsNullOrEmpty(location.ZoneId) && !_current.Story.VisitedZones.Contains(location.ZoneId))
			_current.Story.VisitedZones.Add(location.ZoneId);
		return WriteCurrent();
	}

	/// <summary>Escribe la partida en memoria tal cual (más el tiempo de juego acumulado).</summary>
	public bool WriteCurrent()
	{
		if (_current == null)
			return false;
		long sessionWhole = (long)_sessionSeconds;
		_current.PlayTimeSeconds += sessionWhole;
		_sessionSeconds -= sessionWhole;
		_current.UpdatedAtUtc = SaveFactory.FormatUtc(DateTime.UtcNow);
		try
		{
			SaveJson.Validate(_current);
			_store.Write(_current);
		}
		catch (Exception e)
		{
			LastError = e.Message;
			GD.PushError($"Partida: no se pudo guardar: {e.Message}");
			return false;
		}
		GD.Print($"[Partida] Guardada en {_store.DatPath} ({_current.Character.Location.ZoneId}).");
		EmitSignal(SignalName.GameSaved, _store.DatPath);
		return true;
	}

	// ---------------------------------------------------------------- ajustes (submenú de Opciones)

	/// <summary>Valor de un ajuste de <see cref="GameOptionCatalog"/>; sin partida, el de por defecto. "" si no existe.</summary>
	public string GetOption(string id)
	{
		GameOption option = GameOptionCatalog.Find(id);
		return option == null ? "" : _current == null ? option.Default : option.Get(_current.Options);
	}

	/// <summary>Cambia un ajuste en memoria; <see cref="SaveOptions"/> lo escribe. False si no existe o el valor no vale.</summary>
	public bool SetOption(string id, string value)
	{
		GameOption option = GameOptionCatalog.Find(id);
		if (_current == null || option == null || !option.Values.Contains(value))
			return false;
		if (option.Get(_current.Options) == value)
			return true;
		option.Set(_current.Options, value);
		EmitSignal(SignalName.OptionChanged, id, value);
		return true;
	}

	/// <summary>
	/// Escribe solo los ajustes: el archivo conserva la posición, el equipo y todo lo demás del último guardado. Una partida nueva
	/// que aún no se ha guardado no toca el archivo, que es de otra: sus ajustes van con su primer guardado.
	/// </summary>
	public bool SaveOptions()
	{
		if (_current == null)
			return false;
		try
		{
			if (!_store.DatExists)
				return true;
			SaveFile saved = _store.ReadDat();
			if (saved.Character.SecretTrainerId != _current.Character.SecretTrainerId || saved.Options == _current.Options)
				return true;
			saved.Options = _current.Options with { };
			_store.Write(saved);
			return true;
		}
		catch (Exception e)
		{
			LastError = e.Message;
			GD.PushError($"Partida: no se pudieron guardar los ajustes: {e.Message}");
			return false;
		}
	}

	/// <summary>Cuántas veces más rápido que el normal aparece el texto de los diálogos.</summary>
	public float GetTextSpeedFactor() => GameOptionCatalog.TextSpeedFactor(GetOption(GameOptionCatalog.TextSpeed));

	/// <summary>El jugador eligió que todos los que pueden volar le sigan siempre volando.</summary>
	public bool AreFlyersAlwaysFlying() => GetOption(GameOptionCatalog.FlyingPokemon) == GameOptionCatalog.FlyingAlways;

	// ---------------------------------------------------------------- consultas (GDScript)

	public bool HasActiveGame() => _current != null;

	public long GetPlayTimeSeconds() => (_current?.PlayTimeSeconds ?? 0) + (long)_sessionSeconds;

	/// <summary>Datos para la tarjeta «Continuar» de la pantalla de título.</summary>
	public Godot.Collections.Dictionary GetContinueSummary()
	{
		if (_current == null)
			return new();
		return new()
		{
			["player_character"] = _current.PlayerCharacter,
			["story_id"] = _current.StoryId,
			["trainer_id"] = _current.Character.TrainerId,
			["chapter_id"] = _current.Story.ChapterId,
			["play_time_seconds"] = GetPlayTimeSeconds(),
			["badges"] = _current.Character.Medals.Count(b => b.Obtained),
			["pokedex_seen"] = _current.Character.Pokedex.Seen.Count,
			["zone_id"] = _current.Character.Location.ZoneId,
		};
	}

	public Godot.Collections.Dictionary GetLocationSummary()
	{
		if (_current == null)
			return new();
		var l = _current.Character.Location;
		return new()
		{
			["map_id"] = l.MapId,
			["zone_id"] = l.ZoneId,
			["subregion_id"] = l.SubregionId,
			["position"] = new Vector3((float)l.Position[0], (float)l.Position[1], (float)l.Position[2]),
			["facing"] = l.Facing,
		};
	}

	public Godot.Collections.Array GetPartySummary()
	{
		var result = new Godot.Collections.Array();
		if (_current == null)
			return result;
		foreach (var p in _current.Character.Party)
		{
			var moves = new Godot.Collections.Array();
			foreach (var m in p.Moves)
				moves.Add(m.Id);
			result.Add(new Godot.Collections.Dictionary
			{
				["uid"] = p.Uid,
				["species"] = p.Species,
				["nickname"] = p.Nickname,
				["level"] = p.Level,
				["hp"] = p.Hp,
				["moves"] = moves,
			});
		}
		return result;
	}

	/// <summary>
	/// Ordena los Pokémon de todas las cajas abiertas y guarda, como Mover en el equipo. Si algo falla devuelve false y las
	/// cajas quedan como estaban.
	/// </summary>
	public bool SortBoxes(System.Collections.Generic.IComparer<PokemonInstance> order)
	{
		if (_current == null)
			return false;
		var boxes = _current.Character.Boxes;
		var before = boxes.Select(b => b.Slots).ToList();
		if (!BoxSorter.Sort(_current.Character, order))
		{
			LastError = "Al ordenar no coincidían los Pokémon: no se ha cambiado nada.";
			GD.PushError($"Partida: {LastError}");
			return false;
		}
		if (WriteCurrent())
			return true;
		for (int i = 0; i < boxes.Count; i++)
			boxes[i].Slots = before[i];
		return false;
	}

	/// <summary>
	/// Mueve Pokémon entre el equipo y las cajas (<see cref="PokemonStorage"/>) y guarda. <paramref name="party"/> son los
	/// seis puestos con sus huecos y queda actualizado. Si algo falla devuelve false, con <see cref="LastError"/>, y todo
	/// queda como estaba.
	/// </summary>
	public bool MovePokemon(PokemonInstance[] party, System.Collections.Generic.IReadOnlyList<StorageMove> moves,
		string follower, Func<PokemonInstance, bool> canFollow)
	{
		if (_current == null)
			return false;
		CharacterState c = _current.Character;
		var oldPlaces = (PokemonInstance[])party.Clone();
		(var oldParty, string oldFollower) = (c.Party, c.Follower);
		var oldBoxes = c.Boxes.Select(b => b.Slots).ToList();
		string error = PokemonStorage.Apply(c, party, moves, follower, canFollow);
		if (error.Length > 0)
		{
			LastError = error;
			return false;
		}
		if (WriteCurrent())
			return true;
		Array.Copy(oldPlaces, party, party.Length);
		(c.Party, c.Follower) = (oldParty, oldFollower);
		for (int i = 0; i < c.Boxes.Count; i++)
			c.Boxes[i].Slots = oldBoxes[i];
		return false;
	}

	/// <summary>Cajas del PC que se pueden usar.</summary>
	public int GetUnlockedBoxes() => _current?.Character.UnlockedBoxes ?? 0;

	/// <summary>
	/// Abre más cajas al avanzar la historia (en memoria hasta Guardar), sin pasar de <see cref="SaveFile.BoxCount"/>.
	/// Devuelve cuántas quedan abiertas.
	/// </summary>
	public int UnlockBoxes(int amount)
	{
		if (_current == null)
			return 0;
		_current.Character.UnlockedBoxes = Mathf.Clamp(_current.Character.UnlockedBoxes + Mathf.Max(amount, 0), 1, SaveFile.BoxCount);
		return _current.Character.UnlockedBoxes;
	}

	/// <summary>Vida del personaje (0 a <see cref="CharacterState.MaxHp"/>).</summary>
	public int GetCharacterHp() => _current?.Character.Hp ?? 0;

	/// <summary>Cambia la vida del personaje (en memoria hasta Guardar), sin salirse de 0 a 100.</summary>
	public void SetCharacterHp(int hp)
	{
		if (_current != null)
			_current.Character.Hp = Mathf.Clamp(hp, 0, CharacterState.MaxHp);
	}

	/// <summary><c>uid</c> del Pokémon que sigue al jugador, o "" si ninguno.</summary>
	public string GetFollower() => _current?.Character.Follower ?? "";

	/// <summary>
	/// Elige el Pokémon que sigue al jugador (en memoria hasta Guardar). Vale "" para ninguno o el uid de un
	/// Pokémon del equipo que no sea huevo; si no, false y <see cref="LastError"/>.
	/// </summary>
	public bool SetFollower(string uid)
	{
		if (_current == null)
			return false;
		uid ??= "";
		if (uid.Length > 0 && !_current.Character.Party.Exists(p => p != null && p.Uid == uid && !p.IsEgg))
		{
			LastError = $"El Pokémon {uid} no está en el equipo o es un huevo.";
			return false;
		}
		_current.Character.Follower = uid;
		return true;
	}

	/// <summary>
	/// Esa especie sigue al jugador volando: lo eligió con ella o con otra de su línea evolutiva (Docs/seguidor_volador.md), o
	/// para todas en Opciones (<see cref="AreFlyersAlwaysFlying"/>).
	/// </summary>
	public bool IsSpeciesFlying(string speciesId) => _current != null
		&& (AreFlyersAlwaysFlying() || _current.Character.FlyingLines.Contains(PokemonEvolutionLine.FirstOf(speciesId)));

	/// <summary>
	/// Toda la línea evolutiva de esa especie pasa a seguir al jugador volando o caminando (en memoria hasta Guardar). False si no
	/// hay partida o la especie está vacía.
	/// </summary>
	public bool SetSpeciesFlying(string speciesId, bool flying)
	{
		string line = PokemonEvolutionLine.FirstOf(speciesId);
		if (_current == null || line.Length == 0)
			return false;
		_current.Character.FlyingLines.Remove(line);
		if (flying)
			_current.Character.FlyingLines.Add(line);
		return true;
	}

	/// <summary>Primeras especies de las líneas que vuelan (pruebas).</summary>
	public string[] GetFlyingLines() => _current?.Character.FlyingLines.ToArray() ?? Array.Empty<string>();

	/// <summary>
	/// Al cargar: la primera especie de una línea puede haber cambiado desde que se guardó, si se añadió la ficha de una anterior.
	/// </summary>
	private void UpdateFlyingLines()
	{
		if (_current != null)
			_current.Character.FlyingLines = _current.Character.FlyingLines.Select(PokemonEvolutionLine.FirstOf).Distinct().ToList();
	}

	/// <summary>
	/// Intercambia dos puestos del equipo (submenú Pokémon → Mover), en memoria; <see cref="WriteCurrent"/> lo guarda.
	/// Solo puestos ocupados (0 … tamaño del equipo − 1). False y <see cref="LastError"/> si no se puede.
	/// </summary>
	public bool SwapPartyMembers(int from, int to)
	{
		if (_current == null)
			return false;
		var party = _current.Character.Party;
		if (from < 0 || to < 0 || from >= party.Count || to >= party.Count)
		{
			LastError = $"Puestos fuera del equipo ({from} → {to}, hay {party.Count}).";
			return false;
		}
		if (from != to)
			(party[from], party[to]) = (party[to], party[from]);
		return true;
	}

	/// <summary>
	/// Especies distintas que ha capturado el jugador: las de la Pokédex más las de los Pokémon que tiene (equipo, cajas y
	/// guardería). Una mega o una forma cuenta como su especie; un huevo no cuenta.
	/// </summary>
	public int GetCaughtSpeciesCount()
	{
		if (_current == null)
			return 0;
		CharacterState c = _current.Character;
		return c.Party.Concat(c.Daycare.Slots).Concat(c.Boxes.SelectMany(b => b.Slots))
			.Where(p => p is { IsEgg: false }).Select(p => p.Species)
			.Concat(c.Pokedex.Caught).Distinct().Count();
	}

	public string GetPlayerCharacter() => _current?.PlayerCharacter ?? "";

	public string GetStoryId() => _current?.StoryId ?? "";

	/// <summary>IDs del entrenador de la partida: <c>trainer_id</c> (int) y <c>secret_trainer_id</c> (hex).</summary>
	public Godot.Collections.Dictionary GetTrainerIds()
	{
		if (_current == null)
			return new();
		return new()
		{
			["trainer_id"] = _current.Character.TrainerId,
			["secret_trainer_id"] = _current.Character.SecretTrainerId,
		};
	}

	/// <summary>
	/// Cambia el personaje jugable dentro de la misma historia (time lapse: <c>cynthia_young</c> →
	/// <c>cynthia_grown</c>, <c>belium</c> → <c>cyrus</c>). Solo en memoria hasta Guardar. Rechaza (false y
	/// <see cref="LastError"/>) un personaje desconocido o de otra historia: la historia nunca cambia. Aún sin uso.
	/// </summary>
	public bool SetPlayerCharacter(string characterId)
	{
		if (_current == null)
		{
			LastError = "No hay partida cargada.";
			return false;
		}
		if (!PlayableCharacters.IsCharacter(characterId))
		{
			LastError = $"player_character «{characterId}» desconocido.";
			GD.PushError($"Partida: {LastError}");
			return false;
		}
		if (!PlayableCharacters.BelongsTo(characterId, _current.StoryId))
		{
			LastError = $"«{characterId}» no pertenece a la historia «{_current.StoryId}»; la historia no cambia a mitad de partida.";
			GD.PushError($"Partida: {LastError}");
			return false;
		}
		string before = _current.PlayerCharacter;
		_current.PlayerCharacter = characterId;
		NotifyPlayerCharacterIfChanged(before);
		return true;
	}

	// ---------------------------------------------------------------- historia (fachada SaveManager)
	// Solo memoria: se escriben con la partida al guardar. Los valores pasan por JSON (los números vuelven como float).

	public string GetChapterId() => _current?.Story.ChapterId ?? "";

	public Variant GetStoryFlag(string key, Variant defaultValue)
	{
		if (_current == null || string.IsNullOrEmpty(key) || !_current.Story.Flags.TryGetPropertyValue(key, out JsonNode node))
			return defaultValue;
		return ToVariant(node);
	}

	public bool SetStoryFlag(string key, Variant value)
	{
		if (_current == null || string.IsNullOrEmpty(key))
			return false;
		_current.Story.Flags[key] = ToJsonNode(value);
		return true;
	}

	public Godot.Collections.Dictionary GetStoryFlags() =>
		_current == null ? new() : ToVariant(_current.Story.Flags).AsGodotDictionary();

	/// <summary>Copia de <c>story.dialogues</c> (<c>areas</c> con NPC/capítulos y <c>history</c>).</summary>
	public Godot.Collections.Dictionary GetStoryDialogues() =>
		_current == null ? new() : ToVariant(_current.Story.Dialogues).AsGodotDictionary();

	public bool SetStoryDialogues(Godot.Collections.Dictionary dialogues)
	{
		if (_current == null || dialogues == null)
			return false;
		_current.Story.Dialogues = ToJsonNode(dialogues) as JsonObject ?? new JsonObject();
		return true;
	}

	/// <summary>Añade una CameraZone a <c>story.visited_zones</c>. Devuelve true si era nueva.</summary>
	public bool MarkZoneVisited(string zoneId)
	{
		if (_current == null || string.IsNullOrEmpty(zoneId) || _current.Story.VisitedZones.Contains(zoneId))
			return false;
		_current.Story.VisitedZones.Add(zoneId);
		return true;
	}

	private static JsonNode ToJsonNode(Variant value) => JsonNode.Parse(Json.Stringify(value));

	private static Variant ToVariant(JsonNode node) => Json.ParseString(node?.ToJsonString() ?? "null");

	public Godot.Collections.Dictionary GetLastLocationReport() => _binder.LastReport;

	public string GetDatPath() => _store.DatPath;

	/// <summary>Ruta del espejo <c>partida.json</c> (lo escribe el juego solo en desarrollo; también el conversor).</summary>
	public string GetJsonPath() => _store.JsonPath;

	/// <summary>Desde GDScript: true si este proceso escribe el espejo <c>partida.json</c> (<see cref="JsonMirrorEnabled"/>).</summary>
	public bool IsJsonMirrorEnabled() => _store.WriteJsonMirror;

	public string GetSaveDirectory() => _store.Directory;

	/// <summary>Pruebas: usar otra carpeta (ruta absoluta o <c>user://…</c>). No carga nada; llamar luego a LoadOrCreate.</summary>
	public void SetSaveDirectory(string directory)
	{
		_store = new SaveStore(ProjectSettings.GlobalizePath(directory), JsonMirrorEnabled);
	}

	/// <summary>Pruebas: borra la partida de la carpeta actual (.dat, .json y .tmp) y la quita de memoria.</summary>
	public void DeleteSaveFiles()
	{
		_store.Delete();
		_current = null;
		ResetSession();
	}

	private void ResetSession()
	{
		_sessionSeconds = 0;
		_sessionActive = false;
	}

	// ---------------------------------------------------------------- conversor (Tools/Save)

	/// <summary>Lee un .json de partida, lo valida y lo escribe como .dat. Devuelve "" o el error.</summary>
	public string ConvertJsonToDat(string jsonPath, string datPath)
	{
		try
		{
			byte[] bytes = File.ReadAllBytes(ProjectSettings.GlobalizePath(jsonPath));
			SaveFile save = SaveJson.Parse(bytes);
			string target = ProjectSettings.GlobalizePath(datPath);
			Directory.CreateDirectory(Path.GetDirectoryName(target)!);
			SaveStore.WriteAtomic(target, SaveCodec.Encode(SaveJson.ToUtf8(save), save.FormatVersion));
			return "";
		}
		catch (Exception e)
		{
			return e.Message;
		}
	}

	/// <summary>Lee un .dat (comprueba la firma) y lo escribe como .json legible. Devuelve "" o el error.</summary>
	public string ConvertDatToJson(string datPath, string jsonPath)
	{
		try
		{
			SaveFile save = SaveStore.ReadDatFile(ProjectSettings.GlobalizePath(datPath));
			string target = ProjectSettings.GlobalizePath(jsonPath);
			Directory.CreateDirectory(Path.GetDirectoryName(target)!);
			SaveStore.WriteAtomic(target, SaveJson.ToUtf8(save));
			return "";
		}
		catch (Exception e)
		{
			return e.Message;
		}
	}

	/// <summary>Comprueba un .dat sin escribir nada. Devuelve "" si es válido o el motivo.</summary>
	public string VerifyDat(string datPath)
	{
		try
		{
			SaveStore.ReadDatFile(ProjectSettings.GlobalizePath(datPath));
			return "";
		}
		catch (Exception e)
		{
			return e.Message;
		}
	}
}
