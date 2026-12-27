using Belium.Pokemon.Species;
using Belium.UI.Pokemon;
using Godot;

namespace Belium.UI.Boxes;

/// <summary>
/// Panel derecho del submenú de cajas, en dos tarjetas: arriba el modelo 3D (<see cref="PokemonPartyStage"/>), que acaba
/// donde acaba la caja, y debajo la ficha con Poké Ball, nivel, nombre, sexo y tipos del Pokémon que está bajo el cursor.
/// Un Pokémon shiny lleva su icono arriba a la derecha del modelo. En las cajas el modelo espera a que el cursor pare
/// (<see cref="ModelDelay"/>) y se carga en segundo plano: mientras, se ve la ficha con la tarjeta vacía.
/// Entra desde el borde derecho y vuelve a salir cuando el cursor deja a los Pokémon; oculto no dibuja nada.
/// </summary>
public partial class BoxModelPanel : Control
{
	private const float Inset = 6f;
	/// <summary>Alto de todos los modelos respecto al ancho de su tarjeta: el mismo para todos (pedido de Andi).</summary>
	private const float ModelHeight = 0.88f;
	private const float SlideSeconds = 0.2f;
	private const int Radius = 18;
	private const int NameSize = 30;
	private const int MinNameSize = 16;
	private const float TypeAspect = 200f / 44f;
	private const float MaxTypeWidth = 114f;
	private const float TypeGap = 6f;
	// Ficha: banda oscura con la Poké Ball y el nivel, corte en diagonal y, a la derecha, nombre y tipos.
	private const float AccentWidth = 52f;
	private const float AccentSlant = 16f;
	private const float StripeWidth = 5f;
	private const float InfoLeft = AccentWidth + AccentSlant + StripeWidth + 3f;
	private const float InfoRight = 12f;
	private const float GenderRadius = 11f;
	private const float ShinySize = 34f;
	private const double ModelDelay = 0.12;
	private static readonly StringName TopColor = "color_top";
	private static readonly StringName BottomColor = "color_bottom";
	private static readonly StringName RectSize = "rect_size";
	private static readonly StringName FloorY = "floor_y";
	private static readonly StringName CornerRadius = "corner_radius";

	private Control _body;
	private ColorRect _back;
	private ShaderMaterial _backMaterial;
	private PokemonPartyStage _stage;
	private Control _overlay;
	private Label _name;
	private PartySlotData _data;
	private Tween _slide;
	private float _openT;
	private float _modelHeight;
	private float _gap;
	private double _modelWait = -1;
	private BoxModelKeeper _keeper;

	/// <summary>El panel está abierto (o abriéndose).</summary>
	public bool IsOpen { get; private set; }

	/// <summary>Modelos de las cajas retenidos en memoria (pruebas).</summary>
	public int HeldModels => _keeper.HeldCount;

	/// <summary>Nombre del Pokémon de la ficha (pruebas).</summary>
	public string ShownName => _data?.Name ?? "";

	/// <summary>Rectángulo del icono de shiny en coordenadas del panel (vacío si no lo es).</summary>
	public Rect2 ShinyRect => IsShiny
		? new Rect2(ModelRect.End.X - Inset - 10f - ShinySize, ModelRect.Position.Y + Inset + 10f, ShinySize, ShinySize)
		: default;

	/// <summary>Escenario del modelo 3D.</summary>
	public PokemonPartyStage GetStage() => _stage;

	/// <summary>Tarjeta del modelo, en coordenadas del panel.</summary>
	public Rect2 ModelRect => new(0, 0, Size.X, _modelHeight);

	/// <summary>Ficha de datos, en coordenadas del panel.</summary>
	public Rect2 InfoRect => new(0, _modelHeight + _gap, Size.X, Size.Y - _modelHeight - _gap);

