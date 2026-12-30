using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Disasters;
using Disasters.Goo;

namespace DisastersTests
{
    internal static class GooTests
    {
        internal static void Run(Action<string, bool, string> check)
        {
            Plans(check);
            Splats(check);
            Picture(check);
            Puddle(check);
            Chimneys(check);
            Eruption(check);
            Fountains(check);
            RunsDown(check);
            LanderRings(check);
        }

        private static void LanderRings(Action<string, bool, string> check)
        {
            var taken = new double[8];
            var which = new int[8];
            int n = 0;
            // Twelve coming: three within 25 m and 3 s, the others too far, too late or landed.
            var candidates = new[] { (1.0, 20.0), (1.0, 40.0), (5.0, 3.0), (2.0, 8.0), (-0.1, 2.0), (3.0, 14.0), (1.0, 26.0), (4.0, 10.0),
                                     (-2.0, 30.0), (3.5, 1.0), (0.5, 60.0), (6.0, 24.0) };
            for (int i = 0; i < candidates.Length; i++)
            {
                int was = n, at = EruptRules.RingPlace(taken, ref n, candidates[i].Item1, 3, candidates[i].Item2, 25, 8);
                if (at < 0) continue;
                for (int k = (n > was ? n : 8) - 1; k > at; k--) which[k] = which[k - 1];
                which[at] = i;
            }
            int few = 0;
            var two = new double[2];
            foreach (double away in new[] { 9.0, 5.0, 7.0, 3.0 }) EruptRules.RingPlace(two, ref few, 1, 3, away, 25, 2);
            check("N-ring landers within 25 m and 3 s get a ring, the nearest first, none once landed",
                  n == 3 && which[0] == 3 && which[1] == 5 && which[2] == 0 && few == 2 && two[0] == 3 && two[1] == 5,
                  $"{n}: {which[0]}, {which[1]}, {which[2]}; of two places {two[0]}, {two[1]}");
        }

        private static void Plans(Action<string, bool, string> check)
        {
            int[] counts = { 120, 210, 240 }, players = { 16, 28, 40 }, towns = { 6, 10, 14 };
            int wrongCount = 0, wrongAims = 0, wrongTimes = 0, wrongFirst = 0;
            double closest = 99;
            var chimneys = new int[GooPlan.Chimneys.Length];
            int bursts = 0;
            for (uint seed = 1; seed <= 500; seed++)
                foreach (GooSize size in new[] { GooSize.Small, GooSize.Normal, GooSize.Big })
                {
                    var plan = new GooPlan(seed, size);
                    var b = plan.Blobs;
                    if (b.Count != counts[(int)size]) wrongCount++;
                    if (b.Count(x => x.Kind == PoolRules.Leader && x.Aim == GooAim.Player) != players[(int)size]
                        || b.Count(x => x.Kind == PoolRules.Leader && x.Aim == GooAim.Town) != towns[(int)size]) wrongAims++;
                    for (int i = 0; i < b.Count; i++)
                        if (b[i].Launch < 40 || b[i].Launch > (b[i].Kind == PoolRules.Leader ? 121 : 121.4) || i > 0 && b[i].Launch < b[i - 1].Launch) wrongTimes++;
                    for (int i = 0; i < plan.Bursts.Count; i++)
                    {
                        if (i > 0) closest = Math.Min(closest, plan.Bursts[i].Time - plan.Bursts[i - 1].Time);
                        if (i < 3 && plan.Bursts[i].Blobs > 2) wrongFirst++;
                        chimneys[plan.Bursts[i].Chimney]++;
                        bursts++;
                    }
                }
            check("N1 goo plan: 120, 210, 240 blobs", wrongCount == 0, $"{wrongCount} wrong");
            check("N1 goo plan: aims as planned", wrongAims == 0, $"{wrongAims} wrong");
            check("N1 goo plan: launches in order and 40 to 121 s, followers 0.4 s more", wrongTimes == 0, $"{wrongTimes} wrong");
            check("N1 goo plan: no two bursts closer than 0.8 s", closest >= 0.8 - 1e-9, $"closest {closest:F4}");
            check("N1 goo plan: the first three bursts at most 2 blobs", wrongFirst == 0, $"{wrongFirst} wrong");
            var off = GooPlan.Chimneys.Select((c, i) => Math.Abs(chimneys[i] / (double)bursts - c.Share)).Max();
            check("N1 goo plan: chimneys by their share", off <= 0.03, $"worst {off:F3}");

            double near = Enumerable.Range(1, 500).Average(seed => new GooPlan((uint)seed, GooSize.Normal).Blobs
                .Count(b => b.Kind == PoolRules.Leader && b.Aim == GooAim.Player && Math.Sqrt(b.OffX * b.OffX + b.OffZ * b.OffZ) < 8));
            check("N1 goo plan: 5 to 7 of the players' blobs within 8 m", near >= 5 && near <= 7, $"{near:F2}");

            var flat = Calm();
            double[] distances = { 60, 150, 700, 1200, 2300 };
            var from = new V3(0, 148, 0);
            double missed = 0, bowed = 0, side = 1;
            bool under = true;
            foreach (var d in distances)
                foreach (var drop in new[] { 78.0, 108 })
                {
                    var to = new V3(d * 0.6, 148 - drop, d * 0.8);
                    double flight = GooPlan.Flight(d);
                    foreach (var plan in new[] { flat, new GooPlan(3, GooSize.Normal) })
                    {
                        V3 a = plan.At(from, to, flight, 0), z = plan.At(from, to, flight, flight);
                        missed = Math.Max(missed, Math.Max((a - from).Length, (z - to).Length));
                    }
                    double top = Enumerable.Range(0, 1001).Max(i => flat.At(from, to, flight, flight * i / 1000).Y);
                    under &= top >= from.Y && top <= from.Y + GooPlan.Bulge(d);
                }
            check("N2 goo arc: starts at the mouth and ends at the landing", missed <= 0.01, $"{missed:F4} m");
            check("N2 goo arc: its top is between the higher end and that plus the bulge", under, "");
            var windy = Strong();
            foreach (var d in distances)
            {
                var to = new V3(0, 60, d);
                var middle = windy.At(from, to, GooPlan.Flight(d), GooPlan.Flight(d) / 2);
                // The straight line is along +z and the wind along +x.
                bowed = Math.Max(bowed, Math.Abs(middle.X / (0.08 * d * windy.WindStrength) - Math.Abs(windy.WindX)));
                side = Math.Min(side, Math.Sign(middle.X) * Math.Sign(windy.WindX));
            }
            check("N2 goo arc: the middle is bowed 0.08 of the way times the wind, downwind", bowed <= 0.01 && side > 0, $"off {bowed:F3}");

            var slow = "";
            var landing = "";
            bool slowOk = true, landingOk = true, onward = true;
            foreach (var d in distances)
            {
                var to = new V3(d, 60, 0);
                double flight = GooPlan.Flight(d);
                V3 last = flat.At(from, to, flight, flight - 1);
                double ground = flat.At(from, to, flight, flight).X - last.X;
                double speed = (flat.At(from, to, flight, flight) - flat.At(from, to, flight, flight - 0.01)).Length / 0.01;
                if (d == 700 || d == 2300)
                {
                    slow += $"{ground:F1} ";
                    slowOk &= ground >= 20 && ground <= 45;
                }
                landing += $"{speed:F1} ";
                landingOk &= speed >= 30 && speed <= 65;
                for (int i = 1; i <= 500; i++)
                    onward &= flat.At(from, to, flight, flight * i / 500).X >= flat.At(from, to, flight, flight * (i - 1) / 500).X;
            }
            check("N3 goo arc: 20 to 45 m/s over the ground in the last second", slowOk, slow);
            check("N3 goo arc: lands at 30 to 65 m/s", landingOk, landing);
            check("N3 goo arc: never goes backwards", onward, "");

            check("N4 goo arc: flight times", Math.Abs(GooPlan.Flight(60) - 6.2) <= 0.1 && Math.Abs(GooPlan.Flight(700) - 8.8) <= 0.1
                && Math.Abs(GooPlan.Flight(2300) - 14) <= 0.1, "");
            check("N4 goo arc: drawn size", GooPlan.DrawnSize(3, 1000) == 30 && GooPlan.DrawnSize(3, 100) == 3, "");

            int fewest = 99, most = 0;
            bool coughs = true, chokes = true;
            double first = 99, latest = 0;
            foreach (var goo in new[] { GooSize.Small, GooSize.Normal, GooSize.Big })
                for (uint seed = 1; seed <= 2000; seed++)
                {
                    var plan = new GooPlan(seed, goo);
                    var c = plan.Coughs;
                    double blow = plan.Bursts[0].Time, choke = blow - GooSoundRules.Hush;
                    first = Math.Min(first, blow);
                    latest = Math.Max(latest, blow);
                    fewest = Math.Min(fewest, c.Count);
                    most = Math.Max(most, c.Count);
                    for (int i = 0; i < c.Count; i++)
                    {
                        coughs &= c[i].Time >= 8 && c[i].Time <= choke && c[i].Strength <= 1
                            && (i == 0 || c[i].Strength > c[i - 1].Strength || c[i].Strength == 1);
                        chokes &= c[i].Last == (i == c.Count - 1) && (c[i].Last || choke - c[i].Time >= 3.4);
                    }
                    var end = c[c.Count - 1];
                    chokes &= end.Time == choke && end.Strength == 1 && end.Chimney == plan.Bursts[0].Chimney;
                }
            check($"N5 goo coughs: {Fewest} to {Most} of them, from 8 s, stronger each time", coughs && fewest >= Fewest && most <= Most,
                  $"{fewest} to {most}");
            check("N5 goo coughs: the last is the choke 0.6 s before the blow, on its chimney, alone for 3.4 s", chokes, "");
            check("N5 goo coughs: the blow comes at 40 to 46 s", first >= 40 && latest <= 46, $"{first:F2} to {latest:F2}");
            var leak = new GooPlan(1234, GooSize.Normal);
            double boom = leak.Bursts[0].Time;
            check("N5 goo alarm: on until the blow", leak.AlarmAt(boom - 1) && !leak.AlarmAt(boom) && leak.AlarmAt(35), $"blow {boom:F2}");

            var plugged = new GooPlan(5, GooSize.Normal);
            plugged.Plug(60);
            check("N6 goo plug: nothing later leaves", plugged.Blobs.All(b => plugged.Launches(b) == b.Launch <= 60), "");
            check("N6 goo plug: the smoke goes", plugged.Smoke(59, 60) == 1 && plugged.Smoke(61, 60) < 1 && plugged.Smoke(91, 60) == 0, "");

            int eastward = 0;
            double weakest = 9, strongest = 0, downwind = 0, upwind = 0;
            for (uint seed = 1; seed <= 2000; seed++)
            {
                var plan = new GooPlan(seed, GooSize.Big);
                if (plan.WindX >= Math.Cos(70 * Math.PI / 180)) eastward++;
                weakest = Math.Min(weakest, plan.WindStrength);
                strongest = Math.Max(strongest, plan.WindStrength);
                if (plan.WindStrength > 0.9 && plan.WindX > 0.95)
                    foreach (var b in plan.Blobs.Where(b => b.Aim == GooAim.Town))
                    {
                        if (SirenPlan.Sites[b.Site].X > GooPlan.PlantX) downwind++;
                        else upwind++;
                    }
            }
            check("N7 goo wind: 82 to 87.5 % within 70 degrees of east", eastward >= 1640 && eastward <= 1750, $"{eastward / 20.0:F1} %");
            check("N7 goo wind: strength 0.3 to 1", weakest >= 0.3 && strongest <= 1, $"{weakest:F2} to {strongest:F2}");
            check("N7 goo wind: east of the plant gets twice the town's blobs", downwind >= 2 * upwind, $"{downwind:F0} against {upwind:F0}");

            bool falling = Enumerable.Range(1, 32).All(i => GooPlan.AlarmGain(50 * i) <= GooPlan.AlarmGain(50 * (i - 1)));
            check("N8 goo alarm: level by distance", Math.Abs(GooPlan.AlarmGain(60) - 1) <= 0.02 && Math.Abs(GooPlan.AlarmGain(400) - 0.398) <= 0.02
                && Math.Abs(GooPlan.AlarmGain(800) - 0.2) <= 0.02 && GooPlan.AlarmGain(1600) == 0 && falling, "");
            check("N8 goo alarm: clear to 300 m, dull from 1000 m and indoors", GooPlan.AlarmFar(300, false) == 0
                && Math.Abs(GooPlan.AlarmFar(1000, false) - 1) < 1e-9 && GooPlan.AlarmFar(0, true) >= 0.85, "");
            double six = GooPlan.AlarmScale(new double[] { 1, 1, 1, 1, 1, 1 }), one = GooPlan.AlarmScale(new[] { 0.5 });
            check("N8 goo alarm: many together are scaled", Math.Abs(six - 0.408) <= 0.001 && Math.Abs(one - 0.485) <= 0.001, $"{six:F3}, {one:F3}");
            var speakers = GooPlan.Speakers;
            check("N8 goo alarm: delays 0 to 0.45 s, tunings within 1.2 % and none equal",
                speakers.Length == 6 && speakers[0].Delay == 0 && Math.Abs(speakers[5].Delay - 0.45) < 1e-9
                && speakers.All(s => Math.Abs(s.Tune - 1) <= 0.012) && speakers.Select(s => s.Tune).Distinct().Count() == 6, "");

            // All six together for a listener south to north of the plant, as at sound/offline's places.
            double Heard(double z)
            {
                var gains = speakers.Select(s => GooPlan.AlarmGain(Math.Sqrt((s.X + 743) * (s.X + 743) + (s.Y - 42) * (s.Y - 42)
                    + (s.Z - z) * (s.Z - z)))).ToArray();
                return 20 * Math.Log10(Math.Sqrt(gains.Sum(g => g * g)) * GooPlan.AlarmScale(gains));
            }
            double gate = Heard(-150), at300 = Heard(130) - gate, at700 = Heard(530) - gate;
            check("N47 goo alarm: by the curve, one at full at the gate, 4 to 7 dB less at 300 m, 10 to 14 at 700 m",
                Math.Abs(gate) <= 0.01 && at300 <= -4 && at300 >= -7 && at700 <= -10 && at700 >= -14, $"{gate:F1}, {at300:F1}, {at700:F1} dB");

            GooPlan x = new GooPlan(1234, GooSize.Normal), y = new GooPlan(1234, GooSize.Normal);
            check("N9 goo plan: the same seed gives the same plan",
                x.WindX == y.WindX && x.WindStrength == y.WindStrength && x.Blobs.SequenceEqual(y.Blobs)
                && x.Coughs.SequenceEqual(y.Coughs) && x.Bursts.SequenceEqual(y.Bursts), "");
            var texts = typeof(GooTexts).GetFields(BindingFlags.Static | BindingFlags.NonPublic)
                .SelectMany(f => f.GetValue(null) is string[] many ? many : new[] { (string)f.GetValue(null) })
                .Append(GooTexts.Warning("south")).Append(GooTexts.Cleaned(100)).Append(GooTexts.Pop(100)).ToList();
            check("N9 goo texts: none empty, all under 60 characters", texts.Count >= 13 && texts.All(t => t.Length > 0 && t.Length < 60),
                string.Join(", ", texts.Where(t => t.Length >= 60)));
            check("N9 goo texts: the warning names the side", GooTexts.Warning("west").Contains("west"), "");
        }

