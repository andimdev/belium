using System.Collections.Generic;
using Godot;

namespace Belium.UI.Pokemon;

/// <summary>
/// Menú flotante de un Pokémon en su submenú y en el de cajas (cada uno pone sus opciones): panel blanco con esquinas
/// redondeadas y franja negra alrededor, cursor ▶ en la opción elegida. Lo abre y coloca
/// la pantalla; el teclado llega por <see cref="HandleKey"/> y el ratón por el propio panel.
/// Una opción desactivada se ve gris y no se puede elegir.
/// </summary>
public partial class PartyActionMenu : Control
{
	[Signal] public delegate void OptionChosenEventHandler(string id);
	[Signal] public delegate void CancelledEventHandler();

	public const string Data = "data";
	public const string Move = "move";
	public const string Rename = "rename";
	public const string Item = "item";
	public const string TakeItem = "take_item";
	public const string Follow = "follow";
	public const string Exit = "exit";

	private const float MinWidth = 214f;
	private const float TextLeft = 52f;
	private const float RowHeight = 44f;
	private const float Band = 5f;	// franja negra
	private const float PadY = 12f;
	private const int FontSize = 30;
	private static readonly Color BandColor = new(0.13f, 0.13f, 0.15f);
	private static readonly Color Disabled = new(0.19f, 0.19f, 0.22f, 0.32f);

	private readonly List<(string Id, string Text, bool Enabled)> _options = new();
	private int _cursor;
	private float _cursorBob;
	private Tween _tween;

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Stop;
		Visible = false;
	}

	/// <summary>Muestra las opciones con el cursor en la primera activa.</summary>
	public void Open(IReadOnlyList<(string Id, string Text, bool Enabled)> options)
	{
		_options.Clear();
		_options.AddRange(options);
		float width = MinWidth;
		foreach ((string _, string text, bool _) in _options)
			width = Mathf.Max(width, TextLeft + PartyTheme.Font.GetStringSize(text, HorizontalAlignment.Left, -1, FontSize).X + 26f);
		Size = new Vector2(Mathf.Ceil(width), PadY * 2 + RowHeight * _options.Count + Band * 2);
		PivotOffset = new Vector2(0, 0);
		_cursor = Mathf.Max(0, _options.FindIndex(o => o.Enabled));
		Visible = true;
		QueueRedraw();

		_tween?.Kill();
		Modulate = new Color(1, 1, 1, 0);
		Scale = new Vector2(0.94f, 0.94f);
		_tween = CreateTween().SetPauseMode(Tween.TweenPauseMode.Process).SetParallel();
		_tween.TweenProperty(this, "modulate:a", 1f, 0.12f);
		_tween.TweenProperty(this, "scale", Vector2.One, 0.18f).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
	}

	/// <summary>Opciones en orden (pruebas).</summary>
	public Godot.Collections.Array<string> GetOptionIds()
	{
		var ids = new Godot.Collections.Array<string>();
		foreach ((string id, string _, bool _) in _options)
			ids.Add(id);
		return ids;
	}

	public void Close()
	{
		_tween?.Kill();
		Visible = false;
	}

	/// <summary>Pivote del «pop» de entrada: la esquina pegada a la tarjeta.</summary>
	public void SetPivotSide(bool fromLeft) => PivotOffset = new Vector2(fromLeft ? 0 : Size.X, 0);

	/// <summary>Opción bajo el cursor (pruebas).</summary>
	public string CurrentOption => _cursor >= 0 && _cursor < _options.Count ? _options[_cursor].Id : "";

	public bool IsEnabled(string id) => _options.Exists(o => o.Id == id && o.Enabled);

	/// <summary>Teclas mientras está abierto: ↑/↓ (W/S) mueven, Enter/F eligen, Z/Esc cierran. True si la usó.</summary>
	public bool HandleKey(Key key)
	{
		if (!Visible)
			return false;
		switch (key)
		{
			case Key.Up or Key.W:
				MoveCursor(-1);
				return true;
			case Key.Down or Key.S:
				MoveCursor(1);
				return true;
			case Key.Enter or Key.KpEnter or Key.F:
				Activate(_cursor);
				return true;
			case Key.Z or Key.Escape:
				EmitSignal(SignalName.Cancelled);
				return true;
		}
		return false;
	}

	/// <summary>Elige una opción por id como si se pulsara (pruebas).</summary>
	public void Choose(string id) => Activate(_options.FindIndex(o => o.Id == id));

	public override void _Process(double delta)
	{
		if (!Visible)
			return;
		_cursorBob = (_cursorBob + (float)delta * 3.2f) % Mathf.Tau;
		QueueRedraw();
	}

	public override void _GuiInput(InputEvent e)
	{
		if (e is InputEventMouseMotion motion)
		{
			int row = RowAt(motion.Position);
			if (row >= 0 && row != _cursor && _options[row].Enabled)
				_cursor = row;
			AcceptEvent();
		}
		else if (e is InputEventMouseButton { Pressed: true } button)
		{
			// El segundo clic de uno doble pertenece a lo que abrió el menú.
			if (button.ButtonIndex == MouseButton.Left && !button.DoubleClick)
			{
				int row = RowAt(button.Position);
				if (row >= 0)
					Activate(row);
			}
			AcceptEvent();
		}
	}

	private int RowAt(Vector2 p)
	{
		float y = p.Y - Band - PadY;
		if (p.X < 0 || p.X > Size.X || y < 0)
			return -1;
		int row = (int)(y / RowHeight);
		return row < _options.Count ? row : -1;
	}

	private void MoveCursor(int step)
	{
		if (_options.Count == 0)
			return;
		int i = _cursor;
		for (int n = 0; n < _options.Count; n++)
		{
			i = ((i + step) % _options.Count + _options.Count) % _options.Count;
			if (_options[i].Enabled)
				break;
		}
		_cursor = i;
	}

	private void Activate(int row)
	{
		if (row < 0 || row >= _options.Count || !_options[row].Enabled)
			return;
		_cursor = row;
		EmitSignal(SignalName.OptionChosen, _options[row].Id);
	}

	public override void _Draw()
	{
		var rect = new Rect2(Vector2.Zero, Size);
		var band = PartyTheme.RoundedPanel(BandColor, 18, 0.5f, 9);
		DrawStyleBox(band, rect);
		var inner = PartyTheme.RoundedPanel(PartyTheme.PanelWhite, 13, 0f);
		DrawStyleBox(inner, rect.Grow(-Band));

		for (int i = 0; i < _options.Count; i++)
		{
			float top = Band + PadY + i * RowHeight;
			(string _, string text, bool enabled) = _options[i];
			Color ink = enabled ? PartyTheme.TextDark : Disabled;
			DrawString(PartyTheme.Font, new Vector2(TextLeft, top + RowHeight * 0.5f + 10), text, HorizontalAlignment.Left, -1, FontSize, ink);
			if (i == _cursor)
			{
				float x = 24 + Mathf.Sin(_cursorBob) * 2.5f;
				float cy = top + RowHeight * 0.5f;
				var tri = new[] { new Vector2(x, cy - 10), new Vector2(x + 15, cy), new Vector2(x, cy + 10) };
				DrawColoredPolygon(tri, PartyTheme.TextDark);
			}
		}
	}
}
