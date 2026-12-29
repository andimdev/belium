using System.Collections.Generic;
using Belium.Pokemon.Appearance;
using Belium.Pokemon.Playback;
using Belium.Pokemon.Species;
using Godot;

namespace Belium.Pokemon;

/// <summary>
/// Nodo genérico de Pokémon 3D. Dos formas de usarlo:
/// <list type="bullet">
/// <item><see cref="SpeciesId"/> (<c>pm0350</c>): lee <c>species/pm0350.json</c>, carga su modelo y entiende sus
/// roles de animación (<see cref="PlayAction"/> / <see cref="EndAction"/>).</item>
/// <item><see cref="ModelPath"/>: cualquier <c>.glb</c>, <c>.gltf</c> o escena, sin datos de especie; solo clips
/// por nombre (<see cref="PlayClip"/>).</item>
/// </list>
/// La carga va en segundo plano y se comparte entre instancias (<see cref="PokemonModelCache"/>). El nodo solo
/// coordina: los datos son de <see cref="PokemonSpeciesCatalog"/> y las acciones de <see cref="PokemonActionPlayer"/>.
/// No sabe nada de menús, seguidor ni combate.
/// </summary>
[Tool]
[GlobalClass]
public partial class PokemonView3D : Node3D
{
	/// <summary>Se emite cuando el modelo ya está instanciado como hijo.</summary>
	[Signal] public delegate void ModelLoadedEventHandler(Node3D model);

	/// <summary>Se emite si la ruta no existe o no es una escena.</summary>
	[Signal] public delegate void ModelLoadFailedEventHandler(string path);

	/// <summary>Se emite al terminar un clip que no es bucle (nombre tal como está en el AnimationPlayer).</summary>
	[Signal] public delegate void ClipFinishedEventHandler(StringName clip);

	/// <summary>Un rol por fases llegó a su <c>loop</c> (p. ej. el ataque está cargando).</summary>
	[Signal] public delegate void ActionLoopingEventHandler(string role);

	/// <summary>Un rol terminó del todo (tras su <c>end</c>, o un clip suelto sin bucle).</summary>
	[Signal] public delegate void ActionFinishedEventHandler(string role);

	private const string ModelNodeName = "Model";

	private string _speciesId = "";
	private string _gender = "";
	private int _form;
	private string _modelPath = "";
	private int _variantIndex;
	private string _loadingPath = "";
	private string _heldPath = "";	// ruta retenida en PokemonModelCache (se suelta al cambiar de modelo o al borrarse)

	/// <summary>
	/// Especie (<c>pm0350</c>). Al asignarla se lee su json y, si <see cref="ModelPath"/> está vacío o era el de otra
	/// especie, se usa el modelo de la especie.
	/// </summary>
	[Export]
	public string SpeciesId
	{
		get => _speciesId;
		set
		{
			if (_speciesId == value)
				return;
			string previousModel = SpeciesData?.Visual.ModelPath ?? "";
			_speciesId = value ?? "";
			SpeciesData = PokemonSpeciesCatalog.GetForm(_speciesId, _form);
			if (SpeciesData != null && (_modelPath.Length == 0 || _modelPath == previousModel))
				_modelPath = SpeciesData.Visual.ModelPath;
			ApplyGender();
			if (IsInsideTree())
				Reload();
		}
	}

	/// <summary>
	/// Forma del ejemplar (<c>form</c> del guardado, <c>forms.list[].index</c> del json). Cambia los datos de especie
	/// (roles, overworld…) y la variante del modelo si la forma trae <c>visual.model_variant</c>, o el modelo entero si
	/// tiene el suyo (megas, p. ej. 51 = <c>pm0003_51</c>). Para cambiar a la vez de especie y de forma, usar
	/// <see cref="ShowSpecies"/>.
	/// </summary>
	[Export(PropertyHint.Range, "0,99,1")]
	public int Form
	{
		get => _form;
		set
		{
			value = Mathf.Max(0, value);
			if (_form == value)
				return;
			_form = value;
			if (_speciesId.Length == 0)
				return;
			string previousModel = SpeciesData?.Visual.ModelPath ?? "";
			SpeciesData = PokemonSpeciesCatalog.GetForm(_speciesId, _form);
			string model = SpeciesData?.Visual.ModelPath ?? "";
			bool ownModel = model.Length > 0 && model != previousModel && _modelPath == previousModel;
			if (!ownModel)
				_actions?.SetVisual(ActiveVisual);	// los roles de la forma nueva, antes de cambiar de variante
			ApplyGender();
			if (ownModel)
				ModelPath = model;	// la forma trae su propio glb: sus roles empiezan al cargarlo
			else
				SetupLight();
		}
	}

	/// <summary>
	/// Sexo del ejemplar (<c>male</c>, <c>female</c> o vacío). Con datos de especie elige la variante del modelo
	/// según <c>visual.model_variants</c>; sin ellos no hace nada.
	/// </summary>
	[Export(PropertyHint.Enum, ",male,female")]
	public string Gender
	{
		get => _gender;
		set
		{
			_gender = value ?? "";
			ApplyGender();
		}
	}