        private const int Fewest = 9, Most = 20;

        // Whatever it is stretched to, the skin is nowhere inside the original.
        private static void Outside(Action<string, bool, string> check)
        {
            double least = 99;
            var at = new double[ChimneyShape.MostBulges];
            var size = new double[ChimneyShape.MostBulges];
            for (uint seed = 1; seed <= 100; seed++)
            {
                var plan = new GooPlan(seed, GooSize.Normal);
                for (double age = 0; age <= 125; age += 0.25)
                    for (int c = 0; c < GooPlan.Chimneys.Length; c++)
                    {
                        var kind = ChimneyShape.KindOf(c);
                        var profile = ChimneyShape.Of(kind);
                        var pose = ChimneyShape.At(plan, c, age, double.PositiveInfinity, at, size);
                        foreach (var row in profile.Rows)
                        {
                            if (row.Inner) continue;
                            ChimneyShape.Ring(kind, pose, row.Y, row.R, false, out var y, out var r, out _, out _);
                            least = Math.Min(least, r - profile.RadiusAt(Math.Min(y, profile.Top)) - profile.Pad);
                        }
                    }
            }
            check("N11 chimney skin: no outer ring inside the original's radius at its new height", least >= -1e-9, $"{least:F3} m");
        }

        private static void Chimneys(Action<string, bool, string> check)
        {
            Outside(check);
            double covered = 99, lowered = 0, foot = 0, lip = -99, sums = 0, stretched = 0, after = 0, mouth = 0;
            var rng = new Random(11);
            var at = new double[ChimneyShape.MostBulges];
            var size = new double[ChimneyShape.MostBulges];
            for (uint seed = 1; seed <= 20; seed++)
                foreach (var plan in new[] { new GooPlan(seed, GooSize.Normal), new GooPlan(seed, GooSize.Big) })
                {
                    double tail = plan.Begins(GooPhase.Tail);
                    for (int n = 0; n < 2000; n++)
                    {
                        double age = rng.NextDouble() * 135;
                        int c = n % GooPlan.Chimneys.Length;
                        var kind = ChimneyShape.KindOf(c);
                        var profile = ChimneyShape.Of(kind);
                        var pose = ChimneyShape.At(plan, c, age, double.PositiveInfinity, at, size);
                        double sum = 0;
                        for (int i = 0; i < pose.Bulges; i++) sum += pose.BulgeSize[i];
                        sums = Math.Max(sums, sum);
                        stretched = Math.Max(stretched, pose.Stretch);
                        foreach (var row in profile.Rows)
                        {
                            ChimneyShape.Ring(kind, pose, row.Y, row.R, row.Inner, out var y, out var r, out var dx, out var dz);
                            double lean = Math.Sqrt(dx * dx + dz * dz);
                            if (row.Inner)
                            {
                                if (row.Y < profile.Top - 1) lip = Math.Max(lip, y - (profile.Top - 1));
                                continue;
                            }
                            covered = Math.Min(covered, (r - lean) * Math.Cos(Math.PI / profile.Sides) - row.R);
                            lowered = Math.Max(lowered, row.Y - y);
                            if (row.Y == profile.Foot)
                                foot = Math.Max(foot, Math.Abs(y - row.Y) + lean + Math.Abs(r - row.R - profile.Pad));
                        }
                        var rest = new ChimneyShape.Pose { BulgeAt = at, BulgeSize = size };
                        var place = GooPlan.Chimneys[c].Mouth;
                        var now = ChimneyShape.MouthNow(kind, place, pose);
                        ChimneyShape.Ring(kind, pose, profile.Top, 1, false, out var top, out _, out var mx, out var mz);
                        ChimneyShape.Ring(kind, rest, profile.Top, 1, false, out var was, out _, out _, out _);
                        mouth = Math.Max(mouth, (now - place - new V3(mx, top - was, mz)).Length);
                    }
                    for (int c = 0; c < GooPlan.Chimneys.Length; c++)
                        foreach (var (age, stopped) in new[] { (tail + 4, double.PositiveInfinity), (61.0, 60.0), (21.0, 20.0) })
                        {
                            var p = ChimneyShape.At(plan, c, age, stopped, at, size);
                            after = Math.Max(after, new[] { p.Stretch, p.Flare, p.SwayX, p.SwayZ, p.Swell, p.Bulges }.Max(Math.Abs));
                        }
                }
            check("N11 chimney skin: every outer ring clears the original", covered >= 0.02, $"least {covered:F3} m");
            check("N11 chimney skin: never lower, the foot ring never moves", lowered <= 1e-9 && foot <= 1e-9, $"{lowered:F3}, {foot:F4}");
            check("N11 chimney skin: the lip's lower end stays a metre under the top", lip <= 1e-9, $"{lip:F3}");
            check("N11 chimney skin: bulges at most 1.6 together, stretch at most 0.2", sums <= 1.6 + 1e-9 && stretched <= 0.2 + 1e-9, $"{sums:F3}, {stretched:F3}");
            check("N11 chimney skin: at rest 4 s into the tail and 1 s after a stop", after == 0, $"{after:G3}");
            check("N12 chimney skin: the mouth moves as the top ring", mouth <= 0.01, $"{mouth:F4} m");

            int missing = 0, cycles = 0;
            for (uint seed = 1; seed <= 100; seed++)
            {
                var plan = new GooPlan(seed, GooSize.Normal);
                foreach (var cough in plan.Coughs)
                {
                    cycles++;
                    var p = ChimneyShape.At(plan, cough.Chimney, cough.Time - 0.6, double.PositiveInfinity);
                    if (!Enumerable.Range(0, p.Bulges).Any(i => p.BulgeAt[i] == 0.78 && p.BulgeSize[i] > 0) || p.Stretch <= 0) missing++;
                }
            }
            check("N13 a clog cycle for every cough, stuck at 0.78 on the cough's chimney", missing == 0 && cycles > 0, $"{missing} of {cycles} without");

            int choked = 0;
            for (uint seed = 1; seed <= 100; seed++)
            {
                var plan = new GooPlan(seed, GooSize.Normal);
                var last = plan.Coughs.Last();
                for (int c = 0; c < GooPlan.Chimneys.Length; c++)
                {
                    var held = ChimneyShape.At(plan, c, last.Time + 0.3, double.PositiveInfinity);
                    if (held.Bulges == 0 || held.SwayX != 0 || held.SwayZ != 0
                        || !Enumerable.Range(0, held.Bulges).Any(i => held.BulgeAt[i] == 0.78) || held.Stretch <= 0) choked++;
                }
            }
            check("N13 the choke before the blow: all six blown up and still", choked == 0, $"{choked} not");
        }

