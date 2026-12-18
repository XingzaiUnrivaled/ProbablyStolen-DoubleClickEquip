using System;

namespace DoubleClickEquip
{
    /// <summary>
    /// Config entries shown in the in-game mod settings window (gear icon on the mod).
    ///
    /// Labels and tooltips are fixed bilingual strings instead of locale lookups:
    /// the game only shows one entry per key, and a bilingual caption makes the
    /// Chinese text visible even when the game itself runs in English.
    /// Every getter falls back to the safe default when the entry could not be created.
    /// </summary>
    internal sealed class ModSettings
    {
        private ConfigEntry<bool> _equipOnDoubleClick;
        private ConfigEntry<bool> _preserveContainerOpen;
        private readonly string _modId;
        private bool _bound;

        internal ModSettings(string modId)
        {
            _modId = modId;
        }

        internal bool EquipOnDoubleClick
        {
            get { return _equipOnDoubleClick == null || _equipOnDoubleClick.Value; }
        }

        internal bool PreserveContainerOpen
        {
            get { return _preserveContainerOpen == null || _preserveContainerOpen.Value; }
        }

        internal void Bind()
        {
            if (_bound) return;

            ModConfig config = ModHelper.GetConfig(_modId);
            const string section = "操作 / Controls";

            _equipOnDoubleClick = config.Define(
                "equip_on_double_click",
                true,
                section,
                delegate { return "双击左键装备 / Double-click equips"; },
                delegate { return "双击左键即进入原版装备流程（等同右键菜单「装备」）；关闭后恢复原版的使用。 / Left double-click runs the vanilla Equip action; turn this off to get Use back."; },
                false);

            _preserveContainerOpen = config.Define(
                "preserve_container_open",
                true,
                section,
                delegate { return "容器仍双击打开 / Containers still open on double-click"; },
                delegate { return "带窗口的物品（箱子、包裹等）仍保持双击打开；关闭后它们也会被装备。 / Items with their own window keep opening on double-click; turn this off to equip them too."; },
                false);

            _bound = true;
        }
    }
}
