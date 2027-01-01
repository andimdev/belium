using Belium.UI.Pokemon;
using Godot;

namespace Belium.UI.Save;

/// <summary>
/// Aviso de guardado, arriba a la derecha: un anillo que gira con «Guardando...» y, al terminar, una marca con el resultado.
/// </summary>
public partial class SaveIndicator : Control
{
	private enum State { Saving, Saved, Failed }

	private const float PanelHeight = 42f;
	private const int TextSize = 28;
	private const float RingRadius = 11f;
	private static readonly Color Done = new(0.27f, 0.86f, 0.42f);

	private State _state;
	private float _spin;
	private Tween _fade;

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Ignore;
		Visible = false;
	}

	/// <summary>Texto que se ve, o "" si el aviso está oculto (pruebas).</summary>
	public string GetText() => Visible ? Message : "";

	private string Message => _state switch
	{
		State.Saving => "Guardando...",
		State.Saved => "Partida guardada",
		_ => "No se pudo guardar",
	};

	public void ShowSaving()
	{
		SetState(State.Saving);
		_fade?.Kill();
		Visible = true;
		Modulate = new Color(1, 1, 1, 0);
		_fade = CreateTween().SetPauseMode(Tween.TweenPauseMode.Process);
		_fade.TweenProperty(this, "modulate:a", 1f, 0.12f);
	}

	/// <summary>Muestra el resultado un momento y se va.</summary>
	public void ShowResult(bool saved)
	{
		SetState(saved ? State.Saved : State.Failed);
		_fade?.Kill();
		Modulate = Colors.White;
		_fade = CreateTween().SetPauseMode(Tween.TweenPauseMode.Process);
		_fade.TweenInterval(saved ? 1.8 : 3.5);
		_fade.TweenProperty(this, "modulate:a", 0f, 0.3f);
		_fade.TweenCallback(Callable.From(() => Visible = false));
	}

	private void SetState(State state)
	{
		_state = state;
		Size = new Vector2(66f + PartyTheme.Font.GetStringSize(Message, HorizontalAlignment.Left, -1, TextSize).X, PanelHeight);
		QueueRedraw();
	}

	public override void _Process(double delta)
	{
		if (!Visible || _state != State.Saving)
			return;
		_spin = (_spin + (float)delta * 6.5f) % Mathf.Tau;
		QueueRedraw();
	}

	public override void _Draw()
	{
		// Pegado al borde derecho de la pantalla: su posición es la de la esquina superior derecha.
		var rect = new Rect2(-Size.X, 0, Size.X, PanelHeight);
		DrawStyleBox(PartyTheme.RoundedPanel(PartyTheme.FooterBg with { A = 0.94f }, 22, 0.45f, 6), rect);
		Vector2 c = rect.Position + new Vector2(28f, PanelHeight * 0.5f);
		switch (_state)
		{
			case State.Saving:
				DrawArc(c, RingRadius, 0, Mathf.Tau, 40, new Color(1, 1, 1, 0.2f), 4f, true);
				DrawArc(c, RingRadius, _spin, _spin + Mathf.Pi * 0.6f, 24, Colors.White, 4f, true);
				break;
			case State.Saved:
				DrawPolyline(new[] { c + new Vector2(-9, 0), c + new Vector2(-2.5f, 7), c + new Vector2(10, -8) }, Done, 4.5f, true);
				break;
			default:
				DrawLine(c + new Vector2(-8, -8), c + new Vector2(8, 8), PartyTheme.Accent, 4.5f, true);
				DrawLine(c + new Vector2(8, -8), c + new Vector2(-8, 8), PartyTheme.Accent, 4.5f, true);
				break;
		}
		SaveText.Draw(this, new Rect2(rect.Position.X + 48f, 0, rect.Size.X - 58f, PanelHeight), Message, TextSize, Colors.White);
	}
}
