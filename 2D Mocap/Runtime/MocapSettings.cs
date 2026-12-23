using System;
using System.Collections.Generic;
using UnityEngine;

namespace Mocap2D
{
    /// <summary>The parts of 2D Mocap that run in the finished game.</summary>
    public enum MocapFeature
    {
        [Tooltip("Capes, scarves and hair swing by themselves. Off = they hang stiff.")] SwingingParts,
        [Tooltip("A swoosh follows the weapon while it hits.")] WeaponTrail,
        [Tooltip("The Footstep event of Mocap Character is called when a foot lands.")] Footsteps,
        [Tooltip("The character can change clothes, armour and colours in the game.")] Outfits,
    }

    [Serializable]
    public class MocapSwitch
    {
        public MocapFeature feature;
        [Tooltip("Part of the game at all.")] public bool included = true;
        [Tooltip("On when the game starts.")] public bool on = true;
        [Tooltip("The player may change it (call MocapSettings.SetByPlayer from your options menu).")] public bool player;
        [Tooltip("Only in the Editor and development builds, never in the finished game.")] public bool devOnly;
    }

    /// <summary>Switches for what runs in the game. Tools > 2D Mocap > Switches. Without the asset, everything is on.</summary>
    public class MocapSettings : ScriptableObject
    {
        public const string ResourceName = "MocapSettings";
        public List<MocapSwitch> switches = new List<MocapSwitch>();

        static MocapSettings s_Active;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_Active = null;

        public static MocapSettings Active
        {
            get
            {
                if (s_Active != null) return s_Active;
                s_Active = Resources.Load<MocapSettings>(ResourceName);
                if (s_Active == null) s_Active = CreateInstance<MocapSettings>();
                s_Active.AddMissing();
                return s_Active;
            }
        }

        public void AddMissing()
        {
            foreach (MocapFeature f in Enum.GetValues(typeof(MocapFeature)))
                if (!switches.Exists(s => s.feature == f)) switches.Add(new MocapSwitch { feature = f, player = f == MocapFeature.SwingingParts || f == MocapFeature.WeaponTrail });
        }

        static string Key(MocapFeature f) => "Mocap2D." + f;

        public static bool IsOn(MocapFeature f)
        {
            var s = Active.switches.Find(x => x.feature == f);
            if (s == null || !s.included || s.devOnly && !Application.isEditor && !Debug.isDebugBuild) return false;
            return s.player ? PlayerPrefs.GetInt(Key(f), s.on ? 1 : 0) == 1 : s.on;
        }

        /// <summary>For your options menu. Does nothing when the player may not change it.</summary>
        public static void SetByPlayer(MocapFeature f, bool on)
        {
            var s = Active.switches.Find(x => x.feature == f);
            if (s != null && s.player) PlayerPrefs.SetInt(Key(f), on ? 1 : 0);
        }
    }
}
