using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Rendering;

namespace Mocap2D
{
    /// <summary>
    /// Makes ordinary Unity things out of a drawing and its movements: a picture for every part, a character made of
    /// them, and animation clips. Doing it again updates them, so everything that uses them stays connected.
    /// </summary>
    static class CharacterMaker
    {
        static readonly string[] k_Bones = MakePaths();

        static string[] MakePaths()
        {
            var paths = new string[Parts.Count];
            for (int i = 0; i < Parts.Count; i++) paths[i] = (Parts.Parent(i) < 0 ? "" : paths[Parts.Parent(i)] + "/") + Parts.Name(i);
            return paths;
        }

        static string FolderOf(Drawing d) => $"{Work.Characters}/{Work.Clean(d.name)}";

        public static GameObject MakeCharacter(Drawing d)
        {
            var body = Body.From(d.parts, d.tall);
            string folder = FolderOf(d);
            Work.Need(folder + "/Parts");
            CutParts(d, body, folder + "/Parts");

            string path = $"{folder}/{Work.Clean(d.name)}.prefab";
            bool had = AssetDatabase.LoadAssetAtPath<GameObject>(path) != null;
            // An existing character is only brought up to date: what you added to it stays.
            var root = had ? PrefabUtility.LoadPrefabContents(path) : new GameObject(d.name);
            try
            {
                if (!root.TryGetComponent<SortingGroup>(out _)) root.AddComponent<SortingGroup>();
                if (!root.TryGetComponent<Animator>(out var animator)) animator = root.AddComponent<Animator>();
                animator.applyRootMotion = false;
                if (animator.runtimeAnimatorController == null) animator.runtimeAnimatorController = ControllerOf(d);
                var bones = new Transform[Parts.Count];
                for (int i = 0; i < Parts.Count; i++)
                {
                    var parent = Parts.Parent(i) < 0 ? root.transform : bones[Parts.Parent(i)];
                    var bone = parent.Find(Parts.Name(i));
                    if (bone == null)
                    {
                        bone = new GameObject(Parts.Name(i)).transform;
                        bone.SetParent(parent, false);
                    }
                    bones[i] = bone;
                    bone.localPosition = i == 0 ? new Vector3(0f, body.HipsHeight, 0f) : (Vector3)body.onParent[i];
                    bone.localRotation = Quaternion.identity;
                    if (!bone.TryGetComponent<SpriteRenderer>(out var shown)) shown = bone.gameObject.AddComponent<SpriteRenderer>();
                    shown.sprite = d[i].hidden ? null : d[i].sprite;
                    shown.color = d[i].tint;
                    shown.sortingOrder = Parts.Order(i);
                }
                d.character = PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                if (had) PrefabUtility.UnloadPrefabContents(root);
                else Object.DestroyImmediate(root);
            }
            EditorUtility.SetDirty(d);
            AssetDatabase.SaveAssets();
            return d.character;
        }

        /// <summary>Cuts the template into one picture per part. Their pivots are the joints.</summary>
        static void CutParts(Drawing d, Body body, string folder)
        {
            var pixels = Work.Load(AssetDatabase.GetAssetPath(d.picture), out int w, out int h);
            if (pixels == null) return;
            float k = w / (float)Template.Size, ky = h / (float)Template.Size;
            var made = new List<(int part, string path, Vector2 pivot, int size)>();
            for (int i = 0; i < Parts.Count; i++)
            {
                var p = d[i];
                if (p.hidden || p.borrowed) continue;
                var box = Paper.Painted(pixels, w, h, p.area);
                if (box.width == 0) continue;
                // A see-through rim of two pixels, so the edge stays soft.
                int pw = box.width + 4, ph = box.height + 4;
                var cut = new Color32[pw * ph];
                for (int y = 0; y < box.height; y++) System.Array.Copy(pixels, (box.y + y) * w + box.x, cut, (y + 2) * pw + 2, box.width);
                string path = $"{folder}/{Parts.Name(i)}.png";
                Work.Save(path, cut, pw, ph);
                made.Add((i, path, new Vector2((p.joint.x * k - box.x + 2f) / pw, (p.joint.y * ky - box.y + 2f) / ph), Mathf.Max(pw, ph)));
            }
            AssetDatabase.Refresh();
            for (int n = 0; n < made.Count; n++)
            {
                var m = made[n];
                EditorUtility.DisplayProgressBar("2D Mocap", $"Cutting out the parts: {Parts.Name(m.part).ToLowerInvariant()}", n / (float)made.Count);
                DrawingFiles.Settings(m.path, k / body.perPixel, m.pivot, m.size);
                d[m.part].sprite = AssetDatabase.LoadAssetAtPath<Sprite>(m.path);
            }
            EditorUtility.ClearProgressBar();
            for (int i = 0; i < Parts.Count; i++) if (d[i].borrowed) d[i].sprite = d[i - 3].sprite;
        }

