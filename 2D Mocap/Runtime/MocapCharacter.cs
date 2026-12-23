using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace Mocap2D
{
    [Serializable] public class FootstepEvent : UnityEvent<Vector3> { }

    /// <summary>
    /// On every character made with 2D Mocap. Its animations tell it when a foot lands and when an attack hits, and it
    /// can change clothes. Connect sounds, dust or your own attack script to the events below.
    /// </summary>
    [AddComponentMenu("2D Mocap/Mocap Character")]
    [DisallowMultipleComponent]
    public class MocapCharacter : MonoBehaviour
    {
        [Tooltip("A foot lands. Gives its place, for a sound or a puff of dust.")] public FootstepEvent footstep = new FootstepEvent();
        [Tooltip("The attack starts to hurt.")] public UnityEvent hitStarts = new UnityEvent();
        [Tooltip("The attack stops hurting.")] public UnityEvent hitEnds = new UnityEvent();
        [Tooltip("The outfit it wears at the start. Empty = the first drawing.")] public string outfit = "";

        [HideInInspector] public SpriteRenderer[] parts = Array.Empty<SpriteRenderer>();
        [HideInInspector] public Sprite[] usual = Array.Empty<Sprite>();
        [HideInInspector] public List<Outfit> outfits = new List<Outfit>();

        /// <summary>True between the two moments that an attack hurts.</summary>
        public bool Hitting => Time.time < m_HitUntil;
        float m_HitUntil = -1f;
        const float k_LongestHit = 1f; // an attack that was broken off never says that it's over

        void Start() { if (!string.IsNullOrEmpty(outfit)) Wear(outfit); }

        // ---- called by the animations

        void MocapStep(int side)
        {
            if (!MocapSettings.IsOn(MocapFeature.Footsteps)) return;
            int foot = side == 0 ? (int)Part.NearFoot : (int)Part.FarFoot;
            footstep.Invoke(parts.Length > foot && parts[foot] != null ? parts[foot].transform.position : transform.position);
        }

        void MocapHitOn() { m_HitUntil = Time.time + k_LongestHit; hitStarts.Invoke(); }
        void MocapHitOff() { m_HitUntil = -1f; hitEnds.Invoke(); }

        /// <summary>Changes clothes. An empty name, or one that doesn't exist, is the first drawing again.</summary>
        public void Wear(string name)
        {
            var o = MocapSettings.IsOn(MocapFeature.Outfits) ? outfits.Find(x => x.name == name) : null;
            outfit = o != null ? name : "";
            for (int i = 0; i < parts.Length && i < usual.Length; i++)
                if (parts[i] != null) parts[i].sprite = o != null && o.has[i] && o.sprites[i] != null ? o.sprites[i] : usual[i];
        }
    }
}
