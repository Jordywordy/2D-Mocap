using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Mocap2D
{
    /// <summary>Turns mocap files (BVH and FBX) and animation clips into movements.</summary>
    static class MocapFiles
    {
        const float k_LongestSeconds = 120f;

        public static bool Takes(string path)
        {
            string e = Path.GetExtension(path).ToLowerInvariant();
            return e == ".bvh" || e == ".fbx";
        }

        /// <summary>Every mocap file in a folder and in the folders inside it.</summary>
        public static List<string> In(string folder)
        {
            var list = new List<string>();
            if (Directory.Exists(folder)) foreach (var file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories)) if (Takes(file) && !Path.GetFileName(file).StartsWith(".", StringComparison.Ordinal)) list.Add(file);
            list.Sort(StringComparer.OrdinalIgnoreCase);
            return list;
        }

        public static Movement Sample(int which)
        {
            string path = $"{Work.Movements}/{Samples.Names[which]}.asset";
            var had = AssetDatabase.LoadAssetAtPath<Movement>(path);
            return had != null ? had : Store(Samples.Make(which));
        }

        /// <summary>Reads a file and makes one movement for each animation in it. Says in plain words what's wrong when it can't.</summary>
        public static List<Movement> Add(string file, out string problem)
        {
            problem = null;
            var made = new List<Movement>();
            string name = Work.Clean(Path.GetFileNameWithoutExtension(file));
            try
            {
                EditorUtility.DisplayProgressBar("2D Mocap", $"Reading {name}...", 0.3f);
                if (Path.GetExtension(file).ToLowerInvariant() == ".bvh")
                {
                    var bvh = BvhFile.Read(File.ReadAllText(file));
                    var map = JointFinder.Find(bvh.names, bvh.parents);
                    if (!JointFinder.Enough(map)) { problem = Missing(name, map); return made; }
                    made.Add(Store(Recording.From(bvh, map, name)));
                }
                else foreach (var r in Fbx(file, name, out problem)) made.Add(Store(r));
            }
            catch (Exception e) when (e is FormatException || e is IOException || e is UnauthorizedAccessException) { problem = $"{name}: {e.Message}"; }
            finally { EditorUtility.ClearProgressBar(); }
            return made;
        }

        static string Missing(string name, int[] map) =>
            $"{name} has no body that can be used.\n\n{string.Join("\n", JointFinder.Problems(map))}\n\nIt works best with files of one whole person, such as those from Mixamo (choose \"FBX for Unity\", with or without skin).";

        /// <summary>FBX files are read by Unity itself, from a copy with its own import settings, so your own model isn't changed.</summary>
        static List<Recording> Fbx(string file, string name, out string problem)
        {
            problem = null;
            var list = new List<Recording>();
            Work.Need(Work.Mocap);
            string copy = $"{Work.Mocap}/{name}.fbx";
            if (Path.GetFullPath(file) != Path.GetFullPath(copy)) File.Copy(file, copy, true);
            AssetDatabase.ImportAsset(copy, ImportAssetOptions.ForceUpdate);
            if (!(AssetImporter.GetAtPath(copy) is ModelImporter importer)) { problem = $"Unity can't read {name}.fbx."; return list; }
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
            importer.importAnimation = true;
            importer.animationCompression = ModelImporterAnimationCompression.Off;
            importer.optimizeGameObjects = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.SaveAndReimport();

            var model = AssetDatabase.LoadAssetAtPath<GameObject>(copy);
            var clips = new List<AnimationClip>();
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(copy)) if (o is AnimationClip c && !c.name.StartsWith("__preview__", StringComparison.Ordinal) && c.length > 0.1f) clips.Add(c);
            if (model == null || clips.Count == 0) { problem = $"{name} has no movement in it, only a model. Download it again with an animation."; return list; }
            var body = UnityEngine.Object.Instantiate(model);
            body.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                var joints = body.GetComponentsInChildren<Transform>(true);
                var names = new string[joints.Length];
                var parents = new int[joints.Length];
                for (int i = 0; i < joints.Length; i++) { names[i] = joints[i].name; parents[i] = Array.IndexOf(joints, joints[i].parent); }
                var map = JointFinder.Find(names, parents);
                if (!JointFinder.Enough(map)) { problem = Missing(name, map); return list; }
                var rest = new Vector3[joints.Length];
                for (int i = 0; i < joints.Length; i++) rest[i] = joints[i].position;
                var all = new Vector3[joints.Length];
                foreach (var clip in clips)
                {
                    float fps = Mathf.Clamp(clip.frameRate, 24f, 60f);
                    int frames = Mathf.FloorToInt(Mathf.Min(clip.length, k_LongestSeconds) * fps + 0.01f) + 1;
                    string called = clips.Count == 1 ? name : $"{name} {Work.Clean(clip.name)}";
                    list.Add(Recording.From(frames, fps, map, called, false, f =>
                    {
                        if (f < 0) return rest;
                        clip.SampleAnimation(body, Mathf.Min(f / fps, clip.length));
                        for (int i = 0; i < joints.Length; i++) all[i] = joints[i].position;
                        return all;
                    }));
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(body); }
            return list;
        }

        /// <summary>Saves a movement with good settings. A file you add again keeps the settings you made.</summary>
        public static Movement Store(Recording r, MoveKind? kind = null)
        {
            if (r.fps > 61f) r = r.At(60f);
            if (r.Seconds > k_LongestSeconds)
            {
                int keep = Mathf.RoundToInt(k_LongestSeconds * r.fps);
                Array.Resize(ref r.at, keep * Recording.Joints);
                r.frames = keep;
                Debug.Log($"2D Mocap: {r.name} is very long, so only its first {k_LongestSeconds / 60f:0} minutes were taken.");
            }
            Work.Need(Work.Movements);
            string path = $"{Work.Movements}/{Work.Clean(r.name)}.asset";
            var movement = AssetDatabase.LoadAssetAtPath<Movement>(path);
            bool isNew = movement == null;
            if (isNew) movement = ScriptableObject.CreateInstance<Movement>();
            bool changed = isNew || movement.recording.frames != r.frames;
            movement.recording = r;
            if (changed) movement.settings = Flattener.Suggest(r, kind);
            if (isNew) AssetDatabase.CreateAsset(movement, path);
            EditorUtility.SetDirty(movement);
            AssetDatabase.SaveAssetIfDirty(movement);
            return movement;
        }
    }

    /// <summary>A movement has thousands of numbers. The Inspector shows a button instead.</summary>
    [CustomEditor(typeof(Movement))]
    class MovementInspector : Editor
    {
        public override void OnInspectorGUI()
        {
            var m = (Movement)target;
            EditorGUILayout.LabelField($"{m.recording.Seconds:0.0} seconds of mocap");
            if (GUILayout.Button("Open in 2D Mocap", GUILayout.Height(28f))) MocapWindow.Open().Show(m);
        }
    }

    [CustomEditor(typeof(Drawing))]
    class DrawingInspector : Editor
    {
        public override void OnInspectorGUI()
        {
            if (GUILayout.Button("Open in 2D Mocap", GUILayout.Height(28f))) MocapWindow.Open().Show((Drawing)target);
        }
    }
}
