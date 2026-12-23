using System;
using System.Collections.Generic;
using Metroidvania.Movement;

namespace Mocap2D
{
    /// <summary>One attack of the toolkit and how long its parts last, in seconds.</summary>
    struct Blow
    {
        public string trigger, name;
        public float windup, strike, recovery;
        public float Seconds => windup + strike + recovery;
    }

    /// <summary>Works out which movement is for what: first what you chose, then the names, then the kind of movement.</summary>
    static class Casting
    {
        public static string Key(AnimatedKind kind, string role) => kind + "/" + role;

        public static Dictionary<string, Movement> Fill(AnimatedKind kind, List<AnimationRole> roles, List<Movement> movements, List<Cast> chosen, Func<Movement, string> nameOf)
        {
            var result = new Dictionary<string, Movement>();
            var used = new HashSet<Movement>();
            var open = new List<AnimationRole>();
            foreach (var r in roles)
            {
                string key = Key(kind, r.id);
                var c = chosen.Find(x => x.role == key);
                if (c == null) { open.Add(r); continue; }
                if (c.movement == null) continue; // left out on purpose
                result[r.id] = c.movement;
                used.Add(c.movement);
            }
            var free = new Dictionary<string, Movement>();
            foreach (var m in movements) if (!used.Contains(m)) free[nameOf(m)] = m;
            foreach (var pair in AnimationPlan.Guess(open, free.Keys)) { result[pair.Key] = free[pair.Value]; used.Add(free[pair.Value]); }
            // The important ones that are still open take a movement of the right kind.
            foreach (var r in open)
            {
                if (!r.important || result.ContainsKey(r.id)) continue;
                foreach (var kindOf in KindsFor(r))
                {
                    var m = movements.Find(x => x.settings.kind == kindOf && !used.Contains(x));
                    // One attack may do for several until there are more.
                    if (m == null && r.IsAttack) m = movements.Find(x => x.settings.kind == kindOf);
                    if (m == null) continue;
                    result[r.id] = m;
                    used.Add(m);
                    break;
                }
            }
            return result;
        }

        static MoveKind[] KindsFor(AnimationRole r)
        {
            if (r.IsAttack) return new[] { MoveKind.Attack };
            switch (r.id)
            {
                case "idle": return new[] { MoveKind.Idle };
                case "run": return new[] { MoveKind.Run, MoveKind.Walk };
                case "jump": return new[] { MoveKind.Jump };
                default: return Array.Empty<MoveKind>();
            }
        }

        /// <summary>What to type when looking for this movement in a mocap library.</summary>
        public static string SearchFor(AnimationRole r)
        {
            if (r.IsAttack) return "sword attack";
            switch (r.id)
            {
                case "idle": return "idle";
                case "run": return "run";
                case "jump": case "airjump": return "jump";
                case "fall": case "air": case "glide": return "falling idle";
                case "land": return "landing";
                case "dash": return "dodge";
                case "wallslide": case "cling": return "climbing idle";
                case "walljump": return "jump";
                case "ledgehang": case "swing": case "zipline": return "hanging idle";
                case "ledgeclimb": return "climbing up";
                case "climb": return "climbing ladder";
                case "rope": return "climbing rope";
                case "groundpound": return "jump attack";
                case "swim": return "swimming";
                case "hurt": case "parried": return "hit reaction";
                case "stunned": return "stunned";
                case "slide": return "running slide";
                case "parry": return "block";
                case "death": return "death";
                case "asleep": return "sleeping idle";
                case "hidden": return "crouch idle";
                case "roar": return "roar";
                case "charge": return "power up";
                case "superdash": return "flying";
                case "grapple": return "hanging";
                default: return r.id.StartsWith("phase", StringComparison.Ordinal) ? "power up" : r.label.ToLowerInvariant();
            }
        }

        /// <summary>The settings with which a movement lasts exactly as long as an attack of the toolkit, and hits at the same moment.</summary>
        public static MotionSettings Timed(Movement m, Blow blow, Body body)
        {
            var s = m.settings.Copy();
            if (blow.Seconds < 0.05f) return s;
            s.loop = false;
            if (s.HasHit)
            {
                s.timing = true;
                s.windup = blow.windup;
                s.strike = blow.strike;
                s.recovery = blow.recovery;
            }
            else s.speed = Math.Min(4f, Math.Max(0.25f, s.speed * Flattener.Flatten(m.recording, s, body).Seconds / blow.Seconds));
            return s;
        }

        const float k_Fastest = 2.2f, k_Slowest = 0.5f; // beyond this, legs look like a sped-up film

        /// <summary>Walking or running at the speed the game moves the body. <paramref name="slides"/> = it's too far off to match.</summary>
        public static MotionSettings Paced(Movement m, float speed, Body body, float scale, out bool slides)
        {
            slides = false;
            var s = m.settings.Copy();
            float ground = Math.Abs(Flattener.Flatten(m.recording, s, body).groundSpeed) * scale;
            if (!s.loop || ground < 0.1f || speed < 0.1f) return s;
            float want = speed / ground, can = Math.Min(k_Fastest, Math.Max(k_Slowest, want));
            slides = Math.Abs(want - can) > 0.01f;
            s.speed = Math.Min(4f, Math.Max(0.25f, s.speed * can));
            return s;
        }
    }
}
