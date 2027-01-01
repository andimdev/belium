using System;
using System.Collections.Generic;
using Godot;

namespace Belium.UI.Options;

/// <summary>
/// Todas las opciones en una sola lista que baja en diagonal, con el título de cada categoría. Lo que no cabe se desplaza siguiendo
/// la misma diagonal: aparece y se va por arriba y por abajo, y la barra de la derecha también va inclinada.
/// Se mueve sola para mostrar lo elegido; además, con la rueda o arrastrando la barra.
/// </summary>
public partial class OptionsList : Control
{
	[Signal] public delegate void HoveredEventHandler(string id);
	[Signal] public delegate void ValuePressedEventHandler(string id, int index);
	[Signal] public delegate void HelpPressedEventHandler(string id);

	private const float BandMargin = 30f;
	private const float RowGap = 11f;
	private const float HeaderGap = 7f;
	private const float SectionGap = 18f;
	private const float EndMargin = 8f;	// para la sombra de la primera y la última
	private const float BarGap = 30f;
	private const float BarWidth = 7f;
	private const float WheelStep = 57f;
	private const float ScrollSpeed = 14f;
	private const float Fade = 26f;	// lo que tarda en desvanecerse lo que sale de la lista

	private static readonly StringName FadeTop = "top";
	private static readonly StringName FadeBottom = "bottom";
	private static readonly StringName FadeTopLength = "top_fade";
	private static readonly StringName FadeBottomLength = "bottom_fade";