	/// <summary>Modelo a mostrar: <c>res://…/pm0350.glb</c>, un <c>.gltf</c> o una escena. Vacío = nada.</summary>
	[Export(PropertyHint.File, "*.glb,*.gltf,*.tscn,*.scn")]
	public string ModelPath
	{
		get => _modelPath;
		set
		{
			if (_modelPath == value)
				return;
			_modelPath = value ?? "";
			if (IsInsideTree())
				Reload();
		}
	}

	/// <summary>
	/// Variante visible cuando el modelo trae varias (macho/hembra o formas, una por esqueleto, ordenadas por el
	/// nombre del nodo padre). Con una sola variante no hace nada. <see cref="Gender"/> la fija si hay especie.
	/// </summary>
	[Export(PropertyHint.Range, "0,8,1")]
	public int VariantIndex
	{
		get => _variantIndex;
		set
		{
			_variantIndex = Mathf.Max(0, value);
			if (Model != null)
				ApplyVariant();
		}
	}

	/// <summary>
	/// Colores shiny: aplica la paleta <c>palettes/pmXXXX_shiny.tres</c> que está junto al modelo (la generan
	/// <c>Tools/Pokemon/make_shiny_textures.py</c> desde los renders de Pokémon HOME). Sin paleta no cambia nada.
	/// </summary>
	[Export]
	public bool Shiny
	{
		get => _shiny;
		set
		{
			if (_shiny == value)
				return;
			_shiny = value;
			if (Model != null)
				ApplyShiny();
		}
	}
	private bool _shiny;
	private PokemonColorFit _colorFit;
	private string _spawnedPath = "";

	/// <summary>True si el modelo cargado tiene ahora mismo los colores shiny puestos.</summary>
	public bool IsShinyApplied { get; private set; }

	/// <summary>Rol que empieza al cargar, si hay datos de especie. Vacío = ninguno.</summary>
	[Export] public string AutoplayAction { get; set; } = "wait";

	/// <summary>Clip que empieza al cargar si no hay datos de especie (nombre completo o final).</summary>
	[Export] public string AutoplayClip { get; set; } = "defaultwait01_loop";

	/// <summary>Velocidad de todas las animaciones (1 = normal).</summary>
	[Export(PropertyHint.Range, "0,4,0.05")]
	public float AnimationSpeed
	{
		get => _animationSpeed;
		set
		{
			_animationSpeed = value;
			if (Animations != null)
				Animations.SpeedScale = value;
		}
	}
	private float _animationSpeed = 1f;

	/// <summary>
	/// Pestañeo automático cada <see cref="BlinkIntervalMin"/>–<see cref="BlinkIntervalMax"/> s (rol <c>eye</c>, o el
	/// clip <c>eye01</c> sin especie). Se mezcla encima de cualquier animación: solo mueve los huesos que el clip de
	/// pestañeo anima de verdad (párpados). Durante <see cref="NoBlinkRoles"/> (idle, dormir, descansar, debilitado)
	/// no pestañea y el contador vuelve a empezar. Sin efecto en el editor o si el Pokémon no tiene ese clip.
	/// </summary>
	[Export] public bool AutoBlink { get; set; } = true;
	[Export(PropertyHint.Range, "1,30,0.5")] public float BlinkIntervalMin { get; set; } = 5f;
	[Export(PropertyHint.Range, "1,30,0.5")] public float BlinkIntervalMax { get; set; } = 10f;

	/// <summary>Roles durante los que no pestañea (y el contador se reinicia).</summary>
	public static readonly HashSet<string> NoBlinkRoles = new() { "idle_1", "idle_2", "sleep", "rest", "faint", "eye" };

	/// <summary>El modelo tiene un pestañeo utilizable (clip con párpados que se mueven).</summary>
	public bool CanBlink => _blinkPlayer != null && IsInstanceValid(_blinkPlayer);

	/// <summary>Está pestañeando ahora.</summary>
	public bool IsBlinking => CanBlink && _blinkPlayer.IsPlaying();

	/// <summary>Pistas del clip de pestañeo que se usan (huesos que se mueven; pruebas).</summary>
	public int BlinkTrackCount { get; private set; }

	/// <summary>Segundos que faltan para el próximo pestañeo (pruebas).</summary>
	public double BlinkCountdown => _blinkIn;

	/// <summary>Pestañeos hechos desde que se cargó el modelo (pruebas).</summary>
	public int BlinkCount { get; private set; }

	/// <summary>
	/// Da luz a su alrededor, a cualquier hora, si su especie la tiene (<c>visual.light</c>). En los menús, false.
	/// </summary>
	[Export] public bool EmitsMapLight { get; set; } = true;

