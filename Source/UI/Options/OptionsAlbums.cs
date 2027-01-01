using Belium.UI.Pokemon;
using Belium.UI.Save;
using Godot;

namespace Belium.UI.Options;

/// <summary>Los álbumes de música: una tarjeta por carátula, con una marca en la elegida.</summary>
public partial class OptionsAlbums : OptionsItem
{
	private const float Gap = 18f;
	private const float Frame = 6f;
	private const float NameHeight = 46f;
	private const float CoverRatio = 0.86f;	// alto de la carátula respecto a su ancho: la de Diamante Brillante es apaisada

	private int _hovered = -1;

	private OptionsAlbums() { }

	public OptionsAlbums(OptionEntry entry)
	{
		Entry = entry;
		TextureFilter = TextureFilterEnum.LinearWithMipmaps;	// las carátulas miden más de 1000 px y se ven a unos 200
	}

	public override float HeightFor(float width) => Mathf.Round((CardWidth(width) - Frame * 2f) * CoverRatio) + Frame + NameHeight;

	private float CardWidth(float width) => (width - Gap * (Entry.Values.Length - 1)) / Entry.Values.Length;

	public override Rect2 ValueRect(int index)
	{
		float width = CardWidth(Size.X);
		return new Rect2(index * (width + Gap), 0, width, Size.Y);
	}

	protected override void SetHover(Vector2 point)
	{
		int hovered = -1;
		for (int i = 0; i < Entry.Values.Length; i++)
			if (ValueRect(i).HasPoint(point))
				hovered = i;
		if (hovered == _hovered)
			return;
		_hovered = hovered;
		QueueRedraw();
	}

	public override void _Draw()
	{
		for (int i = 0; i < Entry.Values.Length; i++)
			DrawCard(ValueRect(i), Entry.Values[i], i == Value, i == _hovered);
		DrawArrow(Size.Y * 0.5f);
	}

	private void DrawCard(Rect2 card, OptionValue album, bool chosen, bool hovered)
	{
		Color frame = chosen ? PartyTheme.Accent : PartyTheme.PanelWhite;
		DrawStyleBox(PartyTheme.RoundedPanel(frame, 12, 0.5f, 7), card);
		var cover = new Rect2(card.Position + new Vector2(Frame, Frame), new Vector2(card.Size.X - Frame * 2f, card.Size.Y - Frame - NameHeight));
		if (PartyTheme.Texture(album.ImagePath) is { } image)
			DrawTextureRectRegion(image, cover, CenterCrop(image.GetSize(), cover.Size), Colors.White.Darkened(chosen ? 0f : hovered ? 0.12f : 0.38f));
		else
			DrawRect(cover, PartyTheme.PanelDark);

		string[] lines = album.Text.Split('\n');
		int size = lines.Length > 1 ? 20 : 27;
		float lineHeight = lines.Length > 1 ? 19f : NameHeight;
		float top = cover.End.Y + (NameHeight - lineHeight * lines.Length) * 0.5f;
		for (int i = 0; i < lines.Length; i++)
			SaveText.Draw(this, new Rect2(card.Position.X + 8f, top + lineHeight * i, card.Size.X - 16f, lineHeight), lines[i], size,
				chosen ? Colors.White : PartyTheme.TextDark, HorizontalAlignment.Center);

		if (!chosen)
			return;
		Vector2 c = new(cover.End.X - 22f, cover.Position.Y + 22f);
		DrawCircle(c, 18f, Colors.White, true, -1f, true);
		DrawCircle(c, 15f, PartyTheme.Accent, true, -1f, true);
		DrawPolyline(new[] { c + new Vector2(-7.5f, 0.5f), c + new Vector2(-2f, 6f), c + new Vector2(8f, -5.5f) }, Colors.White, 4f, true);
	}

	/// <summary>La parte central de la imagen con las proporciones de <paramref name="target"/>.</summary>
	private static Rect2 CenterCrop(Vector2 image, Vector2 target)
	{
		float scale = Mathf.Min(image.X / target.X, image.Y / target.Y);
		Vector2 size = target * scale;
		return new Rect2((image - size) * 0.5f, size);
	}
}
