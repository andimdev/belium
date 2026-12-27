using System.Collections.Generic;
using System.Linq;
using Belium.Characters;
using Belium.Save;
using Belium.Save.Model;
using Belium.UI.Pokemon;
using Godot;

namespace Belium.UI.Overworld;

/// <summary>
/// Tarjeta del personaje en el mapa, en la esquina derecha: nombre, barra de vida y la Poké Ball de cada Pokémon del
/// equipo, en su orden y de izquierda a derecha. Con el cursor sobre una, sale el nombre de su Pokémon. Hace pareja con la tarjeta de tiempo (Scripts/time_card.gd): misma
/// altura en pantalla y misma distancia al borde. Cuándo se ve lo decide Scripts/ui_root.gd.
/// </summary>
public partial class CharacterCard : Control
{
	private const int NameSize = 31;
	private const float NameBaseline = 22f;
	private const float BarTop = 31f;
	private const float BarHeight = 8f;
	private const float BallRadius = 11f;
	private const int PartySize = 6;
	private const int HintSize = 23;
	private const float HintGap = 7f;
	private static readonly Vector2 HintPadding = new(12f, 4f);
	private static readonly Color BarFrame = new(0.02f, 0.02f, 0.035f, 0.62f);
	private static readonly Color Shade = new(0.02f, 0.02f, 0.035f, 0.75f);

	/// <summary>Lo que tarda en aparecer o irse.</summary>
	[Export(PropertyHint.Range, "0,2,0.05")] public float FadeSeconds { get; set; } = 0.35f;
	/// <summary>Lo que tarda la barra en llegar a la vida nueva.</summary>
	[Export(PropertyHint.Range, "0,2,0.05")] public float HealthSeconds { get; set; } = 0.5f;

	/// <summary>Lo que tarda en salir o irse el nombre de un Pokémon.</summary>
	[Export(PropertyHint.Range, "0,1,0.05")] public float HintSeconds { get; set; } = 0.12f;

	private readonly List<Ball> _balls = new();
	private string _name = "";
	private float _hpTarget = -1f;
	private float _hpShown;
	private bool _shown;
	private Tween _fade;
	private Tween _health;
	/// <summary>Bola bajo el cursor (−1 = ninguna) y la del último nombre, que sigue visible mientras se desvanece.</summary>
	private int _hovered = -1;
	private int _hinted;
	private float _hintAlpha;
	private Tween _hint;

	private readonly record struct Ball(string Id, bool Fainted, string PokemonName);

	private static Font TextFont => PartyTheme.Font;

	public override void _Ready()
	{
		TextureFilter = TextureFilterEnum.LinearWithMipmaps;
		MouseFilter = MouseFilterEnum.Pass;
		MouseExited += () => Hover(-1);
		Visible = false;
	}

	public override void _GuiInput(InputEvent e)
	{
		if (e is InputEventMouseMotion motion)
			Hover(BallAt(motion.Position));
	}

	/// <summary>Nombres de las Poké Balls dibujadas, de izquierda a derecha (pruebas).</summary>
	public string[] GetBallNames() => _balls.Select(b => b.PokemonName).ToArray();

	/// <summary>Muestra u oculta la tarjeta. Al irse el mapa (menú, batalla) desaparece con él, sin fundido.</summary>
	public void SetShown(bool shown)
	{
		shown = shown && Partida?.Current != null;
		if (shown == _shown)
			return;
		_shown = shown;
		_fade?.Kill();
		Visible = shown;
		if (!shown)
		{
			_hint?.Kill();
			_hovered = -1;
			_hintAlpha = 0f;
			return;
		}
		Modulate = Modulate with { A = 0f };
		_fade = NewTween();
		_fade.TweenProperty(this, "modulate:a", 1f, FadeSeconds);
	}

	/// <summary>Lee la partida en memoria y solo redibuja si algo cambió.</summary>
	public void Refresh()
	{
		if (!_shown || Partida?.Current is not { } save)
			return;
		string name = CharacterLibrary.DisplayName(save.PlayerCharacter);
		var balls = save.Character.Party.Where(p => p != null).Take(PartySize)
			.Select(p => new Ball(p.Ball, !p.IsEgg && p.Hp <= 0, PartySlotData.NameOf(p))).ToList();
		if (name != _name || !balls.SequenceEqual(_balls))
		{
			_name = name;
			_balls.Clear();
			_balls.AddRange(balls);
			if (_hovered >= _balls.Count)
				Hover(-1);
			QueueRedraw();
		}
		MoveHealth(Mathf.Clamp(save.Character.Hp / (float)CharacterState.MaxHp, 0f, 1f));
	}

