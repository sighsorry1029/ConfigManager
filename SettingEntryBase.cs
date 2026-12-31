// Based on code made by MarC0 / ManlyMarco
// Copyright 2018 GNU General Public License v3.0

using BepInEx;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Reflection;

namespace ConfigurationManager
{
    /// <summary>
    /// Class representing all data about a setting collected by ConfigurationManager.
    /// </summary>
    public abstract class SettingEntryBase
    {
        /// <summary>
        /// List of values this setting can take
        /// </summary>
        public object[] AcceptableValues { get; protected set; }

        /// <summary>
        /// Range of the values this setting can take
        /// </summary>
        public KeyValuePair<object, object> AcceptableValueRange { get; protected set; }

        /// <summary>
        /// Should the setting be shown as a percentage (only applies to value range settings)
        /// </summary>
        public bool? ShowRangeAsPercent { get; protected set; }

        /// <summary>
        /// Custom setting draw action.
        /// Use either CustomDrawer or CustomHotkeyDrawer, using both at the same time leads to undefined behaviour.
        /// </summary>
        public Action<BepInEx.Configuration.ConfigEntryBase> CustomDrawer { get; private set; }

        /// <summary>
        /// Custom setting draw action that allows polling keyboard input with the Input class.
        /// Use either CustomDrawer or CustomHotkeyDrawer, using both at the same time leads to undefined behaviour.
        /// </summary>
        public CustomHotkeyDrawerFunc CustomHotkeyDrawer { get; private set; }

        /// <summary>
        /// Custom setting draw action that allows polling keyboard input with the Input class.
        /// </summary>
        /// <param name="setting">Setting currently being set, is available</param>
        /// <param name="isCurrentlyAcceptingInput">Set this ref parameter to true when you want the current setting drawer to receive Input events. Remember to set it to false after you are done!</param>
        public delegate void CustomHotkeyDrawerFunc(BepInEx.Configuration.ConfigEntryBase setting, ref bool isCurrentlyAcceptingInput);

        /// <summary>
        /// Show this setting in the settings screen at all? If false, don't show.
        /// </summary>
        public bool? Browsable { get; protected set; }

        /// <summary>
        /// Category the setting is under. Null to be directly under the plugin.
        /// </summary>
        public string Category { get; protected set; }

        /// <summary>
        /// If set, a "Default" button will be shown next to the setting to allow resetting to default.
        /// </summary>
        public object DefaultValue { get; protected set; }

        /// <summary>
        /// Force the "Reset" button to not be displayed, even if a valid DefaultValue is available.
        /// </summary>
        public bool HideDefaultButton { get; protected set; }

        /// <summary>
        /// Force the setting name to not be displayed. Should only be used with a <see cref="CustomDrawer"/> to get more space.
        /// Can be used together with <see cref="HideDefaultButton"/> to gain even more space.
        /// </summary>
        public bool HideSettingName { get; protected set; }

        /// <summary>
        /// Optional description shown when hovering over the setting
        /// </summary>
        public string Description { get; protected internal set; }

        /// <summary>
        /// Name of the setting
        /// </summary>
        public virtual string DispName { get; protected internal set; }

        /// <summary>
        /// Plugin this setting belongs to
        /// </summary>
        public BepInPlugin PluginInfo { get; protected internal set; }

        /// <summary>
        /// Only allow showing of the value. False whenever possible by default.
        /// </summary>
        public bool? ReadOnly { get; protected set; }

        /// <summary>
        /// Type of the variable
        /// </summary>
        public abstract Type SettingType { get; }

        /// <summary>
        /// Instance of the plugin that owns this setting
        /// </summary>
        public BaseUnityPlugin PluginInstance { get; private set; }

        /// <summary>
        /// Is this setting advanced
        /// </summary>
        public bool? IsAdvanced { get; internal set; }

        /// <summary>
        /// Order of the setting on the settings list relative to other settings in a category. 0 by default, higher is shown first.
        /// </summary>
        public int Order { get; protected set; }

