using System;
using System.IO;
using Belium.Save.Model;

namespace Belium.Save;

/// <summary>
/// Archivo de la partida en una carpeta (por defecto <c>user://Saved</c>, ya convertida a ruta absoluta):
/// <c>partida.dat</c> y, solo si <see cref="WriteJsonMirror"/> (fase de desarrollo: juego ejecutado con el binario
/// del editor), su espejo legible <c>partida.json</c> con el mismo contenido. El juego solo lee el <c>.dat</c>.
/// Escritura atómica: se escribe un <c>.tmp</c>, se vuelca al disco y se renombra sobre el archivo final.
/// No se guarda ningún <c>.backup</c>.
/// Sin dependencias de Godot: se puede probar fuera del motor.
/// </summary>
public sealed class SaveStore
{
	public const string DatFileName = "partida.dat";
	public const string JsonFileName = "partida.json";
	public const string TempSuffix = ".tmp";

	public string Directory { get; }
	public string DatPath => Path.Combine(Directory, DatFileName);
	public string JsonPath => Path.Combine(Directory, JsonFileName);

	/// <summary>Si es true, cada <see cref="Write"/> escribe también <c>partida.json</c> (solo desarrollo).</summary>
	public bool WriteJsonMirror { get; }

	public SaveStore(string absoluteDirectory, bool writeJsonMirror = false)
	{
		Directory = absoluteDirectory;
		WriteJsonMirror = writeJsonMirror;
	}

	public bool DatExists => File.Exists(DatPath);

	/// <summary>Lee y valida <c>partida.dat</c>. Lanza <see cref="SaveCorruptException"/> si está dañado.</summary>
	public SaveFile ReadDat() => ReadDatFile(DatPath);

	public static SaveFile ReadDatFile(string path) => ReadDatBytes(File.ReadAllBytes(path));

	/// <summary>Lee y valida el contenido de un <c>.dat</c> ya en memoria (p. ej. el incluido en la build).</summary>
	public static SaveFile ReadDatBytes(byte[] bytes)
	{
		byte[] json = SaveCodec.Decode(bytes, out int headerVersion);
		SaveFile save = SaveJson.Parse(json);
		if (save.FormatVersion != headerVersion)
			throw new SaveCorruptException($"La cabecera dice versión {headerVersion} y el JSON {save.FormatVersion}.");
		return save;
	}

	/// <summary>Escribe <c>partida.dat</c> y, con <see cref="WriteJsonMirror"/>, después <c>partida.json</c>
	/// (mismo JSON indentado que va cifrado dentro del .dat). Ambos atómicos.</summary>
	public void Write(SaveFile save)
	{
		System.IO.Directory.CreateDirectory(Directory);
		byte[] json = SaveJson.ToUtf8(save);
		WriteAtomic(DatPath, SaveCodec.Encode(json, save.FormatVersion));
		if (WriteJsonMirror)
			WriteAtomic(JsonPath, json);
	}

	/// <summary>Borra el .dat, el .json espejo y sus .tmp (partida nueva confirmada, pruebas).</summary>
	public void Delete()
	{
		foreach (var path in new[] { DatPath, DatPath + TempSuffix, JsonPath, JsonPath + TempSuffix })
			if (File.Exists(path))
				File.Delete(path);
	}

	public static void WriteAtomic(string path, ReadOnlySpan<byte> bytes)
	{
		string tmp = path + TempSuffix;
		using (var stream = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
		{
			stream.Write(bytes);
			stream.Flush(flushToDisk: true);
		}
		File.Move(tmp, path, overwrite: true);
	}
}