	public override void _Draw()
	{
		DrawStringOutline(TextFont, new Vector2(0, NameBaseline + 1f), _name, HorizontalAlignment.Left, Size.X, NameSize, 6, Shade);
		DrawString(TextFont, new Vector2(0, NameBaseline), _name, HorizontalAlignment.Left, Size.X, NameSize, Colors.White);

		var bar = new Rect2(0, BarTop, Size.X, BarHeight);
		DrawStyleBox(PartyTheme.RoundedPanel(BarFrame, 5, 0f), bar.Grow(1.5f));
		if (_hpShown > 0.001f)
		{
			// Con muy poca vida sigue viéndose una punta redonda.
			float width = Mathf.Max(bar.Size.X * _hpShown, BarHeight);
			DrawStyleBox(PartyTheme.RoundedPanel(PartyTheme.HpColor(_hpShown), 4, 0f), new Rect2(bar.Position, new Vector2(width, BarHeight)));
		}

		for (int i = 0; i < _balls.Count; i++)
			PartyTheme.DrawPokeBall(this, BallCenter(i), BallRadius, _balls[i].Fainted, ballId: _balls[i].Id, ring: 0f);
		if (_hintAlpha > 0.001f && _hinted < _balls.Count)
			DrawHint();
	}

	/// <summary>Nombre del Pokémon bajo su bola, sin salirse por la derecha de la tarjeta.</summary>
	private void DrawHint()
	{
		string text = _balls[_hinted].PokemonName;
		float width = TextFont.GetStringSize(text, HorizontalAlignment.Left, -1, HintSize).X;
		var size = new Vector2(width, TextFont.GetHeight(HintSize)) + HintPadding * 2f;
		float x = Mathf.Min(BallCenter(_hinted).X - size.X * 0.5f, Size.X - size.X);
		var panel = new Rect2(new Vector2(x, Size.Y + HintGap), size);
		StyleBoxFlat style = PartyTheme.RoundedPanel(PartyTheme.PanelWhite with { A = _hintAlpha }, 9, 0.5f * _hintAlpha, 4);
		DrawStyleBox(style, panel);
		var baseline = panel.Position + HintPadding + new Vector2(0, TextFont.GetAscent(HintSize));
		DrawString(TextFont, baseline, text, HorizontalAlignment.Left, -1, HintSize, PartyTheme.TextDark with { A = _hintAlpha });
	}

	/// <summary>Seis sitios fijos: con menos Pokémon, los de la derecha quedan vacíos.</summary>
	private Vector2 BallCenter(int index) => new(BallRadius + BallStep * index, Size.Y - BallRadius);

	private float BallStep => (Size.X - BallRadius * 2f) / (PartySize - 1);

	/// <summary>Bola que hay en un punto de la tarjeta, con algo de margen alrededor; −1 si no hay ninguna.</summary>
	private int BallAt(Vector2 point)
	{
		int index = Mathf.RoundToInt((point.X - BallRadius) / BallStep);
		return index >= 0 && index < _balls.Count && Mathf.Abs(point.Y - BallCenter(index).Y) <= BallRadius + 4f ? index : -1;
	}

	private void Hover(int index)
	{
		if (index == _hovered)
			return;
		_hovered = index;
		if (index >= 0)
			_hinted = index;
		_hint?.Kill();
		_hint = NewTween();
		_hint.TweenMethod(Callable.From<float>(ShowHint), _hintAlpha, index >= 0 ? 1f : 0f, HintSeconds);
	}

	private void ShowHint(float alpha)
	{
		_hintAlpha = alpha;
		QueueRedraw();
	}

	private SaveService Partida => GetNodeOrNull<SaveService>("/root/Partida");

	private void MoveHealth(float ratio)
	{
		if (Mathf.IsEqualApprox(ratio, _hpTarget))
			return;
		bool first = _hpTarget < 0f;
		_hpTarget = ratio;
		_health?.Kill();
		if (first)
		{
			ShowHealth(ratio);
			return;
		}
		_health = NewTween();
		_health.TweenMethod(Callable.From<float>(ShowHealth), _hpShown, ratio, HealthSeconds);
	}

	private void ShowHealth(float ratio)
	{
		_hpShown = ratio;
		QueueRedraw();
	}

	private Tween NewTween()
	{
		Tween tween = CreateTween().SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
		tween.SetPauseMode(Tween.TweenPauseMode.Process);
		return tween;
	}
}