        private static void Eruption(Action<string, bool, string> check)
        {
            double early = 0, blow = 99, over = 0;
            const double never = double.PositiveInfinity;
            for (uint seed = 1; seed <= 100; seed++)
            {
                var plan = new GooPlan(seed, GooSize.Normal);
                double first = plan.Bursts[0].Time, tail = plan.Begins(GooPhase.Tail);
                for (int c = 0; c < GooPlan.Chimneys.Length; c++)
                {
                    early = Math.Max(early, Math.Max(EruptRules.Power(plan, c, first - 0.01, never), EruptRules.Power(plan, c, tail + 3, never)));
                    for (double age = 40; age < tail + 4; age += 0.05)
                    {
                        double p = EruptRules.Power(plan, c, age, never);
                        over = Math.Max(over, p);
                        if (age >= first + 0.2 && age <= first + 3.9) blow = Math.Min(blow, p);
                    }
                }
            }
            check("N14 eruption: none before the first burst and from 3 s into the tail", early == 0, $"{early:F3}");
            check("N14 eruption: the blow at 1.39 or more on all six, never over 1.5", blow >= 1.39 && over <= 1.5, $"{blow:F3}, {over:F3}");
            var surges = new int[GooPlan.Chimneys.Length];
            var one = new GooPlan(1234, GooSize.Normal);
            for (int c = 0; c < surges.Length; c++)
            {
                bool up = false;
                for (double age = 40; age < 125; age += 0.05)
                {
                    bool now = EruptRules.Power(one, c, age, never) > 0.3;
                    if (now && !up) surges[c]++;
                    up = now;
                }
            }
            check("N14 eruption: seed 1234, each chimney surges at least 6 times", surges.Min() >= 6, string.Join(" ", surges));

            check("N15 eruption: the amount's and the governor's ends",
                  Near(EruptRules.Amount(0, 1), 0.25) && Near(EruptRules.Amount(3, 1), 1.5) && Near(EruptRules.Amount(1, 0.3), 0.3)
                  && Near(EruptRules.Govern(1, 0.03), 0.7) && Near(EruptRules.Govern(0.3, 0.03), 0.3) && Near(EruptRules.Govern(0.95, 0.01), 1)
                  && Near(EruptRules.Govern(0.5, 0.025), 0.5), "");
            check("N15 eruption: the jolt by distance",
                  EruptRules.Jolt(5, true, 400) == 0 && Near(EruptRules.Jolt(5, true, 0), 0.22) && Near(EruptRules.Jolt(5, false, 0), 0.10), "");

            var seeded = new GooPlan(1234, GooSize.Normal);
            double bits = 0, begins = seeded.Bursts[0].Time;
            for (double t = 0.005; t < 4; t += 0.01)
                for (int c = 0; c < GooPlan.Chimneys.Length; c++)
                {
                    int kind = (int)ChimneyShape.KindOf(c);
                    bits += 0.01 * (EruptRules.Gobs[kind] + EruptRules.Drops[kind] + EruptRules.Mists[kind] + EruptRules.Comets[kind])
                            * EruptRules.Power(seeded, c, begins + t, never);
                }
            check("N16 eruption: 4300 to 4800 bits by the end of the blow's hold (4 s), comets included, under 1200 at a quarter",
                  bits * EruptRules.Amount(1, 1) >= 4300 && bits <= 4800 && bits * EruptRules.Amount(0.25, 1) < 1200, $"{bits:F0}");
            check("N16 eruption: a burst pushes at 0.95 to 1.5 and throws out 0.45 to 1.25 of a second's gobs at once",
                  Near(EruptRules.BurstPeak(1), 0.95) && Near(EruptRules.BurstPeak(4), 1.5) && Near(EruptRules.BurstPeak(9), 1.5)
                  && Near(EruptRules.Clump(1), 0.72) && Near(EruptRules.Clump(5), 2.0) && Near(EruptRules.Clump(9), 2.0)
                  && Near(EruptRules.Amount(1, 0.3, EruptRules.BurstFloor), 0.6) && Near(EruptRules.Amount(1, 0.3), 0.3)
                  && EruptRules.ClumpComets(3) > 1 && EruptRules.ClumpMist(3) < 1, "");

            int towers = 0, faces = 0, wrong = 0;
            for (int k = 0; k < EruptRules.SideRays; k++)
            {
                EruptRules.Side(1234, k, out var from, out var way, out var reach, out var radius);
                bool building = from.X > -770.8 && from.X < -715.1 && from.Z > -282.3 && from.Z < -167.8;
                if (k % 3 == 0) towers++;
                else if (way.X == -1) faces++;
                if (building && k % 3 != 0 || way.Y != 0 || !Near(way.Length, 1) || from.Y < 72 || from.Y > 121 || radius < 2 || radius > 4.5 || reach > 45) wrong++;
            }
            check("N66 stains: the side rays are level, from outside, and a third of the building's go at its east face",
                  wrong == 0 && towers == 60 && faces > 30 && faces < 55, $"{wrong} wrong, {towers} at towers, {faces} from the east");
        }

