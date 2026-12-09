using System.Collections.Generic;
using Belium.World.Actors;
using Godot;

namespace Belium.World.Fauna.Fireflies;

/// <summary>
/// Simulación de la nube de luciérnagas (sin nodos): presencia según la hora, paseo, deriva, piruetas,
/// tirones y pulsos de brillo. Vuelan en una caja alrededor de un centro y se envuelven por los bordes.
/// </summary>
public sealed class FireflySwarm
{
	public struct Firefly
	{
		public Vector3 Home; // x, z = punto de paseo; y = altura deseada sobre el suelo
		public float Heading, Ground;
		public Vector3 Phase, Freq;
		public float Rank; // orden de aparición por cantidad (0..1)
		public float InOffset, OutOffset; // horas tras el inicio en que llega / antes del final en que se va
		public float Presence; // 0..1 suavizado
		public Vector3 Personality; // x = gusto por piruetas, y = por tirones, z = calidez del tono
		public float PulseT, PulseLen, PulseFrom, PulseTo, PulsePeak, Brightness;
		public float PirTimer, PirT, PirLen, PirRadius, PirTurns; // PirT < 0 = sin pirueta
		public Vector3 PirA, PirB;
		public float DartTimer;
		public Vector3 DartOff, DartVel;
		public Vector3 Pos;
	}

	private readonly FireflySettings _s;
	private readonly FireflyWorldProbe _probe;
	private readonly RandomNumberGenerator _rng;
	private IReadOnlyList<ActorSample> _actors;
	private float _time;
	private int _frame;

	public Firefly[] Flies { get; private set; } = System.Array.Empty<Firefly>();
	public int Count => Flies.Length;

	public FireflySwarm(FireflySettings settings, FireflyWorldProbe probe, RandomNumberGenerator rng)
	{
		_s = settings;
		_probe = probe;
		_rng = rng;
	}

	public void Allocate(int n, Vector3 center)
	{
		Flies = new Firefly[n];
		// Rango de aparición repartido de forma uniforme (así la cantidad sube de forma estable).
		var ranks = new float[n];
		for (int i = 0; i < n; i++)
			ranks[i] = (i + _rng.Randf()) / Mathf.Max(n, 1);
		for (int i = n - 1; i > 0; i--)
		{
			int j = _rng.RandiRange(0, i);
			(ranks[i], ranks[j]) = (ranks[j], ranks[i]);
		}
		for (int i = 0; i < n; i++)
		{
			Flies[i].Rank = ranks[i];
			Spawn(ref Flies[i], center, true);
		}
	}

	/// <summary>Avanza la simulación. Devuelve el factor de noche (presencia máxima).</summary>
	public float Update(float dt, float hour, float moonlessFactor, Vector3 center, Vector3 wind,
		IReadOnlyList<ActorSample> actors = null)
	{
		_actors = actors;
		_time += dt;
		_frame++;
		var s = _s;
		var (since, length) = NightSchedule.Clock(hour, s.StartHour, s.EndHour);
		float desired = Mathf.Lerp(s.BaseCount, s.BaseCount * s.MoonlessMultiplier, moonlessFactor);
		float rankLimit = desired / Mathf.Max(Flies.Length, 1);
		float brightMult = Mathf.Lerp(1f, s.MoonlessBrightness, moonlessFactor);
		float half = s.AreaSize * 0.5f;
		float appearStep = dt / Mathf.Max(s.AppearSeconds, 0.01f);

		float nf = 0f;
		for (int i = 0; i < Flies.Length; i++)
		{
			ref var f = ref Flies[i];
			// Presencia: cada una llega y se va a su propia hora, y la cantidad depende de la luna.
			bool wants = f.Rank < rankLimit;
			if (!s.ForceNight)
				wants = wants && since >= f.InOffset && since <= length - f.OutOffset;
			f.Presence = Mathf.MoveToward(f.Presence, wants ? 1f : 0f, appearStep);
			if (f.Presence <= 0f)
				continue;
			nf = Mathf.Max(nf, f.Presence);
			Step(ref f, i, dt, center, half, wind);
			f.Brightness = Pulse(ref f, dt) * f.Presence * brightMult;
		}
		return nf;
	}