	/// <summary>
	/// Hacia quién se adelanta esa luz para alumbrarle el camino (el seguidor pone aquí al jugador). Null = alrededor del Pokémon.
	/// </summary>
	public Node3D LightFocus
	{
		get => _lightFocus;
		set
		{
			_lightFocus = value;
			if (IsInstanceValid(_light))
				_light.Focus = value;
		}
	}

	/// <summary>En el juego, true carga en segundo plano. En el editor siempre se carga al momento.</summary>
	[Export] public bool LoadInBackground { get; set; } = true;

	/// <summary>Datos de la especie, o null si no hay <see cref="SpeciesId"/> o su json no existe.</summary>
	public PokemonSpecies SpeciesData { get; private set; }

	/// <summary>
	/// Usa los roles de vuelo (<c>visual.animations_flying</c>) en lugar de los de tierra. Sin efecto si la especie no tiene los dos
	/// juegos. Un rol en curso sigue con su clip: el nuevo empieza al pedirlo. No sube el modelo; eso es cosa de quien lo usa.
	/// </summary>
	public bool Flying
	{
		get => _flying;
		set
		{
			if (_flying == value)
				return;
			_flying = value;
			_actions?.SetVisual(ActiveVisual);
		}
	}
	private bool _flying;

	/// <summary>Bloque <c>visual</c> con los roles que se usan ahora, de tierra o de vuelo (<see cref="Flying"/>). Null sin especie.</summary>
	public PokemonVisualData ActiveVisual => _flying ? SpeciesData?.Visual.ToFlying() : SpeciesData?.Visual;

	/// <summary>Raíz del modelo instanciado, o null si aún no hay.</summary>
	public Node3D Model { get; private set; }

	/// <summary>AnimationPlayer del modelo, o null si no trae animaciones.</summary>
	public AnimationPlayer Animations { get; private set; }

	/// <summary>True mientras se espera la carga en segundo plano.</summary>
	public bool IsLoading => _loadingPath.Length > 0;

	/// <summary>Rol en curso (vacío si no hay o si se usa <see cref="PlayClip"/>).</summary>
	public string CurrentAction => _actions?.CurrentRole ?? "";

	/// <summary>Fase del rol en curso: <c>None</c>, <c>Start</c>, <c>Main</c>, <c>Loop</c> o <c>End</c>.</summary>
	public string CurrentActionPhase => (_actions?.CurrentPhase ?? PokemonActionPlayer.Phase.None).ToString();

	private readonly PokemonFormSelector _variants = new();
	private readonly PokemonPaletteApplier _palette = new();
	private static readonly Dictionary<string, PokemonPalette> ShinyPalettes = new();
	private AnimationTree _overlayTree;
	private bool _overlayActive;
	private string _overlayClip = "";
	private string _overlayBaseClip = "";
	private double _overlayBaseStart;
	private double _overlayBaseTime;
	private double _overlayBaseLength;
	private bool _overlayBaseLoops;
	private double _overlayDuration;
	private double _overlayT;
	private float _overlayPeak;
	private PokemonActionPlayer _actions;
	private List<PokemonFlame3D> _fires = new();
	private PokemonLight3D _light;
	private Node3D _lightFocus;
	private string _pendingAction = "";
	private AnimationPlayer _blinkPlayer;	// hermano del AnimationPlayer del modelo; solo anima los párpados
	private double _blinkIn;
	private readonly RandomNumberGenerator _blinkRng = new();
	private const string BlinkAnimation = "blink";

	public override void _Ready()
	{
		SetProcess(false);
		Reload();
	}

	public override void _ExitTree()
	{
		_loadingPath = "";
		SetProcess(false);
	}

	/// <summary>
	/// Cambia especie y forma de una vez. Asignar <see cref="Form"/> y luego <see cref="SpeciesId"/> cargaría por el
	/// camino la forma nueva de la especie anterior (p. ej. Venusaur al pasar de su mega a otro Pokémon).
	/// </summary>
	public void ShowSpecies(string speciesId, int form)
	{
		if (_speciesId != speciesId)
			_form = Mathf.Max(0, form);	// los datos se leen al asignar la especie
		SpeciesId = speciesId;
		Form = form;
	}

	/// <summary>Cambia el modelo (igual que asignar <see cref="ModelPath"/>).</summary>
	public void Load(string path) => ModelPath = path;

	/// <summary>Vuelve a cargar el modelo de <see cref="ModelPath"/>.</summary>
	public void Reload()
	{
		ClearModel();
		_loadingPath = "";
		SetProcess(false);
		Hold(_modelPath);
		if (_modelPath.Length == 0)
			return;

		if (Engine.IsEditorHint() || !LoadInBackground || PokemonModelCache.Get(_modelPath) != null)
		{
			Spawn(_modelPath, PokemonModelCache.LoadNow(_modelPath));
			return;
		}

		if (!PokemonModelCache.Request(_modelPath))
		{
			Fail(_modelPath);
			return;
		}
		_loadingPath = _modelPath;
		SetProcess(true);
	}