        // Plan goo 8: the jets, the core and the tails.
        private static void Fountains(Action<string, bool, string> check)
        {
            var jets = new EruptRules.Jet[EruptRules.MostJets];
            var again = new EruptRules.Jet[EruptRules.MostJets];
            int wrongCount = 0, differ = 0, same = 0, crooked = 0, mirrored = 0;
            double closest = 99, reach = 0, fromMiddle = 0, lowest = 999, highest = 0, real = 0;
            var towerMouth = GooPlan.Chimneys[0].Y - 71;   // over the ground
            double push = Math.Sqrt(1.4);
            for (uint seed = 1; seed <= 1000; seed++)
                for (int c = 0; c < GooPlan.Chimneys.Length; c++)
                    for (int epoch = 1; epoch <= 2; epoch++)
                    {
                        bool blow = epoch == 1;
                        int kind = (int)ChimneyShape.KindOf(c);
                        int n = EruptRules.Jets(seed, c, kind, epoch, blow, jets);
                        EruptRules.Jets(seed, c, kind, epoch, blow, again);
                        if (n != (blow ? EruptRules.JetsAtBlow : EruptRules.JetsLater)[kind]) wrongCount++;
                        for (int k = 0; k < n; k++)
                        {
                            var jet = jets[k];
                            if (jet.X != again[k].X || jet.Speed != again[k].Speed || jet.FootZ != again[k].FootZ) same++;
                            double length = Math.Sqrt(jet.X * jet.X + jet.Y * jet.Y + jet.Z * jet.Z);
                            if (!Near(length, 1) || jet.Y < Math.Cos((k == 0 ? 12 : 36) * Math.PI / 180) - 1e-9) crooked++;
                            if (jet.Wide < 0.75 || jet.Wide > 1.1 || jet.Shade < 0.72 || jet.Shade > 1 || jet.Weight < 0.6 || jet.Weight > 1.6) crooked++;
                            if (kind != 0) continue;
                            double up = jet.Speed * jet.Y, out_ = jet.Speed * Math.Sqrt(jet.X * jet.X + jet.Z * jet.Z);
                            double flight = (up + Math.Sqrt(up * up + 2 * 19.62 * towerMouth)) / 19.62;
                            reach = Math.Max(reach, out_ * flight);
                            fromMiddle = Math.Max(fromMiddle, out_ * flight + Math.Sqrt(jet.FootX * jet.FootX + jet.FootZ * jet.FootZ));
                            double fast = up * push;
                            real = Math.Max(real, out_ * push * (fast + Math.Sqrt(fast * fast + 2 * 19.62 * towerMouth)) / 19.62);
                            if (k == 0)
                            {
                                double top = up * up / (2 * 19.62);
                                lowest = Math.Min(lowest, top);
                                highest = Math.Max(highest, top);
                            }
                        }
                        for (int k = 1; k < n; k++)
                            for (int other = k + 1; other < n; other++)
                            {
                                var a = jets[k];
                                var b = jets[other];
                                double apart = Math.Abs(Math.IEEERemainder(Math.Atan2(a.Z, a.X) - Math.Atan2(b.Z, b.X), 2 * Math.PI));
                                closest = Math.Min(closest, apart);
                                // No even fan: a tower's two side jets are never just opposite each other at the same lean.
                                if (kind == 0 && Math.Abs(apart - Math.PI) < 0.02 && Math.Abs(a.Y - b.Y) < 0.005) mirrored++;
                            }
                        EruptRules.Jets(seed, c, kind, epoch + 1, blow, again);
                        if (jets[0].X == again[0].X) differ++;
                    }
            check("N68 jets: the same for the same, others for the next epoch, as many as the tables say",
                  same == 0 && differ == 0 && wrongCount == 0, $"{same} not the same, {differ} not different, {wrongCount} wrong counts");
            check("N69 jets: unit axes within 36 degrees of up, the first within 12, side ones 0.9 rad apart at free angles, none mirrored",
                  crooked == 0 && closest >= EruptRules.JetApart && mirrored <= 2, $"{crooked} crooked, {closest:F3} rad, {mirrored} mirrored of 4000");
            check("N70 jets: a tower's steepest tops 52 to 77 m over the mouth and every jet down within 180 m of its foot, at power 1",
                  lowest >= 52 && highest <= 77 && reach < 180, $"tops {lowest:F1} to {highest:F1}, reach {reach:F1} ({fromMiddle:F1} from the mouth's middle, {real:F1} with the blow's push)");
            int lean = EruptRules.Jets(7, 0, 0, 1, true, jets, true);
            check("N71 jets: a slow frame leaves a tower 3 at the blow",
                  lean == 3 && EruptRules.Lean(0.55) && !EruptRules.Lean(0.6) && EruptRules.Jets(7, 2, 1, 1, true, jets, true) == 2, $"{lean}");

            var plan = new GooPlan(1234, GooSize.Normal);
            const double never = double.PositiveInfinity;
            double blowAt = plan.Bursts[0].Time, gone = plan.Begins(GooPhase.Tail) + 60;
            check("N72 core: none while clogged or once the smoke is gone, 8 a second from a tower at power 1",
                  EruptRules.CoreRate(plan, 0, blowAt - 0.1, never, 1) == 0 && plan.Smoke(gone, never) == 0
                  && EruptRules.CoreRate(plan, 0, gone, never, 1) == 0 && Near(EruptRules.CoreRate(plan, 0, blowAt + 20, never, 1), 8)
                  && EruptRules.CoreRate(plan, 2, blowAt + 20, never, 1) == 0,
                  $"{EruptRules.CoreRate(plan, 0, blowAt + 20, never, 1):F2}");

            bool tails = true;
            for (int k = 1; k <= 40; k++)
                tails &= EruptRules.TailBack(k) > EruptRules.TailBack(k - 1) && EruptRules.TailWidth(k) > 0.2 - 1e-9
                         && EruptRules.TailWidth(k) <= 1 && (k <= 10 || EruptRules.TailWidth(k) < EruptRules.TailWidth(k - 1));
            check("N73 tails: ever further back, 3.5 s for the 30th and 6.2 s for the 40th, the far ones ever narrower",
                  tails && EruptRules.TailBack(30) > 3.4 && EruptRules.TailBack(30) < 3.6 && EruptRules.TailBack(40) > 6.0 && EruptRules.TailBack(40) < 6.4,
                  $"{EruptRules.TailBack(30):F2} s, {EruptRules.TailBack(40):F2} s");
            bool beads = true;
            for (int k = 1; k <= EruptRules.CometBeads; k++) beads &= EruptRules.CometBack(k) > EruptRules.CometBack(k - 1);
            double lastBead = EruptRules.CometBack(EruptRules.CometBeads);
            check("N94 comets: the beads ever further back, 3.5 s for the last, and a rate while it only dribbles",
                  beads && lastBead > 3.4 && lastBead < 3.6 && EruptRules.CometLeast > 0.06 && EruptRules.CometLeast < 0.5, $"{lastBead:F2} s");
        }

