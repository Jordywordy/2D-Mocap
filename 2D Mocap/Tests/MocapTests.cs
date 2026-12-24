using System;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using UnityEngine;

namespace Mocap2D
{
    public class MocapTests
    {
        static Body Usual => Body.From(Template.Parts(), 1.8f);

        /// <summary>A small walking body as a BVH file, with names from two different programs.</summary>
        static string Bvh(bool mixamo)
        {
            string[] n = mixamo
                ? new[] { "mixamorig:Hips", "mixamorig:Spine", "mixamorig:Neck", "mixamorig:Head", "mixamorig:LeftShoulder", "mixamorig:LeftArm", "mixamorig:LeftForeArm", "mixamorig:LeftHand", "mixamorig:LeftUpLeg", "mixamorig:LeftLeg", "mixamorig:LeftFoot", "mixamorig:LeftToeBase" }
                : new[] { "Hips", "Chest", "Neck", "Head", "LeftCollar", "LeftShoulder", "LeftElbow", "LeftWrist", "LeftHip", "LeftKnee", "LeftAnkle", "LeftToe" };
            var s = new StringBuilder("HIERARCHY\nROOT " + n[0] + "\n{\nOFFSET 0 0 0\nCHANNELS 6 Xposition Yposition Zposition Zrotation Yrotation Xrotation\n");
            int joints = 1;
            void Open(string name, string offset) { s.Append($"JOINT {name}\n{{\nOFFSET {offset}\nCHANNELS 3 Zrotation Yrotation Xrotation\n"); joints++; }
            void End(string offset, int close) { s.Append($"End Site\n{{\nOFFSET {offset}\n}}\n"); for (int i = 0; i < close; i++) s.Append("}\n"); }
            Open(n[1], "0 20 0");
            Open(n[2], "0 30 0"); Open(n[3], "0 10 0"); End("0 20 0", 2);
            for (int side = 1; side >= -1; side -= 2)
            {
                string N(int i) => side > 0 ? n[i] : n[i].Replace("Left", "Right");
                Open(N(4), $"{3 * side} 25 0"); Open(N(5), $"{12 * side} 0 0"); Open(N(6), "0 -28 0"); Open(N(7), "0 -25 0"); End("0 -8 0", 4);
            }
            s.Append("}\n");
            for (int side = 1; side >= -1; side -= 2)
            {
                string N(int i) => side > 0 ? n[i] : n[i].Replace("Left", "Right");
                Open(N(8), $"{9 * side} 0 0"); Open(N(9), "0 -45 0"); Open(N(10), "0 -43 0"); Open(N(11), "0 -6 13"); End("0 0 5", 4);
            }
            s.Append("}\nMOTION\nFrames: 2\nFrame Time: 0.0333333\n");
            for (int f = 0; f < 2; f++) { s.Append($"0 95 {f * 5}"); for (int i = 0; i < joints * 3; i++) s.Append(" 0"); s.Append('\n'); }
            return s.ToString();
        }

        [Test]
        public void ABvhFileIsRead()
        {
            foreach (bool mixamo in new[] { true, false })
            {
                var file = BvhFile.Read(Bvh(mixamo));
                Assert.AreEqual(2, file.Frames);
                var map = JointFinder.Find(file.names, file.parents);
                Assert.IsTrue(JointFinder.Enough(map), string.Join(" ", JointFinder.Problems(map)));
                Assert.IsEmpty(JointFinder.Problems(map));
                // The arm starts at the shoulder, not at the collarbone, whatever the file calls them.
                StringAssert.EndsWith(mixamo ? "LeftArm" : "LeftShoulder", file.names[map[(int)Joint.LeftArm]]);
                var all = new Vector3[file.names.Count];
                file.Positions(0, all);
                Assert.AreEqual(7f, all[map[(int)Joint.LeftFoot]].y, 0.01f);
            }
        }

