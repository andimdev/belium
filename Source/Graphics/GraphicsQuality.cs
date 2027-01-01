using System;
using Godot;

namespace Belium.Graphics;

/// <summary>
/// Lo que cambia en cada nivel de «Calidad» (submenú de Opciones). <see cref="High"/> es el aspecto con que se hizo el juego: sus
/// valores son los de project.godot y los de los mapas (factores en 1); los demás se miden contra él.
/// <para>
/// <see cref="GraphicsService"/> aplica lo que depende del motor y de los nodos ajenos (Sky3D, Terrain3D). Lo demás lo lee de
/// <see cref="Current"/> quien lo dibuja: lluvia y nieve, luciérnagas, reflejo del Pokémon y modelos de los submenús.
/// </para>
/// </summary>
public sealed record GraphicsQuality(string Id)
{
	public Viewport.Msaa Msaa { get; init; } = Viewport.Msaa.Msaa2X;
	/// <summary>Resolución del mundo 3D respecto a la de la ventana. La interfaz va siempre a resolución completa.</summary>
	public float Scale3D { get; init; } = 1f;
	/// <summary>Píxeles del mapa de sombras del sol y la luna.</summary>
	public int SunShadowSize { get; init; } = 2048;
	/// <summary>Distancia a la que llegan esas sombras, respecto a la que pone cada mapa.</summary>
	public float SunShadowReach { get; init; } = 1f;
	/// <summary>Píxeles para las sombras de faroles y demás luces; 0 las quita.</summary>
	public int LampShadowSize { get; init; } = 2048;
	public RenderingServer.ShadowQuality SoftShadows { get; init; } = RenderingServer.ShadowQuality.SoftLow;
	public bool CloudShadows { get; init; } = true;
	/// <summary>
	/// Distancia a la que se ve la hierba, respecto a la que pone cada mapa (45 m). No bajarla de 1: Terrain3D la oculta por cuadros de
	/// 32 m según la distancia a su centro, y con menos desaparecen a la vista cuadros enteros a pocos metros del jugador.
	/// </summary>
	public float GrassReach { get; init; } = 1f;
	/// <summary>Parte de las gotas, copos, granizo, arena y salpicaduras que se dibuja.</summary>
	public float Precipitation { get; init; } = 1f;
	/// <summary>Lado en píxeles del reflejo del Pokémon en el agua; 0 lo quita.</summary>
	public int PokemonReflectionSize { get; init; } = 320;
	public bool FireflyGroundGlow { get; init; } = true;
	public bool FireflyLights { get; init; } = true;
	/// <summary>Suavizado de bordes de los modelos del submenú Pokémon y de las cajas.</summary>
	public Viewport.Msaa ModelMsaa { get; init; } = Viewport.Msaa.Msaa4X;
	public Viewport.AnisotropicFiltering Anisotropy { get; init; } = Viewport.AnisotropicFiltering.Anisotropy4X;

	public static readonly GraphicsQuality Low = new("low")
	{
		Msaa = Viewport.Msaa.Disabled,
		Scale3D = 0.75f,
		SunShadowSize = 1024,
		SunShadowReach = 0.6f,
		LampShadowSize = 0,
		SoftShadows = RenderingServer.ShadowQuality.Hard,
		CloudShadows = false,
		Precipitation = 0.4f,
		PokemonReflectionSize = 0,
		FireflyGroundGlow = false,
		FireflyLights = false,
		ModelMsaa = Viewport.Msaa.Disabled,
		Anisotropy = Viewport.AnisotropicFiltering.Anisotropy2X,
	};

	public static readonly GraphicsQuality Medium = new("medium")
	{
		Msaa = Viewport.Msaa.Disabled,
		SunShadowReach = 0.83f,
		LampShadowSize = 1024,
		SoftShadows = RenderingServer.ShadowQuality.SoftVeryLow,
		Precipitation = 0.7f,
		PokemonReflectionSize = 160,
		FireflyLights = false,
		ModelMsaa = Viewport.Msaa.Msaa2X,
	};

	public static readonly GraphicsQuality High = new("high");

	public static readonly GraphicsQuality Ultra = new("ultra")
	{
		Msaa = Viewport.Msaa.Msaa4X,
		SunShadowSize = 4096,
		LampShadowSize = 4096,
		SoftShadows = RenderingServer.ShadowQuality.SoftMedium,
		GrassReach = 1.33f,
		PokemonReflectionSize = 512,
		Anisotropy = Viewport.AnisotropicFiltering.Anisotropy16X,
	};

	/// <summary>En OpenGL, los niveles con el mismo valor dibujan el mapa con los mismos shaders.</summary>
	public (bool SmoothShadows, bool FullResolution) ShaderVariant => (SoftShadows != RenderingServer.ShadowQuality.Hard, Scale3D == 1f);

	/// <summary>De menor a mayor.</summary>
	public static readonly GraphicsQuality[] All = { Low, Medium, High, Ultra };
	public static GraphicsQuality Default => High;

	/// <summary>El nivel en uso. Lo cambia <see cref="GraphicsService"/>.</summary>
	public static GraphicsQuality Current { get; internal set; } = High;

	/// <summary>El nivel con ese id, o el de por defecto.</summary>
	public static GraphicsQuality Of(string id)
	{
		GraphicsQuality quality = Array.Find(All, q => q.Id == id) ?? Default;
		return OpenGlOutput.IsActive ? quality.InOpenGl() : quality;
	}

	/// <summary>
	/// En OpenGL el filtro de las sombras cambia los shaders de todo el mapa. Solo hay dos (sin filtro y con él): con el mismo en
	/// Medio, Alto y Ultra, cambiar entre ellos no obliga a prepararlos otra vez en plena partida (<see cref="ShaderVariant"/>).
	/// </summary>
	private GraphicsQuality InOpenGl() =>
		SoftShadows == RenderingServer.ShadowQuality.SoftVeryLow ? this with { SoftShadows = RenderingServer.ShadowQuality.SoftLow } : this;
}