        static AnimatorController ControllerOf(Drawing d)
        {
            string path = $"{FolderOf(d)}/{Work.Clean(d.name)} Animator.controller";
            var c = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            return c != null ? c : AnimatorController.CreateAnimatorControllerAtPath(path);
        }

        /// <summary>Writes a movement as an animation clip of this character.</summary>
        public static AnimationClip MakeClip(Drawing d, Movement movement)
        {
            var body = Body.From(d.parts, d.tall);
            var m = Flattener.Flatten(movement.recording, movement.settings, body);
            string folder = FolderOf(d) + "/Animations";
            Work.Need(folder);
            string path = $"{folder}/{Work.Clean(movement.name)}.anim";
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            bool isNew = clip == null;
            if (isNew) clip = new AnimationClip();
            else clip.ClearCurves();
            clip.frameRate = 60f;

            var bindings = new List<EditorCurveBinding>();
            var curves = new List<AnimationCurve>();
            void Add(int part, string property, System.Func<int, float> value, float exact, bool turns)
            {
                bindings.Add(EditorCurveBinding.FloatCurve(k_Bones[part], typeof(Transform), property));
                curves.Add(Curve(m, value, exact, turns));
            }
            for (int i = 0; i < Parts.Count; i++)
            {
                int part = i;
                Add(i, "localEulerAnglesRaw.x", _ => 0f, 1f, false);
                Add(i, "localEulerAnglesRaw.y", _ => 0f, 1f, false);
                Add(i, "localEulerAnglesRaw.z", f => m.Local(f, part), 0.15f, true);
            }
            Add(0, "m_LocalPosition.x", f => m.hips[f].x, 0.001f, false);
            Add(0, "m_LocalPosition.y", f => m.hips[f].y, 0.001f, false);
            Add(0, "m_LocalPosition.z", _ => 0f, 1f, false);
            AnimationUtility.SetEditorCurves(clip, bindings.ToArray(), curves.ToArray());
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = m.loop;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            if (isNew) AssetDatabase.CreateAsset(clip, path);
            EditorUtility.SetDirty(clip);

            var controller = ControllerOf(d);
            var states = controller.layers[0].stateMachine;
            bool there = false;
            foreach (var s in states.states) there |= s.state.motion == clip;
            if (!there)
            {
                var state = states.AddState(clip.name);
                state.motion = clip;
                // Standing still is the best way to begin.
                if (movement.settings.kind == MoveKind.Idle) states.defaultState = state;
                EditorUtility.SetDirty(controller);
            }
            AssetDatabase.SaveAssets();
            return clip;
        }

        /// <summary>A curve with only the keys it needs, so you can still edit it by hand in the Animation window.</summary>
        static AnimationCurve Curve(FlatMotion m, System.Func<int, float> value, float exact, bool turns)
        {
            var v = new List<float>();
            for (int f = 0; f < m.frames; f++) v.Add(value(f));
            if (m.loop) v.Add(turns ? Angles.Near(v[0], v[v.Count - 1]) : v[0]); // back to the beginning
            var keep = Thinner.Keep(v, exact);
            var keys = new List<Keyframe>();
            for (int n = 0; n < keep.Count; n++)
            {
                int i = keep[n];
                float before = n > 0 ? (v[i] - v[keep[n - 1]]) / (i - keep[n - 1]) * m.fps : 0f, after = n < keep.Count - 1 ? (v[keep[n + 1]] - v[i]) / (keep[n + 1] - i) * m.fps : 0f;
                keys.Add(new Keyframe(i / m.fps, v[i], before, after));
            }
            var curve = new AnimationCurve(keys.ToArray());
            for (int i = 0; i < curve.length; i++)
            {
                AnimationUtility.SetKeyBroken(curve, i, true);
                AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
                AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
            }
            return curve;
        }

