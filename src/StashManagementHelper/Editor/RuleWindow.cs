using System;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using SPTushonka.GameClasses;
using StashManagementHelper.Configuration;
using StashManagementHelper.Helpers;
using StashManagementHelper.SortingStrategy;
using UnityEngine;
using UnityEngine.EventSystems;
using Engine = StashManagementHelper.SortingStrategy.SortingStrategy;

namespace StashManagementHelper.Editor;

[GameClass]
public partial class EditorDriver : MonoBehaviour
{
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822",
        Justification = "Unity invokes Update on the registered MonoBehaviour instance.")]
    private void Update()
    {
#if SMH_DIAGNOSTICS
        SortTrace.Poll();
#endif
        TraderExtensions.Poll();
        SortCommand.Tick();
        Patches.GridSortPanelContextPatch.Tick();
        if (RuleWindow.Available) RuleWindow.Tick();
    }
}

// Keep the driver free of managed state. UI and drafts live only while the modal is open.
internal static partial class RuleWindow
{
    internal static bool Available { get; set; }
    private static EditorSession session;
    private static Draft Draft => session.Draft;
    private static Rules Current => Draft.Current;
    private static bool launch, returnToManager, redraw, confirming, compact, categories;
    private static int selected, offset, visible, drag = -1, target, lastWidth, lastHeight, closedFrame = -1;
    internal static bool CapturesInput => session != null || closedFrame >= 0;
    private static float scrollTime, summaryTime;
    private static string summary, message;
    private static GameObject previous;
    private static bool previousCursor;
    private static CursorLockMode previousLock;
    private static int Count => categories ? Current.Categories.Length : Current.Priority.Length;
    private static Rect priorityArea, categoryArea;
    private static RowDrag rowDrag;

    public static void DrawLauncher(ConfigEntryBase entry)
    {
        if (!Available) { GUILayout.Label("Editor unavailable. Check the plugin log."); return; }
        if (summary == null || Time.unscaledTime >= summaryTime)
        {
            summaryTime = Time.unscaledTime + 1;
            try
            {
                var rules = EditorSession.Read(Engine.ReadSnapshot());
                var names = string.Join(" > ", rules.Priority.Where(r => r.Enabled)
                    .Select(r => r.Id == "ItemType" ? r.Name : $"{r.Name} ({r.Direction})"));
                summary = rules.Mode == SortEnum.Default ? "Default EFT  /  Custom inactive" :
                    names.Length == 0 ? "No rules enabled" : names;
            }
            catch { summary = "Check customSortConfig.json"; }
        }
        if (GUILayout.Button("Edit sorting rules")) Open(true);
        GUILayout.Label(summary);
    }

    public static void Open(bool fromManager, EFT.InventoryLogic.CompoundItem context = null)
    {
        if (!Available || SortCommand.Busy || session != null || launch) return;
        returnToManager = fromManager;
        previewContext = context;
        launch = true; // Leave the F12 IMGUI draw pass before switching windows.
    }

    private static PropertyInfo managerWindow;

    private static void Manager(bool show)
    {
        if (!IL2CPPChainloader.Instance.Plugins.TryGetValue("com.bepis.bepinex.configurationmanager", out var info)) return;
        var plugin = info.Instance;
        managerWindow ??= plugin.GetType().GetProperty("DisplayingWindow", BindingFlags.Public | BindingFlags.Instance);
        if (managerWindow?.GetValue(plugin) is bool visibleNow && visibleNow != show) managerWindow.SetValue(plugin, show);
    }

    private static void Start()
    {
        launch = false;
        session = new EditorSession();
        ItemManager.Logger.LogInfo("[Editor] Opened from " + (returnToManager ? "F12" : "Sort menu"));
        previous = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        if (returnToManager) Manager(false);
        previousCursor = Cursor.visible;
        previousLock = Cursor.lockState;
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
        categories = confirming = false;
        selected = offset = 0;
        drag = -1;
        grab = 0;
        tip = pendingTip = null;
        message = null;
        redraw = true;
        CreateCanvas();
        StartPreview();
    }

    private static void Close()
    {
        closedFrame = Time.frameCount;
        session = null;
        EndPreview();
        DestroyCanvas();
        Cursor.lockState = previousLock;
        Cursor.visible = previousCursor;
        if (previous != null && EventSystem.current != null) EventSystem.current.SetSelectedGameObject(previous);
        previous = null;
        if (returnToManager) Manager(true);
    }

    private static void Cancel()
    {
        if (!Draft.Dirty) { Close(); return; }
        confirming = !confirming;
        drag = -1;
        redraw = true;
    }

    private static void Save()
    {
        var saved = false;
        try
        {
            session.Save();
            saved = true;
            summary = null;
            session = new EditorSession();
            message = Current.Mode == SortEnum.Custom ? "Rules saved. Use Sort in your stash to apply them."
                : "Rules saved. Switch to Custom to use them.";
            ItemManager.Logger.LogInfo("[Editor] " + message);
        }
        catch (Exception e)
        {
            message = (saved ? "Rules saved. Reopen failed. " : "Save failed. ") + e.Message;
            ItemManager.Logger.LogError("[Editor] " + e);
        }
        redraw = true;
    }

    private static void Edit(Rules next)
    {
        Draft.Change(next);
        message = null;
        redraw = true;
    }

