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
    }
}
