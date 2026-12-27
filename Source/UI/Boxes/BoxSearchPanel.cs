using System;
using System.Collections.Generic;
using System.Linq;
using Belium.UI.Pokemon;
using Godot;

namespace Belium.UI.Boxes;

/// <summary>
/// Ventana de Buscar: desenfoca las cajas y pone un campo de texto en el centro con la lista de coincidencias debajo. Busca
/// 300 ms después de la última tecla, por mote y por especie, sin distinguir mayúsculas ni tildes.
///
/// Teclado: mientras está abierta el campo siempre tiene el foco, así que las letras se escriben y no llegan a las cajas.
/// Solo ↑/↓ y Re Pág/Av Pág (elegir un resultado), Enter (ir a él) y Esc (cerrar) tienen otra función. Con el ratón, un clic.
/// </summary>
public partial class BoxSearchPanel : Control
{
	[Signal] public delegate void CloseRequestedEventHandler();
	/// <summary>Se ha elegido un Pokémon de los resultados.</summary>
	[Signal] public delegate void PokemonChosenEventHandler(string uid);
	[Signal] public delegate void ResultsChangedEventHandler();

	private const double SearchDelay = 0.3;
	private const float PanelWidth = 660f;
	private const float PanelHeight = 520f;
	private const float FieldHeight = 60f;
	private const float Gap = 12f;
	private const float Pad = 14f;
	private const float StatusHeight = 32f;
	private const float Accent = 62f;
	private const int MaxLength = 24;
	private static readonly StringName Amount = "amount";

	private ColorRect _blur;
	private ShaderMaterial _blurMaterial;
	private Control _panel;
	private LineEdit _field;
	private BoxResultList _list;
	private IReadOnlyList<BoxResultList.Entry> _all = Array.Empty<BoxResultList.Entry>();
	private double _wait = -1;
	private string _searched = "";
	private bool _openingKeyHeld;
	private Tween _tween;