	public override void _Process(double delta)
	{
		UpdateOverlay(delta);
		UpdateBlink(delta);
		if (_loadingPath.Length == 0)
		{
			if (!_overlayActive && !CanBlink)
				SetProcess(false);
			return;
		}
		switch (PokemonModelCache.Poll(_loadingPath))
		{
			case PokemonModelCache.Status.Loading:
				return;
			case PokemonModelCache.Status.Ready:
				string path = _loadingPath;
				_loadingPath = "";
				SetProcess(false);
				if (path == _modelPath)
					Spawn(path, PokemonModelCache.Get(path));
				break;
			default:
				string failed = _loadingPath;
				_loadingPath = "";
				SetProcess(false);
				Fail(failed);
				break;
		}
	}

	// ---- Roles de visual.animations ----

	/// <summary>True si la especie tiene ese rol con algún clip.</summary>
	public bool HasAction(string role) => ActiveVisual?.GetRole(role) != null;

	/// <summary>
	/// Empieza un rol de <c>visual.animations</c> (<c>walk</c>, <c>roar</c>, <c>sleep</c>…) con 0,15 s de mezcla.
	/// Un rol por fases se queda en su <c>loop</c> hasta <see cref="EndAction"/>. Si el modelo aún carga, empieza al
	/// terminar. False si la especie no tiene el rol.
	/// </summary>
	public bool PlayAction(string role) => PlayActionBlended(role, 0.15);

	/// <summary>Como <see cref="PlayAction"/>, con la mezcla en segundos.</summary>
	public bool PlayActionBlended(string role, double blendSeconds)
	{
		StopOverlay();
		if (!HasAction(role))
		{
			if (SpeciesData != null)
				GD.PushWarning($"PokemonView3D: {SpeciesData.SpeciesId} no tiene el rol «{role}».");
			return false;
		}
		if (_actions == null)
		{
			_pendingAction = role;	// el modelo aún no está
			return true;
		}
		return _actions.Play(role, blendSeconds);
	}

	/// <summary>Termina el rol en curso: reproduce su <c>end</c> y vuelve al reposo. False si no había rol.</summary>
	public bool EndAction() => EndActionBlended(0.15);

	/// <summary>Como <see cref="EndAction"/>, con la mezcla en segundos.</summary>
	public bool EndActionBlended(double blendSeconds) => _actions?.End(blendSeconds) ?? false;

	// ---- Clips sueltos (sirve también sin especie) ----

	/// <summary>Nombres de todos los clips del modelo (vacío si no hay modelo o no tiene animaciones).</summary>
	public string[] GetClipNames()
	{
		if (Animations == null)
			return System.Array.Empty<string>();
		var list = new List<string>();
		foreach (StringName name in Animations.GetAnimationList())
			list.Add(name);
		return list.ToArray();
	}

	/// <summary>Clip real para un nombre completo o su final (ver <see cref="PokemonClipResolver"/>). "" si no hay.</summary>
	public string FindClip(string name) => PokemonClipResolver.Resolve(Animations, name, VisibleVariantPrefix());

	/// <summary>Reproduce un clip con 0,15 s de mezcla, fuera de los roles. False si no existe.</summary>
	public bool PlayClip(string name) => PlayClipBlended(name, 0.15);

	/// <summary>
	/// Como <see cref="PlayClip"/>, con la mezcla en segundos (0 = corte seco). Nombre aparte porque GDScript no ve
	/// los parámetros opcionales ni las sobrecargas de C#.
	/// </summary>
	public bool PlayClipBlended(string name, double blendSeconds)
	{
		string clip = FindClip(name);
		if (clip.Length == 0)
			return false;
		StopOverlay();
		_actions?.Reset();
		Animations.Play(clip, blendSeconds);
		return true;
	}

	// ---- Capa encima del clip en curso (girar caminando) ----

	/// <summary>Hay un clip mezclándose encima del que se reproduce (<see cref="PlayOverlayClip"/>).</summary>
	public bool IsOverlayPlaying => _overlayActive;

	/// <summary>Peso actual de la capa (0..1; pruebas).</summary>
	public float OverlayWeight { get; private set; }

	/// <summary>Clip de la capa en curso (pruebas).</summary>
	public string OverlayClip => _overlayActive ? _overlayClip : "";

