using System.Collections.Generic;
using Belium.UI.Pokemon;
using Godot;

namespace Belium.UI.Boxes;

/// <summary>
/// Pokémon que se están moviendo: sus PNG siguen al cursor, algo elevados y con sombra, y saltan desde donde estaban. Un
/// grupo conserva su forma y marca las casillas que va a ocupar; sobre el equipo se junta. Solo dibujo: los datos no
/// cambian hasta soltarlos.
/// </summary>
public partial class BoxHeldPokemon : Control
{
	/// <summary>Un Pokémon y su casilla respecto a la del cursor.</summary>
	public sealed record Item(BoxPage.Entry Entry, Vector2I Offset);

	private const float JumpSeconds = 0.26f;
	private const float JumpHeight = 44f;
	private const float Lift = 9f;
	private const float CompactScale = 0.62f;

	private IReadOnlyList<Item> _items = System.Array.Empty<Item>();
	private Vector2 _from;
	private float _fromScale;
	private Vector2 _target;
	private Vector2 _position;
	private float _jump = 1f;
	private float _spread = 1f;
	private bool _compact;
	private float _time;
	private Rect2 _cell;
	private Vector2 _pitch;

	/// <summary>Centro del dibujo y su destino (pruebas).</summary>
	public Vector2 Center => _position;
	public Vector2 Target => _target;
	public int Count => _items.Count;

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Ignore;
		TextureFilter = TextureFilterEnum.LinearWithMipmaps;
		Visible = false;
	}

	/// <summary>Medidas de la cuadrícula: tamaño de una casilla y distancia entre dos.</summary>
	public void SetGrid(Vector2 cell, Vector2 pitch)
	{
		_cell = new Rect2(-cell * 0.5f, cell);
		_pitch = pitch;
	}

	/// <summary>Coge unos Pokémon, que saltan desde <paramref name="from"/> con ese tamaño (en píxeles).</summary>
	public void PickUp(IReadOnlyList<Item> items, Vector2 from, float size)
	{
		_items = items;
		_from = _position = from;
		_fromScale = size / BoxLayout.PokemonIconSize;
		_jump = 0f;
		_spread = 1f;
		Visible = true;
		QueueRedraw();
	}

	public void Clear()
	{
		_items = System.Array.Empty<Item>();
		Visible = false;
	}

	/// <param name="compact">Sobre el equipo o el nombre de la caja: el grupo se junta.</param>
	public void MoveTo(Vector2 center, bool compact, bool instant)
	{
		_target = center;
		_compact = compact && _items.Count > 1;
		if (!instant)
			return;
		_position = center;
		_jump = 1f;
	}

	public override void _Process(double delta)
	{
		if (!Visible)
			return;
		_time = (_time + (float)delta) % 1000f;
		float follow = 1f - Mathf.Exp(-24f * (float)delta);
		_spread = Mathf.Lerp(_spread, _compact ? 0f : 1f, follow);
		if (_jump < 1f)
		{
			_jump = Mathf.Min(1f, _jump + (float)delta / JumpSeconds);
			_position = _from.Lerp(_target, 1f - Mathf.Pow(1f - _jump, 3f));
		}
		else
			_position = _position.Lerp(_target, follow);
		QueueRedraw();
	}

	public override void _Draw()
	{
		float arc = Mathf.Sin(Mathf.Pi * _jump) * JumpHeight;
		float grow = Mathf.Lerp(_fromScale, 1f, _jump) * Mathf.Lerp(_items.Count > 1 ? CompactScale : 1f, 1f, _spread);
		Vector2 step = _pitch * Mathf.Lerp(0.3f, 1f, _spread);
		// Al juntarse, el grupo queda centrado en el cursor en lugar de colgar de su esquina.
		Vector2 middle = Vector2.Zero;
		foreach (Item item in _items)
			middle += (Vector2)item.Offset / _items.Count;
		Vector2 origin = _position - middle * step * (1f - _spread);

		if (_items.Count > 1 && _spread > 0.5f)
		{
			StyleBoxFlat mark = PartyTheme.RoundedPanel(new Color(PartyTheme.Accent, 0.24f), 7, 0f);
			mark.SetBorderWidthAll(3);
			mark.BorderColor = PartyTheme.Accent;
			foreach (Item item in _items)
				DrawStyleBox(mark, new Rect2(origin + (Vector2)item.Offset * step + _cell.Position, _cell.Size));
		}
		float lift = Lift + 2f * Mathf.Sin(_time * 5f) + arc;
		foreach (bool shadow in new[] { true, false })
		{
			foreach (Item item in _items)
			{
				Vector2 center = origin + (Vector2)item.Offset * step;
				if (shadow)
					DrawShadow(center, BoxLayout.PokemonIconSize * grow, arc / JumpHeight);
				else
					DrawPokemon(item.Entry, center - new Vector2(0, lift), grow);
			}
		}
	}

	/// <summary>Sombra suave en el suelo; se hace pequeña y tenue al subir.</summary>
	private void DrawShadow(Vector2 center, float side, float height)
	{
		float shrink = 1f - 0.4f * height;
		DrawSetTransform(center + new Vector2(0, side * 0.42f), 0f, new Vector2(1f, 0.32f));
		for (int i = 0; i < 5; i++)
			DrawCircle(Vector2.Zero, side * (0.46f - i * 0.05f) * shrink, new Color(0, 0, 0, 0.1f * shrink), true, -1f, true);
		DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
	}

	private void DrawPokemon(BoxPage.Entry entry, Vector2 center, float scale)
	{
		float side = BoxLayout.PokemonIconSize * scale;
		if (entry.IconPath.Length == 0 || BoxIconCache.Get(entry.IconPath) is not { } icon)
		{
			PartyTheme.DrawPokeBall(this, center, side * 0.4f, ballId: entry.Ball, ring: 0f);
			return;
		}
		Vector2 size = icon.GetSize() * (side / Mathf.Max(icon.GetWidth(), icon.GetHeight()));
		DrawTextureRect(icon, new Rect2(center - size * 0.5f, size), false);
	}
}
