using System;

namespace DoubleClickEquip
{
    /// <summary>
    /// Entry point. The game's ModLoader finds the first IMod implementation in the
    /// mod assembly, calls Init(manifest), patches every [HarmonyPatch] type in this
    /// assembly with a Harmony instance owned by the loader, and then calls OnEnable().
    /// OnDisable() runs and the loader unpatches everything when the mod is disabled.
    /// </summary>
    public sealed class ModEntry : IMod
    {
        public const string ModId = "probablystolen.doubleclickequip";

        internal static ModLog Log;
        internal static ModSettings Settings;

        /// <summary>True only while the loader has enabled this mod.</summary>
        internal static bool Active;

        public void Init(ModManifest manifest)
        {
            Log = new ModLog(manifest);
            Settings = new ModSettings(manifest.ID);
        }

        public void OnEnable()
        {
            try
            {
                Settings.Bind();
            }
            catch (Exception e)
            {
                // A broken settings file must never cost the player the feature itself.
                Log.Error("settings: " + e);
            }

            Active = true;
            Log.Log("enabled: double-click now equips (fallback to the vanilla action)");
        }

        public void OnDisable()
        {
            Active = false;
        }
    }
}