	/// <summary>Coloca el panel y su división: la tarjeta del modelo mide <paramref name="modelHeight"/> y la ficha, el resto.</summary>
	public void Place(Rect2 rect, float modelHeight, float gap)
	{
		_modelHeight = modelHeight;
		_gap = gap;
		Position = rect.Position;
		Size = rect.Size;
		Layout();
	}

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Ignore;
		_body = new Control { MouseFilter = MouseFilterEnum.Ignore, Visible = false };
		_body.Draw += DrawBody;
		AddChild(_body);
		_backMaterial = new ShaderMaterial { Shader = ResourceLoader.Load<Shader>("res://Shaders/UI/box_model_panel.gdshader") };
		_back = new ColorRect { Material = _backMaterial, MouseFilter = MouseFilterEnum.Ignore };
		_body.AddChild(_back);
		_stage = new PokemonPartyStage();
		_body.AddChild(_stage);
		_overlay = new Control { MouseFilter = MouseFilterEnum.Ignore, TextureFilter = TextureFilterEnum.LinearWithMipmaps };
		_overlay.Draw += DrawOverlay;
		_body.AddChild(_overlay);
		_name = new Label
		{
			LabelSettings = PartyTheme.Label(NameSize, PartyTheme.TextDark),
			HorizontalAlignment = HorizontalAlignment.Left,
			VerticalAlignment = VerticalAlignment.Center,
			ClipText = true,
			MouseFilter = MouseFilterEnum.Ignore,
		};
		_body.AddChild(_name);
		_keeper = new BoxModelKeeper();
		AddChild(_keeper);
	}

	/// <summary>Muestra un Pokémon. Con <paramref name="fromBox"/>, el modelo espera a que el cursor se detenga.</summary>
	public void ShowPokemon(PartySlotData data, bool fromBox = false)
	{
		_data = data;
		Color type = data.PrimaryTypeColor;
		_backMaterial.SetShaderParameter(TopColor, type.Darkened(0.68f));
		_backMaterial.SetShaderParameter(BottomColor, type.Darkened(0.08f));
		_name.Text = data.Name.ToUpperInvariant();
		LayoutName();
		_overlay.QueueRedraw();
		_modelWait = -1;
		if (data.Species == null || data.Instance.IsEgg)
			_stage.Clear();
		else if (!fromBox)
			ShowModel();
		else if (!_stage.IsShowing(data.Instance.Species, data.Instance.Form, data.GenderKey, data.Instance.Shiny))
		{
			_stage.Clear();	// nunca se ve el modelo anterior con la ficha nueva
			_modelWait = ModelDelay;
		}
		SetOpen(true);
	}

	public void HidePanel()
	{
		_modelWait = -1;
		SetOpen(false);
	}

	/// <summary>Suelta los modelos de las cajas al cerrar el submenú.</summary>
	public void ReleaseModels() => _keeper.Finish();

	public override void _Process(double delta)
	{
		if (_modelWait < 0)
			return;
		_modelWait -= delta;
		if (_modelWait >= 0)
			return;
		_keeper.Use(_data.Species.Visual.ModelPath ?? "");
		ShowModel();
	}

	private void ShowModel() => _stage.ShowPokemonShiny(_data.Instance.Species, _data.Instance.Form, _data.GenderKey,
		_data.Instance.Shiny, _data.Species.Visual.MenuYawDegrees);

	private void SetOpen(bool open)
	{
		if (IsOpen == open)
			return;
		IsOpen = open;
		_slide?.Kill();
		if (open)
			_body.Visible = true;
		_slide = CreateTween().SetPauseMode(Tween.TweenPauseMode.Process);
		_slide.TweenMethod(Callable.From<float>(SetOpenT), _openT, open ? 1f : 0f, SlideSeconds)
			.SetTrans(Tween.TransitionType.Cubic).SetEase(open ? Tween.EaseType.Out : Tween.EaseType.In);
		if (!open)
			_slide.TweenCallback(Callable.From(() => _body.Visible = false));
	}

	private void SetOpenT(float t)
	{
		_openT = t;
		// Cerrado queda fuera de la pantalla, más allá del margen derecho y de su sombra.
		_body.Position = new Vector2((1f - t) * (Size.X + 60f), 0);
	}

	private void Layout()
	{
		_body.Size = _overlay.Size = Size;
		_back.Position = new Vector2(Inset, Inset);
		_back.Size = ModelRect.Size - new Vector2(Inset, Inset) * 2f;
		_backMaterial.SetShaderParameter(RectSize, _back.Size);
		_backMaterial.SetShaderParameter(CornerRadius, Radius - Inset);
		// Todos miden lo mismo y van centrados, así que también pisan a la misma altura.
		_stage.FixedHeight = Mathf.Min(_back.Size.X * ModelHeight, _back.Size.Y * 0.8f);
		_backMaterial.SetShaderParameter(FloorY, 0.5f + (_stage.FixedHeight * 0.5f - 6f) / _back.Size.Y);
		_stage.Position = _back.Position;
		_stage.Size = _back.Size;
		LayoutName();
		SetOpenT(_openT);
		_body.QueueRedraw();
		_overlay.QueueRedraw();
	}

	/// <summary>El nombre ocupa lo que dejan libre el sexo, y encoge si no cabe.</summary>
	private void LayoutName()
	{
		Rect2 info = InfoRect;
		_name.Position = new Vector2(InfoLeft, info.Position.Y + 4);
		_name.Size = new Vector2(info.Size.X - InfoLeft - InfoRight - IconsWidth(), info.Size.Y * 0.5f);
		int size = NameSize;
		while (size > MinNameSize && PartyTheme.Font.GetStringSize(_name.Text, HorizontalAlignment.Left, -1, size).X > _name.Size.X)
			size--;
		_name.LabelSettings.FontSize = size;
	}

	private bool HasGender => _data?.GenderKey is "male" or "female";

	private bool IsShiny => _data != null && _data.Instance.Shiny && !_data.Instance.IsEgg;

	private float IconsWidth() => HasGender ? GenderRadius * 2f + 6f : 0f;

	private void DrawBody()
	{
		_body.DrawStyleBox(PartyTheme.RoundedPanel(PartyTheme.PanelWhite, Radius), ModelRect);
		_body.DrawStyleBox(PartyTheme.RoundedPanel(PartyTheme.PanelDark, Radius), InfoRect);
		Rect2 info = InfoRect;
		var white = new StyleBoxFlat { BgColor = PartyTheme.PanelWhite, CornerDetail = 10, AntiAliasing = true };
		white.CornerRadiusTopRight = white.CornerRadiusBottomRight = Radius;
		_body.DrawStyleBox(white, new Rect2(info.Position + new Vector2(AccentWidth, 0), info.Size - new Vector2(AccentWidth, 0)));
	}

	private void DrawOverlay()
	{
		if (_data == null)
			return;
		Rect2 info = InfoRect;
		float top = info.Position.Y;
		float bottom = info.End.Y;

		// Corte en diagonal de la banda oscura, rematado con una franja del color del tipo.
		_overlay.DrawColoredPolygon(new[]
		{
			new Vector2(AccentWidth - 2, top), new Vector2(AccentWidth + AccentSlant, top),
			new Vector2(AccentWidth, bottom), new Vector2(AccentWidth - 2, bottom),
		}, PartyTheme.PanelDark);
		_overlay.DrawColoredPolygon(new[]
		{
			new Vector2(AccentWidth + AccentSlant, top), new Vector2(AccentWidth + AccentSlant + StripeWidth, top),
			new Vector2(AccentWidth + StripeWidth, bottom), new Vector2(AccentWidth, bottom),
		}, _data.PrimaryTypeColor);

		const float accentCenter = AccentWidth * 0.5f + 2f;
		const int levelSize = 21;
		PartyTheme.DrawPokeBall(_overlay, new Vector2(accentCenter, top + info.Size.Y * 0.36f), 15, _data.IsFainted, ballId: _data.Instance.Ball);
		_overlay.DrawString(PartyTheme.Font, new Vector2(0, bottom - 11), $"Nv. {_data.Instance.Level}", HorizontalAlignment.Center,
			accentCenter * 2f, levelSize, PartyTheme.PanelWhite);

		float x = info.End.X - InfoRight;
		float nameY = _name.Position.Y + _name.Size.Y * 0.5f;
		if (HasGender)
			PartyTheme.DrawGender(_overlay, new Vector2(x - GenderRadius, nameY), GenderRadius, _data.GenderKey);
		if (IsShiny)
			PartyTheme.DrawShinyIcon(_overlay, ShinyRect.GetCenter(), ShinySize);

		_overlay.DrawRect(new Rect2(InfoLeft, top + info.Size.Y * 0.54f, info.End.X - InfoRight - InfoLeft, 1), new Color(PartyTheme.TextDark, 0.16f));

		float typeWidth = Mathf.Min(MaxTypeWidth, (info.Size.X - InfoLeft - InfoRight - TypeGap) * 0.5f);
		var typeSize = new Vector2(typeWidth, typeWidth / TypeAspect);
		float typeY = top + info.Size.Y * 0.76f - typeSize.Y * 0.5f;
		x = InfoLeft;
		for (int i = 0; i < Mathf.Min(_data.Types.Count, 2); i++)
		{
			Texture2D card = PartyTheme.TypeCard(PokemonTypeCatalog.Get(_data.Types[i])?.Resource);
			if (card != null)
				_overlay.DrawTextureRect(card, new Rect2(new Vector2(x, typeY), typeSize), false);
			x += typeWidth + TypeGap;
		}
	}
}