        [Test]
        public void RightIsTheNearSide()
        {
            var file = BvhFile.Read(Bvh(true));
            var r = Recording.From(file, JointFinder.Find(file.names, file.parents), "walk");
            var s = Flattener.LookFromTheSide(r, 0, 1, true, 0f);
            Assert.Greater(s.depth[(int)Joint.RightHand], 0f);
            Assert.Less(s.depth[(int)Joint.LeftHand], 0f);
            Assert.Greater(s[0, Joint.RightToes].x, s[0, Joint.RightFoot].x, "The toes point to the right");
            Assert.Greater(s.travel[1], 0f, "Walking goes to the right");
        }

        [Test]
        public void BrokenFilesSayWhatIsWrong()
        {
            Assert.Throws<FormatException>(() => BvhFile.Read("something else"));
            Assert.Throws<FormatException>(() => BvhFile.Read("HIERARCHY\nROOT Hips\n{\nOFFSET 0 0 0\n"));
            Assert.Throws<FormatException>(() => BvhFile.Read(""));
        }

        [Test]
        public void TheMoveIsGuessed()
        {
            var kinds = new[] { MoveKind.Walk, MoveKind.Run, MoveKind.Idle, MoveKind.Attack, MoveKind.Jump };
            for (int i = 0; i < kinds.Length; i++)
            {
                var r = Samples.Make(i);
                r.name = "take 01"; // the name gives nothing away
                Assert.AreEqual(kinds[i], Flattener.Guess(r), Samples.Names[i]);
            }
        }

        [Test]
        public void ALoopIsFound()
        {
            Assert.IsTrue(Flattener.FindLoop(Samples.Make(0), 0, 180, out int a, out int b, out _, MoveKind.Walk));
            Assert.AreEqual(63, b - a, 1); // one round of the walk is 1.05 seconds
        }

        /// <summary>The animation as Unity plays it: only the kept keys, with straight lines between them.</summary>
        static FlatMotion AsSaved(FlatMotion m)
        {
            float[] Line(Func<int, float> value, float exact, bool turns)
            {
                var v = new List<float>();
                for (int f = 0; f < m.frames; f++) v.Add(value(f));
                if (m.loop) v.Add(turns ? Angles.Near(v[0], v[v.Count - 1]) : v[0]);
                var keep = Thinner.Keep(v, exact);
                var o = new float[v.Count];
                for (int n = 1; n < keep.Count; n++) for (int i = keep[n - 1]; i <= keep[n]; i++) o[i] = v[keep[n - 1]] + (v[keep[n]] - v[keep[n - 1]]) * (i - keep[n - 1]) / (keep[n] - keep[n - 1]);
                return o;
            }
            var s = new FlatMotion { fps = m.fps, frames = m.frames, loop = m.loop, groundSpeed = m.groundSpeed, planted = m.planted, hips = new Vector2[m.frames], turned = new float[m.turned.Length] };
            float[] x = Line(f => m.hips[f].x, 0.001f, false), y = Line(f => m.hips[f].y, 0.001f, false);
            for (int f = 0; f < m.frames; f++) s.hips[f] = new Vector2(x[f], y[f]);
            for (int p = 0; p < Parts.Count; p++)
            {
                var local = Line(f => m.Local(f, p), 0.15f, true);
                for (int f = 0; f < m.frames; f++) s.turned[f * Parts.Count + p] = local[f] + (Parts.Parent(p) < 0 ? 0f : s.Turned(f, Parts.Parent(p)));
            }
            return s;
        }

