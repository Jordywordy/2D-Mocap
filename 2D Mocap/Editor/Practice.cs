using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Mocap2D
{
    /// <summary>
    /// Starts the practice room. Unity plays an empty scene of the tool for once, so your own scene isn't touched and is
    /// back as it was when you stop.
    /// </summary>
    [InitializeOnLoad]
    static class Practice
    {
        const string k_Who = "Mocap2D.Practice", k_Before = "Mocap2D.Practice.Before";

        static Practice() { EditorApplication.playModeStateChanged += Changed; }

        public static void Go(Drawing d, List<Movement> movements)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { EditorUtility.DisplayDialog("2D Mocap", "Unity is already playing. Press the Play button to stop, then try again.", "OK"); return; }
            if (EditorUtility.scriptCompilationFailed) { EditorUtility.DisplayDialog("2D Mocap", "Unity can't play now, because a script in your project has an error. The Console shows which one, in red.", "OK"); return; }
            string scene = Work.Art("Practice room.unity");
            var room = scene == null ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(scene);
            if (room == null) { EditorUtility.DisplayDialog("2D Mocap", "The practice room is missing from the tool's Art folder. Import the tool again to get it back.", "OK"); return; }
            try
            {
                CharacterMaker.MakeCharacter(d);
                for (int i = 0; i < movements.Count; i++)
                {
                    EditorUtility.DisplayProgressBar("2D Mocap", $"Getting {movements[i].name} ready", i / (float)movements.Count);
                    if (movements[i].recording.frames > 1) CharacterMaker.MakeClip(d, movements[i]);
                }
            }
            finally { EditorUtility.ClearProgressBar(); }
            // Your project may already have a scene that it always starts with.
            SessionState.SetString(k_Before, EditorSceneManager.playModeStartScene != null ? AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene) : "");
            SessionState.SetString(k_Who, AssetDatabase.GetAssetPath(d));
            EditorSceneManager.playModeStartScene = room;
            EditorApplication.isPlaying = true;
        }

        static void Changed(PlayModeStateChange now)
        {
            string who = SessionState.GetString(k_Who, "");
            if (who.Length == 0) return;
            if (now == PlayModeStateChange.EnteredPlayMode) Fill(AssetDatabase.LoadAssetAtPath<Drawing>(who));
            else if (now == PlayModeStateChange.EnteredEditMode)
            {
                string before = SessionState.GetString(k_Before, "");
                EditorSceneManager.playModeStartScene = before.Length > 0 ? AssetDatabase.LoadAssetAtPath<SceneAsset>(before) : null;
                SessionState.EraseString(k_Who);
                SessionState.EraseString(k_Before);
            }
        }

        static void Fill(Drawing d)
        {
            if (d == null || d.character == null) return;
            var go = new GameObject("Practice room");
            go.SetActive(false);
            var room = go.AddComponent<PracticeRoom>();
            room.character = d.character;
            room.tall = d.tall;
            var body = Body.Of(d);
            foreach (var m in Work.All<Movement>())
            {
                if (m.recording.frames < 2) continue;
                var flat = Flattener.Flatten(m.recording, m.settings, body);
                var move = new PracticeMove { name = Work.Clean(m.name), kind = m.settings.kind, loop = flat.loop, speed = flat.groundSpeed, seconds = flat.Seconds, hits = flat.hitFrom >= 0f };
                if (m.settings.kind == MoveKind.Jump && Flattener.FindJump(m.recording, m.settings.from, m.settings.to, out int leaves, out _, out int lands))
                {
                    move.leaves = flat.FrameOf(leaves) / flat.fps;
                    move.lands = flat.FrameOf(lands) / flat.fps;
                }
                room.moves.Add(move);
            }
            go.SetActive(true);
        }
    }
}
