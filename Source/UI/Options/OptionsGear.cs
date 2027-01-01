using System.Collections.Generic;
using Godot;

namespace Belium.UI.Options;

/// <summary>Engranaje de líneas que gira en el fondo de Opciones.</summary>
[Tool]
public partial class OptionsGear : Control
{
	private const float Hub = 0.42f;	// radio del círculo de dentro, respecto al exterior
	private const float Root = 0.76f;	// radio entre dientes

	[Export] public Color LineColor { get; set; } = Colors.White;
	[Export(PropertyHint.Range, "1,40,0.5")] public float LineWidth { get; set; } = 4f;
	[Export(PropertyHint.Range, "5,16")] public int Teeth { get; set; } = 8;
	/// <summary>Vueltas por segundo.</summary>
	[Export(PropertyHint.Range, "-1,1,0.005")] public float SpinSpeed { get; set; }

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Ignore;
		Resized += () => PivotOffset = Size * 0.5f;
		PivotOffset = Size * 0.5f;
		SetProcess(SpinSpeed != 0f && !Engine.IsEditorHint());
	}

	public override void _Process(double delta) => Rotation = Mathf.PosMod(Rotation + SpinSpeed * Mathf.Tau * (float)delta, Mathf.Tau);

	public override void _Draw()
	{
		Vector2 c = Size * 0.5f;
		float outer = Mathf.Min(Size.X, Size.Y) * 0.5f - LineWidth;
		var points = new List<Vector2>();
		float step = Mathf.Tau / Teeth;
		for (int i = 0; i < Teeth; i++)
		{
			float a = i * step;
			foreach ((float turn, float radius) in new[] { (-0.3f, Root), (-0.17f, 1f), (0.17f, 1f), (0.3f, Root) })
				points.Add(c + Vector2.FromAngle(a + turn * step) * outer * radius);
		}
		// Se cierra a mitad de un lado: la unión no cae en una esquina.
		points.Insert(0, (points[0] + points[^1]) * 0.5f);
		points.Add(points[0]);
		DrawPolyline(points.ToArray(), LineColor, LineWidth, true);
		DrawArc(c, outer * Hub, 0, Mathf.Tau, 64, LineColor, LineWidth, true);
	}
}