	public bool IsOpen { get; private set; }
	/// <summary>Hay texto escrito que aún no se ha buscado.</summary>
	public bool IsWaiting => _wait >= 0;
	public string Text => _field.Text;
	public BoxResultList GetList() => _list;
	/// <summary>Texto que se ve en lugar de la lista cuando está vacía.</summary>
	public string Message => _searched.Length == 0 ? "Escribe un nombre o un mote"
		: _list.Count == 0 ? $"No hay ningún Pokémon que coincida con «{_searched}»" : "";
	public Rect2 GetFieldRect() => new(_panel.GlobalPosition, new Vector2(_panel.Size.X, FieldHeight));
	public Rect2 GetListRect() => _list.GetGlobalRect();

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Stop;
		Visible = false;
		_blurMaterial = new ShaderMaterial { Shader = ResourceLoader.Load<Shader>("res://Shaders/UI/box_blur.gdshader") };
		_blur = new ColorRect { Material = _blurMaterial, MouseFilter = MouseFilterEnum.Ignore };
		_blur.SetAnchorsPreset(LayoutPreset.FullRect);
		AddChild(_blur);
		_panel = new Control { MouseFilter = MouseFilterEnum.Ignore };
		_panel.Draw += DrawPanel;
		AddChild(_panel);
		_field = new LineEdit
		{
			PlaceholderText = "Nombre o mote",
			MaxLength = MaxLength,
			Flat = true,
			CaretBlink = true,
			ContextMenuEnabled = false,
			FocusMode = FocusModeEnum.All,
		};
		_field.AddThemeFontOverride("font", PartyTheme.Font);
		_field.AddThemeFontSizeOverride("font_size", 32);
		_field.AddThemeColorOverride("font_color", PartyTheme.TextDark);
		_field.AddThemeColorOverride("font_placeholder_color", new Color(PartyTheme.TextMuted, 0.6f));
		_field.AddThemeColorOverride("caret_color", PartyTheme.Accent);
		_field.AddThemeColorOverride("selection_color", new Color(PartyTheme.Accent, 0.3f));
		_field.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
		_field.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
		_field.TextChanged += _ => _wait = SearchDelay;
		_panel.AddChild(_field);
		_list = new BoxResultList();
		_list.RowClicked += Choose;
		_panel.AddChild(_list);
		Resized += Layout;
		Layout();
	}

	/// <param name="byKey">Se abrió con una tecla: su repetición no debe escribirse en el campo.</param>
	public void Open(IReadOnlyList<BoxResultList.Entry> entries, bool byKey)
	{
		_all = entries;
		_openingKeyHeld = byKey;
		_field.Text = "";
		_wait = -1;
		_searched = "";
		_list.SetEntries(Array.Empty<BoxResultList.Entry>());
		IsOpen = Visible = true;
		_panel.QueueRedraw();
		Callable.From(Focus).CallDeferred();
		_tween?.Kill();
		_panel.Modulate = new Color(1, 1, 1, 0);
		_panel.Scale = new Vector2(0.97f, 0.97f);
		_tween = CreateTween().SetPauseMode(Tween.TweenPauseMode.Process).SetParallel();
		_tween.TweenMethod(Callable.From<float>(v => _blurMaterial.SetShaderParameter(Amount, v)), 0f, 1f, 0.18f);
		_tween.TweenProperty(_panel, "modulate:a", 1f, 0.16f);
		_tween.TweenProperty(_panel, "scale", Vector2.One, 0.18f).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
	}

	public void Close()
	{
		_tween?.Kill();
		_field.ReleaseFocus();
		IsOpen = Visible = false;
		_wait = -1;
		_all = Array.Empty<BoxResultList.Entry>();
		_list.SetEntries(_all);
	}

	/// <summary>Hay miniaturas nuevas.</summary>
	public void RefreshIcons()
	{
		if (IsOpen)
			_list.QueueRedraw();
	}

	public override void _Process(double delta)
	{
		if (!IsOpen)
			return;
		if (!_field.HasFocus() || !_field.IsEditing())
			Focus();
		if (_wait < 0)
			return;
		_wait -= delta;
		if (_wait < 0)
			Search();
	}

	/// <summary>Antes que el campo: teclas con otra función.</summary>
	public override void _Input(InputEvent e)
	{
		if (!IsOpen || e is not InputEventKey key)
			return;
		if (_openingKeyHeld)
		{
			_openingKeyHeld = key.Echo;
			if (key.Echo)
			{
				GetViewport().SetInputAsHandled();
				return;
			}
		}
		if (!key.Pressed)
			return;
		switch (key.PhysicalKeycode != Key.None ? key.PhysicalKeycode : key.Keycode)
		{
			case Key.Escape:
				if (!key.Echo)
					EmitSignal(SignalName.CloseRequested);
				break;
			case Key.Up: _list.MoveSelection(-1); break;
			case Key.Down: _list.MoveSelection(1); break;
			case Key.Pageup: _list.MoveSelection(-5); break;
			case Key.Pagedown: _list.MoveSelection(5); break;
			case Key.Enter or Key.KpEnter:
				if (key.Echo)
					break;
				if (IsWaiting)
				{
					// Lo que se ve aún es de lo escrito antes.
					_wait = -1;
					Search();
				}
				Choose(_list.Selected);
				break;
			case Key.Tab: break;
			default: return;
		}
		GetViewport().SetInputAsHandled();
	}

	private void Choose(int row)
	{
		if (row >= 0 && row < _list.Count)
			EmitSignal(SignalName.PokemonChosen, _list.GetRowUid(row));
	}

	private void Focus()
	{
		if (!IsOpen)
			return;
		_field.GrabFocus();
		_field.Edit();
	}

	/// <summary>Primero los que empiezan por el texto y luego los que lo contienen, en el orden de las cajas.</summary>
	private void Search()
	{
		_searched = _field.Text.Trim();
		string text = BoxText.ForSearch(_searched);
		var found = new List<BoxResultList.Entry>();
		if (text.Length > 0)
			found = _all.Where(p => p.NameKey.Contains(text) || p.SpeciesKey.Contains(text))
				.OrderByDescending(p => p.NameKey.StartsWith(text) || p.SpeciesKey.StartsWith(text)).ToList();
		_list.SetEntries(found);
		_panel.QueueRedraw();
		EmitSignal(SignalName.ResultsChanged);
	}

	private void Layout()
	{
		if (_panel == null)
			return;
		_panel.Size = new Vector2(Mathf.Min(PanelWidth, Size.X - 60f), Mathf.Min(PanelHeight, Size.Y - 40f));
		_panel.Position = ((Size - _panel.Size) * 0.5f).Floor();
		_panel.PivotOffset = _panel.Size * 0.5f;
		_field.Position = new Vector2(Accent + 26f, 4f);
		_field.Size = new Vector2(_panel.Size.X - Accent - 40f, FieldHeight - 8f);
		float top = FieldHeight + Gap;
		_list.Position = new Vector2(Pad, top + Pad + StatusHeight);
		_list.Size = new Vector2(_panel.Size.X - Pad * 2f, _panel.Size.Y - top - Pad * 2f - StatusHeight);
		_panel.QueueRedraw();
	}

	private void DrawPanel()
	{
		var field = new Rect2(0, 0, _panel.Size.X, FieldHeight);
		_panel.DrawStyleBox(PartyTheme.RoundedPanel(PartyTheme.Accent, BoxActionBar.Radius), field);
		BoxActionBar.DrawWhiteSide(_panel, field, Accent, 20f, PartyTheme.Accent);
		BoxIcons.Search(_panel, new Vector2(Accent * 0.5f + 5f, FieldHeight * 0.5f), Colors.White);

		var box = new Rect2(0, FieldHeight + Gap, _panel.Size.X, _panel.Size.Y - FieldHeight - Gap);
		_panel.DrawStyleBox(PartyTheme.RoundedPanel(PartyTheme.PanelWhite, 18), box);
		string count = _searched.Length == 0 ? "BUSCAR EN TODAS LAS CAJAS" : _list.Count == 1 ? "1 RESULTADO" : $"{_list.Count} RESULTADOS";
		_panel.DrawString(PartyTheme.Font, new Vector2(Pad + 4f, box.Position.Y + Pad + 17f), count, HorizontalAlignment.Left, -1, 24, PartyTheme.TextMuted);
		if (Message.Length > 0)
		{
			Vector2 c = _list.Position + _list.Size * 0.5f;
			BoxIcons.Search(_panel, c - new Vector2(0, 34), new Color(PartyTheme.TextMuted, 0.55f));
			_panel.DrawString(PartyTheme.Font, new Vector2(_list.Position.X, c.Y + 14), Message, HorizontalAlignment.Center, _list.Size.X, 27, PartyTheme.TextMuted);
		}
	}
}