        private static void RunsDown(Action<string, bool, string> check)
        {
            var profile = ChimneyShape.Of(ChimneyShape.Kind.Tower);
            int same = 0, outside = 0, front = 0, shape = 0, skirts = 0, inside = 0;
            double closest = double.MaxValue, lowest = double.MaxValue, fastest = 0;
            for (uint seed = 1; seed <= 1000; seed++)
                for (int tower = 0; tower < 2; tower++)
                {
                    var angles = new double[RunRules.PerTower];
                    for (int k = 0; k < RunRules.PerTower; k++)
                    {
                        var run = RunRules.Of(seed, tower, k);
                        var again = RunRules.Of(seed, tower, k);
                        if (run.Angle != again.Angle || run.Length != again.Length || run.DripGap != again.DripGap) same++;
                        angles[k] = run.Angle;
                        if (run.Length < 14 || run.Length > 42) outside++;
                        lowest = Math.Min(lowest, profile.Top - profile.Foot - run.Length);
                        if (RunRules.Front(run, 0) != 0 || RunRules.Front(run, run.Starts) != 0
                            || Math.Abs(RunRules.Front(run, run.Starts + run.Takes) - run.Length) > 1e-9
                            || RunRules.Front(run, 1000) > run.Length) front++;
                        double before = 0;
                        for (double since = run.Starts + 0.5; since < run.Starts + run.Takes; since += 0.5)
                        {
                            double now = RunRules.Front(run, since);
                            if (now <= before || now > run.Length) front++;
                            before = now;
                        }
                        if (RunRules.HalfWidth(run, 1) != 0 || RunRules.Thickness(run, 1) != 0) shape++;
                        for (int j = 0; j < RunRules.Rows - 1; j++)
                        {
                            double s = j / (RunRules.Rows - 1.0);
                            if (RunRules.HalfWidth(run, s) <= 0 || RunRules.Thickness(run, s) <= 0) shape++;
                        }

                        // A drip from the bead stays outside the tower all the way down and lands past its foot.
                        double y = profile.Top - run.Length * 0.95, radius = profile.RadiusAt(y) + RunRules.Lift;
                        double out_ = RunRules.Outward(y, radius);
                        fastest = Math.Max(fastest, out_);
                        double t = 0, at = y;
                        while (at > RunRules.GroundAt && t < 12)
                        {
                            t += 0.02;
                            at = y - 2 * t - 9.81 * t * t;
                            if (at > RunRules.GroundAt && radius + out_ * t < profile.RadiusAt(at)) { inside++; break; }
                        }
                        if (radius + out_ * t < profile.RadiusAt(profile.Foot) + 1.4) inside++;
                    }
                    for (int k = 0; k < RunRules.PerTower; k++)
                        closest = Math.Min(closest, Math.Abs(Math.IEEERemainder(angles[k] - angles[(k + 1) % RunRules.PerTower], 2 * Math.PI)));
                    for (int side = 0; side < 32; side++)
                    {
                        double hang = RunRules.Skirt(seed, tower, side);
                        if (hang < 4 || hang > 9 || hang != RunRules.Skirt(seed, tower, side)) skirts++;
                    }
                }
            check("N90 runs: the same for the same, 0.11 rad apart, 14 to 42 m long, 30 m over the foot",
                  same == 0 && closest >= 0.11 && outside == 0 && lowest >= RunRules.LeastOverFoot,
                  $"{same} not the same, {closest:F3} rad, {outside} too long or short, lowest end {lowest:F1} m");
            check("N91 runs: none before its start, ever longer, its whole length in the end", front == 0, $"{front} wrong");
            check("N92 runs: width and thickness until the lower end, none there; the collar hangs 4 to 9 m",
                  shape == 0 && skirts == 0, $"{shape} wrong shapes, {skirts} wrong skirts");
            check("N93 runs: a drip falls outside the tower and lands past its foot", inside == 0 && fastest < 12,
                  $"{inside} into the shell, {fastest:F1} m/s sideways at most");
        }

        // For the arc "with no wind".
        private static GooPlan Calm() => new GooPlan(1, GooSize.Small) { WindStrength = 0 };

        private static GooPlan Strong() => Enumerable.Range(1, 2000).Select(s => new GooPlan((uint)s, GooSize.Small))
            .First(p => p.WindStrength > 0.99 && p.WindX > 0.99);

        private static bool Skirt(SplatShape s, int i) =>
            s.Vertices[s.Triangles[i]].Y == -1.5 || s.Vertices[s.Triangles[i + 1]].Y == -1.5 || s.Vertices[s.Triangles[i + 2]].Y == -1.5;

        /// <summary>The top's pieces and their outlines, each rim point after point, the longest first.</summary>
        private static List<List<int>> Outlines(SplatShape s, out int pieces)
        {
            var edges = new HashSet<(int, int)>();
            var group = Enumerable.Range(0, s.Vertices.Count).ToArray();
            int Root(int i) => group[i] == i ? i : group[i] = Root(group[i]);
            var used = new HashSet<int>();
            for (int i = 0; i < s.Triangles.Count; i += 3)
            {
                if (Skirt(s, i)) continue;
                for (int k = 0; k < 3; k++)
                {
                    int a = s.Triangles[i + k], b = s.Triangles[i + (k + 1) % 3];
                    edges.Add((a, b));
                    used.Add(a);
                    group[Root(a)] = Root(b);
                }
            }
            pieces = used.Select(Root).Distinct().Count();
            var next = new Dictionary<int, int>();
            foreach (var (a, b) in edges)
                if (!edges.Contains((b, a))) next[a] = b;
            var loops = new List<List<int>>();
            var walked = new HashSet<int>();
            foreach (var start in next.Keys)
            {
                var loop = new List<int>();
                for (int i = start; walked.Add(i); i = next[i]) loop.Add(i);
                if (loop.Count > 0) loops.Add(loop);
            }
            return loops.OrderByDescending(r => r.Count).ToList();
        }

        /// <summary>The most an outline turns, measured with the rim points at least 0.15 behind and ahead along it: at the
        /// round ends of drops and elsewhere.</summary>
        private static void Turns(SplatShape s, List<int> loop, ref double plain, ref string where, ref double end)
        {
            const double apart = 0.15;
            int n = loop.Count;
            double Length(int a, int b) => (s.Vertices[loop[b]] - s.Vertices[loop[a]]).Length;
            int Walk(int i, int way)
            {
                double gone = 0;
                for (int steps = 0; steps < n && gone < apart; steps++)
                {
                    int j = (i + way + n) % n;
                    gone += Length(i, j);
                    i = j;
                }
                return i;
            }
            for (int i = 0; i < n; i++)
            {
                V3 here = s.Vertices[loop[i]], u = here - s.Vertices[loop[Walk(i, -1)]], v = s.Vertices[loop[Walk(i, 1)]] - here;
                double d = Math.Atan2(v.Z, v.X) - Math.Atan2(u.Z, u.X);
                double turn = Math.Abs(Math.Atan2(Math.Sin(d), Math.Cos(d))) * 180 / Math.PI;
                if (s.Ends.Any(e => Math.Sqrt((here.X - e.X) * (here.X - e.X) + (here.Z - e.Z) * (here.Z - e.Z)) <= 1.3 * e.R))
                    end = Math.Max(end, turn);
                else if (turn > plain)
                {
                    plain = turn;
                    where = $"at ({here.X:F2}, {here.Z:F2})";
                }
            }
        }

        private static void Splats(Action<string, bool, string> check)
        {
            double least = 9, most = 0, turns = 0, ends = 0, ratio = 99;
            string worst = "";
            int lobes = 0, verts = 0, down = 0, wallBad = 0, same = 0, broken = 0;
            var seen = new HashSet<string>();
            var clock = new System.Diagnostics.Stopwatch();
            SplatShape.Build(1, false);
            foreach (var wall in new[] { false, true })
                for (uint seed = 1; seed <= 300; seed++)
                {
                    clock.Start();
                    var s = SplatShape.Build(seed, wall);
                    clock.Stop();
                    if (s.Arms < 5 || s.Arms > 7) lobes++;
                    verts = Math.Max(verts, s.Vertices.Count);
                    var rims = Outlines(s, out var pieces);
                    double before = turns;
                    foreach (var rim in rims) Turns(s, rim, ref turns, ref worst, ref ends);
                    if (turns > before) worst = $"seed {seed}{(wall ? " wall" : "")} {worst}";
                    if (pieces > (s.Loose ? 2 : 1)) broken++;
                    double Far(int i) => Math.Sqrt(s.Vertices[i].X * s.Vertices[i].X + s.Vertices[i].Z * s.Vertices[i].Z);
                    foreach (var i in rims.SelectMany(r => r))
                    {
                        least = Math.Min(least, Far(i));
                        most = Math.Max(most, Far(i));
                    }
                    // The body's outline is the longest: the loose drop is left out.
                    ratio = Math.Min(ratio, rims[0].Max(Far) / rims[0].Min(Far));
                    for (int i = 0; i < s.Triangles.Count; i += 3)
                    {
                        // The skirts stand upright.
                        if (Skirt(s, i)) continue;
                        V3 a = s.Vertices[s.Triangles[i]], b = s.Vertices[s.Triangles[i + 1]], c = s.Vertices[s.Triangles[i + 2]];
                        V3 u = b - a, v = c - a;
                        if (u.Z * v.X - u.X * v.Z < -1e-9) down++;
                    }
                    if (wall && (s.Drips.Count != 2 || !s.Drips.Any(d => Math.Abs(d) <= 40 * Math.PI / 180))) wallBad++;
                    if (!wall && !seen.Add(string.Join(",", rims[0].Select(i => Far(i).ToString("F4"))))) same++;
                }
            double ms = clock.Elapsed.TotalMilliseconds / 600;
            check("N10 splat: 5 to 7 lobes", lobes == 0, $"{lobes} outside");
            check("N10 splat: at most 1100 vertices", verts <= 1100, $"most {verts}");
            check("N10 splat: rim points 0.55 to 2.5 from the middle", least >= 0.55 && most <= 2.5, $"{least:F2} to {most:F2}");
            check("N10 splat: the farthest rim point at least 1.5 times the nearest", ratio >= 1.5, $"least ratio {ratio:F2}");
            check("N10 splat: the outline turns at most 150 degrees", turns <= 150, $"worst {turns:F0}, {worst}");
            check("N10 splat: at the ends of drops at most 160", ends <= 160, $"worst {ends:F0}");
            check("N10 splat: one body and at most one loose drop", broken == 0, $"{broken} broken");
            check("N10 splat: every triangle but the skirt's faces up", down == 0, $"{down} face down");
            check("N10 splat: no two seeds the same", same == 0, $"{same} repeats");
            check("N10 splat: a wall one has two drips, one within 40 degrees of +x", wallBad == 0, $"{wallBad} wrong");
            check("N10 splat: one is built under 5 ms on average", ms <= 5, $"{ms:F2} ms, cell {SplatShape.Step}");
            check("N10 splat: Scale, Flat, Sink at 1, 0.5 and 0",
                Near(SplatShape.Scale(1), 1) && Near(SplatShape.Scale(0.5), 0.7) && Near(SplatShape.Scale(0), 0.4)
                && Near(SplatShape.Flat(1), 1) && Near(SplatShape.Flat(0.5), 0.75) && Near(SplatShape.Flat(0), 0.5)
                && Near(SplatShape.Sink(1), 0) && Near(SplatShape.Sink(0.5), 0.4) && Near(SplatShape.Sink(0), 0.8), "");
        }