        [Test]
        public void PlantedFeetDontSlideOrSink()
        {
            var body = Usual;
            var a = new Vector2[Parts.Count];
            var b = new Vector2[Parts.Count];
            for (int i = 0; i < Samples.Names.Length; i++)
            {
                var r = Samples.Make(i);
                foreach (float speed in new[] { 0.7f, 1f, 1.6f })
                {
                    var set = Flattener.Suggest(r);
                    set.speed = speed;
                    var m = AsSaved(Flattener.Flatten(r, set, body));
                    int planted = 0;
                    for (int f = 0; f < m.frames - 1; f++)
                    {
                        m.Joints(body, f, a);
                        m.Joints(body, f + 1, b);
                        for (int side = 0; side < 2; side++)
                        {
                            int foot = side == 0 ? (int)Part.NearFoot : (int)Part.FarFoot;
                            var p = a[foot] + Angles.Turn(body.ball[side], m.Turned(f, foot));
                            Assert.Greater(p.y, -0.015f, $"{r.name}: under the ground at frame {f}");
                            if (!m.planted[f * 2 + side] || !m.planted[(f + 1) * 2 + side]) continue;
                            planted++;
                            var q = b[foot] + Angles.Turn(body.ball[side], m.Turned(f + 1, foot));
                            Assert.AreEqual(-m.groundSpeed / m.fps, q.x - p.x, 0.02f, $"{r.name}: slides at frame {f}, speed {speed}");
                        }
                    }
                    Assert.Greater(planted, 5, r.name);
                }
            }
        }

        [Test]
        public void ALoopHasNoJump()
        {
            for (int i = 0; i < 3; i++)
            {
                var r = Samples.Make(i);
                var m = Flattener.Flatten(r, Flattener.Suggest(r), Usual);
                Assert.IsTrue(m.loop);
                float most = 0f, seam = 0f;
                for (int p = 0; p < Parts.Count; p++)
                    for (int f = 0; f < m.frames; f++)
                    {
                        float step = Math.Abs(Angles.Near(m.Turned((f + 1) % m.frames, p) - m.Turned(f, p), 0f));
                        if (f == m.frames - 1) seam = Math.Max(seam, step); else most = Math.Max(most, step);
                    }
                Assert.LessOrEqual(seam, most * 1.2f + 0.5f, r.name);
            }
        }

        [Test]
        public void SpeedChangesTheWalkingSpeedToo()
        {
            var r = Samples.Make(0);
            var set = Flattener.Suggest(r);
            float once = Flattener.Flatten(r, set, Usual).groundSpeed;
            set.speed = 2f;
            var twice = Flattener.Flatten(r, set, Usual);
            Assert.AreEqual(once * 2f, twice.groundSpeed, 0.01f);
        }

        [Test]
        public void TheKneeBendsForward()
        {
            Flattener.Reach(new Vector2(0f, -0.8f), 0.5f, 0.5f, out float upper, out float lower);
            Assert.Greater(Angles.Turn(new Vector2(0.5f, 0f), upper).x, 0.1f);
            var end = Angles.Turn(new Vector2(0.5f, 0f), upper) + Angles.Turn(new Vector2(0.5f, 0f), lower);
            Assert.AreEqual(0f, end.x, 0.001f);
            Assert.AreEqual(-0.8f, end.y, 0.001f);
        }

        /// <summary>A painted template: a filled block around every joint of the near side, the body and the head.</summary>
        static Color32[] Painted(int size, bool far)
        {
            var pixels = new Color32[size * size];
            float k = size / (float)Template.Size;
            foreach (var p in Template.Parts())
            {
                if (!far && (p.part >= Part.FarUpperArm && p.part <= Part.FarHand || p.part >= Part.FarUpperLeg)) continue;
                for (int y = (int)((p.area.yMin + 20f) * k); y < (p.area.yMax - 20f) * k; y++) for (int x = (int)((p.area.xMin + 20f) * k); x < (p.area.xMax - 20f) * k; x++) pixels[y * size + x] = new Color32(90, 80, 70, 255);
            }
            return pixels;
        }

        [Test]
        public void AGoodDrawingHasNoRemarks() => Assert.IsEmpty(Paper.Check(Painted(1024, true), 1024, 1024, Template.Parts()));