	private readonly List<OptionsItem> _items = new();
	private readonly List<float> _tops = new();
	private readonly Dictionary<string, OptionsItem> _rows = new();
	private readonly Dictionary<string, OptionsItem> _headers = new();
	private Control _holder;
	private ShaderMaterial _fade;
	private Vector2 _screen;
	private float _rowWidth;
	private float _contentHeight;
	private float _offset;
	private float _target;
	private bool _dragging;

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Stop;
		ClipContents = true;
		_holder = GetNode<Control>("Items");
		_fade = (ShaderMaterial)_holder.Material;
		foreach (OptionCategory category in OptionsCatalog.Categories)
		{
			_headers[category.Id] = Add(new OptionsHeader(category.Title));
			foreach (OptionEntry entry in category.Entries)
			{
				OptionsItem row = Add(entry.HasImages ? new OptionsAlbums(entry) : new OptionsRow(entry));
				_rows[entry.Id] = row;
				row.Hovered += () => EmitSignal(SignalName.Hovered, entry.Id);
				row.ValuePressed += index => EmitSignal(SignalName.ValuePressed, entry.Id, index);
				row.HelpPressed += () => EmitSignal(SignalName.HelpPressed, entry.Id);
			}
		}
	}

	private OptionsItem Add(OptionsItem item)
	{
		_items.Add(item);
		item.UseParentMaterial = true;
		_holder.AddChild(item);
		return item;
	}

	public OptionsItem Row(string id) => _rows[id];

	/// <summary>Coloca la lista. <paramref name="screen"/>: tamaño de la pantalla entera, de donde sale la diagonal.</summary>
	public void Place(Vector2 screen, Rect2 area, float rowWidth)
	{
		_screen = screen;
		_rowWidth = rowWidth;
		Position = area.Position;
		Size = area.Size;
		_tops.Clear();
		float y = EndMargin;
		for (int i = 0; i < _items.Count; i++)
		{
			bool header = _items[i].Entry == null;
			if (header && i > 0)
				y += SectionGap - RowGap;
			_tops.Add(y);
			float height = _items[i].HeightFor(rowWidth);
			// Las tarjetas son altas y rectas: más estrechas, su esquina de abajo no toca la barra inclinada.
			float width = rowWidth - Mathf.Max(Mathf.Abs(OptionsSlant.Slope(screen)) * height * 0.5f - 10f, 0f);
			height = _items[i].HeightFor(width);
			_items[i].Size = new Vector2(width, height);
			y += height + (header ? HeaderGap : RowGap);
		}
		_contentHeight = y - RowGap + EndMargin;
		_target = Mathf.Clamp(_target, 0, MaxOffset);
		_offset = Mathf.Clamp(_offset, 0, MaxOffset);
		PlaceItems();
	}

	private float MaxOffset => Mathf.Max(_contentHeight - Size.Y, 0);

	public void Select(string id, bool instant)
	{
		foreach ((string key, OptionsItem row) in _rows)
			row.SetSelected(key == id, instant);
	}

	/// <summary>Desplaza lo justo para que se vea entera, con el título de su categoría si es la primera.</summary>
	public void Reveal(string id, bool instant)
	{
		int i = _items.IndexOf(_rows[id]);
		float top = _tops[i > 0 && _items[i - 1].Entry == null ? i - 1 : i] - Fade;
		float bottom = _tops[i] + _items[i].Size.Y + Fade;
		ScrollTo(Mathf.Clamp(_target, bottom - Size.Y, top), instant);
	}

	/// <summary>Pone la categoría arriba del todo.</summary>
	public void RevealCategory(string categoryId) => ScrollTo(_tops[_items.IndexOf(_headers[categoryId])] - Fade * 0.6f, false);

	private void ScrollTo(float offset, bool instant)
	{
		_target = Mathf.Clamp(offset, 0, MaxOffset);
		if (!instant)
			return;
		_offset = _target;
		PlaceItems();
	}

	public override void _Process(double delta)
	{
		if (Mathf.IsEqualApprox(_offset, _target))
			return;
		_offset = Mathf.Lerp(_offset, _target, 1f - Mathf.Exp(-ScrollSpeed * (float)delta));
		if (Mathf.Abs(_offset - _target) < 0.4f)
			_offset = _target;
		PlaceItems();
	}

	private void PlaceItems()
	{
		float slope = OptionsSlant.Slope(_screen);
		for (int i = 0; i < _items.Count; i++)
		{
			OptionsItem item = _items[i];
			float y = Mathf.Round(_tops[i] - _offset);
			float height = item.Size.Y;
			item.Position = new Vector2(Mathf.Round(RowLeft(y + height * 0.5f)), y);
			item.SetSlope(slope);
			item.Visible = y + height > 0f && y < Size.Y;
		}
		// En los extremos no hay nada más que enseñar: ahí no se desvanece.
		_fade.SetShaderParameter(FadeTop, Position.Y / _screen.Y);
		_fade.SetShaderParameter(FadeBottom, (Position.Y + Size.Y) / _screen.Y);
		_fade.SetShaderParameter(FadeTopLength, Mathf.Min(_offset, Fade) / _screen.Y);
		_fade.SetShaderParameter(FadeBottomLength, Mathf.Min(MaxOffset - _offset, Fade) / _screen.Y);
		QueueRedraw();
	}

	/// <summary>Borde izquierdo de lo que esté centrado a esa altura de la lista.</summary>
	private float RowLeft(float y) => OptionsSlant.BandEdge(_screen, Position.Y + y) + BandMargin - Position.X;

	// ---- Barra de desplazamiento ----

	private float BarTop => 14f;
	private float BarBottom => Size.Y - 14f;
	private float ThumbLength => (BarBottom - BarTop) * Mathf.Min(Size.Y / _contentHeight, 1f);
	private Vector2 BarPoint(float y) => new(RowLeft(y) + _rowWidth + BarGap, y);

	public override void _Draw()
	{
		if (MaxOffset <= 0)
			return;
		DrawBar(BarTop, BarBottom, new Color(0.06f, 0.02f, 0.07f, 0.34f));
		float top = BarTop + (BarBottom - BarTop - ThumbLength) * _offset / MaxOffset;
		DrawBar(top, top + ThumbLength, new Color(1, 1, 1, 0.92f));
	}

	private void DrawBar(float from, float to, Color color)
	{
		float width = BarWidth * Mathf.Sqrt(1f + OptionsSlant.Slope(_screen) * OptionsSlant.Slope(_screen));
		OptionsSlant.DrawShape(this, new Rect2(BarPoint((from + to) * 0.5f).X - width * 0.5f, from, width, to - from), OptionsSlant.Slope(_screen), color);
	}

	public override void _GuiInput(InputEvent e)
	{
		switch (e)
		{
			case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel:
				AcceptEvent();
				ScrollTo(_target + (wheel.ButtonIndex == MouseButton.WheelUp ? -WheelStep : WheelStep), false);
				break;
			case InputEventMouseButton { ButtonIndex: MouseButton.Left } click:
				_dragging = click.Pressed && MaxOffset > 0 && Mathf.Abs(click.Position.X - BarPoint(click.Position.Y).X) < 20f;
				if (_dragging)
					DragTo(click.Position.Y);
				break;
			case InputEventMouseMotion motion when _dragging:
				DragTo(motion.Position.Y);
				break;
		}
	}

	private void DragTo(float y) =>
		ScrollTo((y - BarTop - ThumbLength * 0.5f) / Mathf.Max(BarBottom - BarTop - ThumbLength, 1f) * MaxOffset, false);

	// ---- Consultas para las pruebas (Tools/Options/test_options_screen.gd) ----

	public bool IsScrolling() => !Mathf.IsEqualApprox(_offset, _target);
	public float GetOffset() => _offset;
	public float GetMaxOffset() => MaxOffset;
	public Rect2 GetRowRect(string id) => _rows[id].GetGlobalRect();
	public Rect2 GetValueRect(string id, int index) => new(_rows[id].GlobalPosition + _rows[id].ValueRect(index).Position, _rows[id].ValueRect(index).Size);
	public Rect2 GetHelpRect(string id) => _rows[id] is OptionsRow row && row.HelpRect().HasArea() ? new Rect2(row.GlobalPosition + row.HelpRect().Position, row.HelpRect().Size) : new Rect2();
}