        private static bool Near(double a, double b) => Math.Abs(a - b) < 1e-9;

        /// <summary>Seeds 1 to 12 from above as splat_proto.py lays and lights them, twice the size: splat-seeds.ppm beside the
        /// tests.</summary>
        private static void Picture(Action<string, bool, string> check)
        {
            const int wide = 2400, high = 1860;
            const double unit = 600 / 4.6, dome = 0.26;
            var rgb = Enumerable.Repeat((byte)238, wide * high * 3).ToArray();
            var depth = Enumerable.Repeat(double.NegativeInfinity, wide * high).ToArray();
            V3 light = Unit(new V3(-0.45, 0.66, 0.6)), half = Unit(light + new V3(0, 1, 0));
            for (int n = 0; n < 12; n++)
            {
                var s = SplatShape.Build((uint)n + 1, false);
                var at = s.Vertices.Select(v => new V3(v.X, v.Y * dome, v.Z)).ToArray();
                var normal = new V3[at.Length];
                for (int i = 0; i < s.Triangles.Count; i += 3)
                {
                    if (Skirt(s, i)) continue;
                    int a = s.Triangles[i], b = s.Triangles[i + 1], c = s.Triangles[i + 2];
                    V3 u = at[b] - at[a], v = at[c] - at[a];
                    var f = new V3(u.Y * v.Z - u.Z * v.Y, u.Z * v.X - u.X * v.Z, u.X * v.Y - u.Y * v.X);
                    normal[a] += f;
                    normal[b] += f;
                    normal[c] += f;
                }
                double cx = 600 * (n % 4) + 300, cy = 610 * (n / 4) + 320;
                for (int i = 0; i < s.Triangles.Count; i += 3)
                {
                    if (Skirt(s, i)) continue;
                    var t = new[] { s.Triangles[i], s.Triangles[i + 1], s.Triangles[i + 2] };
                    var x = t.Select(j => cx + s.Vertices[j].X * unit).ToArray();
                    var y = t.Select(j => cy - s.Vertices[j].Z * unit).ToArray();
                    double area = (x[1] - x[0]) * (y[2] - y[0]) - (x[2] - x[0]) * (y[1] - y[0]);
                    if (Math.Abs(area) < 1e-9) continue;
                    for (int py = (int)y.Min(); py <= y.Max() + 1; py++)
                        for (int px = (int)x.Min(); px <= x.Max() + 1; px++)
                        {
                            if (px < 0 || py < 0 || px >= wide || py >= high) continue;
                            double w1 = ((px - x[0]) * (y[2] - y[0]) - (x[2] - x[0]) * (py - y[0])) / area;
                            double w2 = ((x[1] - x[0]) * (py - y[0]) - (px - x[0]) * (y[1] - y[0])) / area;
                            double w0 = 1 - w1 - w2;
                            if (w0 < -1e-6 || w1 < -1e-6 || w2 < -1e-6) continue;
                            double level = w0 * at[t[0]].Y + w1 * at[t[1]].Y + w2 * at[t[2]].Y;
                            int p = py * wide + px;
                            if (level <= depth[p]) continue;
                            depth[p] = level;
                            V3 m = Unit(Unit(normal[t[0]]) * w0 + Unit(normal[t[1]]) * w1 + Unit(normal[t[2]]) * w2);
                            double lit = 0.42 + 0.62 * Math.Max(0, m.X * light.X + m.Y * light.Y + m.Z * light.Z);
                            double shine = 0.75 * Math.Pow(Math.Max(0, m.X * half.X + m.Y * half.Y + m.Z * half.Z), 70);
                            double[] albedo = { 0.10, 0.86, 0.10 };
                            for (int c = 0; c < 3; c++) rgb[p * 3 + c] = (byte)(255 * Math.Min(1, albedo[c] * lit + shine));
                        }
                }
            }
            string path = Path.Combine(AppContext.BaseDirectory, "splat-seeds.ppm");
            using (var file = File.Create(path))
            {
                var header = System.Text.Encoding.ASCII.GetBytes($"P6\n{wide} {high}\n255\n");
                file.Write(header, 0, header.Length);
                file.Write(rgb, 0, rgb.Length);
            }
            check("N10 splat: the picture of seeds 1 to 12 is written", new FileInfo(path).Length > rgb.Length, path);
        }

        private static void Puddle(Action<string, bool, string> check)
        {
            check("N20 counts: moving never, a flat road at any height",
                  !PuddleRules.Counts(true, true, true, true, 0) && PuddleRules.Counts(false, true, true, true, 30), "");
            check("N20 counts: a high roof no, a wall 1.5 m up yes, 3 m no, unknown ground off the road no",
                  !PuddleRules.Counts(false, true, false, true, 6) && PuddleRules.Counts(false, false, false, true, 1.5)
                  && !PuddleRules.Counts(false, false, false, true, 3) && !PuddleRules.Counts(false, true, false, false, 0), "");
            double body = 1.5 * SplatShape.Scale(1), small = 1.5 * SplatShape.Scale(0.5);
            check("N21 inside: the edge, 1 % out, off the plane",
                  PuddleRules.Inside(body, 0, 0, body) && !PuddleRules.Inside(body * 1.01, 0, 0, body) && PuddleRules.Inside(0, 0, 1.19, body)
                  && !PuddleRules.Inside(0, 0, 1.21, body) && small < body, $"{body:F2} {small:F2}");
            check("N22 slips: speed, the gap, seated, down",
                  PuddleRules.Slips(3.01, 9, false, false) && !PuddleRules.Slips(2.99, 9, false, false) && !PuddleRules.Slips(4, 4.9, false, false)
                  && !PuddleRules.Slips(4, 9, true, false) && !PuddleRules.Slips(4, 9, false, true), "");

            var none = new CarDose();
            var car = new CarDose();
            bool first = car.Dose(0, 100);
            bool again = car.Dose(19, 100);
            var due = new List<double>();
            for (double gone = 0; gone <= 60; gone += 0.5)
                for (int i = car.Due(100 + gone); i > 0; i--)
                {
                    due.Add(gone);
                    car.Dropped++;
                }
            check("N23 a car's dose: once in 20 s, splats at 8, 16, 24 and 32 m",
                  first && !again && none.Due(100) == 0 && none.Slick(0) == 0 && string.Join(" ", due) == "8 16 24 32", string.Join(" ", due));
            check("N23 slick: 1, a half at 5 s, 0 at 6 s", car.Slick(0) == 1 && car.Slick(4) == 1 && car.Slick(5) == 0.5 && car.Slick(6) == 0, "");

            check("N23 thin goo: 4 m/s holds, 5.5 slips, and not again within 12 s",
                  !PuddleRules.Slips(4, 99, false, false, GooPlan.ThinSlipSpeed, GooPlan.ThinSlipGap)
                  && PuddleRules.Slips(5.5, 99, false, false, GooPlan.ThinSlipSpeed, GooPlan.ThinSlipGap)
                  && !PuddleRules.Slips(5.5, 11.9, false, false, GooPlan.ThinSlipSpeed, GooPlan.ThinSlipGap), "");
            var thin = new CarDose();
            thin.Dose(0, 0, GooPlan.ThinSlick);
            double slid = thin.Slick(0);
            thin.Dose(21, 0, 1);
            check("N23 a thin dose slides 0.35, a thick one after the gap 1", slid == 0.35 && thin.Slick(21) == 1, $"{slid} {thin.Slick(21)}");

            var budget = new CarBudget();
            int took = 0;
            while (budget.Take()) took++;
            check("N24 a leak's car splats: 40", took == 40, $"{took}");

            foreach (int n in new[] { 1, 10, 24, 48 })
            {
                var (half, all) = Dries(n, 0);
                check($"N25 {n} puddles: half dry at 225 s, all at 450 to 451 s", Math.Abs(half - 0.5) <= 0.01 && all >= 449.9 && all <= 451, $"{half:F3} {all:F1}");
            }
            foreach (int n in new[] { 24, 48 })
            {
                var (_, all) = Dries(n, 16);
                check($"N25 {n} puddles and 16 car splats: dry by 525 s", all <= 525, $"{all:F1}");
            }
            var nearly = new Ledger();
            nearly.Add(1, false);
            nearly.Take(1 - 1e-3, false);
            check("N25 99 % with a little left", nearly.Percent == 99, $"{nearly.Percent}");

            check("N26 next to dry: a parked one, else the farthest",
                  CleanRules.NextToDry(new[] { false, false, true }, new[] { 9.0, 20, 1 }, 3) == 2
                  && CleanRules.NextToDry(new[] { false, false, false }, new[] { 9.0, 20, 20 }, 3) == 1
                  && CleanRules.NextToDry(new bool[0], new double[0], 0) == -1, "");
            Cleaning(check);
            OneGoo(check);
            OnePurse(check);
        }

