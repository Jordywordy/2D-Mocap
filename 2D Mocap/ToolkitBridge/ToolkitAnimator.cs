using System.Collections.Generic;
using System.Linq;
using Metroidvania.Movement;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Mocap2D
{
    /// <summary>Builds the Animator that the toolkit's hero, enemies and bosses talk to. It works like the one from the toolkit's own Animation Setup.</summary>
    static class ToolkitAnimator
    {
        const AnimatorConditionMode More = AnimatorConditionMode.Greater, Less = AnimatorConditionMode.Less, Equal = AnimatorConditionMode.Equals, Not = AnimatorConditionMode.NotEqual, Yes = AnimatorConditionMode.If, No = AnimatorConditionMode.IfNot;
        const float Moving = 0.1f;
        // A puppet can blend from one pose to the next, unlike pictures.
        const float Blend = 0.07f;

        public static AnimatorController Build(string path, AnimatedKind kind, List<AnimationRole> roles, Dictionary<string, AnimationClip> clips)
        {
            var c = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if (c == null) c = AnimatorController.CreateAnimatorControllerAtPath(path);
            else
            {
                // The file stays, so everything that uses it stays connected.
                c.layers = new AnimatorControllerLayer[0];
                c.parameters = new AnimatorControllerParameter[0];
                foreach (var part in AssetDatabase.LoadAllAssetsAtPath(path)) if (part != null && part != c) Object.DestroyImmediate(part, true);
                c.AddLayer("Moves");
            }
            void Add(string p, AnimatorControllerParameterType type) { if (!string.IsNullOrEmpty(p) && c.parameters.All(x => x.name != p)) c.AddParameter(p, type); }
            Add("Speed", AnimatorControllerParameterType.Float);
            if (kind != AnimatedKind.Boss)
            {
                c.AddParameter(new AnimatorControllerParameter { name = "Grounded", type = AnimatorControllerParameterType.Bool, defaultBool = true });
                c.AddParameter(new AnimatorControllerParameter { name = "State", type = AnimatorControllerParameterType.Int, defaultInt = kind == AnimatedKind.Enemy ? (int)EnemyState.Idle : (int)MovementState.Grounded });
            }
            if (kind == AnimatedKind.Hero)
            {
                Add("VerticalSpeed", AnimatorControllerParameterType.Float);
                Add("OnRope", AnimatorControllerParameterType.Bool);
            }
            // Also those without a movement: setting one that's missing fills the Console with warnings.
            foreach (var r in roles) Add(r.trigger, AnimatorControllerParameterType.Trigger);
            Moves(c, kind, roles, clips);
            Actions(c, kind, roles, clips);
            EditorUtility.SetDirty(c);
            return c;
        }

        static void Moves(AnimatorController c, AnimatedKind kind, List<AnimationRole> roles, Dictionary<string, AnimationClip> clips)
        {
            var sm = c.layers[0].stateMachine;
            var states = new Dictionary<string, AnimatorState>();
            int n = 0;
            foreach (var r in roles)
            {
                if (r.trigger.Length > 0 || !clips.TryGetValue(r.id, out var clip)) continue;
                bool ground = r.id == "idle" || r.id == "run";
                var s = sm.AddState(r.id == "death" ? "Death" : r.label, ground ? new Vector3(300f, r.id == "idle" ? 0f : 90f) : new Vector3(620f + 240f * (n / 8), 70f * (n++ % 8)));
                s.motion = clip;
                states[r.id] = s;
            }
            if (states.Count == 0) return;
            AnimatorState Get(string id) => states.TryGetValue(id, out var s) ? s : null;
            var idle = Get("idle") ?? states.Values.First();
            var run = Get("run");
            sm.defaultState = idle;

            const int ground0 = (int)MovementState.Grounded;
            if (run != null && run != idle)
            {
                if (kind == AnimatedKind.Hero) Link(idle.AddTransition(run), ("Speed", More, Moving), ("State", Equal, ground0));
                else Link(idle.AddTransition(run), ("Speed", More, Moving));
                Link(run.AddTransition(idle), ("Speed", Less, Moving));
            }

            if (kind == AnimatedKind.Hero)
            {
                foreach (var id in new[] { "climb", "rope" })
                {
                    var s = Get(id);
                    if (s == null) continue;
                    // Forwards going up, still when the hero is, backwards going down.
                    s.speed = 0.2f;
                    s.speedParameter = "VerticalSpeed";
                    s.speedParameterActive = true;
                }
                foreach (var r in roles)
                {
                    if (r.state <= ground0) continue;
                    var shown = AnimationPlan.Shown(roles, r, x => states.ContainsKey(x.id));
                    var to = shown != null ? states[shown.id] : idle;
                    if (r.id == "climb") Link(FromAny(sm, to), ("State", Equal, r.state), ("OnRope", No, 0f));
                    else if (r.id == "rope") Link(FromAny(sm, to), ("State", Equal, r.state), ("OnRope", Yes, 0f));
                    else Link(FromAny(sm, to), ("State", Equal, r.state));
                }
                foreach (var kv in states)
                {
                    if (kv.Value == idle || kv.Value == run) continue;
                    if (run != null) Link(kv.Value.AddTransition(run), ("State", Equal, ground0), ("Speed", More, Moving));
                    Link(kv.Value.AddTransition(idle), run != null ? new[] { ("State", Equal, (float)ground0), ("Speed", Less, Moving) } : new[] { ("State", Equal, (float)ground0) });
                }
                return;
            }

            foreach (var kv in states)
            {
                var r = AnimationPlan.Find(roles, kv.Key);
                if (kv.Value == idle || kv.Value == run || r == null) continue;
                if (r.id == "air")
                {
                    foreach (var from in new[] { idle, run }) if (from != null) Link(from.AddTransition(kv.Value), ("Grounded", No, 0f));
                    Link(kv.Value.AddTransition(idle), ("Grounded", Yes, 0f));
                }
                else if (r.id != "death" && r.state >= 0) // the enemy plays Death by itself
                {
                    Link(FromAny(sm, kv.Value), ("State", Equal, r.state));
                    Link(kv.Value.AddTransition(idle), ("State", Not, r.state));
                }
            }
        }

        /// <summary>Attacks and other one-time animations are on a layer of their own, so they show whatever the legs are doing.</summary>
        static void Actions(AnimatorController c, AnimatedKind kind, List<AnimationRole> roles, Dictionary<string, AnimationClip> clips)
        {
            var list = roles.Where(r => r.trigger.Length > 0 && clips.ContainsKey(r.id)).ToList();
            if (list.Count == 0) return;
            c.AddLayer("Actions");
            var layers = c.layers; // a copy: changes only count once it's put back
            layers[1].defaultWeight = 1f;
            c.layers = layers;
            var sm = c.layers[1].stateMachine;
            var none = sm.AddState("Nothing", new Vector3(300f, 0f));
            sm.defaultState = none;
            for (int i = 0; i < list.Count; i++)
            {
                var r = list[i];
                var s = sm.AddState(r.label, new Vector3(620f, 70f * i));
                s.motion = clips[r.id];
                var start = FromAny(sm, s);
                start.canTransitionToSelf = true;
                Link(start, (r.trigger, Yes, 0f));
                start.duration = 0.03f;
                if (r.stays) continue;
                var end = s.AddTransition(none);
                end.hasExitTime = true;
                end.hasFixedDuration = true;
                end.duration = 0.1f;
                end.exitTime = 1f;
                if (r.onlyIn != null) Link(s.AddTransition(none), r.onlyIn.Select(x => ("State", Not, (float)x)).ToArray());
                if (r.id == "land") Link(s.AddTransition(none), ("Speed", More, Moving));
                if (kind == AnimatedKind.Enemy)
                    foreach (var stop in new[] { EnemyState.Staggered, EnemyState.Dying, EnemyState.Frozen }) Link(s.AddTransition(none), ("State", Equal, (float)stop));
            }
        }

        static AnimatorStateTransition FromAny(AnimatorStateMachine sm, AnimatorState to)
        {
            var t = sm.AddAnyStateTransition(to);
            t.canTransitionToSelf = false;
            return t;
        }

        static void Link(AnimatorStateTransition t, params (string param, AnimatorConditionMode mode, float value)[] conditions)
        {
            t.hasExitTime = false;
            t.hasFixedDuration = true;
            t.duration = Blend;
            foreach (var (param, mode, value) in conditions) t.AddCondition(mode, value, param);
        }
    }
}
