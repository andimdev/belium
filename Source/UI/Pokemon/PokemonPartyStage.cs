using Belium.Pokemon;
using Godot;

namespace Belium.UI.Pokemon;

/// <summary>
/// Vista 3D del submenú Pokémon: un <see cref="SubViewport"/> con su propio mundo, luces, sombra de contacto y un
/// <see cref="PokemonView3D"/>. Encuadra el modelo con su caja, gira solo en horizontal (arrastrando con el ratón o con
/// <see cref="RotateInput"/>) y un clic sin arrastrar reproduce el rugido (rol <c>roar</c>).
/// </summary>
public partial class PokemonPartyStage : SubViewportContainer
{
	[Signal] public delegate void RoarStartedEventHandler();

	private const float DragDegreesPerPixel = 0.45f;
	private const float KeyDegreesPerSecond = 150f;
	private const float ClickSlop = 6f;
	private const string CryDirectory = "res://Resources/Pokemon/Audio";
	private const float Fov = 28f;
	/// <summary>Parte del alto del escenario que ocupa el modelo.</summary>
	private const float HeightFill = 0.9f;
	/// <summary>Parte del ancho del escenario que puede ocupar como máximo.</summary>
	private const float WidthFill = 0.98f;

	private SubViewport _viewport;
	private Node3D _turntable;
	private PokemonView3D _view;
	private Camera3D _camera;
	private AudioStreamPlayer _cry;

	private string _shownKey = "";
	private float _yaw;
	private float _targetYaw;
	private bool _pressing;
	private float _dragDistance;
	private Tween _fade;

	public PokemonView3D View => _view;

	public override void _Ready()
	{
		Stretch = true;
		MouseFilter = MouseFilterEnum.Stop;
		MouseDefaultCursorShape = CursorShape.PointingHand;
		Modulate = new Color(1, 1, 1, 0);

		_viewport = new SubViewport
		{
			TransparentBg = true,
			OwnWorld3D = true,
			Msaa3D = Viewport.Msaa.Msaa4X,
			HandleInputLocally = false,
			RenderTargetUpdateMode = SubViewport.UpdateMode.WhenVisible,
		};
		AddChild(_viewport);

		var env = new Godot.Environment
		{
			BackgroundMode = Godot.Environment.BGMode.ClearColor,
			AmbientLightSource = Godot.Environment.AmbientSource.Color,
			AmbientLightColor = new Color(0.82f, 0.86f, 0.95f),
			AmbientLightEnergy = 0.55f,
			TonemapMode = Godot.Environment.ToneMapper.Filmic,
		};
		_viewport.AddChild(new WorldEnvironment { Environment = env });

		_viewport.AddChild(new DirectionalLight3D
		{
			RotationDegrees = new Vector3(-38, -32, 0),
			LightEnergy = 1.25f,
			LightColor = new Color(1.0f, 0.97f, 0.92f),
		});
		_viewport.AddChild(new DirectionalLight3D
		{
			RotationDegrees = new Vector3(-12, 140, 0),
			LightEnergy = 0.55f,
			LightColor = new Color(0.62f, 0.78f, 1.0f),
		});

		_turntable = new Node3D();
		_viewport.AddChild(_turntable);
		_view = new PokemonView3D { LoadInBackground = true, AutoplayAction = "wait", AutoplayClip = "" };
		_view.ModelLoaded += OnModelLoaded;
		_turntable.AddChild(_view);

		// Grito del Pokémon (Resources/Pokemon/Audio/pmXXXX.ogg) a volumen completo, en su propio bus.
		_cry = new AudioStreamPlayer { Bus = "Pokemon_Sound", VolumeDb = 0f };
		AddChild(_cry);

		_camera = new Camera3D { Fov = Fov, Current = true, Position = new Vector3(0, 1, 6) };
		_viewport.AddChild(_camera);

		Resized += Frame;
	}

	/// <summary>Muestra un Pokémon (especie + sexo). Si ya es el mismo, no recarga.</summary>
	public void ShowPokemon(string speciesId, string gender, float initialYaw)
	{
		string key = $"{speciesId}/{gender}";
		if (key == _shownKey)
			return;
		_shownKey = key;
		_fade?.Kill();
		Modulate = new Color(1, 1, 1, 0);
		_yaw = _targetYaw = initialYaw;
		_turntable.RotationDegrees = new Vector3(0, _yaw, 0);
		string cryPath = $"{CryDirectory}/{speciesId}.ogg";
		_cry.Stop();
		_cry.Stream = ResourceLoader.Exists(cryPath) ? ResourceLoader.Load<AudioStream>(cryPath) : null;
		_view.Gender = gender;
		_view.SpeciesId = speciesId;
		if (_view.Model != null && !_view.IsLoading)
			OnModelLoaded(_view.Model);
	}

	/// <summary>Quita el modelo (equipo vacío).</summary>
	public void Clear()
	{
		_shownKey = "";
		_view.SpeciesId = "";
		_view.ModelPath = "";
		Modulate = new Color(1, 1, 1, 0);
	}

	/// <summary>Giro con teclado: -1 izquierda, 1 derecha, durante <paramref name="delta"/> segundos.</summary>
	public void RotateInput(float direction, double delta) => _targetYaw += direction * KeyDegreesPerSecond * (float)delta;

	/// <summary>Reproduce el rugido si no está sonando ya.</summary>
	public void Roar()
	{
		if (_view.Model == null || _view.CurrentAction == "roar")
			return;
		bool animated = _view.PlayAction("roar");
		if (_cry.Stream != null)
			_cry.Play();
		if (animated || _cry.Stream != null)
			EmitSignal(SignalName.RoarStarted);
	}

