using System;
using System.IO;
using System.Runtime.InteropServices;
using FMOD;
using FMODUnity;
using UnityEngine;

namespace Disasters
{
    /// <summary>The mod's own recordings, embedded in its DLL: loops and one-shots, played through the game's FMOD into its
    /// SFX bus, so the SFX and master volumes and the game's pauses hold for them.</summary>
    internal static partial class OwnSounds
    {
        private const float DullAbove = 900f, EchoDelay = 620f, EchoFeedback = 28f, EchoLevel = -9f;
        /// <summary>The game's master bus lifts everything by 35 dB, so a loud sound's volume is this little.</summary>
        internal const float Loud = 0.0135f;

        private static readonly Sound[] Sounds = new Sound[Files.Length];
        private static ChannelGroup _plain, _dull;
        // One group for each pop that can sound, each with a low-pass of its own, so every pop has its own tone.
        private static readonly ChannelGroup[] PopGroups = new ChannelGroup[Goo.GooSoundRules.MostPops];
        private static readonly DSP[] PopTones = new DSP[Goo.GooSoundRules.MostPops];
        private static int _loaded;
        private static bool _broken;

        internal static bool Ready { get; private set; }

        /// <summary>Loads one recording a frame while the world is young: together they would be a hitch.</summary>
        internal static void Preload()
        {
            if (Ready || _broken || !Settings.ActiveHere) return;
            try
            {
                if (_loaded < Files.Length) { Load(_loaded); _loaded++; return; }
                Groups();
                Ready = true;
            }
            catch (Exception e)
            {
                _broken = true;
                Plugin.Write.LogWarning("no own sounds: " + e);
            }
        }

        private static void Load(int i)
        {
            byte[] data;
            using (var stream = typeof(OwnSounds).Assembly.GetManifestResourceStream(Files[i]))
            using (var copy = new MemoryStream())
            {
                stream.CopyTo(copy);
                data = copy.ToArray();
            }
            // FMOD copies and decodes it before it returns. The pointer overload is the same on both editions.
            var pin = GCHandle.Alloc(data, GCHandleType.Pinned);
            try
            {
                var info = new CREATESOUNDEXINFO { cbsize = Marshal.SizeOf(typeof(CREATESOUNDEXINFO)), length = (uint)data.Length };
                Must(RuntimeManager.CoreSystem.createSound(pin.AddrOfPinnedObject(),
                    MODE.OPENMEMORY | MODE.CREATESAMPLE | MODE._3D | (Loops(i) ? MODE.LOOP_NORMAL : MODE.LOOP_OFF), ref info, out Sounds[i]), Files[i]);
            }
            finally { pin.Free(); }
        }

        // Two groups in the game's SFX bus: one as it is, one dull and with an echo. They stay for the session.
        private static void Groups()
        {
            var core = RuntimeManager.CoreSystem;
            var bus = RuntimeManager.GetBus("bus:/SFX");
            Must(bus.lockChannelGroup(), "SFX bus");
            Must(RuntimeManager.StudioSystem.flushCommands(), "flush");
            Must(bus.getChannelGroup(out var sfx), "SFX group");
            Must(core.createChannelGroup("Disasters", out _plain), "group");
            Must(core.createChannelGroup("Disasters far", out _dull), "far group");
            Must(sfx.addGroup(_plain), "group in SFX");
            Must(sfx.addGroup(_dull), "far group in SFX");
            for (int i = 0; i < PopGroups.Length; i++)
            {
                Must(core.createChannelGroup("Disasters pop " + i, out PopGroups[i]), "pop group");
                Must(sfx.addGroup(PopGroups[i]), "pop group in SFX");
                // Without it the pops only keep one tone.
                if (core.createDSPByType(DSP_TYPE.LOWPASS_SIMPLE, out PopTones[i]) == RESULT.OK) PopGroups[i].addDSP(0, PopTones[i]);
            }
            // Without them the far sirens are only too clear.
            if (core.createDSPByType(DSP_TYPE.LOWPASS_SIMPLE, out var dull) == RESULT.OK)
            {
                dull.setParameterFloat((int)DSP_LOWPASS_SIMPLE.CUTOFF, DullAbove);
                _dull.addDSP(0, dull);
            }
            if (core.createDSPByType(DSP_TYPE.ECHO, out var echo) == RESULT.OK)
            {
                echo.setParameterFloat((int)DSP_ECHO.DELAY, EchoDelay);
                echo.setParameterFloat((int)DSP_ECHO.FEEDBACK, EchoFeedback);
                echo.setParameterFloat((int)DSP_ECHO.DRYLEVEL, 0f);
                echo.setParameterFloat((int)DSP_ECHO.WETLEVEL, EchoLevel);
                _dull.addDSP(0, echo);
            }
        }