        [Test]
        public void TheFarSideMayBeLeftOut()
        {
            var parts = Template.Parts();
            Paper.Check(Painted(1024, false), 1024, 1024, parts);
            Assert.IsTrue(parts[(int)Part.FarFoot].borrowed);
            Assert.AreEqual(parts[(int)Part.NearFoot].area, parts[(int)Part.FarFoot].area);
            // The same measurements, so the same movement.
            Body whole = Usual, half = Body.From(parts, 1.8f);
            for (int i = 0; i < Parts.Count; i++) Assert.AreEqual(whole.length[i], half.length[i], 0.001f, Parts.Name(i));
            for (int i = 0; i < Parts.Count; i++) Assert.AreEqual(whole.onParent[i].x, half.onParent[i].x, 0.001f, Parts.Name(i));
            // Painted later after all: it's used, in its own colours.
            Paper.Check(Painted(1024, true), 1024, 1024, parts);
            Assert.IsFalse(parts[(int)Part.FarFoot].borrowed);
            Assert.AreEqual(Color.white, parts[(int)Part.FarFoot].tint);
        }

        [Test]
        public void ASketchLosesItsPaper()
        {
            const int size = 512;
            var p = new Color32[size * size];
            for (int i = 0; i < p.Length; i++) p[i] = new Color32(214, 208, 190, 255);
            for (int y = 100; y < 300; y++) for (int x = 100; x < 300; x++) if (y < 106 || y > 293 || x < 106 || x > 293) p[y * size + x] = new Color32(60, 58, 60, 255);
            Paper.Clear(p, size, 0.72f);
            Assert.AreEqual(0, p[20 * size + 20].a, "Paper outside");
            Assert.AreEqual(255, p[200 * size + 200].a, "Inside the lines");
            Assert.AreEqual(255, p[103 * size + 200].a, "The line");
        }

        [Test]
        public void APhotoIsPulledStraight()
        {
            // A dot at one cross of a tilted sheet has to land on that cross.
            const int w = 300, h = 260, size = 256;
            var corners = new[] { new Vector2(40f, 30f), new Vector2(270f, 45f), new Vector2(250f, 230f), new Vector2(55f, 215f) };
            var p = new Color32[w * h];
            for (int y = 226; y < 235; y++) for (int x = 246; x < 255; x++) p[y * w + x] = new Color32(255, 255, 255, 255);
            var o = Paper.Straighten(p, w, h, corners, size);
            int cx = (int)(Paper.Crosses[2].x / Template.Size * size), cy = (int)(Paper.Crosses[2].y / Template.Size * size);
            Assert.Greater(o[cy * size + cx].r, 200);
            Assert.AreEqual(0, o[(size / 2) * size + size / 2].r);
        }

        [Test]
        public void CurvesKeepOnlyTheKeysTheyNeed()
        {
            var line = new List<float>();
            for (int i = 0; i < 50; i++) line.Add(i * 2f);
            Assert.AreEqual(2, Thinner.Keep(line, 0.1f).Count);
            line[25] += 5f;
            Assert.Contains(25, Thinner.Keep(line, 0.1f));
        }

        // ---------------------------------------------------------------- 1.1

        static FlatMotion Slash(Action<MotionSettings> change = null)
        {
            var r = Samples.Make(3);
            var set = Flattener.Suggest(r);
            change?.Invoke(set);
            return Flattener.Flatten(r, set, Usual);
        }

        [Test]
        public void AnAttackKeepsTheTimingYouGiveIt()
        {
            foreach (float snappy in new[] { 0f, 0.5f, 1f })
            {
                var m = Slash(s => { s.timing = true; s.windup = 0.5f; s.strike = 0.05f; s.recovery = 0.4f; s.snappy = snappy; });
                Assert.AreEqual(0.95f, (m.frames - 1) / m.fps, 0.01f);
                Assert.AreEqual(0.5f, m.hitFrom, 0.001f);
                Assert.AreEqual(0.55f, m.hitTo, 0.001f);
            }
        }

        [Test]
        public void TheHitIsWhereTheBladeIsFastest()
        {
            var m = Slash();
            Assert.Greater(m.hitFrom, 0.4f);
            Assert.Less(m.hitTo, 0.7f);
        }