        /// <summary>
        /// Order of the category relative to other categories. 0 keeps the plugin's original category order.
        /// </summary>
        public int CategoryOrder { get; protected set; }

        // Optional ConfigurationManagerAttributes metadata. In normal setting order,
        // supply all rows of the first column, then the matching rows of the second.
        public string GridGroup { get; private set; }
        public int GridRows { get; private set; }
        public string GridColumn { get; private set; }
        public string GridRow { get; private set; }

        internal bool IsGridNumber => !string.IsNullOrWhiteSpace(GridGroup) && GridRows > 0 &&
            !string.IsNullOrWhiteSpace(GridColumn) && !string.IsNullOrWhiteSpace(GridRow) &&
            this is ConfigSettingEntry && SettingType == typeof(float) && !HideSettingName &&
            CustomDrawer == null && CustomHotkeyDrawer == null && AcceptableValues == null &&
            AcceptableValueRange.Key == null && ShowRangeAsPercent != true;

        /// <summary>
        /// Get the value of this setting
        /// </summary>
        public abstract object Get();

        /// <summary>
        /// Set the value of this setting
        /// </summary>
        public void Set(object newVal)
        {
            RefreshDynamicAttributes();
            if (ReadOnly != true && Browsable != false)
                SetValue(newVal);
        }

        private int _attributesDisplayFrame = int.MinValue;
        private bool _visibilityChanged;

        internal virtual bool RefreshDynamicAttributes() => false;
        internal virtual bool HaveAttributeSourcesChanged() => false;

        internal bool RefreshDisplayAttributes(int frame)
        {
            if (_attributesDisplayFrame == frame && !HaveAttributeSourcesChanged()) return false;
            _attributesDisplayFrame = frame;
            return RefreshDynamicAttributes();
        }

        // A write can refresh these flags before the next display pass. Keep the
        // visibility change until the window schedules its filtered-list rebuild.
        internal bool ConsumeVisibilityChange()
        {
            bool changed = _visibilityChanged;
            _visibilityChanged = false;
            return changed;
        }

        protected bool ApplyDynamicAttributes(bool? browsable, bool? readOnly)
        {
            bool changed = Browsable != browsable || ReadOnly != readOnly;
            if (Browsable != browsable) _visibilityChanged = true;
            Browsable = browsable;
            ReadOnly = readOnly;
            return changed;
        }

        internal virtual void TrackAttributeValue(string name, object source, MemberInfo member,
            object value, bool readFailed = false) { }

        /// <summary>
        /// Implementation of <see cref="Set"/>
        /// </summary>
        protected abstract void SetValue(object newVal);

        /// <summary>
        /// Custom converter from setting type to string for the textbox
        /// </summary>
        public Func<object, string> ObjToStr { get; internal set; }

        /// <summary>
        /// Custom converter from string to setting type for the textbox
        /// </summary>
        public Func<string, object> StrToObj { get; internal set; }

        private static readonly PropertyInfo[] MyProperties = typeof(SettingEntryBase).GetProperties(BindingFlags.Instance | BindingFlags.Public);

        internal string SettingID => PluginInfo == null ? "" : $"{PluginInfo.GUID}-{Category}-{DispName}";

        internal void SetFromAttributes(object[] attribs, BaseUnityPlugin pluginInstance)
        {
            PluginInstance = pluginInstance;
            PluginInfo = pluginInstance?.Info?.Metadata;
            ReadAttributeTags(attribs, dynamicOnly: false);
        }

