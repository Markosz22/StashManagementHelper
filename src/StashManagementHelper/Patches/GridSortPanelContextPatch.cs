#nullable enable
using System;
using System.Linq;
using System.Reflection;
using EFT.UI.DragAndDrop;
using SPTushonka.Reflection.Patching;
using System.Collections.Generic;
using StashManagementHelper.Configuration;
using StashManagementHelper.Helpers;
using StashManagementHelper.SortingStrategy;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace StashManagementHelper.Patches
{
    public class GridSortPanelContextPatch : ModulePatch
    {
        private const string LabelFontPath = "LegacyRuntime.ttf";
        private const string MenuCanvasName = "SMH_MenuCanvas";
        private const string MenuBlockerName = "CustomMenuBlocker";
        private const string CustomSortMenuName = "CustomSortMenu";
        private const string LabelGameObjectName = "Label";

        private sealed record Binding(GridSortPanel Panel, EventTrigger Trigger, EventTrigger.Entry Entry);
        private static readonly List<Binding> bindings = [];
        private static readonly List<Button> buttons = [];
        private static GameObject? _menuCanvasObj;
        private static GridSortPanel? owner;
        private static nint item, controller;

        protected override MethodBase GetTargetMethod() =>
            PatchTarget.Require(typeof(GridSortPanel), nameof(GridSortPanel.Show), typeof(void),
                typeof(EFT.InventoryLogic.InventoryController), typeof(EFT.InventoryLogic.CompoundItem));

        [PatchPostfix]
        private static void Postfix(GridSortPanel __instance, ref bool __runOriginal)
        {
            if (!__runOriginal || __instance == null) return;
#if SMH_DIAGNOSTICS
            SortTrace.Event("GridSortPanel.Show");
#endif
            if (Settings.SortingStrategy.Value == SortEnum.Custom &&
                Settings.TraderValue.Value.HasFlag(SortOptions.Enabled))
                TraderExtensions.RefreshSupplyData();
            if (owner == __instance) DestroyCustomMenu();
            for (var i = bindings.Count - 1; i >= 0; i--)
                if (bindings[i].Panel == __instance) Detach(i);

            var button = __instance.GetComponentsInChildren<Button>(true)
                .FirstOrDefault(b => b.name.Contains("Sort", StringComparison.OrdinalIgnoreCase));
            if (button == null) return;
            var trigger = button.GetComponent<EventTrigger>() ?? button.gameObject.AddComponent<EventTrigger>();
            var entry = new EventTrigger.Entry { eventID = EventTriggerType.PointerClick };
            entry.callback.AddListener(data =>
            {
                if (data is not PointerEventData pointer || pointer.button != PointerEventData.InputButton.Right ||
                    !PanelSort.Ready(__instance)) return;
                DestroyCustomMenu();
                owner = __instance;
                item = owner._item.Pointer;
                controller = owner._controller.Pointer;
                if (Settings.SortingStrategy.Value == SortEnum.Custom) TraderExtensions.RefreshSupplyData();
                try { ShowCustomMenu(pointer, owner); }
                catch (Exception e)
                {
                    DestroyCustomMenu();
                    ItemManager.Logger.LogError(e);
                }
            });
            trigger.triggers.Add(entry);
            bindings.Add(new(__instance, trigger, entry));
        }

        private static void Detach(int index)
        {
            var binding = bindings[index];
            bindings.RemoveAt(index);
            if (binding.Trigger == null) return;
            binding.Trigger.triggers.Remove(binding.Entry);
            binding.Entry.callback.RemoveAllListeners();
        }

        internal static void Tick()
        {
            for (var i = bindings.Count - 1; i >= 0; i--)
                if (bindings[i].Panel == null || !bindings[i].Panel.isActiveAndEnabled ||
                    bindings[i].Trigger == null) Detach(i);
            if (item != 0 && !Current(owner)) DestroyCustomMenu();
        }

        private static bool Current(GridSortPanel? panel) => panel != null && panel == owner &&
            PanelSort.Ready(panel) && panel._item.Pointer == item && panel._controller.Pointer == controller;

        private static void DestroyCustomMenu()
        {
            owner = null;
            item = controller = 0;
            foreach (var button in buttons)
                if (button != null) button.onClick.RemoveAllListeners();
            buttons.Clear();
            if (_menuCanvasObj != null)
            {
                _menuCanvasObj.SetActive(false);
                GameObject.Destroy(_menuCanvasObj);
            }
            _menuCanvasObj = null;
        }

        private static void ShowCustomMenu(PointerEventData eventData, GridSortPanel panel)
        {
            // Create overlay canvas for the menu
            _menuCanvasObj = new GameObject(MenuCanvasName);
            var menuCanvas = _menuCanvasObj.AddComponent<Canvas>();
            menuCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            menuCanvas.sortingOrder = 5000; // Set high sorting order for overlay
            _menuCanvasObj.AddComponent<GraphicRaycaster>();

            var canvas = menuCanvas;
            var canvasRt = _menuCanvasObj.GetComponent<RectTransform>();

            // Create full-screen blocker to catch outside clicks
            var blocker = new GameObject(MenuBlockerName);
            blocker.AddComponent<RectTransform>();
            blocker.AddComponent<CanvasRenderer>();
            blocker.AddComponent<Image>();
            blocker.AddComponent<Button>();
            blocker.transform.SetParent(canvas.transform, false);
            blocker.layer = 5; // UI Layer
            var blockerRt = blocker.GetComponent<RectTransform>();
            blockerRt.anchorMin = Vector2.zero;
            blockerRt.anchorMax = Vector2.one;
            blockerRt.offsetMin = Vector2.zero;
            blockerRt.offsetMax = Vector2.zero;
            var blockerImg = blocker.GetComponent<Image>();
            blockerImg.color = new Color(0f, 0f, 0f, 0f);
            blockerImg.raycastTarget = true;
            var blockerBtn = blocker.GetComponent<Button>();
            blockerBtn.onClick.AddListener(() => DestroyCustomMenu());
            buttons.Add(blockerBtn);

            var menu = new GameObject(CustomSortMenuName);
            menu.AddComponent<RectTransform>();
            menu.AddComponent<CanvasRenderer>();
            menu.AddComponent<Image>();
            menu.transform.SetParent(canvas.transform, false);
            menu.transform.SetAsLastSibling(); // Render menu above blocker
            menu.layer = 5; // UI Layer

            var menuRt = menu.GetComponent<RectTransform>();
            menuRt.pivot = new Vector2(0, 1); // Top-left pivot

            // Position the menu at the cursor's click position
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRt, eventData.position, null, out var localPos))
            {
                Debug.LogError("[GridSortPanelContextPatch] Failed to convert screen point to local point for menu positioning.");
                DestroyCustomMenu();
                return;
            }

            if (localPos.y - canvasRt.rect.yMin < 180) menuRt.pivot = Vector2.zero;
            localPos.x = Mathf.Min(localPos.x, canvasRt.rect.xMax - 220);
            menuRt.anchoredPosition = localPos;

            var bg = menu.GetComponent<Image>();
            bg.color = new Color(0f, 0f, 0f, 0.8f);
            bg.raycastTarget = true;

            var layout = menu.AddComponent<VerticalLayoutGroup>();
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            layout.spacing = 2;
            layout.padding = new RectOffset(5, 5, 5, 5);

            var fitter = menu.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            if (Editor.RuleWindow.Available)
                CreateButton(menu, "Edit sorting rules", panel, p => Editor.RuleWindow.Open(false, p._item));
            if (Settings.SortingStrategy.Value == SortEnum.Custom)
            {
                CreateButton(menu, "Sort by Trader Value", panel, p => PanelSort.Quick(p, SortMode.Value));
                CreateButton(menu, "Sort by Item Weight", panel, p => PanelSort.Quick(p, SortMode.Weight));
            }
            else CreateButton(menu, "Quick sorts require Custom mode", panel, null);
            menu.SetActive(true);
        }

        private static void CreateButton(GameObject menu, string caption, GridSortPanel panel, Action<GridSortPanel>? action)
        {
            var obj = new GameObject(caption);
            obj.AddComponent<RectTransform>();
            obj.transform.SetParent(menu.transform, false);
            obj.layer = 5;
            var background = obj.AddComponent<Image>();
            background.color = new Color(0.13f, 0.22f, 0.26f, 1f);
            var button = obj.AddComponent<Button>();
            button.targetGraphic = background;
            buttons.Add(button);
            button.interactable = action != null;
            if (action != null) button.onClick.AddListener(() =>
            {
                var ready = Current(panel);
                DestroyCustomMenu();
                if (ready) action(panel);
            });
            var layout = obj.AddComponent<LayoutElement>();
            layout.preferredWidth = 210;
            layout.preferredHeight = action == null ? 48 : 30;
            AddTextToButton(obj, caption);
        }

        private static void AddTextToButton(GameObject btnObj, string caption)
        {
            var txtObj = new GameObject(LabelGameObjectName);
            txtObj.AddComponent<RectTransform>();
            txtObj.AddComponent<CanvasRenderer>();
            txtObj.AddComponent<Text>();

            txtObj.transform.SetParent(btnObj.transform, false);

            var txtComp = txtObj.GetComponent<Text>();
            txtComp.text = caption;
            txtComp.alignment = TextAnchor.MiddleCenter;
            txtComp.color = Color.white;
            txtComp.font = Resources.GetBuiltinResource<Font>(LabelFontPath);
            txtComp.fontSize = 14;
            txtComp.raycastTarget = false;

            var txtLayout = txtObj.AddComponent<LayoutElement>();
            txtLayout.flexibleWidth = 1f;
            txtLayout.flexibleHeight = 1f;

            var txtRt = txtObj.GetComponent<RectTransform>();
            txtRt.anchorMin = Vector2.zero;
            txtRt.anchorMax = Vector2.one;
            txtRt.offsetMin = Vector2.zero;
            txtRt.offsetMax = Vector2.zero;
        }

    }
}
