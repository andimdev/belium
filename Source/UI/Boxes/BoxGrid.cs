using System;
using System.Collections.Generic;
using Belium.UI.Pokemon;
using Godot;

namespace Belium.UI.Boxes;

/// <summary>
/// Caja del submenú de cajas: el fondo de la caja abierta, sus casillas y sus Pokémon (<see cref="BoxPage"/>). Al cambiar
/// de caja, el fondo nuevo entra deslizándose sobre el anterior, cada uno con sus Pokémon.
/// </summary>
public partial class BoxGrid : Control
{
	[Signal] public delegate void SlotHoveredEventHandler(int slot);
	/// <summary>Clic izquierdo en una casilla (después de <c>SlotHovered</c>).</summary>
	[Signal] public delegate void SlotClickedEventHandler(int slot);

	/// <summary>Clic derecho en una casilla.</summary>
	[Signal] public delegate void SlotMenuRequestedEventHandler(int slot);

	private const float SlideSeconds = 0.22f;

	private Control _clip;
	private TextureRect _current;
	private TextureRect _previous;
	private Control _slots;
	private BoxPage _currentPokemon;
	private BoxPage _previousPokemon;
	private Tween _slide;
	private Control _area;
	private Rect2I _areaCells;
	private bool _areaDone;

	/// <summary>Escala del fondo respecto a la imagen original.</summary>
	public float PageScale => Size.X / BoxLayout.BackgroundSize.X;

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Stop;
		_clip = new Control { ClipContents = true, MouseFilter = MouseFilterEnum.Ignore };
		_clip.SetAnchorsPreset(LayoutPreset.FullRect);
		AddChild(_clip);
		_previous = NewPage();
		_current = NewPage();
		_slots = new Control { MouseFilter = MouseFilterEnum.Ignore };
		_slots.SetAnchorsPreset(LayoutPreset.FullRect);
		_slots.Draw += DrawSlots;
		_clip.AddChild(_slots);
		// Debajo de los Pokémon: el tinte del área no les cambia el color.
		_area = new Control { MouseFilter = MouseFilterEnum.Ignore };
		_area.SetAnchorsPreset(LayoutPreset.FullRect);
		_area.Draw += DrawArea;
		_clip.AddChild(_area);
		_previousPokemon = NewPokemonLayer();
		_currentPokemon = NewPokemonLayer();
		Resized += () =>
		{
			FinishSlide();
			_slots.QueueRedraw();
			_area.QueueRedraw();
		};
	}

	/// <summary>Muestra una caja: su fondo y sus Pokémon. <paramref name="direction"/>: 1 siguiente, -1 anterior, 0 sin animación.</summary>
	public void ShowPage(Texture2D background, BoxPage.Entry[] pokemon, int direction)
	{
		FinishSlide();
		_previous.Texture = _current.Texture;
		_current.Texture = background;
		_previousPokemon.SetEntries((BoxPage.Entry[])_currentPokemon.Entries);
		_previousPokemon.Ghosts = _currentPokemon.Ghosts;
		_previousPokemon.Covered = new HashSet<int>();
		_currentPokemon.SetEntries(pokemon);
		if (direction == 0 || _previous.Texture == null)
			return;
		_previous.Visible = _previousPokemon.Visible = true;
		SetSlide(1f, direction);
		_slide = CreateTween().SetPauseMode(Tween.TweenPauseMode.Process);
		_slide.TweenMethod(Callable.From<float>(t => SetSlide(t, direction)), 1f, 0f, SlideSeconds)
			.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
		_slide.TweenCallback(Callable.From(FinishSlide));
	}

	/// <summary>Capa con los Pokémon de la caja abierta.</summary>
	public BoxPage Pokemon => _currentPokemon;

	/// <summary>Cambia los Pokémon de la caja abierta, sin animación.</summary>
	public void SetPokemon(BoxPage.Entry[] pokemon) => _currentPokemon.SetEntries(pokemon);

	/// <summary>Casillas de la caja abierta cuyos Pokémon lleva el cursor (null: ninguna).</summary>
	public void SetGhosts(IEnumerable<int> slots) => _currentPokemon.Ghosts = new HashSet<int>(slots ?? Array.Empty<int>());

	/// <summary>Casillas con un Pokémon de la mano encima.</summary>
	public void SetCovered(IEnumerable<int> slots) => _currentPokemon.Covered = new HashSet<int>(slots);

	/// <summary>Vuelve a dibujar los Pokémon: hay miniaturas nuevas.</summary>
	public void RefreshPokemon()
	{
		_currentPokemon.QueueRedraw();
		_previousPokemon.QueueRedraw();
	}

	/// <summary>Dibuja el área de selección múltiple (vacía: nada); terminada, con el borde continuo.</summary>
	public void ShowArea(Rect2I cells, bool done)
	{
		_areaCells = cells;
		_areaDone = done;
		_area.QueueRedraw();
	}

	/// <summary>Rectángulo del área de selección en coordenadas de este control.</summary>
	public Rect2 GetAreaRect()
	{
		if (!_areaCells.HasArea())
			return default;
		Vector2I last = _areaCells.End - Vector2I.One;
		return GetSlotRect(_areaCells.Position.Y * BoxLayout.Columns + _areaCells.Position.X)
			.Merge(GetSlotRect(last.Y * BoxLayout.Columns + last.X));
	}

	/// <summary>Rectángulo de una casilla en coordenadas de este control.</summary>
	public Rect2 GetSlotRect(int slot)
	{
		Rect2 r = BoxLayout.SlotRect(slot);
		return new Rect2(r.Position * PageScale, r.Size * PageScale);
	}

	public override void _GuiInput(InputEvent e)
	{
		// Solo con movimiento real: un ratón quieto no debe quitarle el cursor al teclado.
		if (e is InputEventMouseMotion motion && motion.Relative.LengthSquared() > 0.5f
			|| e is InputEventMouseButton { ButtonIndex: MouseButton.Left or MouseButton.Right, Pressed: true })
		{
			int slot = BoxLayout.SlotAt(((InputEventMouse)e).Position / PageScale);
			if (slot >= 0)
			{
				EmitSignal(SignalName.SlotHovered, slot);
				if (e is InputEventMouseButton button)
					EmitSignal(button.ButtonIndex == MouseButton.Left ? SignalName.SlotClicked : SignalName.SlotMenuRequested, slot);
			}
		}
	}

	private TextureRect NewPage()
	{
		var page = new TextureRect
		{
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.Scale,
			MouseFilter = MouseFilterEnum.Ignore,
			TextureFilter = TextureFilterEnum.Linear,
		};
		page.SetAnchorsPreset(LayoutPreset.FullRect);
		_clip.AddChild(page);
		return page;
	}

	private BoxPage NewPokemonLayer()
	{
		var layer = new BoxPage();
		layer.SetAnchorsPreset(LayoutPreset.FullRect);
		_clip.AddChild(layer);
		return layer;
	}

	private void SetSlide(float t, int direction)
	{
		_current.Position = _currentPokemon.Position = new Vector2(Size.X * t * direction, 0);
		_previous.Position = _previousPokemon.Position = new Vector2(Size.X * (t - 1f) * direction, 0);
	}

	private void FinishSlide()
	{
		_slide?.Kill();
		_slide = null;
		_current.Position = _previous.Position = _currentPokemon.Position = _previousPokemon.Position = Vector2.Zero;
		_previous.Visible = _previousPokemon.Visible = false;
		_previous.Texture = null;
	}

	private void DrawArea()
	{
		if (!_areaCells.HasArea())
			return;
		Rect2 rect = GetAreaRect();
		StyleBoxFlat fill = PartyTheme.RoundedPanel(new Color(0.1f, 0.44f, 0.9f, 0.42f), Mathf.RoundToInt(6 * PageScale), 0f);
		if (_areaDone)
		{
			fill.SetBorderWidthAll(4);
			fill.BorderColor = Colors.White;
		}
		_area.DrawStyleBox(fill, rect);
		if (!_areaDone)
			BoxIcons.Dashes(_area, rect.Grow(-2f), Colors.White, 4f, 11f);
	}

	private void DrawSlots()
	{
		var cell = new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.26f), CornerDetail = 6, AntiAliasing = true };
		cell.SetCornerRadiusAll(Mathf.RoundToInt(6 * PageScale));
		cell.SetBorderWidthAll(1);
		cell.BorderColor = new Color(1, 1, 1, 0.34f);
		// Las líneas entre casillas, algo más oscuras que el fondo: se distinguen también en las cajas claras.
		var lines = new StyleBoxFlat { BgColor = new Color(0.05f, 0.05f, 0.12f, 0.16f), CornerDetail = 6, AntiAliasing = true };
		lines.SetCornerRadiusAll(Mathf.RoundToInt(8 * PageScale));
		_slots.DrawStyleBox(lines, GetSlotRect(0).Merge(GetSlotRect(BoxLayout.SlotCount - 1)).Grow(3f * PageScale));
		for (int i = 0; i < BoxLayout.SlotCount; i++)
			_slots.DrawStyleBox(cell, GetSlotRect(i));
	}
}