        [Test]
        public void SnappierKeepsTheLengthAndThePoses()
        {
            FlatMotion plain = Slash(), snappy = Slash(s => s.snappy = 1f);
            Assert.AreEqual(plain.frames, snappy.frames);
            for (int p = 0; p < Parts.Count; p++)
            {
                Assert.AreEqual(plain.Turned(0, p), snappy.Turned(0, p), 0.01f);
                Assert.AreEqual(plain.Turned(plain.frames - 1, p), snappy.Turned(plain.frames - 1, p), 0.01f);
            }
            for (int f = 1; f < snappy.frames; f++) Assert.GreaterOrEqual(snappy.source[f], snappy.source[f - 1], "Time never runs backwards");
        }

        [Test]
        public void WalkingIsNeverMadeUneven()
        {
            var r = Samples.Make(0);
            var set = Flattener.Suggest(r);
            var plain = Flattener.Flatten(r, set, Usual);
            set.snappy = 1f;
            var snappy = Flattener.Flatten(r, set, Usual);
            Assert.AreEqual(plain.source, snappy.source);
            Assert.AreEqual(2, plain.steps.Count, "One round of a walk has two footsteps");
        }

        [Test]
        public void ASavedPoseIsReachedExactlyAndFadesAway()
        {
            var body = Usual;
            var r = Samples.Make(0);
            var set = Flattener.Suggest(r);
            var plain = Flattener.Flatten(r, set, body);
            for (int which = 0; which < ReadyPoses.Names.Length; which++)
            {
                ReadyPoses.Get(which, body, out var points, out float hips);
                int f = plain.frames / 2;
                var fix = new PoseFix { at = (float)Math.Round(plain.source[f]), reach = 0.2f };
                f = plain.FrameOf(fix.at);
                SavedPose.PutInto(points, hips, fix, plain, body, f);
                set.fixes = new List<PoseFix> { fix };
                var m = Flattener.Flatten(r, set, body);
                for (int p = 0; p < Parts.Count; p++)
                {
                    Assert.AreEqual(0f, Angles.Near(m.Turned(f, p) + body.drawn[p] - points[p], 0f), 4f, $"{ReadyPoses.Names[which]}: {Parts.Name(p)}");
                    Assert.AreEqual(plain.Turned(0, p), m.Turned(0, p), 0.01f, "Far away nothing changes");
                }
            }
        }

        [Test]
        public void TurningAPartAloneLeavesTheRestWhereItPoints()
        {
            var body = Usual;
            var r = Samples.Make(2);
            var set = Flattener.Suggest(r);
            var plain = Flattener.Flatten(r, set, body);
            var fix = new PoseFix { always = true };
            fix.Turn((int)Part.NearUpperArm, 30f, true);
            set.fixes.Add(fix);
            var m = Flattener.Flatten(r, set, body);
            Assert.AreEqual(plain.Turned(5, (int)Part.NearUpperArm) + 30f, m.Turned(5, (int)Part.NearUpperArm), 0.01f);
            Assert.AreEqual(plain.Turned(5, (int)Part.NearLowerArm), m.Turned(5, (int)Part.NearLowerArm), 0.01f);
            Assert.AreEqual(plain.Turned(5, (int)Part.NearHand), m.Turned(5, (int)Part.NearHand), 0.01f);
        }

        static readonly Joint[] s_Ends = { Joint.Hips, Joint.LeftHand, Joint.RightHand, Joint.LeftFoot, Joint.RightFoot };

        static float Fastest(Recording r)
        {
            float most = 0f;
            for (int f = 1; f < r.frames; f++) foreach (var joint in s_Ends) most = Mathf.Max(most, (r[f, joint] - r[f - 1, joint]).magnitude);
            return most;
        }

