using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;

namespace Belium.Save;

/// <summary>
/// Formato <c>.dat</c> (Docs/sistema_guardado.md §8): <c>"BLM1"</c> (4 bytes) + format_version (uint16 LE)
/// + nonce (12 bytes, nuevo en cada guardado) + JSON comprimido con gzip y cifrado con AES-GCM + etiqueta (16 bytes).
/// La cabecera (firma + versión) va como datos asociados: tocar cualquier byte del archivo hace fallar la etiqueta.
/// La clave va dentro del juego: impide editar con un editor genérico, no frena a quien descompile.
/// </summary>
public static class SaveCodec
{
	public const int HeaderSize = 6;
	public const int NonceSize = 12;
	public const int TagSize = 16;
	private static readonly byte[] Magic = { (byte)'B', (byte)'L', (byte)'M', (byte)'1' };

	private static readonly byte[] Key =
	{
		0xCD, 0x3D, 0xF5, 0x77, 0x3B, 0xF7, 0xD0, 0x18, 0xF7, 0x84, 0x88, 0x7D, 0xB4, 0x92, 0xD9, 0x6A,
		0x9E, 0x49, 0x08, 0x56, 0x59, 0xD2, 0x44, 0x5D, 0x39, 0x82, 0x51, 0x9A, 0x6E, 0x42, 0x39, 0x34,
	};

	public static byte[] Encode(ReadOnlySpan<byte> json, int formatVersion)
	{
		byte[] plain = Gzip(json);
		byte[] output = new byte[HeaderSize + NonceSize + plain.Length + TagSize];
		var header = output.AsSpan(0, HeaderSize);
		Magic.CopyTo(header);
		BinaryPrimitives.WriteUInt16LittleEndian(header[4..], checked((ushort)formatVersion));
		var nonce = output.AsSpan(HeaderSize, NonceSize);
		RandomNumberGenerator.Fill(nonce);
		var cipher = output.AsSpan(HeaderSize + NonceSize, plain.Length);
		var tag = output.AsSpan(HeaderSize + NonceSize + plain.Length, TagSize);
		using var aes = new AesGcm(Key, TagSize);
		aes.Encrypt(nonce, plain, cipher, tag, header);
		return output;
	}

	/// <summary>Devuelve el JSON (UTF-8). Lanza <see cref="SaveCorruptException"/> si el archivo no es válido.</summary>
	public static byte[] Decode(ReadOnlySpan<byte> data, out int formatVersion)
	{
		formatVersion = 0;
		if (data.Length < HeaderSize + NonceSize + TagSize)
			throw new SaveCorruptException($"Archivo demasiado corto ({data.Length} bytes).");
		var header = data[..HeaderSize];
		if (!header[..4].SequenceEqual(Magic))
			throw new SaveCorruptException("Firma BLM1 ausente.");
		formatVersion = BinaryPrimitives.ReadUInt16LittleEndian(header[4..]);
		var nonce = data.Slice(HeaderSize, NonceSize);
		int cipherLength = data.Length - HeaderSize - NonceSize - TagSize;
		var cipher = data.Slice(HeaderSize + NonceSize, cipherLength);
		var tag = data.Slice(HeaderSize + NonceSize + cipherLength, TagSize);
		byte[] plain = new byte[cipherLength];
		try
		{
			using var aes = new AesGcm(Key, TagSize);
			aes.Decrypt(nonce, cipher, tag, plain, header);
		}
		catch (CryptographicException e)
		{
			throw new SaveCorruptException("La firma no coincide: el archivo fue modificado o está dañado.", e);
		}
		try
		{
			return Gunzip(plain);
		}
		catch (InvalidDataException e)
		{
			throw new SaveCorruptException("Los datos descifrados no son gzip válido.", e);
		}
	}

	private static byte[] Gzip(ReadOnlySpan<byte> data)
	{
		using var ms = new MemoryStream();
		using (var gz = new GZipStream(ms, CompressionLevel.Optimal, leaveOpen: true))
			gz.Write(data);
		return ms.ToArray();
	}

	private static byte[] Gunzip(byte[] data)
	{
		using var input = new MemoryStream(data);
		using var gz = new GZipStream(input, CompressionMode.Decompress);
		using var output = new MemoryStream();
		gz.CopyTo(output);
		return output.ToArray();
	}
}
