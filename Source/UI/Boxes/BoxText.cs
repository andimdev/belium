using System.Text;

namespace Belium.UI.Boxes;

/// <summary>Nombres preparados para buscar y ordenar en español.</summary>
public static class BoxText
{
	private const string Accented = "áàâäãéèêëíìîïóòôöõúùûüýÿçñ";
	private const string Plain = "aaaaaeeeeiiiiooooouuuuyycn";

	/// <summary>En minúsculas, sin tildes ni diéresis y sin espacios a los lados. La ñ cuenta como n.</summary>
	public static string ForSearch(string text)
	{
		var result = new StringBuilder(text.Length);
		foreach (char c in text.Trim().ToLowerInvariant())
		{
			int i = Accented.IndexOf(c);
			result.Append(i >= 0 ? Plain[i] : c);
		}
		return result.ToString();
	}

	/// <summary>Clave de orden alfabético español: como <see cref="ForSearch"/>, con la ñ entre la n y la o.</summary>
	public static string ForSorting(string text) => ForSearch(text.ToLowerInvariant().Replace("ñ", "n\uffff"));
}