        [Test]
        public void JoinedMovementsFlowIntoEachOther()
        {
            // Every pair of samples, and one from a file that measures the other way round.
            var all = new List<Recording>();
            for (int i = 0; i < Samples.Names.Length; i++) all.Add(Samples.Make(i));
            var turned = Samples.Make(0);
            turned.mirrored = true;
            for (int i = 0; i < turned.at.Length; i++) turned.at[i].z = -turned.at[i].z;
            for (int i = 0; i < turned.rest.Length; i++) turned.rest[i].z = -turned.rest[i].z;
            all.Add(turned);
            foreach (var a in all)
                foreach (var b in all)
                {
                    MotionSettings sa = Flattener.Suggest(a), sb = Flattener.Suggest(b);
                    var j = Joiner.Join(a, sa.from, sa.to, b, sb.from, sb.to, 0.2f, "both");
                    float fast = Mathf.Max(Fastest(a), Fastest(b)) * 1.3f + 0.05f; // hardly faster than the movements themselves
                    for (int f = 1; f < j.frames; f++)
                        foreach (var joint in s_Ends)
                            Assert.Less((j[f, joint] - j[f - 1, joint]).magnitude, fast, $"{a.name} > {b.name}: {joint} jumps at frame {f} of {j.frames}");
                    var s = Flattener.LookFromTheSide(j, 0, j.frames - 1, false, 0f);
                    Assert.Greater(s.travel[j.frames - 1], -0.1f, $"{a.name} > {b.name} goes on in the same direction");
                    Assert.Greater(s.depth[(j.frames - 1) * Recording.Joints + (int)Joint.RightHand], 0f, $"{a.name} > {b.name}: right stays the near side");
                }
        }

        [Test]
        public void AJumpStretchesAndALandingSquashes()
        {
            var r = Samples.Make(4);
            var set = Flattener.Suggest(r);
            set.stretch = 1f;
            var m = Flattener.Flatten(r, set, Usual);
            float least = 1f, most = 1f;
            for (int f = 0; f < m.frames; f++) { least = Mathf.Min(least, m.Tall(f)); most = Mathf.Max(most, m.Tall(f)); }
            Assert.Greater(most, 1.05f);
            Assert.Less(least, 0.95f);
            Assert.AreEqual(1f, m.Tall(0), 0.03f);
            set.stretch = 0f;
            foreach (float t in Flattener.Flatten(r, set, Usual).tall) Assert.AreEqual(1f, t);
        }

        [Test]
        public void ClothKeepsItsLengthAndComesToRest()
        {
            var chain = new SwingChain();
            var hang = new Vector2(0f, -1f);
            chain.Reset(Vector2.zero, hang);
            var root = Vector2.zero;
            for (int f = 0; f < 300; f++)
            {
                if (f < 60) root += new Vector2(f % 20 < 10 ? 0.15f : -0.12f, f % 14 < 7 ? 0.1f : -0.1f);
                chain.Step(1f / 60f, root, hang, 0.2f, 0.5f);
                float length = 0f;
                for (int i = 1; i < SwingChain.Points; i++) length += (chain.at[i] - chain.at[i - 1]).magnitude;
                Assert.AreEqual(1f, length, 0.02f, $"frame {f}");
            }
            Assert.AreEqual(root.x, chain.at[SwingChain.Points - 1].x, 0.03f);
            Assert.AreEqual(root.y - 1f, chain.at[SwingChain.Points - 1].y, 0.03f);
        }

        [Test]
        public void ClothSwingsTheSameAtEveryFrameRate()
        {
            Vector2 End(int fps)
            {
                var chain = new SwingChain();
                chain.Reset(Vector2.zero, new Vector2(0f, -1f));
                for (int f = 1; f <= fps; f++) chain.Step(1f / fps, new Vector2(2f * f / fps, 0f), new Vector2(0f, -1f), 0.2f, 0.5f);
                return chain.at[SwingChain.Points - 1];
            }
            Assert.Less((End(30) - End(120)).magnitude, 0.05f);
            Assert.Less((End(60) - End(120)).magnitude, 0.05f);
        }

