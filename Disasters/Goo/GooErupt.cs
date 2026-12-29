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
        private const byte Gob = 0, Drop = 1, Mist = 2, Smoke = 3, Core = 4, Comet = 5, Kinds = 6;
        private const int Capacity = 6144, Cameras = 8, Side = 64;
        private const int MessEvery = 1;
        private const float MessReach = 150f;
        private const float Gravity = 19.62f, Ground = 71f, Roof = 115.3f, BitLife = 12f, CometLife = 16f, JoltGap = 0.7f;
        private const string PuffTexture = "_ParticleBillboardReplacement";
        private static readonly int[] Caps = { 2600, 1300, 700, 720, 160, 110 };
        private static readonly Color GobGreen = new Color(0.32f, 1f, 0.18f), MistGreen = new Color(0.45f, 0.95f, 0.30f),
            SmokeDark = new Color(0.04f, 0.20f, 0.05f), SmokeMid = new Color(0.10f, 0.40f, 0.08f),
            SmokeLight = new Color(0.42f, 0.95f, 0.20f), Haze = new Color(0.45f, 0.62f, 0.40f),
            CoreHot = new Color(0.95f, 1f, 0.28f), CoreCool = new Color(0.40f, 0.85f, 0.14f),
            BeadGreen = new Color(0.18f, 0.95f, 0.10f), HaloGreen = new Color(0.55f, 1f, 0.35f);

        private struct Bit
        {
            internal Vector3 At, Speed;
            internal float Age, Life, Size, Turn, Shade;
            internal byte Kind, Chimney;
        }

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
        private static int _count, _eyes, _burst, _frames, _timed, _fell;
        private static Rng _rng;
        private static double _governor = 1, _frameSum, _frameSeconds, _msSum;
        private static Transform _holder;
        private static Puffs _gobs, _strings, _mists, _billows, _cores, _comets;
        private static Texture2D _picture;
        private static Material _gobLook;
        private static bool _broken, _joltBroken;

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
            Most = MostDrawn = Jolted = JetFills = _timed = _fell = 0;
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
                if (_billows == null) Make(plan);
                Run(plan, age, stoppedAt, most);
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
                _billows.Flush();
                _cores?.Flush();
                _comets?.Flush();
                int shown = (_gobs?.Shown ?? 0) + (_strings?.Shown ?? 0) + (_mists?.Shown ?? 0) + _billows.Shown + (_cores?.Shown ?? 0)
                    + (_comets?.Shown ?? 0);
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
                _cores?.Hide();
                _comets?.Hide();
            }
            catch (Exception again) { Plugin.Write.LogWarning("its puffs stay: " + again.Message); }
        }

        /// <summary>One gob that falls from a streak's end, with the gobs' own flight and landing. False when there is no
        /// room for it.</summary>
        internal static bool Drip(Vector3 at, float size, Vector3 sideways = default)
        {
            if (_broken || _billows == null || Live[Gob] >= Caps[Gob] || _count >= Bits.Length) return false;
            Keep(new Bit { At = at, Speed = new Vector3(sideways.x, -2f, sideways.z), Size = size, Life = BitLife, Kind = Gob });
            return true;
        }

        // ------------------------------------------------------------------ looks

        private static void Make(GooPlan plan)
        {
            if (!LookAssets.Done) return;
            var soft = LookAssets.Dust ?? LookAssets.Cloud;
            if (soft == null) return;
            _rng = new Rng(plan.Seed ^ 0xe2a7u);
            var material = GobMaterial();
            if (material != null)
            {
                _gobs = new Puffs(_holder, "goo gobs", new PuffLook { Material = material, Mode = ParticleSystemRenderMode.Billboard }, Caps[Gob]);
                _strings = new Puffs(_holder, "goo strings", new PuffLook { Material = material, Mode = ParticleSystemRenderMode.Stretch }, Caps[Drop]);
                // A comet's head and the beads of its tail.
                _comets = new Puffs(_holder, "goo comets", new PuffLook { Material = material, Mode = ParticleSystemRenderMode.Billboard },
                                    Caps[Comet] * (EruptRules.CometBeads + 1));
            }
            // The comets' halos are in with the mist.
            _mists = new Puffs(_holder, "goo mist", soft, Caps[Mist] + Caps[Comet]);
            _billows = new Puffs(_holder, "goo billows", soft, Caps[Smoke] * 2);
            _cores = new Puffs(_holder, "goo core", soft, Caps[Core]);
            // Drawn over the billows, so it reads as a glow through the smoke. Without it, in whatever order Unity picks.
            try { Puffs.Set(_cores.System.GetComponent<ParticleSystemRenderer>(), "sortingFudge", -60f); }
            catch (Exception e) { Plugin.Write.LogWarning("the goo's core may hide behind its smoke: " + e.Message); }
            // The goo itself over both: the jets stand in the middle of the column and would be lost in it.
            try
            {
                if (_gobs != null) Puffs.Set(_gobs.System.GetComponent<ParticleSystemRenderer>(), "sortingFudge", -120f);
                if (_comets != null) Puffs.Set(_comets.System.GetComponent<ParticleSystemRenderer>(), "sortingFudge", -120f);
            }
            catch (Exception e) { Plugin.Write.LogWarning("the goo's jets may hide behind its smoke: " + e.Message); }
        }

        // As the soft dust is made: the cloud material with our picture on it.
        private static Material GobMaterial()
        {
            _picture = Picture();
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
                    return null;
                }
                _gobLook = new Material(shader) { mainTexture = _picture };
            }
            _gobLook.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return _gobLook;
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
            if (_billows == null) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            Govern(most);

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
                Spawn(plan, age, stoppedAt, wind, dt);
            }
            Most = Math.Max(Most, _count);
            Step(wind, dt, left);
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
                if (cameras[i].IsValid && cameras[i].Camera.isActiveAndEnabled) Eyes[_eyes++] = cameras[i].Camera.transform.position;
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
            double share = plan.Smoke(age, stoppedAt), calm = EruptRules.Calm(plan, age);
            for (int c = 0; c < Powers.Length; c++)
            {
                var mouth = GooClog.Mouth(c);
                if (Near(mouth) > far) continue;
                int kind = (int)ChimneyShape.KindOf(c);
                double power = Powers[c];
                float push = Mathf.Sqrt(Mathf.Clamp((float)power, 0.5f, 1.5f));

                for (int n = Due(c, Gob, EruptRules.Gobs[kind] * power * amount * dt); n > 0 && Live[Gob] < Caps[Gob]; n--)
                {
                    Bit bit;
                    if (JetCount[c] > 0 && _rng.Next01() < EruptRules.JetShare[kind])
                    {
                        var jet = PickJet(c);
                        bit = NewAt(c, Gob, mouth + new Vector3((float)jet.FootX, 0f, (float)jet.FootZ), 0.2f * (float)EruptRules.Disc[kind]);
                        // Tight, wide gobs and the same wind for all of them: one rope, not a spray.
                        var way = new Vector3((float)jet.X + Range(-0.02, 0.02), (float)jet.Y + Range(-0.02, 0.02), (float)jet.Z + Range(-0.02, 0.02));
                        bit.Speed = way.normalized * ((float)jet.Speed * Range(0.94, 1.0) * push) + wind * 0.9f;
                        bit.Size = Range(0.7, 1) * (float)EruptRules.JetGob[kind];
                        bit.Shade = 1f;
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
                for (int n = Due(c, Drop, EruptRules.Drops[kind] * power * amount * dt); n > 0 && Live[Drop] < Caps[Drop]; n--)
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
                // The comets: big drops thrown high, slowly outward, each with a beaded tail. They fill the sky from the city.
                double comets = EruptRules.Comets[kind] * Math.Max(power, calm < 1 || power <= 0 ? 0 : EruptRules.CometLeast);
                for (int n = Due(c, Comet, comets * amount * dt); n > 0 && Live[Comet] < Caps[Comet]; n--)
                {
                    var bit = New(c, Comet, kind, mouth);
                    float small = kind == (int)ChimneyShape.Kind.Tower ? 1f : 0.7f, round = Range(0, 2 * Math.PI), out_ = Range(8, 30);
                    bit.Speed = new Vector3(Mathf.Cos(round) * out_, Range(55, 95) * push * small, Mathf.Sin(round) * out_) + wind * Range(0.6, 1.2);
                    bit.Size = Range(3.5, 5.5) * small;
                    bit.Life = CometLife;
                    Keep(bit);
                }
                for (int n = Due(c, Mist, EruptRules.Mists[kind] * power * amount * dt); n > 0 && Live[Mist] < Caps[Mist]; n--)
                {
                    var bit = New(c, Mist, kind, mouth);
                    bit.Speed = Cone(30f) * Range(10, 25);
                    bit.Life = Range(2.5, 4);
                    bit.Size = kind == (int)ChimneyShape.Kind.Tower ? 3f : 1.5f;
                    Keep(bit);
                }
                double rate = EruptRules.SmokeRate(plan, kind, age, stoppedAt, power);
                for (int n = Due(c, Smoke, rate * amount * dt); n > 0 && Live[Smoke] < Caps[Smoke] && share > 0; n--)
                {
                    var bit = New(c, Smoke, kind, mouth);
                    // Its first rise; its way sideways starts at nothing.
                    bit.Speed = new Vector3(0f, (float)(EruptRules.Rise[kind] + EruptRules.RiseMore[kind] * power), 0f);
                    bit.Shade = (float)_rng.Next01();
                    bit.Turn = Range(0, 360);
                    bit.Life = (float)EruptRules.SmokeLife[kind];
                    bit.Size = (float)((calm < 1 ? 0.6 : 1) * (1 + 0.25 * (1 - Math.Min(1, amount))));
                    Keep(bit);
                }
                if (_lean) continue;
                for (int n = Due(c, Core, EruptRules.CoreRate(plan, kind, age, stoppedAt, power) * amount * dt); n > 0 && Live[Core] < Caps[Core]; n--)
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

        // Over the plant's buildings a falling bit ends on the roof.
        private static float Floor(Vector3 at) =>
            at.x > -770.8f && at.x < -715.1f && at.z > -282.3f && at.z < -167.8f ? Roof : Ground;

        // One gob in so many that comes down on the plant's roofs or near it leaves a mark.
        private static void Mess(Vector3 at, float floor)
        {
            float x = at.x - (float)GooPlan.PlantX, z = at.z - (float)GooPlan.PlantZ;
            if (floor != Roof && x * x + z * z > MessReach * MessReach) return;
            if (++_fell % MessEvery == 0) GooView.Stain(at, Range(2.5, 5));
        }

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
                bool dead = bit.Age >= bit.Life;
                float floor = 0f;
                if (!dead)
                {
                    if (bit.Kind <= Drop || bit.Kind == Comet)
                    {
                        bit.Speed.y -= Gravity * dt;
                        bit.At += bit.Speed * dt;
                        if (bit.Speed.y < 0f)
                        {
                            floor = Floor(bit.At);
                            dead = bit.At.y < floor;
                            if (dead && bit.Kind == Gob) Mess(bit.At, floor);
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
                Draw(bit, floor, left, night);
                i++;
            }
        }

        private static void Draw(in Bit bit, float floor, float left, float night)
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
            float d = Near(bit.At), close = (float)LifeCurve.S(8, 25, d);
            if (bit.Kind == Comet)
            {
                Tailed(bit, floor, d, close * left);
                return;
            }
            if (bit.Kind == Mist)
            {
                float share = bit.Age / bit.Life;
                _mists.Add(bit.At, bit.Size * (1f + 2f * share) * close * left, 0.35f * (1f - share) * left, MistGreen, 0);
                return;
            }
            var puffs = bit.Kind == Gob ? _gobs : _strings;
            if (puffs == null) return;
            // Far off it is drawn bigger, so the fountain reads from the city.
            float size = Mathf.Max(bit.Size, (bit.Kind == Drop ? 0.007f : bit.Shade > 0f ? 0.022f : 0.012f) * d) * close * left;
            // It shrinks away over the last 3 m of its fall.
            if (bit.Speed.y < 0f) size *= Mathf.Clamp01((bit.At.y - floor) / 3f);
            // A jet's rope breaks into smaller drops as it falls, so the rising ropes stand out.
            if (bit.Shade > 0f && bit.Speed.y < 0f) size *= 1f - 0.35f * (float)LifeCurve.S(10, 40, -bit.Speed.y);
            puffs.Add(bit.At, size, left, GobGreen, 0, velocity: bit.Kind == Drop ? bit.Speed : default);
        }

        // A comet: a round head in a soft glow, and behind it beads along the way it came, ever smaller. It flies freely, so
        // where it was is worked out from where it is.
        private static void Tailed(in Bit bit, float floor, float d, float shown)
        {
            if (_comets == null) return;
            // Its own size near the plant, so the jets stay the main thing there; ever bigger from 250 m, to read from the city.
            float size = Mathf.Max(bit.Size, 0.028f * (d - 250f)) * shown;
            if (bit.Speed.y < 0f) size *= Mathf.Clamp01((bit.At.y - floor) / 3f);
            _mists.Add(bit.At, size * 2.4f, 0.30f, HaloGreen, 0);
            _comets.Add(bit.At, size, 1f, GobGreen, 0);
            for (int k = 1; k <= EruptRules.CometBeads; k++)
            {
                float back = (float)EruptRules.CometBack(k);
                if (back > bit.Age) break;
                var at = bit.At - bit.Speed * back;
                at.y -= 0.5f * Gravity * back * back;
                _comets.Add(at, size * (0.80f - 0.50f * k / EruptRules.CometBeads), 1f, BeadGreen, 0);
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
            _count = _burst = _frames = 0;
            _frameSum = _frameSeconds = 0;
            _governor = 1;
            Array.Clear(Live, 0, Live.Length);
            Array.Clear(Owed, 0, Owed.Length);
            LastJolt.Clear();
            ForgetJets();
            // The puffs' systems go with the holder.
            _gobs = _strings = _mists = _billows = _cores = _comets = null;
            if (_gobLook) Object.Destroy(_gobLook);
            if (_picture) Object.Destroy(_picture);
            _gobLook = null;
            _picture = null;
            _holder = null;
        }

        internal static string Debug() =>
            $"eruption {_count} bits, {Most} most, {MostDrawn} drawn most, {MsMean:F2} ms mean, {MsWorst:F2} worst, governor {Governor:F2}, " +
            $"{Jolted} jolts, jets laid out {JetFills} times{(_broken ? ", broken" : "")}";
    }
}