        /// <summary>Keeps one loop playing at this level and pitch, and starts or stops it as needed. FMOD only gives the
        /// direction: the level by distance is the caller's.</summary>
        /// <param name="level">1 is loud. About 74 dB below that it gives its voice back.</param>
        /// <param name="spread">Degrees it is spread over, so it is never in one ear alone.</param>
        /// <param name="startMs">Where in the recording it starts; null for anywhere.</param>
        internal static void Set(ref Channel channel, int sound, bool dull, Vector3 at, float level, float pitch, float spread,
                                 uint? startMs = null)
        {
            if (!Ready || level < 0.0002f) { Stop(ref channel); return; }
            var place = new VECTOR { x = at.x, y = at.y, z = at.z };
            var still = new VECTOR();
            if (channel.hasHandle() && channel.isPlaying(out bool playing) == RESULT.OK && playing)
            {
                channel.set3DAttributes(ref place, ref still);
                channel.setVolume(level * Loud);
                channel.setPitch(pitch);
                return;
            }
            if (RuntimeManager.CoreSystem.playSound(Sounds[sound], dull ? _dull : _plain, true, out channel) != RESULT.OK)
            {
                channel.clearHandle();
                return;
            }
            if (startMs.HasValue) channel.setPosition(startMs.Value, TIMEUNIT.MS);
            else
            {
                Sounds[sound].getLength(out uint length, TIMEUNIT.PCM);
                // Each somewhere else in the recording, or two of one kind would be one.
                channel.setPosition((uint)(UnityEngine.Random.value * (length - 1)), TIMEUNIT.PCM);
            }
            channel.set3DAttributes(ref place, ref still);
            channel.set3DMinMaxDistance(9000f, 10000f);
            channel.set3DSpread(spread);
            channel.setVolume(level * Loud);
            channel.setPitch(pitch);
            channel.setPaused(false);
        }

        /// <summary>Keeps one loop playing at a place; FMOD does the distance, logarithmic: full inside
        /// <paramref name="near"/> metres, no quieter beyond <paramref name="far"/>. <paramref name="start"/>, 0 to 1, is
        /// where in the recording it starts.</summary>
        internal static void Place(ref Channel channel, int sound, Vector3 at, float level, float pitch, double start, float near,
                                   float far)
        {
            if (!Ready || level < 0.0002f) { Stop(ref channel); return; }
            var place = new VECTOR { x = at.x, y = at.y, z = at.z };
            var still = new VECTOR();
            if (Playing(channel))
            {
                channel.set3DAttributes(ref place, ref still);
                channel.setVolume(level * Loud);
                return;
            }
            if (RuntimeManager.CoreSystem.playSound(Sounds[sound], _plain, true, out channel) != RESULT.OK)
            {
                channel.clearHandle();
                return;
            }
            Sounds[sound].getLength(out uint length, TIMEUNIT.PCM);
            channel.setPosition((uint)(start * (length - 1)), TIMEUNIT.PCM);
            channel.set3DAttributes(ref place, ref still);
            channel.setMode(MODE._3D_INVERSEROLLOFF);
            channel.set3DMinMaxDistance(near, far);
            channel.set3DSpread(25f);
            channel.setVolume(level * Loud);
            channel.setPitch(pitch);
            channel.setPaused(false);
        }

        /// <summary>Plays a recording once; FMOD does the distance: full inside <paramref name="near"/> metres, nothing at
        /// <paramref name="far"/>. The channel frees itself.</summary>
        internal static void Play(int sound, Vector3 at, float level, float pitch, float near, float far, bool dull = false)
        {
            if (!Ready || level < 0.0002f) return;
            if (RuntimeManager.CoreSystem.playSound(Sounds[sound], dull ? _dull : _plain, true, out var channel) != RESULT.OK) return;
            var place = new VECTOR { x = at.x, y = at.y, z = at.z };
            var still = new VECTOR();
            channel.set3DAttributes(ref place, ref still);
            channel.setMode(MODE._3D_LINEARSQUAREROLLOFF);
            channel.set3DMinMaxDistance(near, far);
            channel.set3DSpread(25f);
            channel.setVolume(level * Loud);
            channel.setPitch(pitch);
            channel.setPaused(false);
        }

        /// <summary>Plays a short recording once from a place, with <see cref="Place"/>'s distances, low-passed at
        /// <paramref name="cutoff"/> Hz. <paramref name="slot"/> is one no other sounding pop has.</summary>
        internal static void PlayPop(out Channel channel, int slot, int sound, Vector3 at, float level, float pitch, float cutoff,
                                 float near, float far)
        {
            channel = default;
            if (!Ready || level < 0.0002f) return;
            if (RuntimeManager.CoreSystem.playSound(Sounds[sound], PopGroups[slot], true, out channel) != RESULT.OK)
            {
                channel.clearHandle();
                return;
            }
            if (PopTones[slot].hasHandle()) PopTones[slot].setParameterFloat((int)DSP_LOWPASS_SIMPLE.CUTOFF, cutoff);
            var place = new VECTOR { x = at.x, y = at.y, z = at.z };
            var still = new VECTOR();
            channel.set3DAttributes(ref place, ref still);
            channel.setMode(MODE._3D_INVERSEROLLOFF);
            channel.set3DMinMaxDistance(near, far);
            channel.set3DSpread(25f);
            channel.setVolume(level * Loud);
            channel.setPitch(pitch);
            channel.setPaused(false);
        }

        /// <summary>A sounding recording's level from now on.</summary>
        internal static void Level(Channel channel, float level) => channel.setVolume(level * Loud);

        /// <summary>How long a recording is at its own pitch.</summary>
        internal static float Seconds(int sound)
        {
            Sounds[sound].getLength(out uint length, TIMEUNIT.MS);
            return length / 1000f;
        }

        internal static void Stop(ref Channel channel)
        {
            if (channel.hasHandle()) channel.stop();
            channel.clearHandle();
        }

        internal static bool Playing(Channel channel) =>
            channel.hasHandle() && channel.isPlaying(out bool playing) == RESULT.OK && playing;

        private static void Must(RESULT result, string what)
        {
            if (result != RESULT.OK) throw new InvalidOperationException($"{what}: {result}");
        }
    }
}