        [Test]
        public void TheSwooshIsABand()
        {
            var places = new List<(Vector2, Vector2, float)>();
            Assert.IsEmpty(TrailShape.Smooth(places));
            for (int i = 0; i < 4; i++) places.Add((Angles.Turn(new Vector2(0.3f, 0f), 120f - i * 40f), Angles.Turn(new Vector2(1f, 0f), 120f - i * 40f), (3 - i) / 60f));
            var band = TrailShape.Smooth(places);
            Assert.Greater(band.Count, 10);
            foreach (var p in band) Assert.AreEqual(1f, p.b.magnitude, 0.06f, "The outer edge is round");
            Assert.Greater(band[band.Count - 1].strength, band[0].strength);
        }
    
        // ---------------------------------------------------------------- 1.2

        [Test]
        public void AttitudesChangeThePoseButNotTheFeet()
        {
            foreach (int sample in new[] { 0, 1, 2 })
            {
                var r = Samples.Make(sample);
                var set = Flattener.Suggest(r);
                var plain = Flattener.Flatten(r, set, Usual);
                for (int i = 1; i < Attitude.Names.Length; i++)
                {
                    var body = Usual;
                    body.attitude = Attitude.Ready(i);
                    var m = Flattener.Flatten(r, set, body);
                    float lean = 0f;
                    for (int f = 0; f < m.frames; f++) lean += m.Turned(f, (int)Part.Chest) / m.frames;
                    for (int f = 0; f < plain.frames; f++) lean -= plain.Turned(f, (int)Part.Chest) / plain.frames;
                    Assert.AreEqual(-body.attitude.lean, lean, 1.5f, $"{r.name} {body.attitude.name}");
                    Vector2[] a = new Vector2[Parts.Count], b = new Vector2[Parts.Count];
                    for (int f = 0; f < m.frames; f++)
                    {
                        int g = (f + 1) % m.frames;
                        m.Joints(body, f, a);
                        m.Joints(body, g, b);
                        for (int side = 0; side < 2; side++)
                        {
                            int foot = side == 0 ? (int)Part.NearFoot : (int)Part.FarFoot;
                            var here = a[foot] + Angles.Turn(body.ball[side], m.Turned(f, foot));
                            var next = b[foot] + Angles.Turn(body.ball[side], m.Turned(g, foot));
                            Assert.Greater(here.y, -0.01f, "under the ground");
                            if (m.planted[f * 2 + side] && m.planted[g * 2 + side]) Assert.Less(Math.Abs(next.x - here.x + m.groundSpeed / m.fps), 0.02f, $"{r.name} {body.attitude.name} slides");
                        }
                    }
                }
            }
        }

        [Test]
        public void NoAttitudeChangesNothing()
        {
            var r = Samples.Make(0);
            var set = Flattener.Suggest(r);
            foreach (var a in new[] { new Attitude(), new Attitude { lean = 30f, steps = 0.5f, amount = 0f } })
            {
                var body = Usual;
                body.attitude = a;
                CollectionAssert.AreEqual(Flattener.Flatten(r, set, Usual).turned, Flattener.Flatten(r, set, body).turned);
            }
        }

        [Test]
        public void AnAttackKeepsItsTimeWithAnAttitude()
        {
            var r = Samples.Make(3);
            var set = Flattener.Suggest(r);
            var body = Usual;
            body.attitude = Attitude.Ready(3);
            Assert.AreEqual(Flattener.Flatten(r, set, Usual).Seconds, Flattener.Flatten(r, set, body).Seconds, 0.001f);
        }