    private static void Select(bool types, int index)
    {
        categories = types;
        selected = Math.Clamp(index, 0, Count - 1);
        if (types) offset = Math.Clamp(offset, Math.Max(0, selected - visible + 1), selected);
        redraw = true;
    }

    private static void Move(bool types, int from, int to)
    {
        Select(types, from);
        to = Math.Clamp(to, 0, Count - 1);
        Edit(Current.Move(types, selected, to));
        Select(types, to);
    }

    private static void History(bool redo)
    {
        if (redo) Draft.Redo(); else Draft.Undo();
        message = null;
        redraw = true;
    }

    private static void Reverse()
    {
        var index = categories ? Count - selected - 1 : 0;
        Edit(Current.Reverse());
        Select(true, index);
    }

    internal static void Tick()
    {
        if (closedFrame >= 0 && closedFrame != Time.frameCount) closedFrame = -1;
        if (!launch && session == null) return;
        try
        {
            if (launch) Start();
            if (canvas == null) { Close(); return; }
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            Manager(false);
            if (lastWidth != Screen.width || lastHeight != Screen.height)
            {
                lastWidth = Screen.width;
                lastHeight = Screen.height;
                drag = -1;
                redraw = true;
            }
            PreviewTick();
            if (redraw) Render();
            HandleKeys();
            if (session != null && !confirming) Pointer();
        }
        catch (Exception e)
        {
            ItemManager.Logger.LogError("[Editor] " + e);
            if (session != null) Close();
        }
    }

    private static void HandleKeys()
    {
        if (Input.GetKeyDown(KeyCode.Escape)) { Cancel(); return; }
        if (confirming) return;
        PreviewKeys();
        var ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
        if (ctrl && Input.GetKeyDown(KeyCode.Z)) History(false);
        if (ctrl && Input.GetKeyDown(KeyCode.Y)) History(true);
        if (ctrl && Input.GetKeyDown(KeyCode.S) && Draft.Dirty) Save();
        if (Input.GetKeyDown(KeyCode.Tab)) Select(!categories, categories ? 0 : offset);
        var step = Input.GetKeyDown(KeyCode.UpArrow) ? -1 : Input.GetKeyDown(KeyCode.DownArrow) ? 1 : 0;
        if (Input.GetKeyDown(KeyCode.Home)) step = -Count;
        if (Input.GetKeyDown(KeyCode.End)) step = Count;
        if (step != 0)
        {
            if (ctrl) Move(categories, selected, selected + step);
            else Select(categories, selected + step);
        }
        if (!categories && Input.GetKeyDown(KeyCode.Space)) Edit(Current.Toggle(selected, SortOptions.Enabled));
        if (Input.GetKeyDown(KeyCode.R))
        {
            if (categories || Current.Priority[selected].Id == "ItemType") Reverse();
            else Edit(Current.Toggle(selected, SortOptions.Descending));
        }
    }

    private static void Pointer()
    {
        var pos = Input.mousePosition;
        var mouse = new Vector2((pos.x - origin.x) / scale, (Screen.height - pos.y - origin.y) / scale);
        HoverTip(mouse);
        if (ScrollPointer(mouse)) return;
        if (drag < 0) PreviewPointer(mouse);
        var overCategories = categoryArea.Contains(mouse);
        var overPriority = priorityArea.Contains(mouse);
        if ((overCategories || categoryTrack.Contains(mouse)) && Input.mouseScrollDelta.y != 0)
        {
            offset = Math.Clamp(offset - Math.Sign(Input.mouseScrollDelta.y) * 3, 0, Current.Categories.Length - visible);
            redraw = true;
        }
        if (Input.GetMouseButtonDown(0) && (overCategories || overPriority))
        {
            var area = overCategories ? categoryArea : priorityArea;
            if (mouse.x < area.x + (overCategories ? area.width - 148 : 166))
            {
                var index = (int)((mouse.y - area.y) / (overCategories ? CategoryHeight : PriorityHeight));
                Select(overCategories, index + (overCategories ? offset : 0));
                drag = target = selected;
                rowDrag = new RowDrag(mouse.x, mouse.y);
            }
        }
        if (drag < 0) return;
        var bounds = categories ? categoryArea : priorityArea;
        var held = Input.GetMouseButton(0);
        if (!rowDrag.Started(mouse.x, mouse.y))
        {
            if (!held)
            {
                if (categories && bounds.Contains(mouse)) InspectCategory(drag);
                drag = -1;
                redraw = true;
            }
            return;
        }
        if (held && categories && Time.unscaledTime > scrollTime && bounds.Contains(mouse))
        {
            var step = mouse.y < bounds.y + 13 ? -1 : mouse.y > bounds.yMax - 13 ? 1 : 0;
            if (step != 0)
            {
                offset = Math.Clamp(offset + step, 0, Count - visible);
                scrollTime = Time.unscaledTime + .15f;
                redraw = true;
            }
        }
        var next = Math.Clamp((int)((mouse.y - bounds.y) / (categories ? CategoryHeight : PriorityHeight)) +
            (categories ? offset : 0), 0, Count - 1);
        if (target != next) { target = next; redraw = true; }
        if (!held)
        {
            if (bounds.Contains(mouse))
            {
                if (drag != target) Move(categories, drag, target);
            }
            drag = -1;
            redraw = true;
        }
    }
}
