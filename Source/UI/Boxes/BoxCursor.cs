using Belium.UI.Pokemon;
using Godot;

namespace Belium.UI.Boxes;

/// <summary>Cursor de las cajas: marco del color de selección del menú con una flecha (encima, o a la izquierda
/// en el equipo para no tapar la tarjeta de arriba). Se desliza entre huecos.</summary>
public partial class BoxCursor : Control
{
	private const float MoveSeconds = 0.09f;
	private const float Margin = 3f;

	private Tween _move;
	private float _time;
	private int _radius = 9;
	private bool _placed;
	private bool _pointerOnLeft;

	public override void _Ready() => MouseFilter = MouseFilterEnum.Ignore;

	/// <summary>Lleva el cursor a un rectángulo del padre.</summary>
	public void MoveTo(Rect2 target, int radius, bool pointerOnLeft, bool instant)
	{
		_pointerOnLeft = pointerOnLeft;
		_move?.Kill();
		_radius = radius;
		Rect2 r = target.Grow(Margin);
		if (instant || !_placed)
		{
			_placed = true;
			Position = r.Position;
			Size = r.Size;
			return;
		}
		_move = CreateTween().SetPauseMode(Tween.TweenPauseMode.Process).SetParallel()
			.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
		_move.TweenProperty(this, "position", r.Position, MoveSeconds);
		_move.TweenProperty(this, "size", r.Size, MoveSeconds);
	}

	public override void _Process(double delta)
	{
		_time = (_time + (float)delta) % 1000f;
		QueueRedraw();
	}

	public override void _Draw()
	{
		float pulse = 0.5f + 0.5f * Mathf.Sin(_time * 4f);
		StyleBoxFlat frame = PartyTheme.RoundedPanel(PartyTheme.Accent, _radius + 3, 0f);
		frame.DrawCenter = false;
		frame.SetBorderWidthAll(4);
		frame.BorderColor = PartyTheme.Accent;
		frame.ShadowColor = PartyTheme.Accent with { A = 0.25f + 0.2f * pulse };
		frame.ShadowSize = 6;
		DrawStyleBox(frame, new Rect2(Vector2.Zero, Size));

		Vector2 dir = _pointerOnLeft ? Vector2.Right : Vector2.Down;
		Vector2 edge = _pointerOnLeft ? new Vector2(0, Size.Y * 0.5f) : new Vector2(Size.X * 0.5f, 0);
		Vector2 tip = edge + dir * (3f - 4f * pulse);
		DrawPointer(tip + dir * 3f, dir, 14f, PartyTheme.Outline);
		DrawPointer(tip, dir, 9f, Colors.White);
	}

	/// <summary>Triángulo que apunta hacia <paramref name="dir"/>, de semiancho <paramref name="half"/>.</summary>
	private void DrawPointer(Vector2 tip, Vector2 dir, float half, Color color)
	{
		Vector2 back = tip - dir * half * 1.15f;
		Vector2 side = dir.Orthogonal() * half;
		Vector2 a = back + side;
		Vector2 b = back - side;
		DrawColoredPolygon(new[] { tip, a, b }, color);
		DrawPolyline(new[] { tip, a, b, tip }, color, 1.5f, true);
	}
}
