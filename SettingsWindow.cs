using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static ConfigurationManager.ConfigurationManagerStyles;

namespace ConfigurationManager
{
    public partial class ConfigurationManager
    {
        internal const int HeaderSize = 20;
        internal const int DefaultWidth = 750;
        internal const int DefaultHeight = 900;

        internal float scaleFactor;
        internal Matrix4x4 guiMatrix;

        private float lastClickTime;
        private Vector2 lastClickPosition;
        private const float DoubleClickThreshold = 0.3f;
        private bool _windowGeometryDirty;
        private bool _windowGeometrySaveFailed;
        private Vector2? _pendingWindowSize;
        private bool _windowGeometryResetPending;

        private ConfigFilesEditor _configFilesEditor;
        private SettingEditWindow _configSettingWindow;
        private readonly List<ConfigSettingEntry> _attributeSettings = new List<ConfigSettingEntry>();
        private readonly Dictionary<SettingEntryBase, bool> _blockedSettingLayouts = new Dictionary<SettingEntryBase, bool>();
        private List<string> _pluginsWithoutSettings = new List<string>();
        private int _nextAttributeRefresh;
        private bool _settingsFilterDirty;
        private const float GridGap = 16f;
        private float _gridLabelWidth;
        private float _gridCellWidth;

        internal string _selectedCategory;
        internal string _selectedPlugin;
        internal string _showPluginCategories;

        public bool SplitView
        {
            get => _splitView == null || _splitView.Value;
            set
            {
                if (_splitView != null)
                    _splitView.Value = value;
            }
        }

        void OnGUI()
        {
            if (DisplayingWindow)
            {
                // Keep the same row/category structure throughout an IMGUI event cycle.
                if (Event.current.type == EventType.Layout && _settingsFilterDirty)
                    RebuildFilteredSettingList();
                CreateStyles();
                SetUnlockCursor(0, true);

                if (scaleFactor != (scaleFactor = ScaleFactor))
                    guiMatrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scaleFactor, scaleFactor, 1f));

                if (!_windowGeometryDirty)
                {
                    currentWindowRect.size = _windowSize.Value;
                    currentWindowRect.position = _windowPosition.Value;
                }

                GUI.tooltip = "";

