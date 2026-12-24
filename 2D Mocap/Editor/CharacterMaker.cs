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

        public static string FolderOf(Drawing d) => $"{Work.Characters}/{Work.Clean(d.name)}";

        public static GameObject MakeCharacter(Drawing d)
        {
            var body = Body.Of(d);
            string folder = FolderOf(d);
            Work.Need(folder + "/Parts");
            CutParts(d, body, folder + "/Parts");
            foreach (var o in d.outfits) if (o.picture != null) CutOutfit(d, o, body, $"{folder}/Parts/{Work.Clean(o.name)}");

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
                Things(d, root, bones, had);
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

        internal const string k_Extra = "Extra ";

        /// <summary>Weapons, capes, trails, clothes and the events.</summary>
        static void Things(Drawing d, GameObject root, Transform[] bones, bool had)
        {
            if (!root.TryGetComponent<MocapCharacter>(out var character)) character = root.AddComponent<MocapCharacter>();
            character.parts = new SpriteRenderer[Parts.Count];
            character.usual = new Sprite[Parts.Count];
            for (int i = 0; i < Parts.Count; i++) { character.parts[i] = bones[i].GetComponent<SpriteRenderer>(); character.usual[i] = character.parts[i].sprite; }
            character.outfits = new List<Outfit>();
            foreach (var o in d.outfits) character.outfits.Add(new Outfit { name = o.name, has = (bool[])o.has.Clone(), sprites = (Sprite[])o.sprites.Clone() });

            // Things that were made here before and aren't wanted any more. Whatever you added yourself has another name.
            var wanted = new HashSet<string>();
            foreach (var x in d.extras) if (!x.hidden && x.picture != null) wanted.Add(k_Extra + x.name);
            if (had)
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    if (t != null && t.name.StartsWith(k_Extra, System.StringComparison.Ordinal) && (!wanted.Contains(t.name) || !Same(d, t))) Object.DestroyImmediate(t.gameObject);

            float perPixel = Body.Of(d).perPixel;
            string folder = FolderOf(d) + "/Extras";
            for (int e = 0; e < d.extras.Count; e++)
            {
                var x = d.extras[e];
                if (x.hidden || x.picture == null) continue;
                Work.Need(folder);
                var bone = bones[(int)x.part];
                var t = bone.Find(k_Extra + x.name);
                if (t == null) { t = new GameObject(k_Extra + x.name).transform; t.SetParent(bone, false); }
                t.localPosition = x.place * perPixel;
                t.localRotation = Quaternion.Euler(0f, 0f, x.angle);
                string source = AssetDatabase.GetAssetPath(x.picture);
                if (x.swings)
                {
                    if (!t.TryGetComponent<SwingingPart>(out var s)) s = t.gameObject.AddComponent<SwingingPart>();
                    s.size = new Vector2(x.Wide, x.tall);
                    s.grip = x.grip;
                    s.stiff = x.stiff;
                    s.weight = x.weight;
                    s.order = x.Order(e);
                    s.GetComponent<MeshRenderer>().sharedMaterial = MaterialOf($"{folder}/{Work.Clean(x.name)}.mat", x.picture, character.parts[0]);
                    s.GetComponent<MeshRenderer>().sortingOrder = s.order;
                }
                else
                {
                    var importer = AssetImporter.GetAtPath(source) as TextureImporter;
                    if (importer == null) continue;
                    importer.GetSourceTextureWidthAndHeight(out _, out int high);
                    DrawingFiles.Settings(source, high / Mathf.Max(0.01f, x.tall), x.grip, high);
                    if (!t.TryGetComponent<SpriteRenderer>(out var r)) r = t.gameObject.AddComponent<SpriteRenderer>();
                    r.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(source);
                    r.sortingOrder = x.Order(e);
                }
                bool has = t.TryGetComponent<WeaponTrail>(out var trail);
                if (x.trail)
                {
                    if (!has) trail = t.gameObject.AddComponent<WeaponTrail>();
                    trail.tip = new Vector2((x.tip.x - x.grip.x) * x.Wide, (x.tip.y - x.grip.y) * x.tall);
                    trail.color = x.trailColor;
                    trail.order = x.Order(e) - 1;
                    trail.material = MaterialOf($"{folder}/Trail.mat", null, character.parts[0]);
                }
                else if (has) Object.DestroyImmediate(trail);
            }
        }

        /// <summary>Whether something made earlier still hangs on the same part and is of the same kind.</summary>
        static bool Same(Drawing d, Transform t)
        {
            var x = d.extras.Find(e => k_Extra + e.name == t.name);
            return x != null && t.parent != null && t.parent.name == Parts.Name((int)x.part) && x.swings == t.TryGetComponent<SwingingPart>(out _);
        }

        /// <summary>A material that looks like the character's sprites, so light falls on it in the same way.</summary>
        static Material MaterialOf(string path, Texture2D picture, SpriteRenderer like)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            // A swoosh is light itself, so it isn't lit.
            var shader = picture != null && like != null && like.sharedMaterial != null ? like.sharedMaterial.shader : Shader.Find("Sprites/Default");
            if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            m.shader = shader;
            m.mainTexture = picture;
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Cuts out the parts that an outfit changes.</summary>
        static void CutOutfit(Drawing d, Outfit o, Body body, string folder)
        {
            var pixels = Work.Load(AssetDatabase.GetAssetPath(o.picture), out int w, out int h);
            if (pixels == null) return;
            Work.Need(folder);
            float k = w / (float)Template.Size, ky = h / (float)Template.Size;
            var made = new List<(int part, string path, Vector2 pivot, int size)>();
            for (int i = 0; i < Parts.Count; i++)
            {
                o.sprites[i] = null;
                if (!o.has[i] || d[i].borrowed) continue;
                var cut = Cut(pixels, w, h, d[i], k, ky, out int pw, out int ph, out var pivot);
                if (cut == null) continue;
                string path = $"{folder}/{Parts.Name(i)}.png";
                Work.Save(path, cut, pw, ph);
                made.Add((i, path, pivot, Mathf.Max(pw, ph)));
            }
            AssetDatabase.Refresh();
            foreach (var m in made)
            {
                DrawingFiles.Settings(m.path, k / body.perPixel, m.pivot, m.size);
                o.sprites[m.part] = AssetDatabase.LoadAssetAtPath<Sprite>(m.path);
            }
            for (int i = 0; i < Parts.Count; i++) if (d[i].borrowed) o.sprites[i] = o.sprites[i - 3];
        }

        /// <summary>One part with a see-through rim of two pixels, so the edge stays soft. Null = nothing is painted there.</summary>
        static Color32[] Cut(Color32[] pixels, int w, int h, DrawnPart p, float k, float ky, out int pw, out int ph, out Vector2 pivot)
        {
            var box = Paper.Painted(pixels, w, h, p.area);
            pw = box.width + 4;
            ph = box.height + 4;
            pivot = new Vector2((p.joint.x * k - box.x + 2f) / pw, (p.joint.y * ky - box.y + 2f) / ph);
            if (box.width == 0) return null;
            var cut = new Color32[pw * ph];
            for (int y = 0; y < box.height; y++) System.Array.Copy(pixels, (box.y + y) * w + box.x, cut, (y + 2) * pw + 2, box.width);
            return cut;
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
                var cut = Cut(pixels, w, h, p, k, ky, out int pw, out int ph, out var pivot);
                if (cut == null) continue;
                string path = $"{folder}/{Parts.Name(i)}.png";
                Work.Save(path, cut, pw, ph);
                made.Add((i, path, pivot, Mathf.Max(pw, ph)));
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
            var clip = MakeClip(d, movement, movement.settings, movement.name);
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

        /// <summary>The same with other settings, for example to last exactly as long as an attack in the game.</summary>
        public static AnimationClip MakeClip(Drawing d, Movement movement, MotionSettings with, string name)
        {
            var body = Body.Of(d);
            var m = Flattener.Flatten(movement.recording, with, body);
            string folder = FolderOf(d) + "/Animations";
            Work.Need(folder);
            string path = $"{folder}/{Work.Clean(name)}.anim";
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
            Add(0, "m_LocalPosition.y", f => m.hips[f].y * m.Tall(f), 0.001f, false);
            Add(0, "m_LocalPosition.z", _ => 0f, 1f, false);
            // Always written, so that a stretched jump can't leave the next movement stretched.
            Add(0, "m_LocalScale.x", f => 1f / m.Tall(f), 0.002f, false);
            Add(0, "m_LocalScale.y", f => m.Tall(f), 0.002f, false);
            Add(0, "m_LocalScale.z", _ => 1f, 1f, false);
            AnimationUtility.SetEditorCurves(clip, bindings.ToArray(), curves.ToArray());
            Marks(clip, m, false);
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = m.loop;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            if (isNew) AssetDatabase.CreateAsset(clip, path);
            EditorUtility.SetDirty(clip);
            return clip;
        }

        /// <summary>One picture of the whole character, standing as a movement begins.</summary>
        public static Sprite Standing(Drawing d, Movement movement, Outfit outfit)
        {
            var body = Body.Of(d);
            var show = new PuppetView.Show(d, body, Flattener.Flatten(movement.recording, movement.settings, body), outfit);
            var room = PuppetView.Room(show);
            const float high = 512f;
            float perUnit = high / d.tall, side = Mathf.Max(-room.xMin, room.xMax) + 0.02f;
            var world = Rect.MinMaxRect(-side, room.yMin - 0.02f, side, room.yMax + 0.02f);
            perUnit = Mathf.Min(perUnit, 2048f / Mathf.Max(world.width, world.height));
            int w = Mathf.CeilToInt(world.width * perUnit), h = Mathf.CeilToInt(world.height * perUnit);
            string path = $"{FolderOf(d)}/{Work.Clean(d.name + (outfit != null ? " " + outfit.name : ""))} standing.png";
            Work.Need(FolderOf(d));
            Work.Save(path, PuppetView.Pixels(world, w, h, show, 0), w, h);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            DrawingFiles.Settings(path, perUnit, new Vector2(0.5f, -world.yMin / world.height), Mathf.Max(w, h));
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        static readonly string[] k_Marks = { "MocapStep", "MocapHitOn", "MocapHitOff" };

        /// <summary>Footsteps and hits, as events of the animation. Events you added yourself stay.</summary>
        static void Marks(AnimationClip clip, FlatMotion m, bool hitOnly)
        {
            var events = new List<AnimationEvent>();
            foreach (var e in AnimationUtility.GetAnimationEvents(clip)) if (System.Array.IndexOf(k_Marks, e.functionName) < 0) events.Add(e);
            void Add(string name, float time, int number) => events.Add(new AnimationEvent { functionName = name, time = Mathf.Min(time, m.Seconds - 0.001f), intParameter = number, messageOptions = SendMessageOptions.DontRequireReceiver });
            if (!hitOnly) foreach (var (time, side) in m.steps) Add("MocapStep", time, side);
            if (m.hitFrom >= 0f) { Add("MocapHitOn", m.hitFrom, 0); Add("MocapHitOff", m.hitTo, 0); }
            events.Sort((a, b) => a.time.CompareTo(b.time));
            AnimationUtility.SetAnimationEvents(clip, events.ToArray());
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
        public static AnimationClip SavePictures(Drawing d, Movement movement, int height, float fps, Outfit outfit, out int count)
        {
            var body = Body.Of(d);
            var m = Flattener.Flatten(movement.recording, movement.settings, body);
            var show = new PuppetView.Show(d, body, m, outfit);
            var room = PuppetView.Room(show);
            // Every picture is as big as the biggest pose needs, with the ground in the same place.
            float perUnit = height / d.tall;
            float side = Mathf.Max(-room.xMin, room.xMax) + 2f / perUnit;
            int w = Mathf.CeilToInt(side * 2f * perUnit / 4f) * 4, h = Mathf.CeilToInt((room.height + 4f / perUnit) * perUnit / 4f) * 4;
            float largest = Mathf.Max(w, h);
            if (largest > 4096f) { perUnit *= 4096f / largest; w = Mathf.CeilToInt(side * 2f * perUnit / 4f) * 4; h = Mathf.CeilToInt((room.height + 4f / perUnit) * perUnit / 4f) * 4; }
            var world = new Rect(-w / perUnit * 0.5f, room.yMin - 2f / perUnit, w / perUnit, h / perUnit);
            var pivot = new Vector2(0.5f, -world.yMin / world.height);

            string name = Work.Clean(movement.name + (outfit != null ? " " + outfit.name : "")), folder = $"{Work.Pictures}/{Work.Clean(d.name)}/{name}";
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
                    Work.Save(path, PuppetView.Pixels(world, w, h, show, frame), w, h);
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
            Marks(clip, m, true);
            if (isNew) AssetDatabase.CreateAsset(clip, clipPath);
            EditorUtility.SetDirty(clip);
            AssetDatabase.SaveAssets();
            return clip;
        }

        public static bool HasPictures(Drawing d, Movement movement, Outfit outfit)
        {
            string name = Work.Clean(movement.name + (outfit != null ? " " + outfit.name : ""));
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