        // Rebinding live flags uses the same ordering and tag contract as collection,
        // without rereading unrelated getters or changing the current drawer/layout.
        internal void ReadAttributeTags(object[] attribs, bool dynamicOnly)
        {
            if (attribs == null || attribs.Length == 0) return;

            foreach (var attrib in attribs)
            {
                switch (attrib)
                {
                    case null: break;

                    case DisplayNameAttribute da:
                        if (!dynamicOnly) DispName = da.DisplayName;
                        break;
                    case CategoryAttribute ca:
                        if (!dynamicOnly) Category = ca.Category;
                        break;
                    case DescriptionAttribute de:
                        if (!dynamicOnly) Description = de.Description;
                        break;
                    case DefaultValueAttribute def:
                        if (!dynamicOnly) DefaultValue = def.Value;
                        break;
                    case ReadOnlyAttribute ro:
                        if (!dynamicOnly) ReadOnly = ro.IsReadOnly;
                        TrackAttributeValue(nameof(ReadOnly), null, null, ro.IsReadOnly);
                        break;
                    case BrowsableAttribute bro:
                        if (!dynamicOnly) Browsable = bro.Browsable;
                        TrackAttributeValue(nameof(Browsable), null, null, bro.Browsable);
                        break;

                    case Action<SettingEntryBase> newCustomDraw:
                        if (!dynamicOnly) CustomDrawer = _ => newCustomDraw(this);
                        break;
                    case string str:
                        switch (str)
                        {
                            case "ReadOnly":
                                if (!dynamicOnly) ReadOnly = true;
                                TrackAttributeValue(nameof(ReadOnly), null, null, true);
                                break;
                            case "Browsable":
                                if (!dynamicOnly) Browsable = true;
                                TrackAttributeValue(nameof(Browsable), null, null, true);
                                break;
                            case "Unbrowsable": case "Hidden":
                                if (!dynamicOnly) Browsable = false;
                                TrackAttributeValue(nameof(Browsable), null, null, false);
                                break;
                            case "Advanced": if (!dynamicOnly) IsAdvanced = true; break;
                        }
                        break;

                    // Copy attributes from a specially formatted object, currently recommended
                    default:

                        var attrType = attrib.GetType();
                        if (attrType.Name == "ConfigurationManagerAttributes")
                        {
                            var otherProperties = attrType.GetProperties(BindingFlags.Instance | BindingFlags.Public);
                            foreach (var propertyPair in MyProperties.Join(otherProperties, my => my.Name, other => other.Name, (my, other) => new { my, other }))
                            {
                                if (dynamicOnly && propertyPair.my.Name != nameof(Browsable) && propertyPair.my.Name != nameof(ReadOnly)) continue;
                                try
                                {
                                    var val = propertyPair.other.GetValue(attrib);
                                    if (!dynamicOnly && val != null)
                                        propertyPair.my.SetValue(this, val);
                                    TrackAttributeValue(propertyPair.my.Name, attrib, propertyPair.other, val);
                                }
                                catch (Exception ex)
                                {
                                    TrackAttributeValue(propertyPair.my.Name, attrib, propertyPair.other, null, readFailed: true);
                                    ConfigurationManager.LogInfo($"Failed to copy value {propertyPair.my.Name} from provided tag object {attrType.FullName} - " + ex.Message);
                                }
                            }

                            var otherFields = attrType.GetFields(BindingFlags.Instance | BindingFlags.Public);
                            foreach (var fieldPair in MyProperties.Join(otherFields, my => my.Name, other => other.Name, (my, other) => new { my, other }))
                            {
                                if (dynamicOnly && fieldPair.my.Name != nameof(Browsable) && fieldPair.my.Name != nameof(ReadOnly)) continue;
                                try
                                {
                                    var val = fieldPair.other.GetValue(attrib);
                                    if (!dynamicOnly && val != null)
                                        fieldPair.my.SetValue(this, val);
                                    TrackAttributeValue(fieldPair.my.Name, attrib, fieldPair.other, val);
                                }
                                catch (Exception ex)
                                {
                                    TrackAttributeValue(fieldPair.my.Name, attrib, fieldPair.other, null, readFailed: true);
                                    ConfigurationManager.LogInfo($"Failed to copy value {fieldPair.my.Name} from provided tag object {attrType.FullName} - " + ex.Message);
                                }
                            }
                            break;
                        }
                        return;
                }
            }

        }

        public override string ToString() => SettingID;
    }
}