                var originalMatrix = GUI.matrix;
                var originalBackground = GUI.backgroundColor;
                var originalColor = GUI.color;
                var originalContentColor = GUI.contentColor;
                var originalEnabled = GUI.enabled;
                try
                {
                    GUI.matrix = guiMatrix;

                    GUI.Box(currentWindowRect, GUIContent.none, GUIStyle.none);
                    var color = GUI.backgroundColor;
                    GUI.backgroundColor = Palette.WindowBackground;

                    CalculateSettingsColumnsWidth(currentWindowRect.width);

                    Rect drawnWindow = GUILayout.Window(WindowId, currentWindowRect, SettingsWindow, UiText.WindowTitle, GetWindowStyle());
                    if (_windowGeometryResetPending)
                    {
                        drawnWindow = new Rect(_windowPosition.Value, _windowSize.Value);
                        _pendingWindowSize = null;
                        _windowGeometryResetPending = false;
                    }
                    else if (_pendingWindowSize.HasValue)
                    {
                        drawnWindow.size = _pendingWindowSize.Value;
                        _pendingWindowSize = null;
                    }
                    currentWindowRect = drawnWindow;

                    if (currentWindowRect.position != _windowPosition.Value)
                        _windowGeometryDirty = true;
                    bool mouseHeld = UnityInput.Current.GetMouseButton(0);
                    if (mouseHeld) _windowGeometrySaveFailed = false;
                    if (_windowGeometryDirty && !mouseHeld && !_windowGeometrySaveFailed)
                        FlushManagerWindowGeometry();

                    GUI.backgroundColor = color;

                    if (!DisplayingWindow) return;
                    _configFilesEditor.OnGUI();

                    _configSettingWindow.OnGUI();
                }
                finally
                {
                    GUI.matrix = originalMatrix;
                    GUI.backgroundColor = originalBackground;
                    GUI.color = originalColor;
                    GUI.contentColor = originalContentColor;
                    GUI.enabled = originalEnabled;
                }
            }
        }

        private void CalculateSettingsColumnsWidth(float width)
        {
            PluginListColumnWidth = Mathf.RoundToInt(width * SplitViewPluginListWidth);
            SettingsListColumnWidth = Mathf.RoundToInt(SplitView ? width - PluginListColumnWidth : width);

            LeftColumnWidth = Mathf.Max(200, Mathf.RoundToInt(Mathf.Clamp(SettingsListColumnWidth * SettingLabelWidth, width * 0.1f, width * 0.6f)) - fontSize / 2);
            RightColumnWidth = Mathf.Max(200, Mathf.RoundToInt(Mathf.Clamp(SettingsListColumnWidth - LeftColumnWidth - fontSize - 90 - fontSize, width * 0.3f, width * 0.8f)));
        }

        internal void SaveCurrentSizeAndPosition()
        {
            var size = new Vector2(Mathf.Clamp(currentWindowRect.size.x, 500f, ScreenWidth), Mathf.Clamp(currentWindowRect.size.y, 200f, ScreenHeight));
            var position = new Vector2(Mathf.Clamp(currentWindowRect.position.x, 0f, ScreenWidth - size.x / 4f), Mathf.Clamp(currentWindowRect.position.y, 0f, ScreenHeight - HeaderSize * 2));
            SaveWindowConfigChanges(Config, () =>
            {
                _windowSize.Value = size;
                _windowPosition.Value = position;
            });
            currentWindowRect = new Rect(position, size);
            _windowGeometryDirty = false;
            _windowGeometrySaveFailed = false;
            _pendingWindowSize = null;
            SettingFieldDrawer.ClearComboboxCache();
        }

        internal void ResetWindowSizeAndPosition()
        {
            CalculateDefaultWindowRect();

            bool saved = false;
            try
            {
                SaveWindowConfigChanges(Config, () =>
                {
                    _windowSize.Value = GetDefaultManagerWindowSize();
                    _windowPosition.Value = GetDefaultManagerWindowPosition();
                    _windowSizeTextEditor.Value = GetDefaultTextEditorWindowSize();
                    _windowPositionTextEditor.Value = GetDefaultTextEditorWindowPosition();
                    _windowPositionEditSetting.Value = GetDefaultEditSettingWindowPosition();
                    _windowSizeEditSetting.Value = GetDefaultEditSettingWindowSize();
                });
                saved = true;
            }
            catch (Exception ex)
            {
                LogWarning("Could not save reset window geometry: " + ex.Message);
            }
            // The in-memory config may already have changed even if saving failed.
            // Do not overwrite it with the pre-reset rectangle on the next flush.
            currentWindowRect = new Rect(_windowPosition.Value, _windowSize.Value);
            _windowGeometryDirty = !saved;
            _windowGeometrySaveFailed = !saved;
            _pendingWindowSize = null;
            _windowGeometryResetPending = true;
            _configFilesEditor?.ResetWindowGeometry();
            _configSettingWindow?.ResetWindowGeometry();
            SettingFieldDrawer.ClearComboboxCache();
        }

        private void HandleHeaderDblClick(Rect titleBarRect)
        {
            if (UnityInput.Current.GetMouseButtonDown(0) && titleBarRect.Contains(Event.current.mousePosition))
            {
                float time = (float)Math.Round(Time.realtimeSinceStartup, 1);
                if (lastClickPosition == Event.current.mousePosition && time != lastClickTime && time - lastClickTime < DoubleClickThreshold)
                    ResetWindowSizeAndPosition();

                lastClickTime = time;
                lastClickPosition = Event.current.mousePosition;
            }
        }

        private void SettingsWindow(int id)
        {
            SettingFieldDrawer.BeginKeyboardShortcutGUI();
            SettingFieldDrawer.RangeTextEditor.BeginWindowEvent();
            SettingFieldDrawer.BeginExternalNumericGUI();
            bool aborted = false;
            try
            {
                DrawWindowBackgroundDimming(currentWindowRect.size);
                var headerRect = new Rect(0, 0, currentWindowRect.width, HeaderSize);
                HandleHeaderDblClick(headerRect);

                GUI.DragWindow(headerRect);
                DrawWindowHeader();

                var backgroundColor = GUI.backgroundColor;
                GUI.backgroundColor = Palette.EntryBackground;

                if (SplitView)
                    DrawSplitView();
                else
                    DrawListView();

                GUI.backgroundColor = backgroundColor;

                if (!SettingFieldDrawer.DrawCurrentDropdown())
                    DrawTooltip(currentWindowRect);

                currentWindowRect = Utilities.Utils.ResizeWindow(id, currentWindowRect, out var sizeChanged);

                if (sizeChanged)
                {
                    currentWindowRect.size = new Vector2(Mathf.Clamp(currentWindowRect.width, 500f, ScreenWidth),
                        Mathf.Clamp(currentWindowRect.height, 200f, ScreenHeight));
                    _pendingWindowSize = currentWindowRect.size;
                    _windowGeometryDirty = true;
                }
            }
            catch (ExitGUIException)
            {
                aborted = true;
                throw;
            }
            finally
            {
                try
                {
                    // An interrupted event did not visit the remaining rows. Their
                    // pending edits must survive until a complete draw can judge them.
                    if (!aborted)
                    {
                        SettingFieldDrawer.FinishUndrawnRangeTextEditors();
                        SettingFieldDrawer.EndExternalNumericGUI();
                    }
                }
                finally
                {
                    if (!aborted) SettingFieldDrawer.FinishUndrawnKeyboardShortcutCapture();
                    SettingFieldDrawer.RangeTextEditor.EndWindowEvent();
                }
            }
        }

        private void DrawSplitView()
        {
            GUILayout.BeginHorizontal();
            {
                GUILayout.BeginVertical(GUILayout.Width(PluginListColumnWidth));

                _settingWindowScrollPos = GUILayout.BeginScrollView(_settingWindowScrollPos, false, true);

                try
                {
                    _filteredSetings.Do(DrawPluginInSplitViewList);

                    GUILayout.Space(5);
                    GUILayout.Label(UiText.NoOptionsPluginsText + ": " + _modsWithoutSettings, GetLabelStyle());
                    GUILayout.Space(5);
                }
                finally
                {
                    GUILayout.EndScrollView();
                }

                GUILayout.EndVertical();

                GUILayout.Space(5f);

                var plugin = _filteredSetings.FirstOrDefault(plg => plg.Selected) ?? _filteredSetings.FirstOrDefault();

                if (plugin != null)
                {
                    plugin.Collapsed = false;
                    if (plugin.Selected != (plugin.Selected = true))
                        plugin.ShowCategories = true;

                    GUILayout.BeginVertical(GUILayout.MaxWidth(SettingsListColumnWidth));

                    bool hasCollapsedCategories = plugin.Categories.Any(cat => cat.Collapsed);
                    SettingFieldDrawer.DrawPluginHeader(GetPluginHeaderName(plugin, showGuid: true), plugin.Collapsed, hasCollapsedCategories, withHover:false, out var toggleCollapseAll);

                    _settingWindowCategoriesScrollPos[plugin.Info.GUID] = GUILayout.BeginScrollView(_settingWindowCategoriesScrollPos.TryGetValue(plugin.Info.GUID, out Vector2 scrollPos) ? scrollPos : Vector2.zero, false, true);
                    try
                    {
                        DrawPluginCategories(plugin, hasCollapsedCategories, toggleCollapseAll);
                    }
                    finally
                    {
                        GUILayout.EndScrollView();
                    }

                    GUILayout.EndVertical();
                }
                else
                {
                    GUILayout.FlexibleSpace();
                }
            }
            GUILayout.EndHorizontal();
        }

        private void DrawListView()
        {
            _settingWindowScrollPos = GUILayout.BeginScrollView(_settingWindowScrollPos, false, true);

            var scrollPosition = _settingWindowScrollPos.y;
            var scrollHeight = currentWindowRect.height;

            GUILayout.BeginVertical();
            try
            {
                float currentHeight = 0;

                foreach (var plugin in _filteredSetings)
                {
                    var visible = plugin.Height == 0 || currentHeight + plugin.Height >= scrollPosition && currentHeight <= scrollPosition + scrollHeight;

                    if (visible)
                    {
                        try
                        {
                            DrawSinglePlugin(plugin);
                        }
                        catch (ArgumentException)
                        {
                            // Needed to avoid GUILayout: Mismatched LayoutGroup.Repaint crashes on large lists
                        }

                        if (Event.current.type == EventType.Repaint)
                            plugin.Height = (int)GUILayoutUtility.GetLastRect().height;
                    }
                    else
                    {
                        try
                        {
                            if (plugin.Height > 0)
                                GUILayout.Space(plugin.Height);
                        }
                        catch (ArgumentException)
                        {
                            // Needed to avoid GUILayout: Mismatched LayoutGroup.Repaint crashes on large lists
                        }
                    }

                    currentHeight += plugin.Height + 1;
                }

                GUILayout.Space(20);
                GUILayout.Label(UiText.NoOptionsPluginsText + ": " + _modsWithoutSettings, GetLabelStyle());
                GUILayout.Space(10);
            }
            finally
            {
                GUILayout.EndVertical();
                GUILayout.EndScrollView();
            }
        }

        private void DrawWindowHeader()
        {
            var backgroundColor = GUI.backgroundColor;
            GUI.backgroundColor = Palette.EntryBackground;

            GUILayout.BeginHorizontal();
            {
                var enabled = GUI.enabled;
                GUI.enabled = !IsSearching;

                if (_showAdvanced.Value != (_showAdvanced.Value = GUILayout.Toggle(_showAdvanced.Value, new GUIContent(UiText.AdvancedText, UiText.AdvancedTextTooltip), GetToggleStyle(), GUILayout.ExpandWidth(false))))
                    BuildFilteredSettingList();

                if (_showKeybinds.Value != (_showKeybinds.Value = GUILayout.Toggle(_showKeybinds.Value, new GUIContent(UiText.ShortcutsText, UiText.ShortcutsTextTooltip), GetToggleStyle(), GUILayout.ExpandWidth(false))))
                    BuildFilteredSettingList();

                GUI.enabled = enabled;

                GUILayout.Space(15f);

                DrawSearchBox();

                GUILayout.Space(15f);

                if (GUILayout.Button(UiText.ToggleTextEditorText, GetButtonStyle(), GUILayout.ExpandWidth(false)))
                    _configFilesEditor.IsOpen = !_configFilesEditor.IsOpen;

                GUILayout.Space(15f);

                var maxString = UiText.ViewModeListViewText.Length > UiText.ViewModeSplitViewText.Length ? UiText.ViewModeListViewText : UiText.ViewModeSplitViewText;
                if (GUILayout.Button(SplitView ? UiText.ViewModeListViewText : UiText.ViewModeSplitViewText, GetButtonStyle(), GUILayout.ExpandWidth(false), GUILayout.Width(GetButtonStyle().CalcSize(new GUIContent(maxString)).x)))
                    SplitView = !SplitView;

                if (GUILayout.Button(UiText.CloseText, GetButtonStyle(), GUILayout.ExpandWidth(false)))
                    DisplayingWindow = false;
            }
            GUILayout.EndHorizontal();

            GUI.backgroundColor = backgroundColor;
        }

        private void DrawSearchBox()
        {
            var backgroundColor = GUI.backgroundColor;
            GUI.backgroundColor = Palette.EntryBackground;

            GUI.SetNextControlName(SearchBoxName);
            SearchString = GUILayout.TextField(SearchString, GetTextStyle(), GUILayout.ExpandWidth(true));

            if (string.IsNullOrEmpty(SearchString) && Event.current.type == EventType.Repaint)
                GUI.Label(GUILayoutUtility.GetLastRect(), UiText.SearchText, GetPlaceholderTextStyle());

            if (_focusSearchBox)
            {
                GUI.FocusWindow(WindowId);
                GUI.FocusControl(SearchBoxName);
                _focusSearchBox = false;
            }

            GUI.backgroundColor = Palette.Widget;

            if (GUILayout.Button(UiText.ClearText, GetButtonStyle(), GUILayout.ExpandWidth(false)))
                SearchString = string.Empty;

            GUI.backgroundColor = backgroundColor;
        }

        private void DrawSinglePlugin(PluginSettingsData plugin)
        {
            GUILayout.BeginVertical();

            try
            {
                var hasCollapsedCategories = plugin.Categories.Any(cat => cat.Collapsed);

                if (SettingFieldDrawer.DrawPluginHeader(GetPluginHeaderName(plugin), plugin.Collapsed, hasCollapsedCategories, withHover:true, out var toggleCollapseAll) && !IsSearching)
                    plugin.Collapsed = !plugin.Collapsed;

                if (IsSearching || !plugin.Collapsed)
                    DrawPluginCategories(plugin, hasCollapsedCategories, toggleCollapseAll);
            }
            finally
            {
                GUILayout.EndVertical();
            }
        }

        private GUIContent GetPluginHeaderName(PluginSettingsData plugin, bool showGuid = false) => new GUIContent($"{plugin.Info.Name.TrimStart('!')} {plugin.Info.Version}{(showGuid ? $" ({plugin.Info.GUID})" : "")}");

        private void DrawPluginInSplitViewList(PluginSettingsData plugin)
        {
            var backgroundColor = GUI.backgroundColor;
            GUI.backgroundColor = Palette.EntryBackground;

            GUILayout.BeginHorizontal(GetBackgroundStyle(withHover: true));

            if (SettingFieldDrawer.DrawPluginHeaderSplitViewList(GetPluginHeaderName(plugin), plugin.Selected))
            {
                plugin.Selected = true;
                plugin.ShowCategories = !plugin.ShowCategories;
            }

            GUILayout.EndHorizontal();

            if (IsSearching || plugin.Selected && plugin.ShowCategories && (plugin.Categories.Count > 1))
            {
                GUILayout.BeginVertical(GetCategorySplitViewBackgroundStyle());
                plugin.Categories.Do(DrawPluginCategorySplitViewCollapsableList);
                GUILayout.EndVertical();
            }

            GUI.backgroundColor = backgroundColor;

            void DrawPluginCategorySplitViewCollapsableList(PluginSettingsData.PluginSettingsGroupData category)
            {
                GUILayout.BeginHorizontal();
                if (SettingFieldDrawer.DrawPluginCategorySplitViewList(new GUIContent(category.Name), category.Selected))
                {
                    plugin.Selected = true;
                    category.Selected = !category.Selected;
                    if (category.Selected)
                        category.Collapsed = false;
                }
                GUILayout.EndHorizontal();
            }
        }

        private void DrawPluginCategories(PluginSettingsData plugin, bool hasCollapsedCategories, bool toggleCollapseAll = false)
        {
            bool hasSelectedCategory = SplitView && plugin.Categories.Any(cat => cat.Selected);

            plugin.Categories.Do(category => DrawSingleCategory(plugin, hasCollapsedCategories, hasSelectedCategory, toggleCollapseAll, category));
        }

        private void DrawSingleCategory(PluginSettingsData plugin, bool hasCollapsedCategories, bool hasSelectedCategory, bool toggleCollapseAll, PluginSettingsData.PluginSettingsGroupData category)
        {
            if (hasSelectedCategory && !category.Selected)
                return;

            var backgroundColor = GUI.backgroundColor;
            GUI.backgroundColor = Palette.EntryBackground;

            if (!string.IsNullOrEmpty(category.Name))
            {
                if (toggleCollapseAll && !IsSearching)
                    category.Collapsed = !hasCollapsedCategories;

                GUILayout.BeginVertical(GetCategoryHeaderBackgroundStyle(withHover: true), GUILayout.ExpandHeight(false));
                if (category.Collapsed && !IsSearching ? SettingFieldDrawer.DrawCollapsedCategoryHeader(category.Name, category.Settings.All(IsDefaultValue)) : SettingFieldDrawer.DrawCategoryHeader(category.Name) && !IsSearching)
                    category.Collapsed = !category.Collapsed;
                GUILayout.EndVertical();
            }

            if (category.Settings.Any() && (!category.Collapsed || IsSearching))
            {
                GUILayout.BeginVertical(GetCategoryBackgroundStyle());
                try
                {
                    if (category.GridStarts != null && Event.current.type == EventType.Layout)
                        CalculateGridWidths();
                    var settings = category.Settings;
                    for (int i = 0; i < settings.Count; i++)
                    {
                        if (_gridCellWidth > 0 && category.GridStarts != null && category.GridStarts.TryGetValue(i, out int rows))
                        {
                            DrawSettingGrid(settings, i, rows);
                            i += 2 * rows - 1;
                        }
                        else DrawSingleSetting(settings[i]);
                    }
                }
                finally
                {
                    GUILayout.EndVertical();
                }
            }

            GUI.backgroundColor = backgroundColor;
        }

        // Build once after filtering. Missing cells, duplicate rows and incompatible
        // editors all fall back to the original flat list, including search results.
        internal static Dictionary<int, int> FindSettingGrids(List<SettingEntryBase> settings)
        {
            Dictionary<int, int> starts = null;
            for (int i = 0; i < settings.Count; i++)
            {
                var first = settings[i];
                if (!first.IsGridNumber) continue;
                int end = i + 1;
                while (end < settings.Count && settings[end].GridGroup == first.GridGroup) end++;
                int rows = first.GridRows;
                if ((end - i) % 2 == 0 && rows == (end - i) / 2)
                {
                    string secondColumn = settings[i + rows].GridColumn;
                    var labels = new HashSet<string>();
                    bool valid = first.GridColumn != secondColumn;
                    for (int row = 0; valid && row < rows; row++)
                    {
                        var a = settings[i + row];
                        var b = settings[i + rows + row];
                        valid = a.IsGridNumber && b.IsGridNumber && a.GridRows == rows && b.GridRows == rows &&
                            a.GridColumn == first.GridColumn && b.GridColumn == secondColumn &&
                            a.GridRow == b.GridRow && labels.Add(a.GridRow);
                    }
                    if (valid)
                    {
                        if (starts == null) starts = new Dictionary<int, int>();
                        starts.Add(i, rows);
                    }
                }
                i = end - 1;
            }
            return starts;
        }

        private void CalculateGridWidths()
        {
            // Use the same layout through Repaint, including while resizing.
            float available = SettingsListColumnWidth - 64f; // scrollbar, padding and column gaps
            _gridLabelWidth = Mathf.Min(available * 0.32f, fontSize * 14f);
            float cellWidth = Mathf.Floor((available - _gridLabelWidth - GridGap) / 2f);
            float buttons = GetButtonStyle().CalcSize(new GUIContent(UiText.EditText)).x +
                            GetButtonStyle().CalcSize(new GUIContent(UiText.ResetSettingText)).x;
            _gridCellWidth = cellWidth >= buttons + 24f + fontSize * 4f ? cellWidth : 0f;
        }

        private void DrawSettingGrid(List<SettingEntryBase> settings, int start, int rows)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(GUIContent.none, GetLabelStyleSettingName(), GUILayout.Width(_gridLabelWidth));
            GUILayout.Label(settings[start].GridColumn, GetCategoryStyle(), GUILayout.Width(_gridCellWidth));
            GUILayout.Space(GridGap);
            GUILayout.FlexibleSpace();
            GUILayout.Label(settings[start + rows].GridColumn, GetCategoryStyle(), GUILayout.Width(_gridCellWidth));
            GUILayout.EndHorizontal();
            for (int i = start; i < start + rows; i++)
            {
                GUILayout.BeginHorizontal();
                try
                {
                    GUILayout.Label(settings[i].GridRow, GetLabelStyleSettingName(), GUILayout.Width(_gridLabelWidth));
                    DrawSingleSetting(settings[i], gridCell: true);
                    GUILayout.Space(GridGap);
                    GUILayout.FlexibleSpace();
                    DrawSingleSetting(settings[i + rows], gridCell: true);
                }
                finally { GUILayout.EndHorizontal(); }
            }
        }

        private void DrawSingleSetting(SettingEntryBase setting, bool gridCell = false)
        {
            RefreshSettingAttributes(setting, Time.frameCount);
            bool povLocked = setting is ConfigSettingEntry config && PathOfValheimanCompatibility.IsLocked(config);
            bool blocked = setting.Browsable == false || setting.ReadOnly == true || povLocked;
            if (Event.current.type == EventType.Layout)
                _blockedSettingLayouts[setting] = blocked;
            else if (_blockedSettingLayouts.TryGetValue(setting, out bool layoutBlocked) && layoutBlocked != blocked)
                GUIUtility.ExitGUI();

            var contentColor = GUI.contentColor;
            var guiEnabled = GUI.enabled;
            try
            {
                if (blocked)
                {
                    GUI.contentColor = Palette.ReadOnlyText;
                    GUI.enabled = false;
                }

                GUILayout.BeginHorizontal(gridCell ? GUILayout.Width(_gridCellWidth) : GUILayout.MaxWidth(SettingsListColumnWidth));
                try
                {
                    if (!gridCell) DrawSettingName(setting);
                    // A custom drawer receives ConfigEntryBase directly and can bypass SetValue.
                    if (blocked)
                    {
                        object lockedValue = setting.Get();
                        GUIContent lockedContent = lockedValue is KeyboardShortcut lockedShortcut
                            ? SettingFieldDrawer.GetKeyboardShortcutContent(lockedShortcut)
                            : new GUIContent(lockedValue?.ToString() ?? string.Empty);
                        GUILayout.Label(lockedContent, GetLabelStyle(), GUILayout.ExpandWidth(true));
                    }
                    else if (setting is ExternalSettingEntry external && external.UsesTextEditor && !external.UsesInlineNumericEditor)
                    {
                        GUILayout.Label(new GUIContent(external.GetPreviewText(), external.ReadOnly == true
                                ? external.Description : "Use Edit to change and apply this value."),
                            GetLabelStyle(), GUILayout.ExpandWidth(true));
                    }
                    else
                        _fieldDrawer.DrawSettingValue(setting);
                    if (gridCell) DrawEditButton(setting);
                    DrawDefaultButton(setting);
                }
                catch (FormatException)
                {
                    LogInfo($"Incorrect input: {setting.PluginInfo.Name} - {setting.Category} - {setting.DispName}");
                }
                catch (ExitGUIException) { throw; }
                catch (Exception ex)
                {
                    Logger.Log(LogLevel.Error, $"Failed to draw setting {setting.PluginInfo.Name} - {setting.Category} - {setting.DispName}:\n{ex}");
                    GUILayout.Label("Failed to draw this field, check log for details.", GetLabelStyle());
                }
                finally
                {
                    GUILayout.EndHorizontal();
                }

                if (setting is ExternalSettingEntry externalSetting && !string.IsNullOrEmpty(externalSetting.ErrorText))
                    GUILayout.Label(externalSetting.ErrorText, GetLabelStyle());
            }
            finally
            {
                if (blocked || !Utilities.ComboBox.IsShown()) GUI.enabled = guiEnabled;
                GUI.contentColor = contentColor;
            }
        }

        private void DrawSettingName(SettingEntryBase setting)
        {
            if (setting.HideSettingName) return;

            var color = GUI.backgroundColor;
            GUI.backgroundColor = Palette.Widget;

            GUILayout.BeginHorizontal(GUILayout.Width(LeftColumnWidth), GUILayout.MaxWidth(LeftColumnWidth));
            GUILayout.Label(new GUIContent(setting.DispName.TrimStart('!'), setting.Description), GetLabelStyleSettingName(), GUILayout.ExpandWidth(true));
            if (!(setting is ExternalSettingEntry external && external.UsesInlineNumericEditor))
                DrawEditButton(setting);
            GUILayout.EndHorizontal();

            GUI.backgroundColor = color;
        }

        private void DrawEditButton(SettingEntryBase setting)
        {
            var color = GUI.backgroundColor;
            GUI.backgroundColor = Palette.Widget;
            bool edit = GUILayout.Button(new GUIContent(UiText.EditText, setting.Description), GetButtonStyle(), GUILayout.ExpandWidth(false));
            GUI.backgroundColor = color;
            if (!edit) return;
            // The dialog must snapshot the value after the inline edit is submitted.
            SettingFieldDrawer.FinishPendingRangeTextEditors();
            _configSettingWindow.EditSetting(setting);
        }

        internal static void DrawDefaultButton(SettingEntryBase setting)
        {
            if (setting.HideDefaultButton) return;

            var color = GUI.backgroundColor;
            GUI.backgroundColor = Palette.Widget;

            bool DrawResetButton()
            {
                GUILayout.Space(5);
                return GUILayout.Button(UiText.ResetSettingText, GetButtonStyle(), GUILayout.ExpandWidth(false));
            }

            if (setting.DefaultValue != null)
            {
                if (DrawResetButton())
                {
                    instance?.CancelKeyboardShortcutCaptures();
                    SettingFieldDrawer.CancelRangeTextEdit(setting);
                    if (setting is ExternalSettingEntry external && external.UsesInlineNumericEditor)
                        external.NumericEditor.Reset();
                    else
                        setting.Set(setting.DefaultValue);
                }
            }
            else if (setting.SettingType.IsClass)
            {
                if (DrawResetButton())
                {
                    instance?.CancelKeyboardShortcutCaptures();
                    SettingFieldDrawer.CancelRangeTextEdit(setting);
                    setting.Set(null);
                }
            }

            GUI.backgroundColor = color;
        }

        public void BuildSettingList()
        {
            CancelKeyboardShortcutCaptures();
            // Capture before collecting: a concurrent registration cannot be mistaken
            // for one already included in the newly built list.
            _externalSettingsRevision = ExternalSettingsRegistry.Revision;
            _configSettingWindow?.CloseUnregisteredExternalSetting();
            SettingFieldDrawer.ClearCache();
            SettingSearcher.CollectSettings(out var results, out var modsWithoutSettings);

            _pluginsWithoutSettings = modsWithoutSettings;
            _allSettings = results.ToList();
            _attributeSettings.Clear();
            _nextAttributeRefresh = 0;
            foreach (SettingEntryBase entry in _allSettings)
                if (entry is ConfigSettingEntry config)
                    _attributeSettings.Add(config);

            BuildFilteredSettingList();
        }

        private void RefreshDynamicSettingAttributes(int frame)
        {
            // Include initially static/untagged entries: a later description can add
            // live flags. Stable sources need only reference checks, not reflection.
            int count = Math.Min(64, _attributeSettings.Count);
            for (int index = 0; index < count; index++)
            {
                if (_nextAttributeRefresh >= _attributeSettings.Count) _nextAttributeRefresh = 0;
                RefreshSettingAttributes(_attributeSettings[_nextAttributeRefresh++], frame);
            }
        }

        private void RefreshSettingAttributes(SettingEntryBase setting, int frame)
        {
            setting.RefreshDisplayAttributes(frame);
            if (setting.ConsumeVisibilityChange()) _settingsFilterDirty = true;
            if (setting.Browsable == false || setting.ReadOnly == true)
                SettingFieldDrawer.CancelSettingEditing(setting);
        }

        public bool IsSearching => SearchString.Length > 1;

        public void BuildFilteredSettingList()
        {
            SettingFieldDrawer.CancelKeyboardShortcutCapture();
            _settingsFilterDirty = true;
        }

        private void RebuildFilteredSettingList()
        {
            _settingsFilterDirty = false;
            // A caller can recollect settings during a mouse event. Retain the old
            // rows' Layout state until this safe point actually replaces their list.
            _blockedSettingLayouts.Clear();
            IEnumerable<SettingEntryBase> results = _allSettings.Where(setting => setting.Browsable != false);
            _modsWithoutSettings = string.Join(", ", _pluginsWithoutSettings.Concat(_allSettings
                    .Where(setting => setting.PluginInfo != null)
                    .GroupBy(setting => setting.PluginInfo)
                    .Where(group => group.All(setting => setting.Browsable == false))
                    .Select(group => group.Key.Name))
                .Select(name => name.TrimStart(new[] { '!' })).Distinct().OrderBy(name => name));
            var categoryOrders = _allSettings
                .Where(setting => setting.PluginInfo != null)
                .GroupBy(setting => Tuple.Create(setting.PluginInfo.GUID, setting.Category))
                .ToDictionary(
                    group => group.Key,
                    group => group.Select(setting => setting.CategoryOrder).Where(order => order != 0).DefaultIfEmpty(0).Max());

            if (HideSettings())
                results = results.Where(x => x is ConfigSettingEntry configEntry ? !configEntry.ShouldBeHidden() :
                    !(x is ExternalSettingEntry externalEntry) || !externalEntry.ShouldBeHidden());

            if (IsSearching)
            {
                string[] searchTokens = SearchString.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                results = results.Where(x => ContainsSearchString(x, searchTokens));
            }
            else
            {
                if (!_showAdvanced.Value)
                    results = results.Where(x => x.IsAdvanced != true);
                if (_showKeybinds.Value)
                    results = results.Where(x => IsKeyboardShortcut(x));
            }

            const bool settingsAreCollapsed = PluginsInitiallyCollapsed;

            var nonDefaultCollapsedPluginState = new HashSet<string>();
            var collapsedCategoryState = new Dictionary<Tuple<string, string>, bool>();
            foreach (var pluginSettings in _filteredSetings)
            {
                if (pluginSettings.Collapsed != settingsAreCollapsed)
                {
                    nonDefaultCollapsedPluginState.Add(pluginSettings.Info.Name);
                }

                foreach (var category in pluginSettings.Categories)
                    collapsedCategoryState[Tuple.Create(pluginSettings.Info.Name, category.Name)] = category.Collapsed;
            }

            _filteredSetings = results
                .GroupBy(x => x.PluginInfo)
                .Select(pluginSettings =>
                {
                    var originalCategoryOrder = pluginSettings.Select(x => x.Category).Distinct().ToList();

                    var categories = pluginSettings
                        .GroupBy(x => x.Category)
                        .Select(x => new
                        {
                            Group = x,
                            OriginalOrder = originalCategoryOrder.IndexOf(x.Key),
                            ExplicitOrder = categoryOrders.TryGetValue(Tuple.Create(pluginSettings.Key.GUID, x.Key), out int categoryOrder)
                                ? categoryOrder
                                : 0
                        })
                        .OrderByDescending(x => x.ExplicitOrder)
                        .ThenBy(x => x.OriginalOrder)
                        .Select(x => new PluginSettingsData.PluginSettingsGroupData(
                            x.Group.OrderByDescending(set => set.Order).ThenBy(set => set.DispName).ToList()) {
                            ID = $"{pluginSettings.Key.GUID}-{x.Group.Key}",
                            Name = x.Group.Key,
                            Collapsed = collapsedCategoryState.TryGetValue(Tuple.Create(pluginSettings.Key.Name, x.Group.Key), out var collapsed)
                                ? collapsed
                                : originalCategoryOrder.Count > 20 && x.Group.All(IsDefaultValue)
                        });

                    return new PluginSettingsData
                    {
                        Info = pluginSettings.Key,
                        Categories = categories.ToList(),
                        Collapsed = nonDefaultCollapsedPluginState.Contains(pluginSettings.Key.Name) ? !settingsAreCollapsed : settingsAreCollapsed
                    };
                })
                .OrderBy(x => x.Info.Name)
                .ThenBy(x => x.Info.GUID)
                .ToList();
        }

        private static bool IsKeyboardShortcut(SettingEntryBase x) => x.SettingType == typeof(KeyboardShortcut) || x.SettingType == typeof(KeyCode);

        private static bool ContainsSearchString(SettingEntryBase setting, string[] searchStrings)
        {
            var combinedSearchTarget = setting.PluginInfo.Name + "\n" +
                                       setting.PluginInfo.GUID + "\n" +
                                       setting.DispName + "\n" +
                                       setting.Category + "\n" +
                                       setting.Description + "\n" +
                                       setting.DefaultValue + "\n" +
                                       setting.SettingType.Name + "\n" +
                                       setting.Get();

            return searchStrings.All(s => combinedSearchTarget.IndexOf(s, StringComparison.InvariantCultureIgnoreCase) >= 0);
        }

        private void CalculateDefaultWindowRect()
        {
            var width = Mathf.Min(ScreenSystemWidth, DefaultWidth * (SplitView ? 1f + SplitViewPluginListWidth : 1f));
            var height = Mathf.Min(ScreenSystemHeight, DefaultHeight);
            var offset = Mathf.RoundToInt(Mathf.Min(ScreenSystemWidth - width, ScreenSystemHeight - height)) / 16f;

            DefaultWindowRect = new Rect(offset, offset, width, height);

            CalculateSettingsColumnsWidth(DefaultWindowRect.width);
        }

        internal static void DrawTooltip(Rect area)
        {
            if (!string.IsNullOrEmpty(GUI.tooltip))
            {
                var currentEvent = Event.current;

                var color = GUI.backgroundColor;
                GUI.backgroundColor = Palette.TooltipBackground;

                float width = 0f;
                GUIStyle style = GetTooltipStyle();
                string tooltip = GUI.tooltip.Replace("\r\n", "\n").Replace("\r", "\n");

                foreach (string line in tooltip.Split('\n'))
                {
                    style.CalcMinMaxWidth(new GUIContent(line), out _, out float w);
                    if (w > width)
                        width = w;
                }

                width = Mathf.Min(width + 2f, area.width * 0.8f);

                var height = GetTooltipStyle().CalcHeight(new GUIContent(tooltip), width) + 10f;

                var x = currentEvent.mousePosition.x + width > area.width
                    ? area.width - width
                    : currentEvent.mousePosition.x;

                var y = currentEvent.mousePosition.y + 25 + height > area.height
                    ? currentEvent.mousePosition.y - height
                    : currentEvent.mousePosition.y + 25;

                GUI.Box(new Rect(x, y, width, height), tooltip, GetTooltipStyle());
                GUI.backgroundColor = color;
            }
        }

        private void CreateBackgrounds()
        {
            if (WindowBackground == null)
            {
                var background = new Texture2D(1, 1, TextureFormat.ARGB32, false);
                background.SetPixel(0, 0, Palette.WindowBackground);
                background.Apply();
                WindowBackground = background;

                var entryBackground = new Texture2D(1, 1, TextureFormat.ARGB32, false);
                entryBackground.SetPixel(0, 0, Palette.EntryBackground);
                entryBackground.Apply();
                EntryBackground = entryBackground;

                var tooltipBackground = new Texture2D(1, 1, TextureFormat.ARGB32, false);
                tooltipBackground.SetPixel(0, 0, Palette.TooltipBackground);
                tooltipBackground.Apply();
                TooltipBackground = tooltipBackground;

                var headerBackground = new Texture2D(1, 1, TextureFormat.ARGB32, false);
                headerBackground.SetPixel(0, 0, Palette.HeaderBackground);
                headerBackground.Apply();
                HeaderBackground = headerBackground;

                var headerBackgroundHover = new Texture2D(1, 1, TextureFormat.ARGB32, false);
                headerBackgroundHover.SetPixel(0, 0, Palette.HeaderHoverBackground);
                headerBackgroundHover.Apply();
                HeaderBackgroundHover = headerBackgroundHover;

                var settingWindowBackground = new Texture2D(1, 1, TextureFormat.ARGB32, false);
                settingWindowBackground.SetPixel(0, 0, Palette.SettingWindowBackground);
                settingWindowBackground.Apply();
                SettingWindowBackground = settingWindowBackground;
            }
        }

        private void SetUnlockCursor(int lockState, bool cursorVisible)
        {
            if (_curLockState != null)
            {
                if (_obsoleteCursor)
                    _curLockState.SetValue(null, Convert.ToBoolean(lockState), null);
                else
                    _curLockState.SetValue(null, lockState, null);

                _curVisible.SetValue(null, cursorVisible, null);
            }
        }
    }
}