	private void Spawn(ref Firefly f, Vector3 center, bool first)
	{
		var s = _s;
		float half = s.AreaSize * 0.5f;
		var p = Vector3.Zero;
		for (int attempt = 0; attempt < 8; attempt++)
		{
			p = new Vector3(center.X + _rng.RandfRange(-half, half), 0f, center.Z + _rng.RandfRange(-half, half));
			if (!_probe.IsAvoided(p))
				break;
		}
		f.Home = new Vector3(p.X, _rng.RandfRange(s.MinHeight, s.MaxHeight), p.Z);
		f.Heading = _rng.Randf() * Mathf.Tau;
		f.Ground = _probe.SampleGround(p, center.Y);
		f.Phase = new Vector3(_rng.Randf() * Mathf.Tau, _rng.Randf() * Mathf.Tau, _rng.Randf() * Mathf.Tau);
		f.Freq = new Vector3(_rng.RandfRange(0.25f, 0.6f), _rng.RandfRange(0.35f, 0.9f), _rng.RandfRange(0.25f, 0.6f));
		f.Personality = new Vector3(_rng.RandfRange(0.3f, 1f), _rng.RandfRange(0.3f, 1f), _rng.Randf());
		if (first)
		{
			f.InOffset = _rng.Randf() * s.StaggerHours;
			f.OutOffset = _rng.Randf() * s.StaggerHours;
			f.Presence = 0f;
			float rest = _rng.RandfRange(s.RestBrightness.X, s.RestBrightness.Y);
			f.PulseFrom = rest;
			f.Brightness = rest;
			NewPulse(ref f);
			f.PulseT = _rng.Randf() * f.PulseLen;
		}
		f.PirT = -1f;
		f.PirTimer = RandRange(s.PirouetteInterval) / f.Personality.X;
		f.DartTimer = RandRange(s.DartInterval) / f.Personality.Y;
		f.DartOff = Vector3.Zero;
		f.DartVel = Vector3.Zero;
	}

	private float RandRange(Vector2 r) => _rng.RandfRange(Mathf.Min(r.X, r.Y), Mathf.Max(r.X, r.Y));

	private void NewPulse(ref Firefly f)
	{
		f.PulseT = 0f;
		f.PulseLen = _rng.RandfRange(Mathf.Min(_s.PulseMinSeconds, _s.PulseMaxSeconds), Mathf.Max(_s.PulseMinSeconds, _s.PulseMaxSeconds));
		f.PulseTo = RandRange(_s.RestBrightness);
		f.PulsePeak = RandRange(_s.PeakBrightness);
	}

