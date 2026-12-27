using System.Collections.Generic;
using Belium.Pokemon.Species;
using Belium.Save.Model;
using Belium.UI.Pokemon;
using Godot;

namespace Belium.UI.Boxes;

/// <summary>
/// Lista de los Pokémon de una selección múltiple, en el sitio del panel derecho. El tamaño es siempre el mismo: lo que no
/// cabe se desplaza con la rueda, la barra o el cursor. Entra y sale por el borde derecho como <see cref="BoxModelPanel"/>.
/// </summary>
public partial class BoxSelectionList : Control
{
	/// <summary>El ratón está sobre una fila.</summary>
	[Signal] public delegate void RowHoveredEventHandler(int row);

	/// <summary>Un Pokémon de la lista y su miniatura («» si es un huevo o no tiene PNG).</summary>
	public sealed record Item(PokemonInstance Pokemon, string IconPath);

	private const float SlideSeconds = 0.2f;
	private const float Inset = 6f;
	private const float HeaderHeight = 48f;
	private const float RowHeight = 54f;
	private const float RowGap = 5f;
	private const float BarWidth = 8f;
	private const int Radius = 18;

	private readonly List<Row> _rows = new();
	private Control _body;
	private ScrollContainer _scroll;
	private VBoxContainer _list;
	private Tween _slide;
	private float _openT;