	/// <summary>
	/// Mezcla un clip de una vez (<paramref name="name"/>, p. ej. <c>turn_r090</c>) encima del clip en bucle que ya
	/// suena (walk, run…), sin cortarlo: dura <paramref name="duration"/> s, entra y sale suave y pesa como máximo
	/// <paramref name="peak"/>. Las piernas (huesos leg/foot/toe/thigh/knee/ankle) siguen con el clip de abajo, para
	/// que no pierda el paso. Usa un AnimationTree temporal; al terminar el AnimationPlayer sigue donde iba. Cualquier
	/// otra animación (rol o clip) corta la capa. False si no hay modelo, clip en curso o el clip pedido.
	/// </summary>
	public bool PlayOverlayClip(string name, double duration, float peak)
	{
		if (Animations == null || duration <= 0.01)
			return false;
		string overlay = FindClip(name);
		string baseClip = Animations.CurrentAnimation;
		if (overlay.Length == 0 || string.IsNullOrEmpty(baseClip))
			return false;
		StopOverlay();
		Animation overlayAnim = Animations.GetAnimation(overlay);
		Animation baseAnim = Animations.GetAnimation(baseClip);
		if (overlayAnim == null || baseAnim == null)
			return false;

		if (_overlayTree == null || !IsInstanceValid(_overlayTree))
		{
			// Hermano del AnimationPlayer: así su root_node («..») apunta al mismo sitio que el del reproductor.
			_overlayTree = new AnimationTree { Name = "OverlayTree", Active = false };
			Animations.GetParent().AddChild(_overlayTree);
		}
		_overlayTree.AnimPlayer = _overlayTree.GetPathTo(Animations);
		_overlayTree.RootNode = Animations.RootNode;
		_overlayTree.RootMotionTrack = Animations.RootMotionTrack;
		_overlayTree.CallbackModeProcess = Animations.CallbackModeProcess;

		var tree = new AnimationNodeBlendTree();
		tree.AddNode("base", new AnimationNodeAnimation { Animation = baseClip }, new Vector2(0, 0));
		tree.AddNode("base_seek", new AnimationNodeTimeSeek(), new Vector2(200, 0));
		tree.AddNode("base_scale", new AnimationNodeTimeScale(), new Vector2(400, 0));
		tree.AddNode("over", new AnimationNodeAnimation { Animation = overlay }, new Vector2(0, 200));
		tree.AddNode("over_seek", new AnimationNodeTimeSeek(), new Vector2(200, 200));
		tree.AddNode("over_scale", new AnimationNodeTimeScale(), new Vector2(400, 200));
		var blend = new AnimationNodeBlend2 { FilterEnabled = true };
		for (int i = 0; i < overlayAnim.GetTrackCount(); i++)
		{
			NodePath path = overlayAnim.TrackGetPath(i);
			string bone = path.GetSubNameCount() > 0 ? path.GetSubName(0) : "";
			if (!IsLegBone(bone))
				blend.SetFilterPath(path, true);
		}
		tree.AddNode("blend", blend, new Vector2(600, 100));
		tree.ConnectNode("base_seek", 0, "base");
		tree.ConnectNode("base_scale", 0, "base_seek");
		tree.ConnectNode("over_seek", 0, "over");
		tree.ConnectNode("over_scale", 0, "over_seek");
		tree.ConnectNode("blend", 0, "base_scale");
		tree.ConnectNode("blend", 1, "over_scale");
		tree.ConnectNode("output", 0, "blend");
		_overlayTree.TreeRoot = tree;

		_overlayClip = overlay;
		_overlayBaseClip = baseClip;
		_overlayBaseStart = Animations.CurrentAnimationPosition;
		_overlayBaseLength = baseAnim.Length;
		_overlayBaseLoops = baseAnim.LoopMode != Animation.LoopModeEnum.None;
		_overlayDuration = duration;
		_overlayPeak = Mathf.Clamp(peak, 0f, 1f);
		_overlayT = 0;
		_overlayBaseTime = 0;
		OverlayWeight = 0f;

		_overlayTree.Set("parameters/base_seek/seek_request", _overlayBaseStart);
		_overlayTree.Set("parameters/over_seek/seek_request", 0.0);
		_overlayTree.Set("parameters/base_scale/scale", Animations.SpeedScale);
		_overlayTree.Set("parameters/over_scale/scale", overlayAnim.Length / duration);
		_overlayTree.Set("parameters/blend/blend_amount", 0f);
		Animations.Active = false;	// el árbol pone la pose mientras dure
		_overlayTree.Active = true;
		_overlayActive = true;
		SetProcess(true);
		return true;
	}

	/// <summary>Quita la capa y devuelve el control al AnimationPlayer, en el punto del clip de abajo donde iba.</summary>
	public void StopOverlay()
	{
		if (!_overlayActive)
			return;
		_overlayActive = false;
		OverlayWeight = 0f;
		if (_overlayTree != null && IsInstanceValid(_overlayTree))
			_overlayTree.Active = false;
		if (Animations == null || !IsInstanceValid(Animations))
			return;
		Animations.Active = true;
		if (Animations.CurrentAnimation == _overlayBaseClip && _overlayBaseLength > 0)
		{
			double position = _overlayBaseStart + _overlayBaseTime;
			position = _overlayBaseLoops ? position % _overlayBaseLength : System.Math.Min(position, _overlayBaseLength);
			Animations.Seek(position, true);
		}
	}

	private static bool IsLegBone(string bone)
	{
		string b = bone.ToLowerInvariant();
		return b.Contains("leg") || b.Contains("foot") || b.Contains("toe") || b.Contains("thigh") || b.Contains("knee")
			|| b.Contains("ankle") || b.Contains("hip");
	}

