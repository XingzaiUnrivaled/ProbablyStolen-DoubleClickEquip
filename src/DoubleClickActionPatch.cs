using System;
using HarmonyLib;

namespace DoubleClickEquip
{
    /// <summary>
    /// The game routes a left double-click on an item through
    /// ItemMouseDoubleClickHandler.DoubleClickAction(GameItem, Vector2), which then calls
    /// ClickAction and runs the vanilla "use/activate the slot item" branch.
    /// We replace that whole call with the same entry point the right-click menu's
    /// Equip button uses (ItemSelectHandler.TryEquipItem), so no vanilla code is
    /// duplicated or reimplemented: if the item cannot be equipped the prefix returns
    /// true and the original method runs exactly as before.
    /// </summary>
    [HarmonyPatch(typeof(ItemMouseDoubleClickHandler), "DoubleClickAction")]
    internal static class DoubleClickActionPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(GameItem __0)
        {
            if (!ModEntry.Active) return true;

            try
            {
                if (EquipRouter.TryEquip(__0)) return false;
            }
            catch (Exception e)
            {
                if (ModEntry.Log != null) ModEntry.Log.Error("double-click equip: " + e);
            }

            return true;
        }
    }
}