        /// <summary>Saves a movement as pictures, with an animation that shows them. They work wherever drawn pictures do, such as in Frame Data.</summary>
        public static AnimationClip SavePictures(Drawing d, Movement movement, int height, float fps, out int count)
        {
            var body = Body.From(d.parts, d.tall);
            var m = Flattener.Flatten(movement.recording, movement.settings, body);
            var room = PuppetView.Room(d, body, m);
            // Every picture is as big as the biggest pose needs, with the ground in the same place.
            float perUnit = height / d.tall;
            float side = Mathf.Max(-room.xMin, room.xMax) + 2f / perUnit;
            int w = Mathf.CeilToInt(side * 2f * perUnit / 4f) * 4, h = Mathf.CeilToInt((room.height + 4f / perUnit) * perUnit / 4f) * 4;
            float largest = Mathf.Max(w, h);
            if (largest > 4096f) { perUnit *= 4096f / largest; w = Mathf.CeilToInt(side * 2f * perUnit / 4f) * 4; h = Mathf.CeilToInt((room.height + 4f / perUnit) * perUnit / 4f) * 4; }
            var world = new Rect(-w / perUnit * 0.5f, room.yMin - 2f / perUnit, w / perUnit, h / perUnit);
            var pivot = new Vector2(0.5f, -world.yMin / world.height);

            string name = Work.Clean(movement.name), folder = $"{Work.Pictures}/{Work.Clean(d.name)}/{name}";
            Work.Need(folder);
            // Pictures of an earlier, longer version would only be in the way. Only files that were made here are touched.
            count = m.loop ? Mathf.Max(2, Mathf.RoundToInt(m.Seconds * fps)) : Mathf.Max(2, Mathf.RoundToInt((m.frames - 1) / m.fps * fps) + 1);
            for (int i = count; File.Exists($"{folder}/{name} {i + 1:000}.png"); i++) AssetDatabase.DeleteAsset($"{folder}/{name} {i + 1:000}.png");
            var paths = new List<string>();
            try
            {
                for (int i = 0; i < count; i++)
                {
                    EditorUtility.DisplayProgressBar("2D Mocap", $"Saving picture {i + 1} of {count}", i / (float)count * 0.6f);
                    int frame = m.loop ? Mathf.RoundToInt(i * m.frames / (float)count) % m.frames : Mathf.RoundToInt(i * (m.frames - 1f) / (count - 1f));
                    string path = $"{folder}/{name} {i + 1:000}.png";
                    Work.Save(path, PuppetView.Pixels(world, w, h, d, body, m, frame), w, h);
                    paths.Add(path);
                }
                AssetDatabase.Refresh();
                for (int i = 0; i < paths.Count; i++)
                {
                    EditorUtility.DisplayProgressBar("2D Mocap", $"Importing picture {i + 1} of {count}", 0.6f + i / (float)count * 0.4f);
                    DrawingFiles.Settings(paths[i], perUnit, pivot, Mathf.Max(w, h));
                }
            }
            finally { EditorUtility.ClearProgressBar(); }

            string clipPath = $"{folder}/{name} pictures.anim";
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
            bool isNew = clip == null;
            if (isNew) clip = new AnimationClip();
            clip.frameRate = fps;
            var keys = new ObjectReferenceKeyframe[count];
            for (int i = 0; i < count; i++) keys[i] = new ObjectReferenceKeyframe { time = i / fps, value = AssetDatabase.LoadAssetAtPath<Sprite>(paths[i]) };
            AnimationUtility.SetObjectReferenceCurve(clip, EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite"), keys);
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = m.loop;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            if (isNew) AssetDatabase.CreateAsset(clip, clipPath);
            EditorUtility.SetDirty(clip);
            AssetDatabase.SaveAssets();
            return clip;
        }

        public static bool HasPictures(Drawing d, Movement movement)
        {
            string name = Work.Clean(movement.name);
            return File.Exists($"{Work.Pictures}/{Work.Clean(d.name)}/{name}/{name} 001.png");
        }

        /// <summary>Puts the character in the open scene, in the middle of the view.</summary>
        public static GameObject PutInScene(Drawing d)
        {
            var made = (GameObject)PrefabUtility.InstantiatePrefab(d.character);
            var view = SceneView.lastActiveSceneView;
            var at = view != null ? view.pivot : Vector3.zero;
            made.transform.position = new Vector3(at.x, at.y, 0f);
            Undo.RegisterCreatedObjectUndo(made, "Put " + d.name + " in the scene");
            Selection.activeGameObject = made;
            return made;
        }
    }
}