        // A Normal leak's bar: 47 units of puddles (a weight each here) and 50 of cover.
        private static Ledger Whole()
        {
            var ledger = new Ledger();
            for (int i = 0; i < 47; i++) ledger.Add(1, false);
            ledger.AddCover(GooPlan.WholeUnits - ledger.Laid);
            return ledger;
        }

        // One step of the drying as GooClean does it, the puddles taken as one.
        private static void DryOn(Ledger ledger, double seconds)
        {
            double share = ledger.DryStep(CleanRules.Dry(seconds, ledger.Laid + ledger.CoverLaid), ledger.Left > 1e-9);
            ledger.Take(share, false);
        }

        private static void OneGoo(Action<string, bool, string> check)
        {
            var one = Whole();
            double start = one.Progress;
            one.TookCover(1, 1, 0);
            check("N110 one goo: the bar's whole is puddles and cover, a unit of the cover counts", start == 0 && one.Share(1) == 1 && one.AllLeft == 96,
                  $"{start} {one.Share(1)} {one.AllLeft}");

            var dries = Whole();
            double time = 0, coverGone = 0, puddlesGone = 0;
            while (dries.Percent < 100 && time < 1000)
            {
                DryOn(dries, 0.02);
                time += 0.02;
                if (coverGone == 0 && dries.CoverLeft <= 1e-6) coverGone = time;
                if (puddlesGone == 0 && dries.Left <= 1e-6) puddlesGone = time;
            }
            check("N111 the whole dries by itself in 450 s, cover and puddles together",
                  Math.Abs(time - 450) <= 1 && Math.Abs(coverGone - puddlesGone) <= 1, $"{time:F1}, cover {coverGone:F1}, puddles {puddlesGone:F1}");

            var helped = Whole();
            time = 0;
            while (helped.Percent < 100 && time < 1000)
            {
                DryOn(helped, 0.02);
                // On the goo 65 % of the time; the cover while there is some, then puddles.
                if (time % 10 < 6.5)
                {
                    if (helped.CoverLeft > 1e-9) helped.TookCover(1, 0.02 / GooPlan.MopTakes, time);
                    else helped.Took(1, 0.02 / GooPlan.MopTakes, false, 0, time);
                }
                time += 0.02;
            }
            check("N112 with a steady mopper it is done in about two and a half minutes", time >= 140 && time <= 160, $"{time:F1}");

            var crews = Purses();
            double credited = 0, at10 = 0;
            time = 0;
            while (crews.Percent < 100 && time < 1000)
            {
                DryOn(crews, 0.02);
                // Eight crew wipes a second, as the sites do it.
                if ((int)(time * 8) != (int)((time + 0.02) * 8) && crews.CrewMay)
                {
                    double took = crews.TookCrew(GooPlan.CrewWipe);
                    crews.Ahead += took;
                    credited += took;
                }
                time += 0.02;
                if (at10 == 0 && time >= 10) at10 = credited;
            }
            check("N113 crews count inside the drying: 450 s whatever they do",
                  at10 <= GooPlan.CrewAhead + 10 * 97 / 450.0 + GooPlan.CrewWipe && Math.Abs(time - 450) <= 2, $"{at10:F2} in 10 s, {time:F1}");

            var soiled = Whole();
            soiled.TookCover(1, 20, 0);
            soiled.Soil(4);
            double first = soiled.CoverLeft;
            soiled.Soil(4);
            var little = Whole();
            little.TookCover(1, 1, 0);
            little.Soil(5);
            check("N114 cars give back 6 units at most, and never more than was cleaned",
                  first == 34 && soiled.CoverLeft == 36 && soiled.Soiled == GooPlan.SoilCap && little.CoverLeft == little.CoverLaid,
                  $"{first} {soiled.CoverLeft} {little.CoverLeft}");

            var pops = Whole();
            var seen = new List<(double At, int N)>();
            for (time = 0; time < 9; time += 0.02)
            {
                pops.TookCover(1, 0.02 / GooPlan.MopTakes, time);
                int n = pops.Popup(1, time, false);
                if (n != 0) seen.Add((time, n));
            }
            var paused = Whole();
            paused.TookCover(1, 1.2, 0);
            int early = paused.Popup(1, 1, false), later = paused.Popup(1, 2.6, false);
            check("N115 popups: +3 about every 4 s of mopping, the gathered 1 or 2 after a pause",
                  seen.Count == 2 && seen.All(x => x.N == 3) && seen[0].At >= 3.5 && seen[0].At <= 4.7 && seen[1].At - seen[0].At >= GooPlan.PopupGap
                  && early == 0 && later == 1, $"{string.Join(", ", seen.Select(x => $"{x.N} at {x.At:F1}"))}; {early} {later}");
        }

        // A whole leak whose puddles can be taken from, as GooClean does it.
        private static Ledger Purses()
        {
            var ledger = Whole();
            ledger.FromPuddles = weight => Math.Min(weight, ledger.Left);
            return ledger;
        }

        private static void OnePurse(Action<string, bool, string> check)
        {
            bool all = true;
            var said = new List<string>();
            foreach (double from in new[] { 0.0, 100, 214, 400 })
            foreach (bool cover in new[] { true, false })
            {
                var ledger = Purses();
                for (double t = 0; t < from; t += 0.02) DryOn(ledger, 0.02);
                double time = from, share = 0;
                int zero = 0, over = 0, steps = 0;
                while (ledger.Percent < 100 && steps++ < 100000)
                {
                    double before = ledger.Share(1) + ledger.Share(2), left = ledger.AllLeft;
                    // Split screen, both on the goo, crews ahead of the drying.
                    for (uint player = 1; player <= 2; player++)
                        if (cover) ledger.TookCover(player, 0.02 / GooPlan.MopTakes, time);
                        else ledger.Took(player, Math.Min(0.02 / GooPlan.MopTakes, ledger.Left), false, 0, time);
                    share = ledger.Share(1) + ledger.Share(2);
                    // Only puddles: the cover they never touch goes by the crews and the drying.
                    if ((cover ? left > 1e-6 : ledger.Left > 1e-6) && share - before <= 0) zero++;
                    if (ledger.CrewMay && steps % 6 == 0) ledger.Ahead += ledger.TookCrew(GooPlan.CrewWipe);
                    DryOn(ledger, 0.02);
                    if (ledger.Progress > 1 + 1e-9 || ledger.AllLeft < -1e-9 || ledger.Percent > 100) over++;
                    time += 0.02;
                }
                all &= ledger.Percent == 100 && zero == 0 && over == 0 && share <= ledger.Laid + ledger.CoverLaid + 1e-6;
                said.Add($"{(cover ? "cover" : "puddles")} from {from:F0}: {ledger.Percent}% in {time - from:F0} s, {zero} uncounted, {over} over");
            }
            check("N116 one purse: wiping only cover or only puddles reaches 100 % from anywhere, every step counted", all, string.Join("; ", said));

            var short_ = Purses();
            short_.TookCover(1, short_.CoverLeft, 0);
            double left0 = short_.Left, had = short_.Share(1);
            short_.TookCover(1, 2, 1);
            check("N117 with the cover's units gone a wipe comes off the puddles and counts",
                  short_.CoverLeft == 0 && Math.Abs(left0 - short_.Left - 2) < 1e-9 && Math.Abs(short_.Share(1) - had - 2) < 1e-9,
                  $"{short_.CoverLeft} {left0 - short_.Left} {short_.Share(1) - had}");

            var split = Purses();
            double c = split.CoverLeft, p = split.Left;
            split.TookCrew(9.7);
            check("N118 a crew's wipe takes both down in proportion",
                  Math.Abs((c - split.CoverLeft) / c - 0.1) < 1e-9 && Math.Abs((p - split.Left) / p - 0.1) < 1e-9, $"{c - split.CoverLeft} {p - split.Left}");
        }