        [Test]
        public void ColoursChangeAndShadingStays()
        {
            var red = new Color32(200, 40, 40, 255);
            var dark = new Color32(100, 20, 20, 128);
            var grey = new Color32(120, 120, 120, 255);
            var pixels = new[] { red, dark, grey, new Color32(0, 0, 0, 0) };
            new Recolour { hue = 120f }.Do(pixels);
            Assert.AreEqual(new Color32(40, 200, 40, 255), pixels[0]);
            Assert.AreEqual(new Color32(20, 100, 20, 128), pixels[1]);
            Assert.AreEqual(grey, pixels[2]);
            Assert.AreEqual(0, pixels[3].a);
            pixels = new[] { red, dark, grey };
            new Recolour().Do(pixels);
            Assert.AreEqual(red, pixels[0]);
            for (int i = 0; i < Recolour.Names.Length; i++)
            {
                pixels = new[] { red, dark };
                Recolour.Ready(i).Do(pixels);
                Assert.Greater(pixels[0].r + pixels[0].g + pixels[0].b, pixels[1].r + pixels[1].g + pixels[1].b, Recolour.Names[i]);
            }
        }

        [Test]
        public void OnlyOneColourChanges()
        {
            var cloak = new Color32(200, 40, 40, 255);
            var skin = new Color32(230, 190, 150, 255);
            var shirt = new Color32(40, 70, 190, 255);
            var pixels = new[] { cloak, skin, shirt };
            new Recolour { hue = 120f, only = true, which = new Color(0.8f, 0.15f, 0.15f), near = 25f }.Do(pixels);
            Assert.AreEqual(new Color32(40, 200, 40, 255), pixels[0]);
            Assert.AreEqual(skin, pixels[1]);
            Assert.AreEqual(shirt, pixels[2]);
        }

        [Test]
        public void AJumpComesApart()
        {
            var r = Samples.Make(4);
            Assert.IsTrue(Flattener.FindJump(r, 0, r.frames - 1, out int leaves, out int top, out int lands));
            Assert.Less(leaves, top);
            Assert.Less(top, lands);
            Assert.Less(lands, r.frames - 1);
            Assert.IsFalse(Flattener.FindJump(Samples.Make(0), 0, Samples.Make(0).frames - 1, out _, out _, out _), "a walk isn't a jump");
        }

        // ---------------------------------------------------------------- from Blender

        [Test]
        public void FilesFromBlenderFindTheirNote()
        {
            const string home = "Assets/My 2D Mocap/From Blender/Hero/";
            Assert.AreEqual(home + "Run fast/Run fast.json", BlenderNote.NoteOf(home + "Run fast/Run fast 012.png"));
            Assert.AreEqual(home + "Movement/Run.json", BlenderNote.NoteOf(home + "Movement/Run.bvh"));
            Assert.AreEqual(home + "Run/Run.json", BlenderNote.NoteOf(home + "Run/Run.json"));
            Assert.IsNull(BlenderNote.NoteOf(home + "Run/my own picture.png"));
            Assert.IsNull(BlenderNote.NoteOf(home + "Run/Run.anim"));
            Assert.IsNull(BlenderNote.NoteOf("Assets/Art/Run/Run 001.png"));
        }

        [Test]
        public void PagesThatArentPaintedYetKeepThePictureBefore()
        {
            var times = BlenderNote.Times(new[] { 5, 3, 1, 9 }, 8, 10f);
            Assert.AreEqual(3, times.Count);
            Assert.AreEqual(0.2f, times[1].time, 1e-5f);
            Assert.AreEqual(5, times[2].picture);
            Assert.AreEqual(0f, BlenderNote.Times(new[] { 4, 5 }, 8, 10f)[0].time);
        }

        [Test]
        public void SettingsStayWhenAMoveIsSentAgain()
        {
            var s = new MotionSettings { from = 0, to = 19 };
            BlenderNote.Fit(s, 20, 30);
            Assert.AreEqual(29, s.to);
            s.from = 5; s.to = 12;
            BlenderNote.Fit(s, 30, 24);
            Assert.AreEqual((5, 12), (s.from, s.to));
            BlenderNote.Fit(s, 24, 4);
            Assert.AreEqual((2, 3), (s.from, s.to));
        }
    }
}