	public override void _Process(double delta)
	{
		float k = 1f - Mathf.Exp(-12f * (float)delta);
		_yaw = Mathf.Lerp(_yaw, _targetYaw, k);
		_turntable.RotationDegrees = new Vector3(0, _yaw, 0);
	}

	public override void _GuiInput(InputEvent e)
	{
		switch (e)
		{
			case InputEventMouseButton { ButtonIndex: MouseButton.Left } button:
				if (button.Pressed)
				{
					_pressing = true;
					_dragDistance = 0;
				}
				else if (_pressing)
				{
					_pressing = false;
					if (_dragDistance < ClickSlop)
						Roar();
				}
				AcceptEvent();
				break;
			case InputEventMouseMotion motion when _pressing:
				_dragDistance += Mathf.Abs(motion.Relative.X) + Mathf.Abs(motion.Relative.Y);
				_targetYaw += motion.Relative.X * DragDegreesPerPixel;
				AcceptEvent();
				break;
		}
	}

	private void OnModelLoaded(Node3D model)
	{
		// Esperar unos frames: la variante visible y la primera pose de «wait» tienen que estar aplicadas para medir.
		GetTree().CreateTimer(0.08, processAlways: true).Timeout += () =>
		{
			if (_view.Model != model)
				return;
			Frame();
			_fade?.Kill();
			_fade = CreateTween().SetPauseMode(Tween.TweenPauseMode.Process);
			_fade.TweenProperty(this, "modulate:a", 1f, 0.25f).SetTrans(Tween.TransitionType.Sine);
		};
	}

	/// <summary>
	/// Coloca el modelo con el origen (el suelo) en y=0 y el eje de giro en su centro, y ajusta la cámara para que
	/// llene el escenario. Se mide con los huesos en la pose actual y no con la caja de las mallas: la caja de una
	/// malla con esqueleto es la de la pose de reposo (Milotic, estirado, mide varias veces más que enroscado).
	/// </summary>
	private void Frame()
	{
		if (_view?.Model == null || !IsInsideTree())
			return;
		_view.Position = Vector3.Zero;
		Aabb? box = BonesBox() ?? MeshBox();
		if (box == null)
			return;
		Aabb b = box.Value;
		Vector3 center = b.GetCenter();
		_view.Position = new Vector3(-center.X, 0, -center.Z);

		float height = Mathf.Max(b.End.Y, 0.01f);
		float width = Mathf.Max(b.Size.X, b.Size.Z);	// gira: vale el lado mayor
		Vector2 vp = _viewport.Size;
		float aspect = vp.Y > 0 ? vp.X / vp.Y : 1f;
		float tanHalf = Mathf.Tan(Mathf.DegToRad(Fov * 0.5f));
		// Alto: el modelo ocupa HeightFill del escenario (como Empoleon en la referencia). Ancho: solo limita si
		// un Pokémon muy largo no cabría de lado.
		float byHeight = height / (2f * tanHalf * HeightFill);
		float byWidth = width / (2f * tanHalf * aspect * WidthFill);
		float distance = Mathf.Max(byHeight, byWidth) + width * 0.2f;

		_camera.Position = new Vector3(0, height * 0.56f, distance);
		_camera.LookAt(new Vector3(0, height * 0.5f, 0), Vector3.Up);
		_camera.Near = Mathf.Max(0.01f, distance * 0.02f);
		_camera.Far = distance * 6f + 10f;
	}

	/// <summary>Caja de los huesos de los esqueletos visibles, en el espacio del plato giratorio, con margen.</summary>
	private Aabb? BonesBox()
	{
		Transform3D toTable = _turntable.GlobalTransform.AffineInverse();
		Aabb? box = null;
		foreach (Node n in _view.Model.FindChildren("*", "Skeleton3D", true, false))
		{
			if (n is not Skeleton3D skeleton || !skeleton.IsVisibleInTree())
				continue;
			Transform3D toLocal = toTable * skeleton.GlobalTransform;
			for (int i = 0; i < skeleton.GetBoneCount(); i++)
			{
				Vector3 p = toLocal * skeleton.GetBoneGlobalPose(i).Origin;
				box = box?.Expand(p) ?? new Aabb(p, Vector3.Zero);
			}
		}
		if (box == null || box.Value.Size.Y <= 0.001f)
			return null;
		// Los huesos van por dentro: margen para el grosor del cuerpo y lo que asoma por encima del último hueso.
		Aabb b = box.Value;
		float pad = Mathf.Max(b.Size.X, Mathf.Max(b.Size.Y, b.Size.Z)) * 0.08f;
		return new Aabb(b.Position - new Vector3(pad, pad, pad), b.Size + new Vector3(pad * 2f, pad * 2.5f, pad * 2f));
	}

	/// <summary>Respaldo para modelos sin esqueleto: caja de las mallas visibles.</summary>
	private Aabb? MeshBox()
	{
		Transform3D toTable = _turntable.GlobalTransform.AffineInverse();
		Aabb? box = null;
		foreach (Node n in _view.Model.FindChildren("*", "MeshInstance3D", true, false))
		{
			if (n is not MeshInstance3D mesh || !mesh.IsVisibleInTree() || mesh.Mesh == null)
				continue;
			Aabb local = (toTable * mesh.GlobalTransform) * mesh.GetAabb();
			box = box?.Merge(local) ?? local;
		}
		return box;
	}
}