	private void UpdateOverlay(double delta)
	{
		if (!_overlayActive)
			return;
		if (_overlayTree == null || !IsInstanceValid(_overlayTree) || Animations == null || !IsInstanceValid(Animations))
		{
			_overlayActive = false;
			return;
		}
		float speed = Animations.SpeedScale;
		_overlayT += delta;
		_overlayBaseTime += delta * speed;
		float t = (float)(_overlayT / _overlayDuration);
		// Entra en el primer 25 % y sale en el último 30 %: sin saltos al empezar ni al terminar.
		OverlayWeight = _overlayPeak * Mathf.SmoothStep(0f, 0.25f, t) * (1f - Mathf.SmoothStep(0.7f, 1f, t));
		_overlayTree.Set("parameters/blend/blend_amount", OverlayWeight);
		_overlayTree.Set("parameters/base_scale/scale", speed);
		if (t >= 1f)
			StopOverlay();
	}

	// ---- Pestañeo ----

	/// <summary>Pestañea ahora (si puede) y vuelve a empezar el contador. False si el modelo no tiene pestañeo.</summary>
	public bool Blink()
	{
		if (!CanBlink)
			return false;
		// Último hermano: se aplica después del AnimationPlayer (y del árbol del giro), así sus párpados ganan.
		Node parent = _blinkPlayer.GetParent();
		parent.MoveChild(_blinkPlayer, parent.GetChildCount() - 1);
		_blinkPlayer.Stop();
		_blinkPlayer.Play(BlinkAnimation);
		BlinkCount++;
		ResetBlinkTimer();
		return true;
	}

	private void ResetBlinkTimer()
	{
		float min = Mathf.Max(0.5f, Mathf.Min(BlinkIntervalMin, BlinkIntervalMax));
		float max = Mathf.Max(min, BlinkIntervalMax);
		_blinkIn = _blinkRng.RandfRange(min, max);
	}

	private void UpdateBlink(double delta)
	{
		if (!CanBlink || !AutoBlink)
			return;
		if (NoBlinkRoles.Contains(CurrentAction))
		{
			// En idle, durmiendo… los ojos los lleva su propio clip: sin pestañeo y el contador vuelve a empezar.
			if (_blinkPlayer.IsPlaying())
				_blinkPlayer.Stop();
			ResetBlinkTimer();
			return;
		}
		if (_blinkPlayer.IsPlaying() || !IsVisibleInTree())
			return;
		_blinkIn -= delta;
		if (_blinkIn <= 0)
			Blink();
	}

	/// <summary>
	/// Prepara el pestañeo del modelo: copia del clip de pestañeo solo con las pistas que cambian (los párpados; el
	/// glb trae todas las pistas muestreadas, quietas), en un AnimationPlayer propio hermano del del modelo.
	/// </summary>
	private void SetupBlink()
	{
		if (_blinkPlayer != null && IsInstanceValid(_blinkPlayer))
			_blinkPlayer.QueueFree();
		_blinkPlayer = null;
		BlinkTrackCount = 0;
		if (Engine.IsEditorHint() || Animations == null || !IsInstanceValid(Animations))
			return;
		string name = "eye01";
		PokemonAnimationRole role = SpeciesData?.Visual.GetRole("eye");
		if (role != null)
			name = role.Main ?? role.Loop ?? role.Start ?? name;
		else if (SpeciesData != null && SpeciesData.Visual.Animations.ContainsKey("eye"))
			return;	// la especie dice que no tiene (null)
		string clip = FindClip(name);
		if (clip.Length == 0)
			return;
		Animation source = Animations.GetAnimation(clip);
		if (source == null)
			return;
		var blink = (Animation)source.Duplicate(true);
		blink.LoopMode = Animation.LoopModeEnum.None;
		for (int i = blink.GetTrackCount() - 1; i >= 0; i--)
		{
			if (!TrackMoves(blink, i) || IsRootMotionTrack(blink.TrackGetPath(i)))
				blink.RemoveTrack(i);
		}
		if (blink.GetTrackCount() == 0)
			return;	// p. ej. ojos por textura: el glb no trae nada que mover
		var library = new AnimationLibrary();
		library.AddAnimation(BlinkAnimation, blink);
		_blinkPlayer = new AnimationPlayer
		{
			Name = "BlinkPlayer",
			RootNode = Animations.RootNode,
			CallbackModeProcess = Animations.CallbackModeProcess,
			Deterministic = false,
		};
		_blinkPlayer.AddAnimationLibrary("", library);
		Animations.GetParent().AddChild(_blinkPlayer);
		_blinkPlayer.SpeedScale = 1f;
		BlinkTrackCount = blink.GetTrackCount();
		BlinkCount = 0;
		ResetBlinkTimer();
		SetProcess(true);
	}

	private bool IsRootMotionTrack(NodePath path)
	{
		string root = Animations.RootMotionTrack.ToString();
		return root.Length > 0 && path.ToString() == root;
	}