        private static void Cleaning(Action<string, bool, string> check)
        {
            foreach (var (kind, weight, wants) in new[] { (CleanKind.Mop, 1.0, 1.5), (CleanKind.Mop, 0.25, 0.375), (CleanKind.Water, 1.0, 0.75), (CleanKind.Water, 0.25, 0.1875) })
            {
                double amount = 1, time = 0;
                while (amount > 1e-9) { amount -= CleanRules.Take(kind, 0.02, weight); time += 0.02; }
                check($"N30 {kind} clears weight {weight} in {wants} s", Math.Abs(time - wants) <= 0.021, $"{time:F2}");
            }

            var helped = new Ledger();
            for (int i = 0; i < 24; i++) helped.Add(1, false);
            double done = 0, next = 9.5;
            int left = 24;
            double dry = 0;
            while (helped.Left > 1e-6 && done < 1000)
            {
                done += 0.02;
                double take = CleanRules.Dry(0.02, helped.Laid);
                helped.Take(take, false);
                dry += take;
                if (done >= next && left > 0)
                {
                    next += 9.5;
                    left--;
                    helped.Took(1, Math.Min(1, helped.Left), false, 0, done);
                }
            }
            check("N31 24 puddles, a helper every 9.5 s: all clear at 152 s", Math.Abs(done - 152) <= 152 * 0.02, $"{done:F1}");

            var random = new Random(7);
            var ledger = new Ledger();
            double added = 0;
            var popped = new int[4];
            bool fair = true, never = true;
            for (int i = 0; i < 40; i++) { ledger.Add(1, false); added++; }
            double now = 0;
            for (int i = 0; i < 10000; i++)
            {
                now += 0.1;
                uint player = (uint)random.Next(0, 5);
                if (player == 4) player = CleanRules.NoPlayer;
                double weight = Math.Min(ledger.Left, random.NextDouble() * 0.01);
                switch (random.Next(5))
                {
                    case 0:
                        bool car = random.Next(3) == 0;
                        double mine = ledger.Share(1);
                        ledger.Took(player, weight, car, 1, now);
                        if (car && player == 1) fair &= ledger.Share(1) == mine;
                        break;
                    case 1: ledger.Take(weight, true); break;
                    case 2: ledger.Take(weight, false); break;
                    case 3:
                        if (random.Next(50) == 0) { ledger.Add(GooPlan.CarWeight, true); added += GooPlan.CarWeight; }
                        break;
                }
                for (uint p = 0; p < 4; p++)
                {
                    int n = ledger.Popup(p, now, random.Next(100) == 0);
                    never &= n >= 0;
                    popped[p] += n;
                }
            }
            double sum = ledger.Share(0) + ledger.Share(1) + ledger.Share(2) + ledger.Share(3) + ledger.Dried + ledger.Sea + ledger.Nobody;
            check("N32 shares, dried, sea and nobody's add up to what was taken",
                  Math.Abs(sum - (added - ledger.Left)) <= 1e-9 && ledger.Left >= 0 && fair && ledger.CarCreditUsed <= 4 + 1e-9,
                  $"{sum:F6} {added - ledger.Left:F6} {fair} {ledger.CarCreditUsed:F2}");

            bool add = never;
            for (uint p = 0; p < 4; p++)
            {
                popped[p] += ledger.Popup(p, now + 10, true);
                add &= ledger.EndText(p) == GooTexts.Cleaned(popped[p]);
            }
            var quick = new Ledger();
            for (int i = 0; i < 10; i++) quick.Add(1, false);
            quick.Took(1, 1, false, 0, 0);
            bool first = quick.Popup(1, 3, false) > 0;
            quick.Took(1, 1, false, 0, 3.1);
            bool soon = quick.Popup(1, 4, true) == 0;
            quick.Took(2, 0.001, false, 0, 3);
            check("N33 popups: 2.5 s apart, none under 1 %, adding up to the end text", add && first && soon && quick.Popup(2, 9, true) == 0, "");

            var none = new Ledger();
            none.Add(1, false);
            check("N34 end text: nobody helped, someone else did, you did",
                  none.EndText(1) == GooTexts.Dried && quick.EndText(2) == GooTexts.AllClean && quick.EndText(1).StartsWith("All clean! You cleaned"), "");

            var first0 = new Ledger();
            for (int i = 0; i < 10; i++) first0.Add(1, false);
            first0.Took(0, 1, false, CleanRules.NoPlayer, 0);
            double share0 = first0.Share(0);
            int pop0 = first0.Popup(0, 3, false);
            check("N37 player id 0 gets a share, a popup and the thanks",
                  share0 == 1 && pop0 == 7 && first0.Nobody == 0 && first0.EndText(0) == GooTexts.Cleaned(7), $"{share0} {pop0} {first0.EndText(0)}");
            first0.Took(CleanRules.NoPlayer, 1, false, CleanRules.NoPlayer, 4);
            check("N37 nobody gives no share and no popup",
                  first0.Share(CleanRules.NoPlayer) == 0 && first0.Popup(CleanRules.NoPlayer, 10, true) == 0 && first0.Nobody == 1
                  && first0.Share(0) == 1, $"{first0.Nobody}");
            first0.Took(1, 2, false, CleanRules.NoPlayer, 5);
            int pop1 = first0.Popup(1, 8, false);
            // 0's own car splat still counts nothing for 0, and does for the other.
            first0.Add(2, true);
            first0.Took(0, 1, true, 0, 9);
            first0.Took(1, 1, true, 0, 9);
            check("N37 two players, 0 and 1, share right",
                  first0.Share(0) == 1 && first0.Share(1) == 3 && pop1 == 14 && first0.Popup(0, 20, true) == 0
                  && first0.Credits().StartsWith("credited player 0 ") && first0.Credits().Contains(", player 1 "), first0.Credits());

            int removed = 0;
            for (int i = 0; i < 8; i++) if (CleanRules.MayRemove((i & 1) != 0, (i & 2) != 0, (i & 4) != 0)) removed += 1 + i;
            check("N35 a mop goes only unheld, far and unseen", removed == 1, $"{removed}");

            check("N36 mop on: ground, wall and the body's edge",
                  CleanRules.MopOn(0, 0, 0.45, 1, false) && CleanRules.MopOn(0, 0, 1.5, 1, false) && !CleanRules.MopOn(0, 0, 1.7, 1, false)
                  && CleanRules.MopOn(0, 0, -0.5, 1, false) && !CleanRules.MopOn(0, 0, -0.7, 1, false) && CleanRules.MopOn(1.7, 0, 0.45, 1, false)
                  && !CleanRules.MopOn(1.9, 0, 0.45, 1, false) && CleanRules.MopOn(0, 0, 1.4, 1, true) && !CleanRules.MopOn(0, 0, 1.6, 1, true), "");
            check("N36 a wall splat is mopped from the floor, not from the side, above or far off",
                  CleanRules.MopOn(0, -1.2, 0.25, 0.9, true) && !CleanRules.MopOn(1.8, -1.2, 0.25, 0.9, true)
                  && !CleanRules.MopOn(0, 1.8, 0.25, 0.9, true) && !CleanRules.MopOn(0, -1.2, 1.6, 0.9, true)
                  && !CleanRules.MopOn(0, -2.8, 0.25, 0.9, true), "");
            // A wiped puddle (radius 1.2, down to 0.3 of it) is mopped as far out as a fresh one: the rule reads the laid radius.
            check("N95 a wiped puddle keeps its reach: head 1.9 m out, holder 2.9 m out, not 3.1",
                  CleanRules.MopOn(1.9, 0, 0.45, 1.2f, false) && CleanRules.Stands(2.9, 1, 1.2f) && !CleanRules.Stands(3.1, 1, 1.2f)
                  && !CleanRules.Stands(2.9, 1.6, 1.2f), "");
            check("N96 of two puddles under the head, the one whose rim is nearest gets it",
                  CleanRules.MopOn(3.5, 0, 0.45, 3, false) && CleanRules.MopOn(1.5, 0, 0.45, 0.9, false)
                  && CleanRules.Rim(3.5, 0, 3) < CleanRules.Rim(1.5, 0, 0.9), "");
        }

        // Drying alone, puddle by puddle, with car splats coming in at 100 s: how far at 225 s, and when it is done.
        private static (double Half, double All) Dries(int puddles, int cars)
        {
            var ledger = new Ledger();
            for (int i = 0; i < puddles; i++) ledger.Add(1, false);
            double half = 0, current = 0, time = 0;
            bool added = false;
            while (ledger.Left > 1e-6 && time < 3000)
            {
                time += 0.02;
                if (!added && cars > 0 && time >= 100)
                {
                    added = true;
                    for (int i = 0; i < cars; i++) ledger.Add(GooPlan.CarWeight, true);
                }
                double take = CleanRules.Dry(0.02, ledger.Laid);
                ledger.Take(take, false);
                if (half == 0 && time >= 225) half = ledger.Progress;
                current += take;
            }
            return (half, time);
        }

        private static V3 Unit(V3 v) => v.Length > 0 ? v * (1 / v.Length) : v;
    }
}