	public bool IsOpen { get; private set; }
	public int RowCount => _rows.Count;
	public float ScrollOffset => _scroll.ScrollVertical;

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Ignore;
		_body = new Control { MouseFilter = MouseFilterEnum.Stop, Visible = false };
		_body.Draw += DrawBody;
		AddChild(_body);
		_scroll = new ScrollContainer
		{
			HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
			VerticalScrollMode = ScrollContainer.ScrollMode.Auto,
			FocusMode = FocusModeEnum.None,
		};
		_body.AddChild(_scroll);
		StyleScrollBar(_scroll.GetVScrollBar());
		_list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Pass };
		_list.AddThemeConstantOverride("separation", (int)RowGap);
		_scroll.AddChild(_list);
		Resized += Layout;
		Layout();
	}

	public void ShowItems(IReadOnlyList<Item> items)
	{
		foreach (Row row in _rows)
		{
			_list.RemoveChild(row);
			row.QueueFree();
		}
		_rows.Clear();
		for (int i = 0; i < items.Count; i++)
		{
			var row = new Row(items[i], i) { CustomMinimumSize = new Vector2(0, RowHeight) };
			row.Hovered += index => EmitSignal(SignalName.RowHovered, index);
			_list.AddChild(row);
			_rows.Add(row);
		}
		_scroll.ScrollVertical = 0;
		_body.QueueRedraw();
		SetOpen(true);
		// Con la lista oculta los contenedores no se recalculan: sin esto queda la barra de la selección anterior.
		_scroll.UpdateMinimumSize();
		_scroll.GetCombinedMinimumSize();	// aquí mide ScrollContainer su contenido
		_scroll.QueueSort();
	}

	/// <summary>Vuelve a mostrar la lista que ya había.</summary>
	public void Reopen() => SetOpen(true);

	public void HideList()
	{
		Highlight(-1);
		SetOpen(false);
	}

	/// <summary>Marca una fila (-1 ninguna) y, si hace falta, desplaza la lista para que se vea entera.</summary>
	public void Highlight(int index, bool scroll = true)
	{
		for (int i = 0; i < _rows.Count; i++)
			_rows[i].Highlighted = i == index;
		if (index < 0 || !scroll)
			return;
		float top = index * (RowHeight + RowGap);
		float view = _scroll.Size.Y;
		if (top < _scroll.ScrollVertical)
			_scroll.ScrollVertical = Mathf.FloorToInt(top);
		else if (top + RowHeight > _scroll.ScrollVertical + view)
			_scroll.ScrollVertical = Mathf.CeilToInt(top + RowHeight - view);
	}

	/// <summary>Desplaza la lista unas filas (Re Pág y Av Pág con el menú abierto).</summary>
	public void ScrollRows(int rows) => _scroll.ScrollVertical += Mathf.RoundToInt(rows * (RowHeight + RowGap));

	/// <summary>Vuelve a dibujar las filas: hay miniaturas nuevas.</summary>
	public void RefreshIcons()
	{
		foreach (Row row in _rows)
			row.QueueRedraw();
	}

	/// <summary>Solo pruebas: nombre y rectángulo global de una fila, y de la zona visible.</summary>
	public string GetRowName(int index) => _rows[index].PokemonName;
	public Rect2 GetRowRect(int index) => _rows[index].GetGlobalRect();
	public bool IsScrollBarVisible() => _scroll.GetVScrollBar().Visible;
	public Rect2 GetViewRect() => _scroll.GetGlobalRect();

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
		_body.Position = new Vector2((1f - t) * (Size.X + 60f), 0);
	}

	private void Layout()
	{
		_body.Size = Size;
		_scroll.Position = new Vector2(Inset + 5f, HeaderHeight + 8f);
		_scroll.Size = new Vector2(Size.X - Inset * 2f - 9f, Size.Y - HeaderHeight - 8f - Inset - 6f);
		SetOpenT(_openT);
		_body.QueueRedraw();
	}

	private void DrawBody()
	{
		var rect = new Rect2(Vector2.Zero, Size);
		_body.DrawStyleBox(PartyTheme.RoundedPanel(PartyTheme.PanelWhite, Radius), rect);
		var header = new StyleBoxFlat { BgColor = PartyTheme.PanelDark, CornerDetail = 10, AntiAliasing = true };
		header.CornerRadiusTopLeft = header.CornerRadiusTopRight = Radius;
		_body.DrawStyleBox(header, new Rect2(0, 0, Size.X, HeaderHeight));
		_body.DrawString(PartyTheme.Font, new Vector2(18, HeaderHeight * 0.5f + 10), "SELECCIONADOS", HorizontalAlignment.Left, -1, 28, PartyTheme.PanelWhite);
		var badge = new Rect2(Size.X - 58, 9, 44, HeaderHeight - 18);
		_body.DrawStyleBox(PartyTheme.RoundedPanel(PartyTheme.Accent, 12, 0f), badge);
		_body.DrawString(PartyTheme.Font, new Vector2(badge.Position.X, HeaderHeight * 0.5f + 9), _rows.Count.ToString(),
			HorizontalAlignment.Center, badge.Size.X, 25, Colors.White);
		if (_rows.Count == 0)
			_body.DrawString(PartyTheme.Font, new Vector2(12, Size.Y * 0.5f), "No hay Pokémon en el área", HorizontalAlignment.Center,
				Size.X - 24, 24, PartyTheme.TextMuted);
	}

	private static void StyleScrollBar(ScrollBar bar)
	{
		static StyleBoxFlat Bar(Color color)
		{
			StyleBoxFlat s = PartyTheme.RoundedPanel(color, (int)(BarWidth * 0.5f), 0f);
			s.ContentMarginLeft = s.ContentMarginRight = BarWidth * 0.5f;
			return s;
		}
		bar.AddThemeStyleboxOverride("scroll", Bar(new Color(PartyTheme.TextDark, 0.12f)));
		bar.AddThemeStyleboxOverride("grabber", Bar(new Color(PartyTheme.TextDark, 0.5f)));
		bar.AddThemeStyleboxOverride("grabber_highlight", Bar(PartyTheme.Accent));
		bar.AddThemeStyleboxOverride("grabber_pressed", Bar(PartyTheme.Accent));
	}

	/// <summary>Una fila: miniatura sobre el color de su tipo, nombre, Poké Ball, nivel, sexo y shiny.</summary>
	private partial class Row : Control
	{
		private const float IconArea = 58f;
		private const float IconMax = 44f;

		private readonly Item _item;
		private readonly int _index;
		private readonly string _gender;
		private readonly Color _color;
		private bool _highlighted;

		public event System.Action<int> Hovered;
		public string PokemonName { get; }

		public bool Highlighted
		{
			set
			{
				if (_highlighted == value)
					return;
				_highlighted = value;
				QueueRedraw();
			}
		}

		public Row() { }

		public Row(Item item, int index)
		{
			_item = item;
			_index = index;
			PokemonInstance p = item.Pokemon;
			PokemonSpecies species = PokemonSpeciesCatalog.GetForm(p.Species, p.Form);
			PokemonName = p.IsEgg ? "Huevo" : PartySlotData.NameOf(p);
			_gender = p.IsEgg ? "" : PokemonVisualData.NormalizeGender(p.Gender);
			string type = !p.IsEgg && species?.Types.Count > 0 ? species.Types[0] : "";
			_color = PartyTheme.TypeColor(PokemonTypeCatalog.Get(type)?.Resource);
		}

		public override void _Ready()
		{
			MouseFilter = MouseFilterEnum.Pass;	// la rueda llega a la lista
			TextureFilter = TextureFilterEnum.LinearWithMipmaps;
		}

		public override void _GuiInput(InputEvent e)
		{
			if (e is InputEventMouseMotion motion && motion.Relative.LengthSquared() > 0.5f)
				Hovered?.Invoke(_index);
		}

		public override void _Draw()
		{
			if (_item == null)
				return;
			StyleBoxFlat back = PartyTheme.RoundedPanel(_color.Darkened(0.35f), 11, 0f);
			if (_highlighted)
			{
				back.SetBorderWidthAll(3);
				back.BorderColor = PartyTheme.Accent;
			}
			DrawStyleBox(back, new Rect2(Vector2.Zero, Size));

			var iconCenter = new Vector2(IconArea * 0.5f + 2f, Size.Y * 0.5f);
			if (_item.IconPath.Length == 0)
				PartyTheme.DrawPokeBall(this, iconCenter, 15f, ballId: _item.Pokemon.Ball, ring: 0f);
			else if (BoxIconCache.Get(_item.IconPath) is { } icon)
			{
				Vector2 size = icon.GetSize() * (IconMax / Mathf.Max(icon.GetWidth(), icon.GetHeight()));
				DrawTextureRect(icon, new Rect2(iconCenter - size * 0.5f, size), false);
			}

			float left = IconArea + 6f;
			float width = Size.X - left - 10f;
			int fontSize = 24;
			while (fontSize > 15 && PartyTheme.Font.GetStringSize(PokemonName, HorizontalAlignment.Left, -1, fontSize).X > width)
				fontSize--;
			DrawString(PartyTheme.Font, new Vector2(left, 23), PokemonName, HorizontalAlignment.Left, width, fontSize, Colors.White);

			float y = Size.Y - 15f;
			float x = left + 8f;
			PartyTheme.DrawPokeBall(this, new Vector2(x, y), 7.5f, ballId: _item.Pokemon.Ball, ring: 1.5f);
			x += 15f;
			if (_item.Pokemon.IsEgg)
				return;
			string level = $"Nv. {_item.Pokemon.Level}";
			DrawString(PartyTheme.Font, new Vector2(x, y + 7), level, HorizontalAlignment.Left, -1, 19, Colors.White);
			x += PartyTheme.Font.GetStringSize(level, HorizontalAlignment.Left, -1, 19).X + 15f;
			if (_gender is "male" or "female")
			{
				PartyTheme.DrawGender(this, new Vector2(x, y), 8f, _gender);
				x += 20f;
			}
			if (_item.Pokemon.Shiny)
				PartyTheme.DrawShinyIcon(this, new Vector2(x, y), 16f);
		}
	}
}
