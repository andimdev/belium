using System.Threading.Tasks;
using Godot;

namespace Belium.Graphics.Preparation;

/// <summary>Negro con una barra fina abajo. El texto y la barra solo salen si la carga tarda.</summary>
public partial class PreparationScreen : CanvasLayer
{
	/// <summary>Por encima de las transiciones de SceneLoader (120).</summary>
	private const int AboveTransitions = 121;
	private const double QuietSeconds = 0.6;
	private const float BarWidth = 260f;
	private const float FadeSeconds = 0.35f;

	private ColorRect _cover;
	private VBoxContainer _status;
	private ColorRect _bar;

	public float Progress { set => _bar.CustomMinimumSize = new Vector2(BarWidth * Mathf.Clamp(value, 0f, 1f), 3f); }

	public override void _Ready()
	{
		Layer = AboveTransitions;
		_cover = new ColorRect { Color = Colors.Black };
		AddChild(_cover);
		_cover.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

		_status = new VBoxContainer { Visible = false };
		_status.AddThemeConstantOverride("separation", 8);
		_cover.AddChild(_status);
		_status.AddChild(new Label { Text = "Preparando el mapa..." });
		var track = new ColorRect { Color = new Color(1f, 1f, 1f, 0.18f), CustomMinimumSize = new Vector2(BarWidth, 3f) };
		_status.AddChild(track);
		_bar = new ColorRect { Color = Colors.White };
		track.AddChild(_bar);
		_status.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomLeft, Control.LayoutPresetMode.Minsize, 28);
		_status.GrowVertical = Control.GrowDirection.Begin;
		GetTree().CreateTimer(QuietSeconds).Timeout += () =>
		{
			if (IsInstanceValid(_status))
				_status.Visible = true;
		};
	}

	public async Task FadeOut()
	{
		_status.Visible = false;
		Tween tween = CreateTween();
		tween.SetPauseMode(Tween.TweenPauseMode.Process);
		tween.TweenProperty(_cover, "modulate:a", 0f, FadeSeconds);
		await ToSignal(tween, Tween.SignalName.Finished);
		Visible = false;
	}
}