	private void Step(ref Firefly f, int i, float dt, Vector3 center, float half, Vector3 wind)
	{
		var s = _s;
		float t = _time;
		var home = f.Home;

		// 1) Paseo: el punto de paseo avanza con un rumbo que gira poco a poco.
		f.Heading += (Mathf.Sin(t * 0.37f + f.Phase.X * 3f) * 0.9f + _rng.RandfRange(-0.6f, 0.6f)) * dt;
		float speed = s.WanderSpeed * (0.6f + 0.4f * Mathf.Sin(t * 0.21f + f.Phase.Y));
		home.X += Mathf.Cos(f.Heading) * speed * dt + wind.X * dt;
		home.Z += Mathf.Sin(f.Heading) * speed * dt + wind.Z * dt;
		// Altura deseada que sube y baja muy lento dentro del rango.
		float hmid = (s.MinHeight + s.MaxHeight) * 0.5f;
		float hamp = (s.MaxHeight - s.MinHeight) * 0.5f;
		home.Y = hmid + hamp * Mathf.Sin(t * 0.07f * f.Freq.Y + f.Phase.Z);

		// Si sale de la caja alrededor del jugador, entra por el lado opuesto.
		bool wrapped = false;
		if (home.X - center.X > half) { home.X -= s.AreaSize; wrapped = true; }
		else if (home.X - center.X < -half) { home.X += s.AreaSize; wrapped = true; }
		if (home.Z - center.Z > half) { home.Z -= s.AreaSize; wrapped = true; }
		else if (home.Z - center.Z < -half) { home.Z += s.AreaSize; wrapped = true; }
		if (wrapped && _probe.IsAvoided(home))
		{
			home.X += _rng.RandfRange(-3f, 3f);
			home.Z += _rng.RandfRange(-3f, 3f);
		}
		// Huida: si un personaje se acerca, se aparta hacia un lado como un insecto.
		if (Flee(ref f, ref home, dt))
			f.Heading += _rng.RandfRange(-0.8f, 0.8f) * dt * 6f;
		// Los edificios y demás obstáculos no se atraviesan: el punto de paseo rebota en la pared.
		if (_probe.PushOutXZ(ref home))
			f.Heading += Mathf.Pi;
		f.Home = home;

		// Suelo: se consulta cada 4 frames (repartido) o al envolver.
		if (wrapped || (i + _frame) % 4 == 0)
		{
			float g = _probe.SampleGround(home, center.Y);
			f.Ground = wrapped ? g : Mathf.Lerp(f.Ground, g, 0.5f);
		}

		// 2) Deriva suave en x/y/z (dos armónicos por eje).
		var ph = f.Phase;
		var fr = f.Freq;
		var drift = new Vector3(
			Mathf.Sin(t * fr.X + ph.X) + 0.4f * Mathf.Sin(t * fr.X * 2.3f + ph.Y),
			(Mathf.Sin(t * fr.Y + ph.Y) + 0.35f * Mathf.Sin(t * fr.Y * 2.7f + ph.Z)) * (s.DriftVertical / Mathf.Max(s.DriftAmplitude, 0.001f)),
			Mathf.Sin(t * fr.Z + ph.Z) + 0.4f * Mathf.Sin(t * fr.Z * 1.9f + ph.X)
		) * s.DriftAmplitude;

		// 3) Pirueta: un bucle completo en un plano inclinado, que empieza y termina en el sitio.
		var pir = Vector3.Zero;
		if (f.PirT >= 0f)
		{
			f.PirT += dt;
			float u = Mathf.Clamp(f.PirT / f.PirLen, 0f, 1f);
			float e = u * u * (3f - 2f * u);
			float ang = Mathf.Tau * f.PirTurns * e;
			pir = (f.PirA * (Mathf.Cos(ang) - 1f) + f.PirB * Mathf.Sin(ang)) * f.PirRadius;
			if (u >= 1f)
			{
				f.PirT = -1f;
				f.PirTimer = RandRange(s.PirouetteInterval) / f.Personality.X;
			}
		}
		else if (s.PirouetteInterval.Y > 0f)
		{
			f.PirTimer -= dt;
			if (f.PirTimer <= 0f)
				StartPirouette(ref f);
		}

		// 4) Tirón: impulso corto con muelle amortiguado (sale disparada y se frena).
		if (s.DartInterval.Y > 0f)
		{
			f.DartTimer -= dt;
			if (f.DartTimer <= 0f)
			{
				var dir = new Vector3(_rng.RandfRange(-1, 1), _rng.RandfRange(-0.5f, 0.7f), _rng.RandfRange(-1, 1)).Normalized();
				f.DartVel += dir * RandRange(s.DartStrength);
				// Parte del tirón se queda: cambia de sitio de verdad.
				f.Home += new Vector3(dir.X, 0f, dir.Z) * 0.25f;
				f.DartTimer = RandRange(s.DartInterval) / f.Personality.Y;
			}
		}
		var acc = -f.DartOff * 38f - f.DartVel * 8.5f;
		f.DartVel += acc * dt;
		f.DartOff += f.DartVel * dt;

		var p = new Vector3(home.X, f.Ground + home.Y, home.Z) + drift + pir + f.DartOff;
		p.Y = Mathf.Max(p.Y, f.Ground + 0.15f);
		// La deriva, las piruetas y los tirones tampoco las meten dentro: se deslizan por la pared.
		if (_probe.PushOut(ref p))
			f.DartVel = Vector3.Zero;
		f.Pos = p;
	}

