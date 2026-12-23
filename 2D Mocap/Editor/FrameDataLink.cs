using System;
using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Mocap2D
{
    /// <summary>
    /// Hands an attack over to the separate Frame Data tool, with its hit boxes already on the weapon. The tool is found
    /// by name, so 2D Mocap also works without it.
    /// </summary>
    static class FrameDataLink
    {
        static Type s_Attack;
        static bool s_Looked;

        public static bool There
        {
            get
            {
                if (s_Looked) return s_Attack != null;
                s_Looked = true;
                foreach (var a in AppDomain.CurrentDomain.GetAssemblies()) if (a.GetName().Name == "FrameDataTool") s_Attack = a.GetType("FrameDataTool.FrameAttack");
                return s_Attack != null;
            }
        }

        /// <summary>Makes an attack from saved pictures, or brings one up to date. Boxes that you drew are kept.</summary>
        public static UnityEngine.Object Make(Drawing d, Movement movement, AnimationClip pictures, float fps)
        {
            if (!There) return null;
            const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance;
            var list = s_Attack.GetField("pictures", all);
            var pictureType = list?.FieldType.IsGenericType == true ? list.FieldType.GetGenericArguments()[0] : null;
            var boxes = pictureType?.GetField("boxes", all);
            var boxType = boxes?.FieldType.IsGenericType == true ? boxes.FieldType.GetGenericArguments()[0] : null;
            if (boxType == null) { Debug.LogWarning("2D Mocap: this version of Frame Data is built in another way, so the attack has to be made there: drag the picture animation into its window."); return null; }

            string path = AssetDatabase.GetAssetPath(pictures).Replace(" pictures.anim", " attack.asset");
            var attack = AssetDatabase.LoadAssetAtPath(path, s_Attack) as ScriptableObject;
            bool isNew = attack == null;
            if (isNew) attack = ScriptableObject.CreateInstance(s_Attack);
            var had = (IList)list.GetValue(attack);

            var body = Body.From(d.parts, d.tall);
            var m = Flattener.Flatten(movement.recording, movement.settings, body);
            var extras = new ExtraMotion(d, body, m);
            var weapon = d.extras.Find(x => !x.hidden && !x.swings && Parts.IsHand((int)x.part));
            var sprites = new List<Sprite>();
            foreach (var b in AnimationUtility.GetObjectReferenceCurveBindings(pictures)) foreach (var key in AnimationUtility.GetObjectReferenceCurve(pictures, b)) if (key.value is Sprite s) sprites.Add(s);

            // The same number of pictures: only the pictures are new. Otherwise the boxes wouldn't fit any more.
            bool keep = !isNew && had.Count == sprites.Count;
            if (!keep) had.Clear();
            int shown = 0;
            for (int i = 0; i < sprites.Count; i++)
            {
                object p = keep ? had[i] : Activator.CreateInstance(pictureType);
                int until = Mathf.Max(shown + 1, Mathf.RoundToInt((i + 1) * 60f / fps));
                pictureType.GetField("sprite", all)?.SetValue(p, sprites[i]);
                pictureType.GetField("hold", all)?.SetValue(p, until - shown);
                shown = until;
                if (keep) continue;
                float time = i / fps;
                if (m.hitFrom >= 0f && time < m.hitTo + 0.001f && time + 1f / fps > m.hitFrom)
                {
                    int f = Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp(time, m.hitFrom, m.hitTo) * m.fps), 0, m.frames - 1);
                    Vector2 a, b;
                    if (weapon != null) { a = extras.PointOf(weapon, f, weapon.grip); b = extras.PointOf(weapon, f, weapon.tip); }
                    else a = b = Fist(d, body, m, f);
                    object box = Activator.CreateInstance(boxType);
                    boxType.GetField("name", all)?.SetValue(box, weapon != null ? weapon.name : "Fist");
                    boxType.GetField("center", all)?.SetValue(box, (a + b) * 0.5f);
                    boxType.GetField("size", all)?.SetValue(box, new Vector2((b - a).magnitude + d.tall * 0.15f, d.tall * 0.16f));
                    boxType.GetField("angle", all)?.SetValue(box, weapon != null ? Angles.Of(b - a) : 0f);
                    ((IList)boxes.GetValue(p)).Add(box);
                }
                had.Add(p);
            }
            s_Attack.GetField("animation", all)?.SetValue(attack, pictures);
            if (isNew) AssetDatabase.CreateAsset(attack, path);
            EditorUtility.SetDirty(attack);
            AssetDatabase.SaveAssets();
            return attack;
        }

        /// <summary>Without a weapon: the hand or foot that is furthest forward.</summary>
        static Vector2 Fist(Drawing d, Body body, FlatMotion m, int frame)
        {
            var joints = new Vector2[Parts.Count];
            m.Joints(body, frame, joints);
            var best = joints[(int)Part.NearHand];
            foreach (var p in new[] { Part.FarHand, Part.NearFoot, Part.FarFoot }) if (joints[(int)p].x > best.x) best = joints[(int)p];
            return best;
        }
    }
}