	/// <summary>True si la pista tiene al menos dos claves distintas (se mueve).</summary>
	private static bool TrackMoves(Animation anim, int track)
	{
		int count = anim.TrackGetKeyCount(track);
		if (count < 2)
			return false;
		Variant first = anim.TrackGetKeyValue(track, 0);
		for (int k = 1; k < count; k++)
		{
			Variant v = anim.TrackGetKeyValue(track, k);
			switch (first.VariantType)
			{
				case Variant.Type.Quaternion:
					if (!first.AsQuaternion().IsEqualApprox(v.AsQuaternion()) && Mathf.Abs(first.AsQuaternion().Dot(v.AsQuaternion())) < 0.99999f)
						return true;
					break;
				case Variant.Type.Vector3:
					if (first.AsVector3().DistanceTo(v.AsVector3()) > 1e-4f)
						return true;
					break;
				case Variant.Type.Float:
					if (Mathf.Abs(first.AsSingle() - v.AsSingle()) > 1e-4f)
						return true;
					break;
				default:
					if (!first.Equals(v))
						return true;
					break;
			}
		}
		return false;
	}

	/// <summary>Duración en segundos de un clip (ver <see cref="FindClip"/>), o 0 si no existe.</summary>
	public double GetClipLength(string name)
	{
		string clip = FindClip(name);
		return clip.Length == 0 ? 0 : Animations.GetAnimation(clip).Length;
	}

	/// <summary>Primer AnimationPlayer bajo <paramref name="root"/> (incluido), o null.</summary>
	public static AnimationPlayer FindAnimationPlayer(Node root)
	{
		if (root is AnimationPlayer player)
			return player;
		foreach (Node child in root.GetChildren())
		{
			AnimationPlayer found = FindAnimationPlayer(child);
			if (found != null)
				return found;
		}
		return null;
	}

	/// <summary>Nombre de clip sin la extensión de origen (<c>.gfbanm</c> o <c>_gfbanm</c>).</summary>
	public static string CleanClipName(string name) => PokemonClipResolver.Clean(name);

	// ---- Interno ----

	private void Spawn(string path, PackedScene scene)
	{
		if (scene == null)
		{
			Fail(path);
			return;
		}
		ClearModel();
		Node instance = scene.Instantiate();
		if (instance is not Node3D model)
		{
			instance.Free();
			GD.PushWarning($"PokemonView3D: la raíz de {path} no es un Node3D.");
			Fail(path);
			return;
		}
		model.Name = ModelNodeName;
		AddChild(model);	// sin Owner: no se guarda dentro de la escena que usa este nodo
		Model = model;
		_spawnedPath = path;
		IsShinyApplied = false;
		Animations = FindAnimationPlayer(model);
		if (Animations != null)
		{
			Animations.SpeedScale = _animationSpeed;
			Animations.AnimationFinished += OnAnimationFinished;
			if (SpeciesData != null)
			{
				_actions = new PokemonActionPlayer(Animations, ActiveVisual, FindClip);
				_actions.Looping += OnActionLooping;
				_actions.Finished += OnActionFinished;
			}
		}
		_variants.Show(Model, _variantIndex);
		ApplyShiny();
		StartAutoplay();
		SetupBlink();
		_fires = PokemonFlame3D.Attach(this, model);	// humo, pavesas y luz si el modelo tiene llamas
		SetupLight();
		_colorFit = PokemonColorFit.Attach(this, model);	// el cielo no le lava el color
		_colorFit?.SetVariant(path.GetFile().GetBaseName(), _shiny);
		EmitSignal(SignalName.ModelLoaded, model);
	}

	/// <summary>Luz de <c>visual.light</c> para el modelo cargado (cambia con la especie y la forma).</summary>
	private void SetupLight()
	{
		if (IsInstanceValid(_light))
			_light.QueueFree();
		_light = Model != null && EmitsMapLight ? PokemonLight3D.Attach(this, Model, SpeciesData?.Visual.Light, _fires) : null;
		if (_light != null)
			_light.Focus = _lightFocus;
	}

	private void StartAutoplay()
	{
		string pending = _pendingAction;
		_pendingAction = "";
		if (_actions != null)
		{
			if (pending.Length > 0 && _actions.Play(pending, 0))
				return;
			if (!string.IsNullOrEmpty(AutoplayAction) && _actions.Play(AutoplayAction, 0))
				return;
		}
		if (!string.IsNullOrEmpty(AutoplayClip))
			PlayClipBlended(AutoplayClip, 0);
	}

	/// <summary>Ruta de la paleta shiny del modelo: <c>&lt;carpeta del glb&gt;/palettes/&lt;nombre&gt;_shiny.tres</c>.</summary>
	public static string ShinyPalettePath(string modelPath)
	{
		if (string.IsNullOrEmpty(modelPath))
			return "";
		return $"{modelPath.GetBaseDir()}/palettes/{modelPath.GetFile().GetBaseName()}_shiny.tres";
	}

