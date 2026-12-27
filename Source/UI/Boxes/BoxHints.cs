using Belium.UI.Pokemon;
using Godot;

namespace Belium.UI.Boxes;

/// <summary>
/// Pie de teclas del submenú de cajas. Los nodos están en la escena (se ven desde el primer fotograma); esta clase les añade
/// ENTER y cambia textos y teclas según lo que se esté haciendo.
/// </summary>
public sealed class BoxHints
{
	private readonly Control _hints;
	private readonly Control[] _enter;

	public BoxHints(Control hints)
	{
		_hints = hints;
		_enter = new Control[]
		{
			new() { CustomMinimumSize = new Vector2(18, 0), MouseFilter = Control.MouseFilterEnum.Ignore },
			new PartyKeyChip { KeyText = "ENTER" },
			new Label { LabelSettings = Text("BoxLabel").LabelSettings, VerticalAlignment = VerticalAlignment.Center },
		};
		int at = hints.GetNode("Space2").GetIndex();
		foreach (Control node in _enter)
		{
			hints.AddChild(node);
			hints.MoveChild(node, at++);
		}
	}

	/// <param name="vertical">Solo las flechas ↑ y ↓.</param>
	/// <param name="boxes">Q y E cambian de caja.</param>
	/// <param name="enter">Qué hace Enter («»: nada, no se muestra).</param>
	/// <param name="onlyEscape">Z no sirve para volver (se está escribiendo).</param>
	public void Show(string move, bool vertical, bool boxes, string enter, string back, bool onlyEscape = false)
	{
		Text("MoveLabel").Text = move;
		SetVisible(!vertical, "KeyLeft", "KeyRight");
		SetVisible(boxes, "Space1", "KeyQ", "KeyE", "BoxLabel");
		foreach (Control node in _enter)
			node.Visible = enter.Length > 0;
		((Label)_enter[2]).Text = enter;
		SetVisible(!onlyEscape, "KeyZ", "OrLabel");
		Text("BackLabel").Text = back;
	}

	/// <summary>Teclas y textos visibles, de izquierda a derecha (pruebas).</summary>
	public string Describe()
	{
		string text = "";
		foreach (Node node in _hints.GetChildren())
		{
			if (node is Label { Visible: true } label)
				text += label.Text + " ";
			else if (node is PartyKeyChip { Visible: true, KeyText.Length: > 0 } chip)
				text += $"[{chip.KeyText}] ";
		}
		return text.TrimEnd();
	}

	private Label Text(string name) => _hints.GetNode<Label>(name);

	private void SetVisible(bool visible, params string[] names)
	{
		foreach (string name in names)
			_hints.GetNode<Control>(name).Visible = visible;
	}
}
