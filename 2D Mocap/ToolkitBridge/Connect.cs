using System.Collections.Generic;
using System.Linq;
using Metroidvania.Movement;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Mocap2D
{
    /// <summary>Puts a character on a hero, an enemy or a boss of the toolkit.</summary>
    static class Connect
    {
        /// <summary>What's selected, or what it's a part of, when the toolkit moves it.</summary>
        public static GameObject Find(GameObject from, out AnimatedKind kind)
        {
            kind = AnimatedKind.Hero;
            if (from == null) return null;
            var hero = from.GetComponentInParent<MetroidvaniaCharacter2D>(true);
            if (hero == null) hero = from.GetComponentInChildren<MetroidvaniaCharacter2D>(true);
            if (hero != null) return hero.gameObject;
            var enemy = from.GetComponentInParent<Enemy>(true);
            if (enemy == null) enemy = from.GetComponentInChildren<Enemy>(true);
            if (enemy != null) { kind = AnimatedKind.Enemy; return enemy.gameObject; }
            var boss = from.GetComponentInParent<Boss>(true);
            if (boss == null) boss = from.GetComponentInChildren<Boss>(true);
            if (boss != null) { kind = AnimatedKind.Boss; return boss.gameObject; }
            return null;
        }

        // ---------------------------------------------------------------- what it can do

        /// <summary>Its animations. With <paramref name="keep"/>, attacks that have no Animator trigger yet get one in their profile.</summary>
        public static List<AnimationRole> Roles(AnimatedKind kind, GameObject target, bool keep, List<Blow> blows)
        {
            blows.Clear();
            IEnumerable<(string, string, float)> Attacks() => blows.Select(b => (b.trigger, b.name, b.Seconds));
            switch (kind)
            {
                case AnimatedKind.Enemy:
                    var enemy = target != null ? target.GetComponent<Enemy>() : null;
                    EnemyBlows(enemy != null ? enemy.profile : null, keep, blows);
                    return AnimationPlan.Enemy(Attacks());
                case AnimatedKind.Boss:
                    var boss = target != null ? target.GetComponent<Boss>() : null;
                    var p = boss != null ? boss.profile : null;
                    BossBlows(p, keep, blows);
                    return AnimationPlan.Boss(Attacks(), p != null ? p.roarTrigger : "Roar",
                        p != null ? p.phases.Where(x => x != null).Select(x => x.animatorTrigger).Where(t => !string.IsNullOrEmpty(t)).Distinct() : new[] { "Phase" }, p != null ? p.deathTrigger : "Die");
                default:
                    var combat = target != null ? target.GetComponentInChildren<CombatController>(true) : null;
                    HeroBlows(combat != null ? combat.attacks : null, blows);
                    return AnimationPlan.Hero(Attacks());
            }
        }

        static void HeroBlows(AttackSet set, List<Blow> blows)
        {
            var seen = new HashSet<AttackDefinition>();
            void Add(AttackDefinition a)
            {
                for (; a != null && seen.Add(a); a = a.next)
                    if (string.IsNullOrEmpty(a.animatorState)) blows.Add(new Blow { trigger = a.animatorTrigger, name = string.IsNullOrEmpty(a.displayName) ? a.name : a.displayName, windup = a.startup, strike = a.active, recovery = a.recovery });
            }
            if (set != null)
            {
                foreach (var a in new[] { set.side, set.up, set.down, set.airSide, set.upForward, set.downForward }) Add(a);
                if (set.charged != null) foreach (var c in set.charged) Add(c?.attack);
            }
            if (blows.Count == 0) blows.Add(new Blow { trigger = "Attack", name = "Attack" });
        }

        static void EnemyBlows(EnemyProfile p, bool keep, List<Blow> blows)
        {
            if (p == null || p.attacks == null) return;
            if (keep) Undo.RecordObject(p, "Connect the character");
            var used = new HashSet<string>(p.attacks.Where(a => a != null).Select(a => a.animatorTrigger));
            for (int i = 0; i < p.attacks.Count; i++)
            {
                var a = p.attacks[i];
                if (a == null) continue;
                string trigger = string.IsNullOrEmpty(a.animatorTrigger) ? Free(AnimationPlan.TriggerFrom(a.name, "Attack"), used) : a.animatorTrigger;
                if (keep) a.animatorTrigger = trigger;
                blows.Add(new Blow { trigger = trigger, name = string.IsNullOrEmpty(a.name) ? $"Attack {i + 1}" : a.name, windup = a.windup, strike = a.active, recovery = a.recovery });
            }
            if (keep) EditorUtility.SetDirty(p);
        }

        static void BossBlows(BossProfile p, bool keep, List<Blow> blows)
        {
            if (p == null) return;
            if (keep) Undo.RecordObject(p, "Connect the character");
            var used = new HashSet<string> { p.roarTrigger, p.deathTrigger, "Stunned", "Parried" };
            foreach (var ph in p.phases) if (ph != null) { used.Add(ph.animatorTrigger); foreach (var m in ph.moves) if (m != null) used.Add(m.animatorTrigger); }
            var byName = new Dictionary<string, string>(); // the same move in two phases shares its animation
            foreach (var ph in p.phases)
            {
                if (ph == null) continue;
                foreach (var m in ph.moves)
                {
                    if (m == null) continue;
                    string label = string.IsNullOrEmpty(m.name) ? ObjectNames.NicifyVariableName(m.GetType().Name) : m.name, trigger = m.animatorTrigger;
                    if (string.IsNullOrEmpty(trigger) && !byName.TryGetValue(label, out trigger)) byName[label] = trigger = Free(AnimationPlan.TriggerFrom(label, "Move"), used);
                    if (keep) m.animatorTrigger = trigger;
                    blows.Add(new Blow { trigger = trigger, name = label });
                }
            }
            if (keep) EditorUtility.SetDirty(p);
        }

        static string Free(string wish, HashSet<string> used)
        {
            string name = wish;
            for (int i = 2; !used.Add(name); i++) name = wish + i;
            return name;
        }

        /// <summary>How fast the game moves it, in meters a second. 0 = not known.</summary>
        public static float SpeedOf(AnimatedKind kind, GameObject target, MoveKind movement)
        {
            if (target == null) return 0f;
            if (kind == AnimatedKind.Hero) { var p = target.GetComponent<MetroidvaniaCharacter2D>().profile; return p != null ? p.maxRunSpeed : 0f; }
            if (kind == AnimatedKind.Enemy) { var p = target.GetComponent<Enemy>().profile; return p == null ? 0f : movement == MoveKind.Run && p.chaseSpeed > 0f ? p.chaseSpeed : p.walkSpeed; }
            return 0f;
        }

        /// <summary>The bottom and height of its body, measured from the object itself.</summary>
        public static bool BodyOf(GameObject target, out float feet, out float tall)
        {
            feet = tall = 0f;
            if (target == null) return false;
            foreach (var c in target.GetComponents<Collider2D>())
            {
                if (c.isTrigger) continue;
                switch (c)
                {
                    case CapsuleCollider2D a: feet = a.offset.y - a.size.y * 0.5f; tall = a.size.y; return true;
                    case BoxCollider2D b: feet = b.offset.y - b.size.y * 0.5f; tall = b.size.y; return true;
                    case CircleCollider2D d: feet = d.offset.y - d.radius; tall = d.radius * 2f; return true;
                }
            }
            return false;
        }

        // ---------------------------------------------------------------- putting it on

        public struct Wishes
        {
            public bool exactAttacks, matchFeet, fitBody;
            public Outfit outfit;
        }

        /// <summary>Makes everything and puts it on. Doing it again brings it up to date. Returns what to say about it.</summary>
        public static string Put(Drawing d, AnimatedKind kind, GameObject target, List<Movement> movements, Wishes wish)
        {
            var blows = new List<Blow>();
            var roles = Roles(kind, target, true, blows);
            var cast = Casting.Fill(kind, roles, movements, d.casts, m => m.name);
            if (cast.Count == 0) return null;
            bool measured = BodyOf(target, out float feet, out float tall);
            float scale = wish.fitBody && measured && tall > 0.05f ? tall / d.tall : 1f;
            string whose = Work.Clean(target.name), notes = "";
            var clips = new Dictionary<string, AnimationClip>();
            Sprite standing;
            RuntimeAnimatorController controller;
            try
            {
                CharacterMaker.MakeCharacter(d);
                var body = Body.Of(d);
                int n = 0;
                foreach (var pair in cast)
                {
                    var role = AnimationPlan.Find(roles, pair.Key);
                    var m = pair.Value;
                    EditorUtility.DisplayProgressBar("2D Mocap", $"{target.name}: {role.label}", n++ / (float)cast.Count);
                    // An animation that is only right for this one gets its own file.
                    if (role.IsAttack && wish.exactAttacks && blows.Find(b => b.trigger == role.trigger) is Blow blow && blow.Seconds >= 0.05f)
                        clips[role.id] = CharacterMaker.MakeClip(d, m, Casting.Timed(m, blow, body), $"{whose} - {role.trigger}");
                    else if (role.id == "run" && wish.matchFeet && SpeedOf(kind, target, m.settings.kind) is float speed && speed > 0f)
                    {
                        clips[role.id] = CharacterMaker.MakeClip(d, m, Casting.Paced(m, speed, body, scale, out bool slides), $"{whose} - {m.name}");
                        if (slides) notes += $" It moves {speed:0.#} meters a second, which is too far from {m.name} to match fully, so its feet slide a little. A sprint or another speed fits better.";
                    }
                    else clips[role.id] = CharacterMaker.MakeClip(d, m);
                }
                controller = ToolkitAnimator.Build($"{CharacterMaker.FolderOf(d)}/{Work.Clean(d.name)} for {whose}.controller", kind, roles, clips);
                cast.TryGetValue("idle", out var first);
                standing = CharacterMaker.Standing(d, first != null ? first : cast.Values.First(), wish.outfit);
            }
            finally { EditorUtility.ClearProgressBar(); }

            if (EditorUtility.IsPersistent(target))
            {
                // A prefab is changed in the file itself.
                string path = AssetDatabase.GetAssetPath(target);
                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    PutOn(d, kind, Find(root, out _), controller, standing, wish.outfit, scale, measured ? feet : 0f, false);
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
            else
            {
                Undo.IncrementCurrentGroup();
                Undo.SetCurrentGroupName("Put " + d.name + " on " + target.name);
                int group = Undo.GetCurrentGroup();
                PutOn(d, kind, target, controller, standing, wish.outfit, scale, measured ? feet : 0f, true);
                Undo.CollapseUndoOperations(group);
                UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(target.scene);
                if (PrefabUtility.IsPartOfPrefabInstance(target)) notes += " It's only on this one in the scene. For all of its kind, choose the prefab in the Project window instead.";
            }
            AssetDatabase.SaveAssets();
            return $"{d.name} is on {target.name}, with {clips.Count} of {roles.Count} animations.{notes}";
        }

        static void PutOn(Drawing d, AnimatedKind kind, GameObject target, RuntimeAnimatorController controller, Sprite standing, Outfit outfit, float scale, float feet, bool undo)
        {
            void Change(Object o) { if (undo) Undo.RecordObject(o, "Connect"); }
            T Need<T>(GameObject go) where T : Component
            {
                var c = go.GetComponent<T>();
                return c != null ? c : undo ? Undo.AddComponent<T>(go) : go.AddComponent<T>();
            }

            var before = target.GetComponentInChildren<StandIn>(true);
            var art = before != null && before.picture != null ? before.picture : PictureOf(kind, target);
            if (art == null)
            {
                var visual = new GameObject("Visual");
                if (undo) Undo.RegisterCreatedObjectUndo(visual, "Connect");
                visual.transform.SetParent(target.transform, false);
                art = visual.AddComponent<SpriteRenderer>();
                if (target.TryGetComponent<MovementJuice>(out var feel) && feel.visual == null) { Change(feel); feel.visual = visual.transform; }
            }

            GameObject puppet = null;
            if (before != null)
            {
                if (PrefabUtility.GetCorrespondingObjectFromOriginalSource(before.gameObject) == d.character) puppet = before.gameObject;
                // Another character that was put here earlier. One that belongs to a prefab can only be switched off.
                else if (PrefabUtility.IsPartOfPrefabInstance(before.transform.parent) && !PrefabUtility.IsAddedGameObjectOverride(before.gameObject)) { Change(before.gameObject); before.gameObject.SetActive(false); }
                else if (undo) Undo.DestroyObjectImmediate(before.gameObject);
                else Object.DestroyImmediate(before.gameObject);
            }
            if (puppet == null)
            {
                puppet = (GameObject)PrefabUtility.InstantiatePrefab(d.character, art.transform);
                if (undo) Undo.RegisterCreatedObjectUndo(puppet, "Connect");
            }

            // The placeholder was a stretched, coloured shape. The character has its own size and colours, and stands on its feet.
            Change(art);
            art.sprite = standing;
            art.color = Color.white;
            art.flipX = false;
            Change(art.transform);
            Change(puppet.transform);
            puppet.transform.localRotation = Quaternion.identity;
            if (art.transform != target.transform)
            {
                art.transform.localScale = new Vector3(scale, scale, 1f);
                art.transform.localPosition = new Vector3(0f, feet, art.transform.localPosition.z);
                puppet.transform.localPosition = Vector3.zero;
                puppet.transform.localScale = Vector3.one;
            }
            else
            {
                puppet.transform.localPosition = new Vector3(0f, feet, 0f);
                puppet.transform.localScale = new Vector3(scale, scale, 1f);
            }
            var sorting = Need<SortingGroup>(puppet);
            Change(sorting);
            sorting.sortingLayerID = art.sortingLayerID;
            sorting.sortingOrder = art.sortingOrder;

            // An Animator that showed pictures would go on changing the hidden one.
            foreach (var old in target.GetComponentsInChildren<Animator>(true))
                if (!old.transform.IsChildOf(puppet.transform) && art.transform.IsChildOf(old.transform)) { Change(old); old.enabled = false; EditorUtility.SetDirty(old); }

            var animator = puppet.GetComponent<Animator>();
            Change(animator);
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            var instead = Need<StandIn>(puppet);
            Change(instead);
            instead.picture = art;
            instead.usual = standing;
            var character = puppet.GetComponent<MocapCharacter>();
            Change(character);
            character.outfit = outfit != null ? outfit.name : "";

            var said = new List<Object> { art, art.transform, puppet, puppet.transform, sorting, animator, instead, character };
            if (kind == AnimatedKind.Hero)
            {
                var bridge = Need<MovementAnimatorBridge>(target);
                Change(bridge);
                bridge.animator = animator;
                said.Add(bridge);
                var combat = target.GetComponentInChildren<CombatController>(true);
                if (combat != null) { Change(combat); combat.animator = animator; said.Add(combat); }
#if MOCAP_WEAPONS
                // What's held changes with the weapon the player equips.
                var held = d.extras.Find(x => !x.hidden && !x.swings && x.picture != null && x.part == Part.NearHand);
                if (held != null)
                    foreach (var r in puppet.GetComponentsInChildren<SpriteRenderer>(true))
                        if (r.name == CharacterMaker.k_Extra + held.name) { said.Add(Need<WeaponInHand>(r.gameObject)); break; }
#endif
            }
            else if (target.TryGetComponent<Enemy>(out var enemy)) { Change(enemy); enemy.animator = animator; enemy.art = art; said.Add(enemy); }
            else if (target.TryGetComponent<Boss>(out var boss)) { Change(boss); boss.animator = animator; boss.art = art; boss.artFacesRight = true; said.Add(boss); }
            foreach (var o in said)
            {
                EditorUtility.SetDirty(o);
                if (PrefabUtility.IsPartOfPrefabInstance(o)) PrefabUtility.RecordPrefabInstancePropertyModifications(o);
            }
        }

        static SpriteRenderer PictureOf(AnimatedKind kind, GameObject target)
        {
            if (target.TryGetComponent<Enemy>(out var e) && e.art != null) return e.art;
            if (target.TryGetComponent<Boss>(out var b) && b.art != null) return b.art;
            if (kind == AnimatedKind.Hero && target.TryGetComponent<MovementJuice>(out var feel) && feel.visual != null)
            {
                var shown = feel.visual.GetComponentInChildren<SpriteRenderer>(true);
                if (shown != null) return shown;
            }
            return target.GetComponentInChildren<SpriteRenderer>(true);
        }

        /// <summary>Whether a character made with this tool is on it already.</summary>
        public static bool IsOn(GameObject target) => target != null && target.GetComponentInChildren<StandIn>(true) != null;
    }
}
