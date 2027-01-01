using System.Collections.Generic;
using System.Linq;
using Belium.Save;
using Belium.Save.Model;
using Belium.UI.Pokemon;
using Godot;

namespace Belium.UI.Save;

/// <summary>
/// Tarjeta «Medallas»: las 8 de Sinnoh en dos filas; las que faltan, en silueta. Detrás gira la Poké Ball del submenú
/// Pokémon (nodo <c>Emblem</c> de la escena, Shaders/UI/pokeball_emblem.gdshader).
/// </summary>
public partial class SaveMedalPanel : Control
{
	private const int Columns = 4;
	private const float HeaderHeight = 36f;
	private const float Inset = 8f;
	private const float TabWidth = 150f;
	private const int Radius = 18;
	private static readonly Color Well = new(0.2f, 0.2f, 0.225f);

	private readonly List<TextureRect> _medals = new();
	private string[] _obtained = System.Array.Empty<string>();
	private ColorRect _emblem;
	private ShaderMaterial _missing;

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Ignore;
		_emblem = GetNode<ColorRect>("Emblem");
		_missing = new ShaderMaterial { Shader = ResourceLoader.Load<Shader>("res://Shaders/UI/medal_silhouette.gdshader") };
		foreach (GymMedal data in GymMedals.All)
		{
			var medal = new TextureRect
			{
				Texture = ResourceLoader.Load<Texture2D>(data.IconPath),
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				TextureFilter = TextureFilterEnum.LinearWithMipmaps,
				MouseFilter = MouseFilterEnum.Ignore,
				Material = _missing,
			};
			_medals.Add(medal);
			AddChild(medal);
		}
		Resized += Layout;
		Layout();
	}

	public void SetMedals(IReadOnlyList<MedalState> medals)
	{
		_obtained = medals.Where(b => b.Obtained).Select(b => b.Id).ToArray();
		for (int i = 0; i < _medals.Count; i++)
			_medals[i].Material = _obtained.Contains(GymMedals.All[i].Id) ? null : _missing;
	}

	/// <summary>Ids de las medallas que se ven en color (pruebas).</summary>
	public string[] GetObtained() => _obtained;

	private Rect2 WellRect => new(Inset, HeaderHeight, Size.X - Inset * 2f, Size.Y - HeaderHeight - Inset);

	private void Layout()
	{
		Rect2 well = WellRect;
		var cell = new Vector2(well.Size.X / Columns, well.Size.Y / 2f);
		float side = Mathf.Min(cell.X, cell.Y) - 8f;
		for (int i = 0; i < _medals.Count; i++)
		{
			Vector2 center = well.Position + cell * new Vector2(i % Columns + 0.5f, i / Columns + 0.5f);
			_medals[i].Size = new Vector2(side, side);
			_medals[i].Position = (center - _medals[i].Size * 0.5f).Round();
		}
		float emblem = well.Size.Y - 14f;
		_emblem.Size = new Vector2(emblem, emblem);
		_emblem.Position = well.GetCenter() - _emblem.Size * 0.5f;
		((ShaderMaterial)_emblem.Material).SetShaderParameter("rect_size", emblem);
		QueueRedraw();
	}

	public override void _Draw()
	{
		DrawStyleBox(PartyTheme.RoundedPanel(PartyTheme.PanelWhite, Radius), new Rect2(Vector2.Zero, Size));
		// Pestaña oscura con el corte en diagonal de las cabeceras del menú.
		var tab = new StyleBoxFlat { BgColor = PartyTheme.PanelDark, CornerDetail = 10, CornerRadiusTopLeft = Radius };
		DrawStyleBox(tab, new Rect2(0, 0, TabWidth, HeaderHeight - 6f));
		DrawColoredPolygon(new Vector2[] { new(TabWidth - 1f, 0), new(TabWidth + 18f, 0), new(TabWidth - 1f, HeaderHeight - 6f) }, PartyTheme.PanelDark);
		SaveText.SoftEdge(this, new Vector2(TabWidth + 18f, 0.5f), new Vector2(TabWidth - 1f, HeaderHeight - 6.5f), PartyTheme.PanelDark);
		SaveText.Draw(this, new Rect2(0, 0, TabWidth, HeaderHeight - 6f), "MEDALLAS", 25, Colors.White, HorizontalAlignment.Center);
		DrawStyleBox(PartyTheme.RoundedPanel(Well, 12, 0f), WellRect);
	}
}