	/// <summary>
	/// Aparta la luciérnaga de los personajes cercanos. Si el personaje se mueve, escapa sobre todo hacia el
	/// lado de su trayectoria en que ya está (y un poco hacia arriba); si está quieto, solo guarda la distancia.
	/// </summary>
	private bool Flee(ref Firefly f, ref Vector3 home, float dt)
	{
		if (_actors == null || _actors.Count == 0 || _s.FleeRadius <= 0f)
			return false;
		bool fled = false;
		foreach (var a in _actors)
		{
			// Solo si vuela a la altura del cuerpo (≈ 2 m sobre los pies).
			if (f.Pos.Y > a.Position.Y + 2.2f || f.Pos.Y < a.Position.Y - 0.5f)
				continue;
			var vel = new Vector3(a.Velocity.X, 0f, a.Velocity.Z);
			float speed = vel.Length();
			// Mira un poco hacia delante: se aparta antes de que el personaje llegue.
			var ahead = a.Position + vel * 0.25f;
			var d = new Vector3(f.Pos.X - ahead.X, 0f, f.Pos.Z - ahead.Z);
			float radius = _s.FleeRadius + a.Radius;
			float dist = d.Length();
			if (dist >= radius)
				continue;
			var away = dist > 0.01f ? d / dist : new Vector3(Mathf.Cos(f.Heading), 0f, Mathf.Sin(f.Heading));
			var dir = away;
			if (speed > 0.3f)
			{
				var fwd = vel / speed;
				var side = new Vector3(-fwd.Z, 0f, fwd.X);
				if (side.Dot(away) < 0f)
					side = -side;
				dir = (side * 0.85f + away * 0.45f).Normalized();
			}
			float s = 1f - dist / radius;
			s *= s;
			float boost = 1f + speed * 0.4f;
			home += dir * (_s.FleeSpeed * s * boost * dt);
			f.DartVel += (dir + Vector3.Up * (speed > 0.3f ? 0.35f : 0.1f)) * (_s.FleeKick * s * boost * dt);
			fled = true;
		}
		return fled;
	}

	private void StartPirouette(ref Firefly f)
	{
		f.PirT = 0f;
		f.PirLen = _rng.RandfRange(0.9f, 2.2f);
		f.PirTurns = _rng.Randf() < 0.7f ? 1f : 2f;
		f.PirRadius = RandRange(_s.PirouetteRadius);
		// Plano del bucle: entre horizontal y vertical, con orientación aleatoria.
		float yaw = _rng.Randf() * Mathf.Tau;
		float tilt = _rng.RandfRange(0.2f, 1.4f);
		var a = new Vector3(Mathf.Cos(yaw), 0f, Mathf.Sin(yaw));
		var side = new Vector3(-Mathf.Sin(yaw), 0f, Mathf.Cos(yaw));
		var b = (side * Mathf.Cos(tilt) + Vector3.Up * Mathf.Sin(tilt)).Normalized();
		if (_rng.Randf() < 0.5f)
			b = -b;
		f.PirA = a;
		f.PirB = b;
	}

	/// <summary>Brillo: sube y baja suavemente una vez por ciclo; cada ciclo dura entre 3 y 15 s.</summary>
	private float Pulse(ref Firefly f, float dt)
	{
		f.PulseT += dt;
		if (f.PulseT >= f.PulseLen)
		{
			f.PulseFrom = f.PulseTo;
			NewPulse(ref f);
		}
		float u = Mathf.Clamp(f.PulseT / f.PulseLen, 0f, 1f);
		float rest = Mathf.Lerp(f.PulseFrom, f.PulseTo, u * u * (3f - 2f * u));
		float bump = Mathf.Sin(Mathf.Pi * u);
		bump *= bump;
		return rest + Mathf.Max(f.PulsePeak - rest, 0f) * bump;
	}
}
