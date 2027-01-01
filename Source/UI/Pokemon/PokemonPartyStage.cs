using System;
using System.Collections.Generic;
using Belium.Graphics;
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
	private const float Fov = 28f;
	/// <summary>Parte del alto del escenario que ocupa el modelo.</summary>
	private const float HeightFill = 0.9f;
	/// <summary>Parte del ancho del escenario que puede ocupar como máximo.</summary>
	private const float WidthFill = 0.98f;
	/// <summary>Parte de medio alto que queda libre, como mínimo, por arriba y por abajo.</summary>
	private const float EdgeMargin = 0.012f;

	/// <summary>Con alto fijo, ancho máximo del modelo respecto al escenario (lo que sobra se recorta).</summary>
	private const float MaxOverflowWidth = 1.5f;
	/// <summary>Con alto fijo, inclinación de la cámara hacia abajo, en grados.</summary>
	private const float FixedPitch = 3f;

	private SubViewport _viewport;
	private Node3D _turntable;
	private PokemonView3D _view;
	private Camera3D _camera;
	private AudioStreamPlayer _cry;

	private string _shownKey = "";
	private float _yaw;
	private float _targetYaw;
	private float _initialYaw;
	private bool _pressing;
	private float _dragDistance;
	private Tween _fade;

	public PokemonView3D View => _view;

	/// <summary>
	/// Alto en píxeles con el que se ven todos los modelos, centrados en el escenario; las alas y colas que no quepan a lo
	/// ancho se recortan. 0 (submenú Pokémon): cada modelo se encuadra entero.
	/// </summary>
	public float FixedHeight { get; set; }

	/// <summary>Con alto fijo, rectángulo que ocupa el modelo en el escenario al encuadrarlo.</summary>
	public Rect2 ModelRect { get; private set; }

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
			Msaa3D = GraphicsQuality.Current.ModelMsaa,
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
		_view = new PokemonView3D { LoadInBackground = true, AutoplayAction = "wait", AutoplayClip = "", EmitsMapLight = false };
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
	public void ShowPokemon(string speciesId, string gender, float initialYaw) => ShowPokemonForm(speciesId, 0, gender, initialYaw);

	/// <summary>Igual que <see cref="ShowPokemon"/> con la forma del ejemplar (<c>form</c> del guardado).</summary>
	public void ShowPokemonForm(string speciesId, int form, string gender, float initialYaw) =>
		ShowPokemonShiny(speciesId, form, gender, false, initialYaw);

	/// <summary>Igual que <see cref="ShowPokemonForm"/> con la variante shiny del ejemplar.</summary>
	public void ShowPokemonShiny(string speciesId, int form, string gender, bool shiny, float initialYaw)
	{
		string key = $"{speciesId}/{form}/{gender}/{shiny}";
		if (key == _shownKey)
			return;
		_shownKey = key;
		_fade?.Kill();
		Modulate = new Color(1, 1, 1, 0);
		_yaw = _targetYaw = _initialYaw = initialYaw;
		_turntable.RotationDegrees = new Vector3(0, _yaw, 0);
		_cry.Stop();
		_cry.Stream = PokemonCryLibrary.GetCry(speciesId, form);
		_view.Gender = gender;
		_view.Shiny = shiny;
		_view.ShowSpecies(speciesId, form);
		if (_view.Model != null && !_view.IsLoading)
			OnModelLoaded(_view.Model);
	}

	/// <summary>Ese Pokémon es el que se muestra (o el que se está cargando).</summary>
	public bool IsShowing(string speciesId, int form, string gender, bool shiny) => _shownKey == $"{speciesId}/{form}/{gender}/{shiny}";

	/// <summary>Quita el modelo (equipo vacío).</summary>
	public void Clear()
	{
		_shownKey = "";
		_fade?.Kill();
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
					// En las cajas el ratón solo gira el modelo.
					if (_dragDistance < ClickSlop && FixedHeight <= 0f)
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
		After(0.08, model, () =>
		{
			// Con el juego cargando, el temporizador puede llegar antes que la primera pose (se mediría la de reposo:
			// los látigos de Bulbasaur, extendidos, miden más del doble que él). Se aplica ya y se mide en otro frame,
			// cuando los esqueletos han pasado la pose a las mallas.
			_view.Animations?.Advance(0);
			After(0.03, model, () =>
			{
				Frame();
				_fade?.Kill();
				_fade = CreateTween().SetPauseMode(Tween.TweenPauseMode.Process);
				_fade.TweenProperty(this, "modulate:a", 1f, 0.25f).SetTrans(Tween.TransitionType.Sine);
			});
		});
	}

	/// <summary>Ejecuta <paramref name="action"/> tras unos segundos si el modelo mostrado sigue siendo <paramref name="model"/>.</summary>
	private void After(double seconds, Node3D model, System.Action action) =>
		GetTree().CreateTimer(seconds, processAlways: true).Timeout += () =>
		{
			if (IsInstanceValid(this) && IsInsideTree() && _view.Model == model)
				action();
		};

	/// <summary>
	/// Coloca el modelo con el origen (el suelo) en y=0 y el eje de giro en su centro, y ajusta la cámara para que
	/// llene el escenario. Se mide con los huesos en la pose actual y no con la caja de las mallas: la caja de una
	/// malla con esqueleto es la de la pose de reposo (Milotic, estirado, mide varias veces más que enroscado). El alto
	/// sale de las mallas ya posadas (<see cref="PosedMeshTop"/>): hay partes sin hueso arriba, como el bulbo de Bulbasaur.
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

		if (FixedHeight > 0f && FrameFixedHeight())
			return;

		float height = Mathf.Max(PosedMeshTop() ?? b.End.Y, 0.01f);
		float width = Mathf.Max(b.Size.X, b.Size.Z);	// gira: vale el lado mayor
		Vector2 vp = _viewport.Size;
		float aspect = vp.Y > 0 ? vp.X / vp.Y : 1f;
		float tanHalf = Mathf.Tan(Mathf.DegToRad(Fov * 0.5f));
		// Alto: el modelo ocupa HeightFill del escenario (como Empoleon en la referencia). Ancho: solo limita si
		// un Pokémon muy largo no cabría de lado.
		float byHeight = height / (2f * tanHalf * HeightFill);
		float byWidth = width / (2f * tanHalf * aspect * WidthFill);
		float distance = Mathf.Max(byHeight, byWidth) + width * 0.2f;

		distance = FitVertically(height, distance, tanHalf);
		_camera.Position = new Vector3(0, height * 0.56f, distance);
		_camera.LookAt(new Vector3(0, height * 0.5f, 0), Vector3.Up);
		_camera.Near = Mathf.Max(0.01f, distance * 0.02f);
		_camera.Far = distance * 6f + 10f;
	}

	/// <summary>
	/// Aleja la cámara lo justo para que nada se corte por arriba ni por abajo en el giro inicial: unos pies muy adelantados
	/// (Dragonite, por su cola larga) quedan más cerca de la cámara y se ven más abajo. A los que ya caben no los cambia.
	/// </summary>
	private float FitVertically(float height, float distance, float tanHalf)
	{
		List<Vector3> points = PosedVertices(_turntable.GlobalTransform.AffineInverse());
		var yaw = new Basis(Vector3.Up, Mathf.DegToRad(_initialYaw));
		for (int i = 0; i < points.Count; i++)
			points[i] = yaw * points[i];
		float limit = tanHalf * (1f - EdgeMargin);
		for (int step = 0; step < 40; step++)
		{
			var camera = new Vector3(0, height * 0.56f, distance);
			Transform3D toCamera = new Transform3D(Basis.Identity, camera).LookingAt(new Vector3(0, height * 0.5f, 0), Vector3.Up).AffineInverse();
			bool fits = true;
			foreach (Vector3 point in points)
			{
				Vector3 p = toCamera * point;
				if (Mathf.Abs(p.Y) > -p.Z * limit)
				{
					fits = false;
					break;
				}
			}
			if (fits)
				break;
			distance *= 1.01f;
		}
		return distance;
	}

	/// <summary>
	/// Encuadre con <see cref="FixedHeight"/>: proyecta los vértices posados y busca la distancia con la que el modelo mide
	/// ese alto en pantalla. En vertical centra la silueta; el eje de giro pasa por el cuerpo (la mediana de los vértices:
	/// unas alas o una cola a un lado no lo desplazan), así que al girar no se mueve del sitio. Se encuadra siempre en la
	/// pose inicial, y la cámara no cambia al girar. False si no hay mallas posadas que medir (headless).
	/// </summary>
	private bool FrameFixedHeight()
	{
		var basis = new Basis(Vector3.Right, Mathf.DegToRad(-FixedPitch));
		List<Vector3> points = PosedVertices(_turntable.GlobalTransform.AffineInverse());
		if (points.Count == 0 || _viewport.Size.Y <= 0)
			return false;
		var axis = new Vector3(Median(points, p => p.X), 0, Median(points, p => p.Z));
		_view.Position -= axis;
		Basis toView = basis.Inverse() * new Basis(Vector3.Up, Mathf.DegToRad(_initialYaw));
		float radius = 0f;	// lo más que se acerca a la cámara al girar
		for (int i = 0; i < points.Count; i++)
		{
			Vector3 p = points[i] - axis;
			radius = Mathf.Max(radius, new Vector2(p.X, p.Z).Length());
			points[i] = toView * p;
		}

		Vector2 screen = _viewport.Size;
		float focal = screen.Y * 0.5f / Mathf.Tan(Mathf.DegToRad(Fov * 0.5f));	// píxeles por unidad a distancia 1
		float front = float.MinValue, back = float.MaxValue, low = float.MaxValue, high = float.MinValue;
		foreach (Vector3 p in points)
		{
			front = Mathf.Max(front, p.Z);
			back = Mathf.Min(back, p.Z);
			low = Mathf.Min(low, p.Y);
			high = Mathf.Max(high, p.Y);
		}
		float nearest = Mathf.Max(front, radius) + (high - low) * 0.25f;
		var camera = new Vector3(0, (low + high) * 0.5f, front + (high - low) * focal / FixedHeight);
		Rect2 rect = default;
		// La perspectiva agranda lo que está más cerca: unas pocas vueltas bastan para converger.
		for (int step = 0; step < 8; step++)
		{
			Vector2 min = Vector2.Inf, max = -Vector2.Inf;
			for (int i = 0; i < points.Count; i++)
			{
				float k = focal / (camera.Z - points[i].Z);
				var p = new Vector2((points[i].X - camera.X) * k, (camera.Y - points[i].Y) * k);
				min = min.Min(p);
				max = max.Max(p);
			}
			rect = new Rect2(min + screen * 0.5f, max - min);
			if (step == 7)
				break;
			float middle = (front + back) * 0.5f;
			float unit = (camera.Z - middle) / focal;
			camera.Y -= (min.Y + max.Y) * 0.5f * unit;
			float scale = Mathf.Max(rect.Size.Y / FixedHeight, rect.Size.X / (screen.X * MaxOverflowWidth));
			camera.Z = Mathf.Max(nearest, middle + (camera.Z - middle) * scale);
		}
		ModelRect = rect;
		_camera.Transform = new Transform3D(basis, basis * camera);
		_camera.Near = Mathf.Max(0.01f, (camera.Z - radius) * 0.1f);
		_camera.Far = (camera.Z + radius) * 4f + 10f;
		return true;
	}

	/// <summary>Mediana de una muestra de los vértices: ordenarlos todos se nota.</summary>
	private static float Median(List<Vector3> points, Func<Vector3, float> value)
	{
		const int sampling = 16;
		var sample = new float[(points.Count + sampling - 1) / sampling];
		for (int i = 0; i < sample.Length; i++)
			sample[i] = value(points[i * sampling]);
		Array.Sort(sample);
		return sample[sample.Length / 2];
	}

	/// <summary>Vértices de las mallas visibles en la pose actual, pasados del mundo del escenario por <paramref name="transform"/>.</summary>
	private List<Vector3> PosedVertices(Transform3D transform)
	{
		var points = new List<Vector3>();
		foreach (Node n in _view.Model.FindChildren("*", "MeshInstance3D", true, false))
		{
			if (n is not MeshInstance3D mesh || !mesh.IsVisibleInTree() || mesh.Mesh == null)
				continue;
			using SkinReference skin = mesh.GetSkinReference();
			if (skin == null || !skin.GetSkeleton().IsValid)
				continue;
			using ArrayMesh posed = mesh.BakeMeshFromCurrentSkeletonPose();
			if (posed == null)
				continue;
			Transform3D toView = transform * mesh.GlobalTransform;
			for (int s = 0; s < posed.GetSurfaceCount(); s++)
			{
				using Godot.Collections.Array arrays = posed.SurfaceGetArrays(s);
				foreach (Vector3 v in arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array())
					points.Add(toView * v);
			}
		}
		return points;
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

	/// <summary>
	/// Punto más alto de las mallas visibles en la pose actual, o null si no se puede calcular (sin esqueleto, o en
	/// headless, donde el servidor de render no guarda esqueletos).
	/// </summary>
	private float? PosedMeshTop()
	{
		Transform3D toTable = _turntable.GlobalTransform.AffineInverse();
		float? top = null;
		foreach (Node n in _view.Model.FindChildren("*", "MeshInstance3D", true, false))
		{
			if (n is not MeshInstance3D mesh || !mesh.IsVisibleInTree() || mesh.Mesh == null)
				continue;
			// using: si C# retiene la SkinReference hasta el cierre, se libera sin servidor de render y Godot falla.
			using SkinReference skin = mesh.GetSkinReference();
			if (skin == null || !skin.GetSkeleton().IsValid)
				continue;
			using ArrayMesh posed = mesh.BakeMeshFromCurrentSkeletonPose();
			if (posed == null)
				continue;
			float y = ((toTable * mesh.GlobalTransform) * posed.GetAabb()).End.Y;
			top = Mathf.Max(top ?? y, y);
		}
		return top;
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
