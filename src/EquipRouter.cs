using System;

namespace DoubleClickEquip
{
    /// <summary>
    /// Decides whether a double-clicked item can be equipped and, when it can, starts
    /// the game's own equip flow. Every guard below mirrors a check inside
    /// ItemSelectHandler.TryEquipItem, so we only take over clicks the game itself
    /// would have accepted as "Equip"; everything else falls back to vanilla behaviour.
    /// </summary>
    internal static class EquipRouter
    {
        internal static bool TryEquip(GameItem item)
        {
            if (!ModEntry.Active || item == null) return false;
            if (ModEntry.Settings == null || !ModEntry.Settings.EquipOnDoubleClick) return false;

            // Boxes and crates: keep the vanilla "open it" double-click.
            if (ModEntry.Settings.PreserveContainerOpen && item.contentWindow != null) return false;

            ItemSelectHandler handler = ItemSelectHandler.current;
            if (handler == null || !handler.isActiveAndEnabled) return false;

            try
            {
                // Same three gates TryEquipItem enforces before it touches any state.
                if (!GeneralHelper.IsItemEffectivelyOwned(item)) return false;
                if (!item.MaySelectSlotItem()) return false;
                if (!item.CanSelectSlotItem()) return false;
            }
            catch (Exception e)
            {
                if (ModEntry.Log != null) ModEntry.Log.Error("equip guard: " + e);
                return false;
            }

            handler.TryEquipItem(item);

            // Only swallow the vanilla use action when the equip flow really started.
            return handler.IsEquipped && handler.GetEquippedItem() == item;
        }
    }
}
