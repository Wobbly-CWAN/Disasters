using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using ModdingToolkit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Disasters.Goo
{
    /// <summary>The eruption: our own gobs, drops, mist and smoke from all six mouths, moved by us and drawn through
    /// <see cref="Puffs"/>. Drawn only, every PC by itself; broken once, it stops and the leak goes on.</summary>
    internal static class GooErupt
    {
        private const byte Gob = 0, Drop = 1, Mist = 2, Smoke = 3, Core = 4, Comet = 5, Sent = 6, Popped = 7, Kinds = 8;
        // A landing near a camera: how long its balls go out, how near its puff is made and how many get one a frame.
        private const float PopTime = 0.45f, PuffNear = 80f, PuffLife = 0.6f;
        private const int PuffBits = 4, PuffsAFrame = 6, BallsMost = 6;
        private static readonly Vector4[] Balls = new Vector4[BallsMost];
        private static int _puffFrame, _puffs;
        // Something that moves under a landing near a camera gets a splat of its own; so many rays a frame for it.
        private const float CarNear = 60f, CarOver = 4f, CarRay = 6f;
        private const int CarsAFrame = 4, WallsAFrame = 4;
        private const float WallNear = 40f, WallAheadTime = 0.4f;
        private static int _carFrame, _cars, _wallFrame, _walls;
        private const int LanderBeads = 5;
        /// <summary>A thing with less than this left in the air does not pop up this near a camera.</summary>
        private const float TooLate = 2f, TooNear = 150f;
        private const int Capacity = 6144, Cameras = 8, Side = 64;
        // How far from where it would come down a thing looks for its place, by what it is.
        private const float GobReach = 16f, CometReach = 24f, DropReach = 10f, DripReach = 8f;
        // What has landed stays this long, near a camera until its goo is drawn and so long at most.
        private const float Sit = 0.25f, SitMost = 1.2f, SitNear = 64f;
        private const int Ring = 64;
        private const float Gravity = 19.62f, Ground = 71f, BitLife = 12f, CometLife = 16f, JoltGap = 0.7f;
        private const string PuffTexture = "_ParticleBillboardReplacement";
        private static readonly int[] Caps = { 2300, 1300, 700, 720, 160, 110, 600, 240 };
        private static readonly Color GobGreen = new Color(0.32f, 1f, 0.18f), MistGreen = new Color(0.45f, 0.95f, 0.30f),
            SmokeDark = new Color(0.04f, 0.20f, 0.05f), SmokeMid = new Color(0.10f, 0.40f, 0.08f),
            SmokeLight = new Color(0.42f, 0.95f, 0.20f), Haze = new Color(0.45f, 0.62f, 0.40f),
            CoreHot = new Color(0.95f, 1f, 0.28f), CoreCool = new Color(0.40f, 0.85f, 0.14f),
            BeadGreen = new Color(0.18f, 0.95f, 0.10f), HaloGreen = new Color(0.55f, 1f, 0.35f),
            RopeEdge = new Color(0.03f, 0.30f, 0.03f);

        private struct Bit
        {
            internal Vector3 At, Speed;
            internal float Age, Life, Size, Turn, Shade;
            internal byte Kind, Chimney;
            // Where and when (seconds after the blow) it comes down, how long it has sat there, and the cover's site.
            internal Vector3 To;
            internal float Lands, Sat;
            internal Fate Fate;
            internal byte Site;
            internal short Tx, Tz;
            /// <summary>Bound for the far sheet's green that comes only after it is there.</summary>
            internal bool Soon;
            /// <summary>Of a thing thrown for a site: the beads of its tail.</summary>
            internal byte Beads;
            // Of a thing with a wall in its way: looked for once, and then where it hits.
            internal bool Sought, Walled;
            internal Vector3 Normal;
            internal Rigidbody Body;
            internal int Layer;
        }

        private struct Landing
        {
            internal Vector3 At;
            internal int Tx, Tz, Site, Frame;
            internal bool Claim;
        }

        // The landings still to be looked at: is the goo there two frames on.
        private static readonly Landing[] Looking = new Landing[Ring];
        private static int _lookFirst, _lookCount, _gooSeen;
        /// <summary>Seconds after the blow, standing still once the leak is shut off.</summary>
        private static double _now;

        // For the log and the self-test: this leak's.
        internal static int Reached, OnSite, InGoo, OnFar, OnSlick, OnWall, Sprayed, Aged, Fell, Looked, Unsplatted;
        // Why things sprayed, and the far ones whose green comes late.
        internal static int NoneBare, NoneFar, NoneWater, NoneHigh, NoTile, FarSoon;
        // Things thrown for a site, those that arrived, and near sites that got none.
        internal static int Landers, LandersDown, Unseen, LandersNear;
        /// <summary>Still in the air: walks the bits, not for every frame.</summary>
        internal static int LandersFlying
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _count; i++)
                    if (Bits[i].Kind == Sent && Bits[i].Sat <= 0f) n++;
                return n;
            }
        }
        internal static int LandersMost { get; private set; }
        // Balls made, the most at once, and those that left with their site not yet drawn.
        internal static int Pops, PopsUnseen;
        /// <summary>Splats on things that move.</summary>
        internal static int OnCar;
        internal static int PopsMost { get; private set; }

        private static readonly Bit[] Bits = new Bit[Capacity];
        private static readonly int[] Live = new int[Kinds];
        /// <summary>What is left over of each chimney's and kind's count from frame to frame.</summary>
        private static readonly double[] Owed = new double[6 * Kinds];
        private static readonly double[] Powers = new double[6];
        private static readonly Vector3[] Eyes = new Vector3[Cameras];
        private static readonly Dictionary<int, float> LastJolt = new Dictionary<int, float>();
        /// <summary>Each chimney's jets for the stretch that runs.</summary>
        private static readonly EruptRules.Jet[][] JetsOf = MakeJets();
        private static readonly int[] JetCount = new int[6];
        private static readonly double[] JetWeights = new double[6];
        private static int _jetsFor = -1;
        private static bool _lean;
        private static int _count, _eyes, _burst, _surge, _frames, _timed;
        /// <summary>The blobs of the burst that starts on each chimney this frame; 0 for most frames.</summary>
        private static readonly int[] Kick = new int[6];
        private static Rng _rng;
        private static double _governor = 1, _frameSum, _frameSeconds, _msSum;
        private static Transform _holder;
        private static Puffs _gobs, _strings, _mists, _billows, _cores, _comets, _edges, _pats;
        // The light on a landing's ball; the first camera's up and right this frame; the widest ball drawn, in degrees.
        private static readonly Color BallLight = Color.Lerp(GobGreen, Color.white, 0.45f);
        private static Vector3 _up = Vector3.up, _right = Vector3.right;
        internal static float BallWidest;
        /// <summary>The widest ball in metres, the landings that threw balls, and the fewest of one.</summary>
        internal static float BallMetres;
        internal static int PopCalls, PopFewest;
        private static Texture2D _picture;
        private static Material _gobLook;
        private static bool _broken, _joltBroken;
        // The looks are made a piece a frame as the alarm starts, and then each kind of bit is run once, unseen, a frame
        // apart: all at once was one frame of 7 to 9 ms, half of it the first run of this code.
        private const int Looks = 9, Tries = Looks + 6, Pieces = Tries + Kinds;
        private static readonly double[] PieceMs = new double[Pieces];
        private static int _made;
        private static PuffLook _soft;
        private static double _makeWorst;

        // For the self-test: this leak's, kept until the next begins.
        internal static int Alive => _count;
        internal static int Most { get; private set; }
        internal static int MostDrawn { get; private set; }
        internal static double MsMean => _timed == 0 ? 0 : _msSum / _timed;
        internal static double MsWorst { get; private set; }
        /// <summary>The lowest the governor came.</summary>
        internal static double Governor { get; private set; } = 1;
        internal static int Jolted { get; private set; }
        /// <summary>How often the jets were laid out anew.</summary>
        internal static int JetFills { get; private set; }
        /// <summary>For the self-test's pictures on a busy PC: full amounts whatever the frames take.</summary>
        internal static bool Ungoverned;
        internal static double GovernorNow => _governor;

        private static EruptRules.Jet[][] MakeJets()
        {
            var jets = new EruptRules.Jet[6][];
            for (int c = 0; c < jets.Length; c++) jets[c] = new EruptRules.Jet[EruptRules.MostJets];
            return jets;
        }

        private static void ForgetJets()
        {
            _jetsFor = -1;
            _lean = false;
            Array.Clear(JetCount, 0, JetCount.Length);
        }

        internal static void Begin(Transform holder)
        {
            _holder = holder;
            _broken = _joltBroken = false;
            _governor = Governor = 1;
            Most = MostDrawn = Jolted = JetFills = _timed = _made = 0;
            Reached = OnSite = InGoo = OnFar = OnSlick = OnWall = Sprayed = Aged = Fell = Looked = Unsplatted = 0;
            NoneBare = NoneFar = NoneWater = NoneHigh = NoTile = FarSoon = 0;
            Landers = LandersDown = Unseen = LandersMost = LandersNear = 0;
            BallWidest = BallMetres = 0f;
            PopCalls = PopFewest = 0;
            Pops = PopsUnseen = PopsMost = OnCar = _puffFrame = _puffs = _carFrame = _cars = _wallFrame = _walls = 0;
            _lookFirst = _lookCount = _gooSeen = 0;
            _now = 0;
            _makeWorst = 0;
            ForgetJets();
            MsWorst = _msSum = 0;
        }

        internal static void Frame(GooPlan plan, double age, double stoppedAt)
        {
            if (!_joltBroken)
                try { Jolts(plan, age, stoppedAt); }
                catch (Exception e)
                {
                    _joltBroken = true;
                    Plugin.Write.LogWarning("the goo's eruption doesn't shake the camera: " + e.Message);
                }
            if (_broken || !_holder) return;
            try
            {
                double most = 0;
                for (int c = 0; c < Powers.Length; c++) most = Math.Max(most, Powers[c] = EruptRules.Power(plan, c, age, stoppedAt));
                GooSounds.Rumble((float)(most / 1.5));
                long began = Stopwatch.GetTimestamp();
                if (_made < Pieces)
                {
                    int piece = _made;
                    Make(plan);
                    double took = (Stopwatch.GetTimestamp() - began) * 1000.0 / Stopwatch.Frequency;
                    if (_made > piece) PieceMs[piece] = took;
                    _makeWorst = Math.Max(_makeWorst, took);
                }
                else Run(plan, age, stoppedAt, most);
                double ms = (Stopwatch.GetTimestamp() - began) * 1000.0 / Stopwatch.Frequency;
                _msSum += ms;
                _timed++;
                MsWorst = Math.Max(MsWorst, ms);
            }
            catch (Exception e) { Broke(e); }
        }

        /// <summary>The puffs shown.</summary>
        internal static int Flush()
        {
            if (_broken || _billows == null) return 0;
            try
            {
                _gobs?.Flush();
                _strings?.Flush();
                _mists?.Flush();
                _edges?.Flush();
                _pats?.Flush();
                _billows.Flush();
                _cores?.Flush();
                _comets?.Flush();
                int shown = (_gobs?.Shown ?? 0) + (_strings?.Shown ?? 0) + (_mists?.Shown ?? 0) + _billows.Shown + (_cores?.Shown ?? 0)
                    + (_comets?.Shown ?? 0) + (_edges?.Shown ?? 0) + (_pats?.Shown ?? 0);
                MostDrawn = Math.Max(MostDrawn, shown);
                return shown;
            }
            catch (Exception e)
            {
                Broke(e);
                return 0;
            }
        }

        private static void Broke(Exception e)
        {
            _broken = true;
            _count = 0;
            GooSounds.Rumble(0f);
            Array.Clear(Live, 0, Live.Length);
            Plugin.Write.LogWarning($"the goo leak goes on without its eruption: {e}");
            try
            {
                _gobs?.Hide();
                _strings?.Hide();
                _mists?.Hide();
                _billows?.Hide();
                _edges?.Hide();
                _pats?.Hide();
                _cores?.Hide();
                _comets?.Hide();
            }
            catch (Exception again) { Plugin.Write.LogWarning("its puffs stay: " + again.Message); }
        }

        private static readonly double[] NearAway = new double[8];

        /// <summary>The landers still in the air that come down on the ground within so far of a player and so soon, the
        /// nearest first, <paramref name="most"/> at most (8): where, and how long each has to go (fix-6 F7).</summary>
        internal static int Near(Vector3[] players, int count, float within, float soon, Vector3[] to, float[] left, int most)
        {
            int n = 0;
            most = Math.Min(most, Math.Min(NearAway.Length, to.Length));
            for (int i = 0; i < _count; i++)
            {
                ref var bit = ref Bits[i];
                if (bit.Kind != Sent || bit.Sat > 0f || bit.Walled || bit.Fate != Fate.Claim && bit.Fate != Fate.Goo) continue;
                float due = (float)(bit.Lands - _now);
                if (due < 0f || due > soon) continue;
                float least = float.MaxValue;
                for (int p = 0; p < count; p++)
                {
                    float dx = bit.To.x - players[p].x, dz = bit.To.z - players[p].z;
                    least = Mathf.Min(least, dx * dx + dz * dz);
                }
                int was = n, at = EruptRules.RingPlace(NearAway, ref n, due, soon, Math.Sqrt(least), within, most);
                if (at < 0) continue;
                for (int k = (n > was ? n : most) - 1; k > at; k--)
                {
                    to[k] = to[k - 1];
                    left[k] = left[k - 1];
                }
                to[at] = bit.To;
                left[at] = due;
            }
            return n;
        }

        /// <summary>One gob that falls from a streak's end, with the gobs' own flight and landing. False when there is no
        /// room for it.</summary>
        internal static bool Drip(Vector3 at, float size, Vector3 sideways = default)
        {
            if (_broken || _made < Pieces || Live[Gob] >= Caps[Gob] || _count >= Bits.Length) return false;
            var bit = new Bit { At = at, Speed = new Vector3(sideways.x, -2f, sideways.z), Size = size, Life = BitLife, Kind = Gob };
            // With nowhere to come down it is not shown falling.
            if (!Aim(ref bit, DripReach, false, out _)) return false;
            Keep(bit);
            return true;
        }

        /// <summary>A thing from a chimney's mouth that left at <paramref name="thrownAt"/> and lands on a site at
        /// <paramref name="landAt"/>, both seconds after the blow. False when it can't be shown: the site lands without it.</summary>
        internal static bool Lander(Vector3 from, Vector3 to, double thrownAt, double landAt, float size, bool tailed, int tx, int tz, int site)
        {
            if (_broken || _made < Pieces || !_holder || Live[Sent] >= Caps[Sent] || _count >= Bits.Length) return false;
            double time = landAt - thrownAt, a = Math.Max(0, _now - thrownAt);
            if (time <= 0) return false;
            LandRules.Arc(new V3(from.x, from.y, from.z), new V3(to.x, to.y, to.z), time, a, out var at, out var speed);
            var here = new Vector3((float)at.X, (float)at.Y, (float)at.Z);
            if (landAt - _now < TooLate && Near(here) <= TooNear) return false;
            Keep(new Bit
            {
                At = here, Speed = new Vector3((float)speed.X, (float)speed.Y, (float)speed.Z), Kind = Sent, Size = size, Age = (float)a,
                Life = (float)time + 2f, Fate = Fate.Claim, Lands = (float)landAt, To = to, Tx = (short)tx, Tz = (short)tz, Site = (byte)site,
                Beads = (byte)(tailed ? LanderBeads : 0),
            });
            Landers++;
            LandersMost = Math.Max(LandersMost, Live[Sent]);
            return true;
        }

        // ------------------------------------------------------------------ looks

        // One piece a call: the gob's picture, its material, the seven puff systems, then the first run of each kind of bit.
        // Run waits for the last.
        private static void Make(GooPlan plan)
        {
            switch (_made)
            {
                case 0:
                    if (!LookAssets.Done) return;
                    _soft = LookAssets.Dust ?? LookAssets.Cloud;
                    if (_soft == null) return;
                    _rng = new Rng(plan.Seed ^ 0xe2a7u);
                    _picture = Picture();
                    break;
                case 1:
                    GobMaterial();
                    break;
                case 2:
                    if (_gobLook != null)
                        _gobs = new Puffs(_holder, "goo gobs", new PuffLook { Material = _gobLook, Mode = ParticleSystemRenderMode.Billboard },
                                          Caps[Gob] + 3 * Caps[Popped]);
                    // A landing's balls flattened on the ground.
                    if (_gobLook != null)
                        _pats = new Puffs(_holder, "goo pats", new PuffLook { Material = _gobLook, Mode = ParticleSystemRenderMode.HorizontalBillboard },
                                          Caps[Popped]);
                    break;
                case 3:
                    if (_gobLook != null)
                        _strings = new Puffs(_holder, "goo strings", new PuffLook { Material = _gobLook, Mode = ParticleSystemRenderMode.Stretch }, Caps[Drop]);
                    break;
                case 4:
                    // A comet's head and the beads of its tail.
                    if (_gobLook != null)
                        _comets = new Puffs(_holder, "goo comets", new PuffLook { Material = _gobLook, Mode = ParticleSystemRenderMode.Billboard },
                                            Caps[Comet] * (EruptRules.CometBeads + 1) + Caps[Sent] * (LanderBeads + 1));
                    break;
                case 5:
                    // The comets' halos are in with the mist.
                    _mists = new Puffs(_holder, "goo mist", _soft, Caps[Mist] + Caps[Comet] + Caps[Sent]);
                    break;
                case 6:
                    _cores = new Puffs(_holder, "goo core", _soft, Caps[Core]);
                    // Drawn over the billows, so it reads as a glow through the smoke. Without it, in whatever order Unity picks.
                    try { Puffs.Set(_cores.System.GetComponent<ParticleSystemRenderer>(), "sortingFudge", -60f); }
                    catch (Exception e) { Plugin.Write.LogWarning("the goo's core may hide behind its smoke: " + e.Message); }
                    // The goo itself over both: the jets stand in the middle of the column and would be lost in it.
                    try
                    {
                        if (_gobs != null) Puffs.Set(_gobs.System.GetComponent<ParticleSystemRenderer>(), "sortingFudge", -120f);
                        if (_comets != null) Puffs.Set(_comets.System.GetComponent<ParticleSystemRenderer>(), "sortingFudge", -120f);
                        if (_pats != null) Puffs.Set(_pats.System.GetComponent<ParticleSystemRenderer>(), "sortingFudge", -120f);
                    }
                    catch (Exception e) { Plugin.Write.LogWarning("the goo's jets may hide behind its smoke: " + e.Message); }
                    break;
                case 7:
                    // A dark disc behind each of a rope's gobs: all of them are drawn before any gob, so a rope gets one
                    // dark outline and stands apart from the rope behind it.
                    if (_gobLook == null) break;
                    _edges = new Puffs(_holder, "goo rope edges", new PuffLook { Material = _gobLook, Mode = ParticleSystemRenderMode.Billboard },
                                       Caps[Gob] + Caps[Popped]);
                    try { Puffs.Set(_edges.System.GetComponent<ParticleSystemRenderer>(), "sortingFudge", -110f); }
                    catch (Exception e) { Plugin.Write.LogWarning("the goo's ropes have their edges in front: " + e.Message); }
                    break;
                case 8:
                    _billows = new Puffs(_holder, "goo billows", _soft, Caps[Smoke] * 2);
                    break;
                // The first run of the code, a piece a frame: none of these makes or shows a thing.
                case Looks:
                    Look();
                    AimJets(plan, 0);
                    Surges(plan, 0);
                    Step(default, 0.001f, 0.01f);
                    Cone(10f);
                    PickJet(0);
                    Chance(0);
                    break;
                case Looks + 1:
                    Gobs(0, 0, default, 0, 0, 1f, default);
                    break;
                case Looks + 2:
                    Drops(0, 0, default, 0, 1f, default);
                    break;
                case Looks + 3:
                    Comets(0, 0, default, 0, 1f, default);
                    break;
                case Looks + 4:
                    Soft(0, 0, default, 0, 0, 0, 0, true, 1);
                    break;
                case Looks + 5:
                    Array.Clear(Kick, 0, Kick.Length);
                    Spawn(plan, 0, double.PositiveInfinity, default, 0f);
                    break;
                default:
                    Try((byte)(_made - Tries));
                    break;
            }
            _made++;
        }

        // One bit of a kind, moved and drawn once at a hundredth of its look, then gone: the first run of that code and of
        // its puffs, in a frame of its own.
        private static void Try(byte kind)
        {
            Look();
            var mouth = GooClog.Mouth(0);
            var bit = New(0, kind, 0, mouth);
            bit.Life = 1f;
            bit.Size = 1f;
            bit.Shade = 1f;
            bit.Fate = Fate.Warm;
            if (kind == Popped) bit.Speed = bit.To = mouth;
            Keep(bit);
            Step(default, 0.001f, 0.01f);
            var puffs = kind == Gob || kind == Popped ? _gobs : kind == Drop ? _strings : kind == Mist ? _mists : kind == Smoke ? _billows : kind == Core ? _cores : _comets;
            puffs?.Add(mouth, 0.01, 0.01, GobGreen, 0);
            if (kind == Popped) _pats?.Add(mouth, 0.01, 0.01, GobGreen, 0);
            if (kind == Gob) _edges?.Add(mouth, 0.01, 0.01, RopeEdge, 0);
            _count = 0;
            Array.Clear(Live, 0, Live.Length);
        }

        // As the soft dust is made: the cloud material with our picture on it.
        private static void GobMaterial()
        {
            var cloud = LookAssets.Cloud;
            if (cloud != null && cloud.Material.HasProperty(PuffTexture))
            {
                _gobLook = new Material(cloud.Material);
                _gobLook.SetTexture(PuffTexture, _picture);
                _gobLook.SetShaderPassEnabled("ForwardAdd", false);
            }
            else
            {
                var shader = Shader.Find("Sprites/Default");
                if (!shader)
                {
                    Plugin.Write.LogWarning("no goo gobs: neither shader is there");
                    return;
                }
                _gobLook = new Material(shader) { mainTexture = _picture };
            }
            _gobLook.hideFlags = HideFlags.DontUnloadUnusedAsset;
        }

        // A round gob: lighter in the middle, dark to the rim, a highlight up and to the left.
        private static Texture2D Picture()
        {
            var texture = new Texture2D(Side, Side, TextureFormat.RGBA32, true) { hideFlags = HideFlags.DontUnloadUnusedAsset, wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[Side * Side];
            for (int j = 0; j < Side; j++)
                for (int i = 0; i < Side; i++)
                {
                    float x = (i + 0.5f) * 2f / Side - 1f, y = (j + 0.5f) * 2f / Side - 1f, r = Mathf.Sqrt(x * x + y * y);
                    float alpha = Mathf.Clamp01((0.86f - r) / 0.06f);
                    float grey = r < 0.45f ? Mathf.Lerp(0.96f, 0.80f, r / 0.45f) : Mathf.Lerp(0.80f, 0.36f, (r - 0.45f) / 0.25f);
                    float light = Mathf.Sqrt((x + 0.30f) * (x + 0.30f) + (y - 0.35f) * (y - 0.35f));
                    grey = Mathf.Lerp(grey, 1f, (0.18f - light) / 0.06f);
                    byte g = (byte)Mathf.RoundToInt(255f * grey);
                    pixels[j * Side + i] = new Color32(g, g, g, (byte)Mathf.RoundToInt(255f * alpha));
                }
            texture.SetPixels32(pixels);
            texture.Apply(true);
            return texture;
        }

        // ------------------------------------------------------------------ the frame

        private static void Run(GooPlan plan, double age, double stoppedAt, double most)
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            Govern(most);

            _now = Math.Min(age, stoppedAt) - (plan.Bursts.Count > 0 ? plan.Bursts[0].Time : 0);
            Check();
            float left = Mathf.Clamp01((float)(1 - (age - stoppedAt)));
            if (left <= 0f)
            {
                _count = 0;
                Array.Clear(Live, 0, Live.Length);
                return;
            }
            Look();
            var wind = GooView.Wind * (float)(6 + 10 * plan.WindStrength);
            if (age <= stoppedAt)
            {
                AimJets(plan, age);
                Surges(plan, age);
                Spawn(plan, age, stoppedAt, wind, dt);
            }
            Most = Math.Max(Most, _count);
            Step(wind, dt, left);
        }

        // The bursts that start this frame, for what each throws out at once. Many at once (a leak joined late) are one each.
        private static void Surges(GooPlan plan, double age)
        {
            Array.Clear(Kick, 0, Kick.Length);
            var bursts = plan.Bursts;
            for (; _surge < bursts.Count && bursts[_surge].Time <= age; _surge++)
            {
                if (age - bursts[_surge].Time > 0.5) continue;
                if (_surge == 0)
                    for (int c = 0; c < Kick.Length; c++) Kick[c] = 3;
                else Kick[bursts[_surge].Chimney] = Math.Max(Kick[bursts[_surge].Chimney], bursts[_surge].Blobs);
            }
        }

        // New jets as the blow's end and as each burst passes: an epoch is the blow's stretch, or the bursts gone by.
        private static void AimJets(GooPlan plan, double age)
        {
            var bursts = plan.Bursts;
            int passed = 0;
            while (passed < bursts.Count && bursts[passed].Time <= age) passed++;
            if (passed == 0) return;
            bool blow = age - bursts[0].Time < EruptRules.BlowJets;
            int epoch = blow ? 1 : passed;
            _lean = EruptRules.Lean(_governor);
            // With no burst since, the blow's end alone changes the jets.
            int now = epoch * 4 + (blow ? 2 : 0) + (_lean ? 1 : 0);
            if (now == _jetsFor) return;
            _jetsFor = now;
            JetFills++;
            for (int c = 0; c < JetCount.Length; c++)
            {
                JetCount[c] = EruptRules.Jets(plan.Seed, c, (int)ChimneyShape.KindOf(c), epoch, blow, JetsOf[c], _lean);
                double weight = 0;
                for (int k = 0; k < JetCount[c]; k++) weight += JetsOf[c][k].Weight;
                JetWeights[c] = weight;
            }
        }

        // Once a second, with that second's mean frame time, while anything erupts.
        private static void Govern(double power)
        {
            if (Ungoverned)
            {
                _governor = 1;
                return;
            }
            if (power <= 0)
            {
                _frames = 0;
                _frameSum = _frameSeconds = 0;
                return;
            }
            _frames++;
            _frameSum += Time.unscaledDeltaTime;
            _frameSeconds += Time.unscaledDeltaTime;
            if (_frameSeconds < 1) return;
            _governor = EruptRules.Govern(_governor, _frameSum / _frames);
            Governor = Math.Min(Governor, _governor);
            _frames = 0;
            _frameSum = _frameSeconds = 0;
        }

        // The cameras, once a frame: asking the toolkit for every bit would walk its list again each time.
        private static void Look()
        {
            _eyes = 0;
            var cameras = ModCameras.All;
            for (int i = 0; i < cameras.Count && _eyes < Cameras; i++)
                if (cameras[i].IsValid && cameras[i].Camera.isActiveAndEnabled)
                {
                    var eye = cameras[i].Camera.transform;
                    if (_eyes == 0)
                    {
                        _up = eye.up;
                        _right = eye.right;
                    }
                    Eyes[_eyes++] = eye.position;
                }
        }

        private static float Near(Vector3 at)
        {
            float least = float.MaxValue;
            for (int i = 0; i < _eyes; i++) least = Mathf.Min(least, (Eyes[i] - at).sqrMagnitude);
            return least < float.MaxValue ? Mathf.Sqrt(least) : least;
        }

        private static void Spawn(GooPlan plan, double age, double stoppedAt, Vector3 wind, float dt)
        {
            float far = RenderSettings.fog ? RenderSettings.fogEndDistance + 300f : float.MaxValue;
            double amount = EruptRules.Amount(Tuning.Debris, _governor);
            // What a burst throws at once, however slow the frames.
            double burst = EruptRules.Amount(Tuning.Debris, _governor, EruptRules.BurstFloor);
            double share = plan.Smoke(age, stoppedAt), calm = EruptRules.Calm(plan, age);
            for (int c = 0; c < Powers.Length; c++)
            {
                var mouth = GooClog.Mouth(c);
                if (Near(mouth) > far) continue;
                int kind = (int)ChimneyShape.KindOf(c);
                double power = Powers[c];
                // A burst's first frame: a lot at once, thrown as hard as its peak will be, as loose spray and not down a jet.
                int kick = Kick[c];
                double clump = kick > 0 ? EruptRules.Clump(kick) * burst : 0;
                float push = Mathf.Sqrt(Mathf.Clamp((float)(kick > 0 ? Math.Max(power, EruptRules.BurstPeak(kick)) : power), 0.5f, 1.5f));
                int loose = (int)(EruptRules.Gobs[kind] * clump);

                Gobs(c, kind, mouth, Due(c, Gob, EruptRules.Gobs[kind] * power * amount * dt) + loose, loose, push, wind);
                Drops(c, kind, mouth, Due(c, Drop, EruptRules.Drops[kind] * (power * amount * dt + clump)), push, wind);
                // The comets: big drops thrown high, slowly outward, each with a beaded tail. They fill the sky from the city.
                // By chance and not by turns: no two chimneys send one in the same frame, none at even gaps.
                double comets = EruptRules.Comets[kind] * Math.Max(power, calm < 1 || power <= 0 ? 0 : EruptRules.CometLeast);
                Comets(c, kind, mouth, Chance(comets * dt * amount + (kick > 0 ? EruptRules.Comets[kind] * EruptRules.ClumpComets(kick) * burst : 0)), push, wind);
                int mists = Due(c, Mist, EruptRules.Mists[kind] * (power * dt * amount + (kick > 0 ? EruptRules.ClumpMist(kick) * burst : 0)));
                int smokes = share > 0 ? Due(c, Smoke, EruptRules.SmokeRate(plan, kind, age, stoppedAt, power) * amount * dt) : 0;
                int cores = _lean ? 0 : Due(c, Core, EruptRules.CoreRate(plan, kind, age, stoppedAt, power) * amount * dt);
                Soft(c, kind, mouth, mists, smokes, cores, power, calm < 1, amount);
            }
        }

        // The pieces of Spawn, each small enough for its first run to fit a frame (Make tries them one a frame).
        private static void Gobs(int c, int kind, Vector3 mouth, int n, int loose, float push, Vector3 wind)
        {
            {
                for (; n > 0 && Live[Gob] < Caps[Gob]; n--)
                {
                    Bit bit;
                    if (n > loose && JetCount[c] > 0 && _rng.Next01() < EruptRules.JetShare[kind])
                    {
                        var jet = PickJet(c);
                        bit = NewAt(c, Gob, mouth + new Vector3((float)jet.FootX, 0f, (float)jet.FootZ), 0.2f * (float)EruptRules.Disc[kind]);
                        // Tight, wide gobs and the same wind for all of them: one rope, not a spray.
                        var way = new Vector3((float)jet.X + Range(-0.02, 0.02), (float)jet.Y + Range(-0.02, 0.02), (float)jet.Z + Range(-0.02, 0.02));
                        bit.Speed = way.normalized * ((float)jet.Speed * Range(0.94, 1.0) * push) + wind * 0.9f;
                        bit.Size = Range(0.7, 1) * (float)(EruptRules.JetGob[kind] * jet.Wide);
                        bit.Shade = (float)jet.Shade;
                    }
                    else
                    {
                        bit = New(c, Gob, kind, mouth);
                        bit.Speed = Cone((float)EruptRules.GobCone[kind]) * (Range(EruptRules.GobSlow[kind], EruptRules.GobFast[kind]) * push);
                        bit.Size = Range(EruptRules.GobSmall[kind], 0.6 * EruptRules.GobLarge[kind]);
                        bit.Speed += wind * Range(0.6, 1.2);
                    }
                    bit.Life = BitLife;
                    Keep(bit);
                }
            }
        }

        private static void Drops(int c, int kind, Vector3 mouth, int n, float push, Vector3 wind)
        {
            {
                for (; n > 0 && Live[Drop] < Caps[Drop]; n--)
                {
                    var bit = New(c, Drop, kind, mouth);
                    // Some go wide, so there are arcs to all sides.
                    var way = _rng.Next01() < 0.65
                        ? Cone(22f) * (Range(25, 80) * push * (kind == (int)ChimneyShape.Kind.Thin ? 0.7f : 1f))
                        : Band(22f, 42f) * (Range(25, 58) * push);
                    bit.Speed = way + wind * Range(0.6, 1.2);
                    bit.Size = Range(1.0, 2.2);
                    bit.Life = BitLife;
                    Keep(bit);
                }
            }
        }

        private static void Comets(int c, int kind, Vector3 mouth, int n, float push, Vector3 wind)
        {
            {
                for (; n > 0 && Live[Comet] < Caps[Comet]; n--)
                {
                    var bit = New(c, Comet, kind, mouth);
                    float small = kind == (int)ChimneyShape.Kind.Tower ? 1f : 0.7f, round = Range(0, 2 * Math.PI), out_ = Range(3, 36);
                    bit.Speed = new Vector3(Mathf.Cos(round) * out_, Range(45, 100) * push * small, Mathf.Sin(round) * out_) + wind * Range(0.6, 1.2);
                    bit.Size = Range(3.5, 5.5) * small;
                    bit.Life = CometLife;
                    Keep(bit);
                }
            }
        }

        // Mist, smoke and the core's puffs.
        private static void Soft(int c, int kind, Vector3 mouth, int mists, int smokes, int cores, double power, bool calm, double amount)
        {
            {
                for (int n = mists; n > 0 && Live[Mist] < Caps[Mist]; n--)
                {
                    var bit = New(c, Mist, kind, mouth);
                    bit.Speed = Cone(30f) * Range(10, 25);
                    bit.Life = Range(2.5, 4);
                    bit.Size = kind == (int)ChimneyShape.Kind.Tower ? 3f : 1.5f;
                    Keep(bit);
                }
                for (int n = smokes; n > 0 && Live[Smoke] < Caps[Smoke]; n--)
                {
                    var bit = New(c, Smoke, kind, mouth);
                    // Its first rise; its way sideways starts at nothing.
                    bit.Speed = new Vector3(0f, (float)(EruptRules.Rise[kind] + EruptRules.RiseMore[kind] * power), 0f);
                    bit.Shade = (float)_rng.Next01();
                    bit.Turn = Range(0, 360);
                    bit.Life = (float)EruptRules.SmokeLife[kind];
                    bit.Size = (float)((calm ? 0.6 : 1) * (1 + 0.25 * (1 - Math.Min(1, amount))));
                    Keep(bit);
                }
                for (int n = cores; n > 0 && Live[Core] < Caps[Core]; n--)
                {
                    var bit = New(c, Core, kind, mouth);
                    bit.Speed = new Vector3(0f, (float)(20 + 8 * power), 0f);
                    bit.Turn = Range(0, 360);
                    bit.Life = (float)EruptRules.CoreLife;
                    bit.Size = 1f;
                    Keep(bit);
                }
            }
        }

        private static int Due(int chimney, int kind, double count)
        {
            int slot = chimney * Kinds + kind;
            double owed = Owed[slot] + count;
            int n = (int)owed;
            Owed[slot] = owed - n;
            return n;
        }

        // A count that isn't whole: its whole part, and one more as often as the rest says.
        private static int Chance(double count)
        {
            int n = (int)count;
            return _rng.Next01() < count - n ? n + 1 : n;
        }

        private static float Range(double a, double b) => (float)_rng.Range(a, b);

        // Within so many degrees of straight up, evenly over the cone's cap.
        private static Vector3 Cone(float half) => Band(0f, half);

        // Between so many degrees from straight up.
        private static Vector3 Band(float least, float most)
        {
            float cos = Range(Math.Cos(most * Mathf.Deg2Rad), Math.Cos(least * Mathf.Deg2Rad)), sin = Mathf.Sqrt(Mathf.Max(0f, 1f - cos * cos));
            float a = Range(0, 2 * Math.PI);
            return new Vector3(sin * Mathf.Cos(a), cos, sin * Mathf.Sin(a));
        }

        // By weight.
        private static EruptRules.Jet PickJet(int chimney)
        {
            var jets = JetsOf[chimney];
            double left = _rng.Next01() * JetWeights[chimney];
            int k = 0;
            while (k < JetCount[chimney] - 1 && left >= jets[k].Weight) left -= jets[k++].Weight;
            return jets[k];
        }

        private static Bit New(int chimney, byte what, int kind, Vector3 mouth) => NewAt(chimney, what, mouth, (float)EruptRules.Disc[kind]);

        // Somewhere in a level disc.
        private static Bit NewAt(int chimney, byte what, Vector3 centre, float radius)
        {
            float round = Range(0, 2 * Math.PI), out_ = radius * Mathf.Sqrt((float)_rng.Next01());
            return new Bit
            {
                At = centre + new Vector3(Mathf.Cos(round) * out_, 0f, Mathf.Sin(round) * out_), Kind = what, Chimney = (byte)chimney,
            };
        }

        private static void Keep(in Bit bit)
        {
            if (_count >= Bits.Length) return;
            Bits[_count++] = bit;
            Live[bit.Kind]++;
        }

        // Where a thing comes down, asked once, while it is high: its path is bent to end there at its time.
        private static bool Aim(ref Bit bit, float reach, bool small, out byte why)
        {
            float drop = bit.At.y - Ground, t = drop > 0f ? (float)LandRules.Fall(drop, bit.Speed.y) : 0f;
            var fate = GooPool.CoverFate(bit.At.x + bit.Speed.x * t, bit.At.z + bit.Speed.z * t, bit.At.y, bit.Speed.y, reach, small,
                                         _now, out var to, out int tx, out int tz, out int site, out why);
            if (fate == Fate.None) return false;
            t = Mathf.Max(0.05f, (float)LandRules.Fall(bit.At.y - to.y, bit.Speed.y));
            bit.Speed.x = (to.x - bit.At.x) / t;
            bit.Speed.z = (to.z - bit.At.z) / t;
            bit.Fate = fate;
            bit.Soon = fate == Fate.Far && why == 6;
            bit.To = to;
            bit.Lands = (float)(_now + t);
            bit.Life = Mathf.Max(bit.Life, bit.Age + t + 2f);
            bit.Tx = (short)tx;
            bit.Tz = (short)tz;
            bit.Site = (byte)site;
            return true;
        }

        // At the top of its flight: its place, or it breaks into spray there and never comes down. False: it ends here.
        private static bool Catch(ref Bit bit)
        {
            float reach = bit.Kind == Comet ? CometReach : bit.Kind == Drop ? DropReach : GobReach;
            if (Aim(ref bit, reach, bit.Kind == Drop, out byte why)) return true;
            Sprayed++;
            if (why == 1) NoneBare++;
            else if (why == 2) NoneFar++;
            else if (why == 3) NoneWater++;
            else if (why == 4) NoneHigh++;
            else if (why == 5) NoTile++;
            if (Live[Mist] >= Caps[Mist]) return false;
            Live[bit.Kind]--;
            Live[Mist]++;
            bit.Kind = Mist;
            // Not a puff at the ground (a jet's gob has a shade of its own).
            bit.Shade = 0f;
            bit.Size *= 1.5f;
            bit.Speed *= 0.5f;
            bit.Age = 0f;
            bit.Life = 2.5f;
            return true;
        }

        // It is there: its goo shows. False: nothing to sit on, gone at once.
        private static bool Arrive(ref Bit bit)
        {
            bit.At = bit.To;
            Reached++;
            if (bit.Kind == Sent) LandersDown++;
            if (bit.Walled)
            {
                Smack(bit);
                return false;
            }
            if (bit.Fate != Fate.Far) Car(bit);
            switch (bit.Fate)
            {
                case Fate.Claim:
                    GooPool.CoverArrived(bit.Tx, bit.Tz, bit.Site);
                    OnSite++;
                    Note(bit, true);
                    Puff(bit);
                    // The thing is its site's balls from here on.
                    if (Pop(bit)) return false;
                    break;
                case Fate.Goo:
                    InGoo++;
                    if (_gooSeen++ % 8 == 0) Note(bit, false);
                    Puff(bit);
                    break;
                case Fate.Far:
                    if (bit.Soon) FarSoon++;
                    else OnFar++;
                    return false;
                default:
                    if (GooView.Splashed(bit.To, Mathf.Clamp(0.6f * bit.Size, 1.5f, 5f))) OnSlick++;
                    break;
            }
            return true;
        }

        // Near a camera a lander or a comet looks once, just before it is down, for a wall in the rest of its way.
        private static void WallAhead(ref Bit bit)
        {
            if (Near(bit.At) > WallNear) return;
            if (_wallFrame != Time.frameCount)
            {
                _wallFrame = Time.frameCount;
                _walls = 0;
            }
            if (_walls >= WallsAFrame) return;
            _walls++;
            bit.Sought = true;
            float fast = bit.Speed.magnitude;
            if (fast < 1f || !Physics.Raycast(bit.At, bit.Speed, out var hit, fast * WallAheadTime + 1f, GooEvent.Sticky,
                                              QueryTriggerInteraction.Ignore)
                || hit.normal.y >= 0.5f || GooEvent.Player(hit.collider)) return;
            if (bit.Kind == Sent) GooPool.CoverUnpromise(bit.Tx, bit.Tz, bit.Site);
            bit.Walled = true;
            bit.To = hit.point;
            bit.Normal = hit.normal;
            bit.Body = hit.rigidbody;
            bit.Layer = hit.collider.gameObject.layer;
            bit.Lands = (float)(_now + hit.distance / fast);
        }

        // Its mark on the wall, a puff off it, and the wall's goo comes sooner.
        private static void Smack(in Bit bit)
        {
            GooEvent.Splat(bit.To, bit.Normal, bit.Speed.normalized, 0.5f * bit.Size, bit.Body,
                           CoverRules.Hash((uint)Reached, bit.Site, 43), bit.Layer, GooPlan.CarWeight);
            OnWall++;
            Puff(bit, bit.Normal);
            if (!bit.Body) GooPool.WallHit(bit.To, bit.Normal);
        }

        // A car or a loose thing where it comes down has its own mark; the ground's site lands as well.
        private static void Car(in Bit bit)
        {
            if (Near(bit.To) > CarNear) return;
            if (_carFrame != Time.frameCount)
            {
                _carFrame = Time.frameCount;
                _cars = 0;
            }
            if (_cars >= CarsAFrame) return;
            _cars++;
            if (!Physics.Raycast(bit.To + Vector3.up * CarOver, Vector3.down, out var hit, CarRay, GooEvent.Moving, QueryTriggerInteraction.Ignore)
                || GooEvent.Player(hit.collider)) return;
            GooEvent.Splat(hit.point, hit.normal, bit.Speed.normalized, 0.5f * bit.Size, hit.rigidbody,
                           CoverRules.Hash((uint)Reached, bit.Site, 41), hit.collider.gameObject.layer, GooPlan.CarWeight);
            OnCar++;
        }

        // Mist up and out from where it hit, and its splat's sound.
        private static void Puff(in Bit bit, Vector3 off = default)
        {
            if (Near(bit.To) > PuffNear || Live[Mist] >= Caps[Mist] - PuffBits) return;
            if (_puffFrame != Time.frameCount)
            {
                _puffFrame = Time.frameCount;
                _puffs = 0;
            }
            if (_puffs >= PuffsAFrame) return;
            _puffs++;
            float round = Range(0, 2 * Math.PI);
            for (int i = 0; i < PuffBits; i++, round += Mathf.PI / 2f)
            {
                float out_ = Range(2, 4);
                var speed = new Vector3(Mathf.Cos(round) * out_, Range(3, 6), Mathf.Sin(round) * out_);
                // Off a wall: what would go into it goes away from it instead.
                float into = Vector3.Dot(speed, off);
                if (into < 0f) speed -= 2f * into * off;
                Keep(new Bit
                {
                    At = bit.To, Speed = speed, Kind = Mist,
                    Size = 0.8f * bit.Size, Life = PuffLife,
                    // Seen down at the ground, as spray is not.
                    Shade = 1f,
                });
            }
            GooSounds.Fell(bit.To);
        }

        // A ball for each of the site's pieces, all from where the thing hit. False: none, the thing sits there as it was.
        private static bool Pop(in Bit bit)
        {
            if (Near(bit.To) > SitNear) return false;
            int n = GooPool.CoverPieces(bit.Tx, bit.Tz, bit.Site, Balls);
            if (n == 0 || Live[Popped] + n > Caps[Popped] || _count + n > Bits.Length) return false;
            for (int i = 0; i < n; i++)
            {
                var piece = Balls[i];
                // As wide as its piece.
                Keep(new Bit
                {
                    At = bit.To, Speed = bit.To, To = new Vector3(piece.x, piece.y + 0.3f * piece.w, piece.z), Kind = Popped,
                    Size = 2f * piece.w, Life = BitLife, Fate = Fate.Claim, Lands = (float)_now + PopTime, Tx = bit.Tx, Tz = bit.Tz,
                    Site = bit.Site,
                });
            }
            // A site of few pieces: more balls round where it hit, so that it reads as a burst.
            int balls = n;
            for (int k = 0; balls < LandRules.BallsLeast && Live[Popped] < Caps[Popped] && _count < Bits.Length; k++, balls++)
            {
                float a = (72f * k + bit.Turn) * Mathf.Deg2Rad, size = 1.2f * Balls[0].w;
                // Lifted as the pieces' balls are, so that its mark lies on the ground.
                var to = bit.To + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (0.6f * Balls[0].w) + Vector3.up * (0.15f * size);
                Keep(new Bit
                {
                    At = bit.To, Speed = bit.To, To = to, Kind = Popped, Size = size, Life = BitLife, Fate = Fate.Claim,
                    Lands = (float)_now + PopTime, Tx = bit.Tx, Tz = bit.Tz, Site = bit.Site,
                });
            }
            Pops += balls;
            PopCalls++;
            PopFewest = PopCalls == 1 ? balls : Math.Min(PopFewest, balls);
            PopsMost = Math.Max(PopsMost, Live[Popped]);
            return true;
        }

        private static float Out(in Bit ball) => Mathf.Clamp01(1f - (ball.Lands - (float)_now) / PopTime);

        // Out to its piece's place with a hop, then there until the site is drawn. A ball's Speed is where it began.
        private static bool Burst(ref Bit ball, float dt)
        {
            float u = Out(ball);
            LandRules.Pop(u, out var e, out var hop);
            float fx = ball.To.x - ball.Speed.x, fz = ball.To.z - ball.Speed.z;
            ball.At = Vector3.Lerp(ball.Speed, ball.To, (float)e) + Vector3.up * (float)(LandRules.Hop(Mathf.Sqrt(fx * fx + fz * fz)) * hop);
            if (u < 1f) return false;
            ball.Sat += dt;
            if (!SatEnough(ref ball)) return false;
            if (ball.Sat >= SitMost && !GooPool.CoverSeen(ball.Tx, ball.Tz, ball.Site)) PopsUnseen++;
            return true;
        }

        private static void Note(in Bit bit, bool claim)
        {
            if (_lookCount >= Ring) return;
            Looking[(_lookFirst + _lookCount++) % Ring] =
                new Landing { At = bit.To, Tx = bit.Tx, Tz = bit.Tz, Site = bit.Site, Claim = claim, Frame = Time.frameCount };
        }

        private static void Check()
        {
            while (_lookCount > 0 && Time.frameCount - Looking[_lookFirst].Frame >= 2)
            {
                var one = Looking[_lookFirst];
                _lookFirst = (_lookFirst + 1) % Ring;
                _lookCount--;
                int there = GooPool.CoverLanded(one.Tx, one.Tz, one.Site);
                if (there < 0) continue;
                Looked++;
                if (one.Claim ? there == 0 : !GooPool.CoverAt(one.At, false)) Unsplatted++;
            }
        }

        private static bool SatEnough(ref Bit bit)
        {
            if (bit.Sat >= SitMost) return true;
            bool site = bit.Fate == Fate.Claim || bit.Fate == Fate.Goo;
            if (site && Near(bit.At) <= SitNear && !GooPool.CoverSeen(bit.Tx, bit.Tz, bit.Site))
            {
                GooPool.CoverUrgent(bit.Tx, bit.Tz);
                return false;
            }
            return bit.Sat >= Sit;
        }

        /// <summary>The log's line of the leak's landings.</summary>
        internal static string Landings() =>
            $"landings: reached {Reached}: claim {OnSite}, goo {InGoo}, far {OnFar}, farSoon {FarSoon}, slick {OnSlick}, wall {OnWall}; sprayed {Sprayed} " +
            $"({(Reached + Sprayed > 0 ? 100.0 * Sprayed / (Reached + Sprayed) : 0):F1} %: bare {NoneBare}, far {NoneFar}, water {NoneWater}, " +
            $"high {NoneHigh}, unsurveyed {NoTile}), landers {Landers} made, {LandersDown} down, {LandersFlying} flying, {LandersMost} most, " +
            $"{Unseen} near sites with none; balls {Pops} made, {PopsMost} most, {PopsUnseen} gone unseen, widest {BallWidest:F1} degrees ({BallMetres:F2} m), {PopCalls} landings threw, fewest {PopFewest} a landing; on cars {OnCar}; aged {Aged}, fell {Fell}, unsplatted {Unsplatted} of {Looked} looked at; " +
            $"blobs {GooEvent.Landed} landed, {GooEvent.Marked} left goo; sites landed {GooPool.LandedSites}, redraws {GooPool.LandRedraws}, " +
            $"worst wait to a redraw near a camera {GooPool.LandWaitWorst:F2} s (most due a frame {GooPool.NearDueMost}, {GooPool.NearLateFrames} frames out of time); eruption {MsMean:F2} ms mean, {MsWorst:F2} worst; " +
            $"cover emit {(GooCover.Emits > 0 ? GooCover.MsSum / GooCover.Emits : 0):F2} ms mean over {GooCover.Emits}";

        // Each bit moved on and drawn; a dead one is overwritten by the last.
        private static void Step(Vector3 wind, float dt, float left)
        {
            float night = 1f - 0.3f * SkyColours.NightShare();
            // The column leans with the wind but stands up for its lower half.
            float ease = dt / 14f;
            var smokeWind = wind * 0.35f;
            for (int i = 0; i < _count;)
            {
                ref var bit = ref Bits[i];
                bit.Age += dt;
                bool flies = bit.Kind <= Drop || bit.Kind == Comet || bit.Kind == Sent;
                bool dead = bit.Age >= bit.Life && bit.Sat <= 0f;
                if (dead && flies && bit.Speed.y < 0f) Aged++;
                if (!dead)
                {
                    if (bit.Kind == Popped) dead = Burst(ref bit, dt);
                    else if (flies)
                    {
                        if (bit.Sat > 0f)
                        {
                            bit.Sat += dt;
                            dead = SatEnough(ref bit);
                        }
                        else if (bit.Fate == Fate.None || bit.Fate == Fate.Warm)
                        {
                            bit.Speed.y -= Gravity * dt;
                            bit.At += bit.Speed * dt;
                            if (bit.Speed.y < 0f && bit.Fate == Fate.None) dead = !Catch(ref bit);
                        }
                        else
                        {
                            if (!bit.Sought && (bit.Kind == Sent || bit.Kind == Comet) && bit.Lands - _now <= WallAheadTime)
                                WallAhead(ref bit);
                            bit.At.x += bit.Speed.x * dt;
                            bit.At.z += bit.Speed.z * dt;
                            LandRules.Step(ref bit.At.y, ref bit.Speed.y, dt);
                            if (_now >= bit.Lands)
                            {
                                if (Arrive(ref bit)) bit.Sat = Mathf.Max(dt, 0.001f);
                                else dead = true;
                            }
                        }
                        // Nothing falls without a place: one that would is a fault.
                        if (!dead && bit.Fate == Fate.None && bit.Kind != Mist && bit.Speed.y < 0f && bit.At.y < Ground)
                        {
                            Fell++;
                            dead = true;
                        }
                    }
                    else if (bit.Kind == Mist)
                    {
                        bit.Speed -= bit.Speed * (0.8f * dt);
                        bit.Speed.y -= 4f * dt;
                        bit.Speed.x += (wind.x - bit.Speed.x) * 0.5f * dt;
                        bit.Speed.z += (wind.z - bit.Speed.z) * 0.5f * dt;
                        bit.At += bit.Speed * dt;
                    }
                    else
                    {
                        int kind = (int)ChimneyShape.KindOf(bit.Chimney);
                        // The core shoots up faster and slows sooner.
                        bool core = bit.Kind == Core;
                        float last = (float)EruptRules.RiseLast[kind] + (core ? 1f : 0f);
                        float rise = last + (bit.Speed.y - last) * Mathf.Exp(-bit.Age / (core ? 3f : 4f));
                        // Old smoke slows and gathers into a head.
                        if (!core) rise *= 1f - 0.55f * (float)LifeCurve.S(0.55, 1, bit.Age / bit.Life);
                        bit.Speed.x += (smokeWind.x - bit.Speed.x) * ease;
                        bit.Speed.z += (smokeWind.z - bit.Speed.z) * ease;
                        bit.At.x += bit.Speed.x * dt;
                        bit.At.y += rise * dt;
                        bit.At.z += bit.Speed.z * dt;
                    }
                }
                if (dead)
                {
                    Live[bit.Kind]--;
                    Bits[i] = Bits[--_count];
                    continue;
                }
                Draw(bit, left, night);
                i++;
            }
        }

        private static void Draw(in Bit bit, float left, float night)
        {
            if (bit.Kind == Smoke)
            {
                Billow(bit, left, night);
                return;
            }
            if (bit.Kind == Core)
            {
                Glow(bit, left);
                return;
            }
            if (bit.Kind == Popped)
            {
                // Never faded near: it is what a near landing shows. A bright ball of goo with a dim edge and a light on it,
                // held small in the view; where it touches, it leaves its mark.
                LandRules.Pop(Out(bit), out var e, out _);
                double s = LandRules.Squash(e);
                float away = Near(bit.At);
                float wide = (float)LandRules.BallSize(bit.Size * LandRules.PopSize(e), away) * left * (float)(1 - 0.35 * s);
                Color goo = GooView.WetGlow;
                if (s > 0)
                    _pats?.Add(new Vector3(bit.To.x, bit.To.y - 0.15f * bit.Size + 0.06f, bit.To.z), wide * 1.3, 0.8 * left * s,
                               goo, bit.Turn);
                var ball = bit.At + Vector3.down * (float)(0.3 * wide * s);
                // All in one system, drawn in the order added.
                _gobs?.Add(ball, wide * 1.12f, left, Color.Lerp(RopeEdge, goo, 0.35f), 0);
                _gobs?.Add(ball, wide, left, goo, 0);
                _gobs?.Add(ball + (_up * 0.22f - _right * 0.18f) * wide, wide * 0.30f, 0.4f * left, BallLight, 0);
                BallMetres = Mathf.Max(BallMetres, wide);
                if (away > 0.1f) BallWidest = Mathf.Max(BallWidest, 2f * Mathf.Atan(wide * 0.5f / away) * Mathf.Rad2Deg);
                return;
            }
            float d = Near(bit.At), close = (float)LifeCurve.S(8, 25, d);
            if (bit.Kind == Comet)
            {
                Tailed(bit, d, close * left, EruptRules.CometBeads);
                return;
            }
            if (bit.Kind == Sent)
            {
                Tailed(bit, d, close * left, bit.Beads);
                return;
            }
            if (bit.Kind == Mist)
            {
                float share = bit.Age / bit.Life;
                // Spray is gone well over the ground: it is never seen to come down.
                _mists.Add(bit.At, bit.Size * (1f + 2f * share) * close * left,
                           0.35f * (1f - share) * left * (bit.Shade > 0f ? 1f : Mathf.Clamp01((bit.At.y - (Ground + 14f)) / 12f)), MistGreen, 0);
                return;
            }
            var puffs = bit.Kind == Gob ? _gobs : _strings;
            if (puffs == null) return;
            // Far off it is drawn bigger, so the fountain reads from the city.
            float size = Mathf.Max(bit.Size, (bit.Kind == Drop ? 0.007f : bit.Shade > 0f ? 0.022f : 0.012f) * d) * close * left;
            // A jet's rope breaks into smaller drops as it falls, so the rising ropes stand out.
            if (bit.Shade > 0f && bit.Speed.y < 0f) size *= 1f - 0.35f * (float)LifeCurve.S(10, 40, -bit.Speed.y);
            if (bit.Shade > 0f && bit.Kind == Gob)
            {
                // Each rope its own green, over its dark edge.
                _edges?.Add(bit.At, size * 1.22f, left, RopeEdge, 0);
                puffs.Add(bit.At, size, left, new Color(GobGreen.r * bit.Shade, GobGreen.g * bit.Shade, GobGreen.b * bit.Shade), 0);
                return;
            }
            puffs.Add(bit.At, size, left, GobGreen, 0, velocity: bit.Kind == Drop && bit.Sat <= 0f ? bit.Speed : default);
        }

        // A comet: a round head in a soft glow, and behind it beads along the way it came, ever smaller. It flies freely, so
        // where it was is worked out from where it is.
        private static void Tailed(in Bit bit, float d, float shown, int beads)
        {
            if (_comets == null) return;
            // Its own size near the plant, so the jets stay the main thing there; ever bigger from 250 m, to read from the city.
            float size = Mathf.Max(bit.Size, 0.028f * (d - 250f)) * shown;
            _mists.Add(bit.At, size * 2.4f, 0.30f, HaloGreen, 0);
            _comets.Add(bit.At, size, 1f, GobGreen, 0);
            for (int k = 1; bit.Sat <= 0f && k <= beads; k++)
            {
                float back = (float)EruptRules.CometBack(k);
                if (back > bit.Age) break;
                var at = bit.At - bit.Speed * back;
                at.y -= 0.5f * Gravity * back * back;
                _comets.Add(at, size * (0.80f - 0.50f * k / beads), 1f, BeadGreen, 0);
            }
        }

        // A body and a lighter cap, so the column billows.
        private static void Billow(in Bit bit, float left, float night)
        {
            int kind = (int)ChimneyShape.KindOf(bit.Chimney);
            float share = bit.Age / bit.Life;
            float first = (float)EruptRules.SmokeFirst[kind], last = (float)EruptRules.SmokeLast[kind];
            if (_lean) last *= 0.75f;
            float size = bit.Size * (first + (last - first) * Mathf.Pow(share, 0.7f));
            var at = bit.At + new Vector3(Mathf.Sin(bit.Age * 0.9f + bit.Turn), 0f, Mathf.Cos(bit.Age * 0.7f + bit.Turn * 2f)) * (size * 0.25f);
            float alpha = 0.9f * Mathf.Min(1f, bit.Age / 0.5f) * (1f - (float)LifeCurve.S(0.65, 1, share));
            // A camera inside the column isn't under forty full-screen layers.
            alpha *= (float)LifeCurve.S(0.3, 0.9, Near(at) / size) * left;
            size *= left;
            // Dark outside and high up, bright where it leaves the mouths: lit from below, so the foot keeps its light at night.
            float young = 1f - (float)LifeCurve.S(0.04, 0.30, share);
            var colour = Color.Lerp(SmokeDark, SmokeMid, bit.Shade);
            colour = Color.Lerp(colour, SmokeLight, 0.55f * young);
            colour = Color.Lerp(colour, Haze, 0.35f * share);
            colour *= Mathf.Lerp(night, 1f, 0.8f * young);
            float turn = bit.Turn + bit.Age * 6f;
            _billows.Add(at, size, alpha, colour * 0.72f, turn);
            _billows.Add(at + Vector3.up * (0.16f * size), size * 0.78f, alpha, colour, turn);
        }

        // The column's yellow-green heart, one puff: never dimmed, so it glows at night.
        private static void Glow(in Bit bit, float left)
        {
            int kind = (int)ChimneyShape.KindOf(bit.Chimney);
            float share = bit.Age / bit.Life;
            float first = (float)EruptRules.CoreFirst[kind], last = (float)EruptRules.CoreLast[kind];
            float size = bit.Size * (first + (last - first) * share);
            float alpha = 0.75f * Mathf.Min(1f, bit.Age / 0.3f) * (1f - (float)LifeCurve.S(0.55, 1, share));
            alpha *= (float)LifeCurve.S(0.3, 0.9, Near(bit.At) / size) * left;
            _cores.Add(bit.At, size * left, alpha, Color.Lerp(CoreHot, CoreCool, share), bit.Turn + bit.Age * 6f);
        }

        // ------------------------------------------------------------------ the shake

        // As a burst's time passes, for the local players near the plant.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Jolts(GooPlan plan, double age, double stoppedAt)
        {
            var bursts = plan.Bursts;
            while (_burst < bursts.Count && bursts[_burst].Time <= Math.Min(age, stoppedAt))
            {
                bool blow = _burst == 0;
                var burst = bursts[_burst++];
                foreach (var player in Net.LocalPlayers)
                {
                    var position = player.Position;
                    if (!position.HasValue) continue;
                    float x = position.Value.x - (float)GooPlan.PlantX, z = position.Value.z - (float)GooPlan.PlantZ;
                    double distance = Math.Sqrt(x * x + z * z);
                    float strength = (float)(EruptRules.Jolt(burst.Blobs, blow, distance) * Tuning.Shake);
                    if (strength <= 0f || LastJolt.TryGetValue(player.LocalPlayerId, out float last) && Time.time - last < JoltGap) continue;
                    LastJolt[player.LocalPlayerId] = Time.time;
                    player.ShakeCamera(blow ? 0.8f : 0.25f, strength, 0.3f);
                    Jolted++;
                }
            }
        }

        internal static void End()
        {
            _count = _burst = _surge = _frames = _made = 0;
            _soft = default;
            _frameSum = _frameSeconds = 0;
            _governor = 1;
            Array.Clear(Live, 0, Live.Length);
            Array.Clear(Owed, 0, Owed.Length);
            LastJolt.Clear();
            ForgetJets();
            // The puffs' systems go with the holder.
            _gobs = _strings = _mists = _billows = _cores = _comets = _edges = _pats = null;
            if (_gobLook) Object.Destroy(_gobLook);
            if (_picture) Object.Destroy(_picture);
            _gobLook = null;
            _picture = null;
            _holder = null;
        }

        internal static string Debug() =>
            $"eruption {_count} bits, {Most} most, {MostDrawn} drawn most, {MsMean:F2} ms mean, {MsWorst:F2} worst, governor {Governor:F2}, " +
            $"{Jolted} jolts, jets laid out {JetFills} times, looks made in {_made} frames ({_makeWorst:F2} ms the worst; {Took()}){(_broken ? ", broken" : "")}";

        // What each piece of the making took, for the log.
        private static string Took()
        {
            var text = new System.Text.StringBuilder();
            for (int i = 0; i < PieceMs.Length; i++) text.Append(i == 0 ? "" : " ").Append(PieceMs[i].ToString("F1", System.Globalization.CultureInfo.InvariantCulture));
            return text.ToString();
        }

        /// <summary>For the self-test, at a picture: the towers' rope gobs, how high over the mouths the highest is and how far
        /// from its mouth the farthest. Walks the bits once: not for every frame.</summary>
        internal static string Ropes()
        {
            int ropes = 0;
            float top = 0f, far = 0f;
            for (int i = 0; i < _count; i++)
            {
                ref var bit = ref Bits[i];
                if (bit.Kind != Gob || bit.Shade <= 0f || bit.Chimney > 1) continue;
                ropes++;
                var mouth = GooClog.Mouth(bit.Chimney);
                top = Mathf.Max(top, bit.At.y - mouth.y);
                float x = bit.At.x - mouth.x, z = bit.At.z - mouth.z;
                far = Mathf.Max(far, Mathf.Sqrt(x * x + z * z));
            }
            return $"{ropes} rope gobs on the towers, the highest {top:F0} m over its mouth, the farthest {far:F0} m out; {Live[Gob]} gobs of {Caps[Gob]}";
        }
    }
}