	/// <summary>Paleta shiny de un modelo (se lee una vez por ruta), o null si no tiene.</summary>
	public static PokemonPalette GetShinyPalette(string modelPath)
	{
		string path = ShinyPalettePath(modelPath);
		if (path.Length == 0)
			return null;
		if (ShinyPalettes.TryGetValue(path, out PokemonPalette cached))
			return cached;
		PokemonPalette palette = ResourceLoader.Exists(path) ? ResourceLoader.Load<PokemonPalette>(path) : null;
		ShinyPalettes[path] = palette;
		return palette;
	}

	private void ApplyShiny()
	{
		if (Model == null)
			return;
		if (IsInstanceValid(_colorFit))
			_colorFit.SetVariant(_spawnedPath.GetFile().GetBaseName(), _shiny);
		PokemonPalette palette = _shiny ? GetShinyPalette(_spawnedPath) : null;
		if (palette == null && !IsShinyApplied)
			return;
		_palette.Apply(Model, palette);
		IsShinyApplied = palette != null;
	}

	private void ApplyGender()
	{
		if (SpeciesData == null || (!SpeciesData.Visual.GenderDifferences && SpeciesData.Visual.ModelVariant < 0))
			return;
		VariantIndex = SpeciesData.Visual.VariantFor(_gender);
	}

	private void ApplyVariant()
	{
		_variants.Show(Model, _variantIndex);
		SetupBlink();	// el clip de pestañeo es de la variante visible
		if (Animations == null || !Animations.IsPlaying())
			return;
		if (_actions != null && _actions.CurrentPhase != PokemonActionPlayer.Phase.None)
		{
			_actions.Refresh();
			return;
		}
		// Clip suelto de la variante anterior: pasar al equivalente de la nueva.
		PlayClipBlended(PokemonClipResolver.WithoutVariant(Animations.CurrentAnimation), 0);
	}

	private string VisibleVariantPrefix()
	{
		if (Model == null)
			return "";
		foreach (Skeleton3D skeleton in GetSkeletons(Model))
		{
			if (!skeleton.Visible)
				continue;
			// "pm0350_01_00_trmdl/Skeleton3D" → "pm0350_01_00"
			string parentName = skeleton.GetParent() is { } parent ? parent.Name : "";
			foreach (string candidate in new[] { (string)skeleton.Name, parentName })
			{
				string[] parts = candidate.Split('_', '.');
				if (parts.Length >= 3 && parts[0].StartsWith("pm"))
					return $"{parts[0]}_{parts[1]}_{parts[2]}";
			}
		}
		return "";
	}

	private static List<Skeleton3D> GetSkeletons(Node root)
	{
		var list = new List<Skeleton3D>();
		var stack = new Stack<Node>();
		stack.Push(root);
		while (stack.Count > 0)
		{
			Node node = stack.Pop();
			if (node is Skeleton3D skeleton)
				list.Add(skeleton);
			foreach (Node child in node.GetChildren())
				stack.Push(child);
		}
		return list;
	}

	private void OnAnimationFinished(StringName clip)
	{
		EmitSignal(SignalName.ClipFinished, clip);
		_actions?.OnClipFinished(clip);
	}

	private void OnActionLooping(string role) => EmitSignal(SignalName.ActionLooping, role);

	private void OnActionFinished(string role) => EmitSignal(SignalName.ActionFinished, role);

	private void ClearModel()
	{
		_overlayActive = false;
		_overlayTree = null;	// es hijo del modelo: se va con él
		_blinkPlayer = null;	// también
		BlinkTrackCount = 0;
		foreach (PokemonFlame3D fire in _fires)
			if (IsInstanceValid(fire))
				fire.QueueFree();
		_fires.Clear();
		if (IsInstanceValid(_light))
			_light.QueueFree();
		_light = null;
		if (IsInstanceValid(_colorFit))
			_colorFit.QueueFree();
		_colorFit = null;
		if (_actions != null)
		{
			_actions.Looping -= OnActionLooping;
			_actions.Finished -= OnActionFinished;
			_actions = null;
		}
		if (Model == null)
			return;
		if (Animations != null && IsInstanceValid(Animations))
			Animations.AnimationFinished -= OnAnimationFinished;
		RemoveChild(Model);
		Model.QueueFree();
		Model = null;
		IsShinyApplied = false;
		Animations = null;
	}

	public override void _Notification(int what)
	{
		if (what == NotificationPredelete)
			Hold("");
	}

	/// <summary>Retiene la ruta nueva antes de soltar la anterior (recargar la misma no la saca de la caché).</summary>
	private void Hold(string path)
	{
		if (path == _heldPath)
			return;
		PokemonModelCache.Acquire(path);
		PokemonModelCache.Release(_heldPath);
		_heldPath = path ?? "";
	}

	private void Fail(string path)
	{
		GD.PushWarning($"PokemonView3D: no se pudo cargar el modelo {path}.");
		EmitSignal(SignalName.ModelLoadFailed, path);
	}
}
