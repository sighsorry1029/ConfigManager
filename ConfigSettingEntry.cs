// Based on code made by MarC0 / ManlyMarco
// Copyright 2018 GNU General Public License v3.0

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;

namespace ConfigurationManager
{
    internal sealed class ConfigSettingEntry : SettingEntryBase
    {
        public ConfigEntryBase Entry { get; }
        private readonly List<DynamicAttributeValue> attributeValues = new List<DynamicAttributeValue>();
        private ConfigDescription attributeDescription;
        private object[] attributeTags;
        private object[] attributeSources;
        internal bool HasDynamicAttributes { get; private set; }

        public ConfigSettingEntry(ConfigEntryBase entry, BaseUnityPlugin owner)
        {
            Entry = entry;
            CacheAttributeSources();

            DispName = entry.Definition.Key;
            Category = entry.Definition.Section;
            Description = entry.Description?.Description;

            var converter = TomlTypeConverter.GetConverter(entry.SettingType);
            if (converter != null)
            {
                ObjToStr = o => converter.ConvertToString(o, entry.SettingType);
                StrToObj = s => converter.ConvertToObject(s, entry.SettingType);
            }

            var values = entry.Description?.AcceptableValues;
            if (values != null)
                GetAcceptableValues(values);

            DefaultValue = entry.DefaultValue;

            SetFromAttributes(attributeSources, owner);
            ApplyAttributeValues();
            ConsumeVisibilityChange();
        }

        // Record overrides in the same order as the initial attribute parser.
        // This includes static tags so an earlier dynamic tag cannot overrule them.
        internal override void TrackAttributeValue(string name, object source, MemberInfo member,
            object value, bool readFailed = false)
        {
            if (name != nameof(Browsable) && name != nameof(ReadOnly)) return;
            bool isDynamic = member is PropertyInfo property &&
                property.GetIndexParameters().Length == 0 && property.GetGetMethod() != null &&
                !property.GetGetMethod().IsStatic && IsBoolean(property.PropertyType) ||
                member is FieldInfo field && !field.IsStatic && IsBoolean(field.FieldType);
            if (!isDynamic && !(value is bool)) return;
            attributeValues.Add(new DynamicAttributeValue(name == nameof(ReadOnly), source,
                isDynamic ? member : null, value is bool boolean ? (bool?)boolean : null, readFailed));
            HasDynamicAttributes |= isDynamic;
        }

        private static bool IsBoolean(Type type) => type == typeof(bool) || type == typeof(bool?);

        private void CacheAttributeSources()
        {
            attributeDescription = Entry.Description;
            attributeTags = attributeDescription?.Tags;
            // A separate snapshot also catches replacement/reordering inside the same array.
            attributeSources = attributeTags == null || attributeTags.Length == 0
                ? Array.Empty<object>() : (object[])attributeTags.Clone();
        }

        internal override bool HaveAttributeSourcesChanged()
        {
            ConfigDescription description = Entry.Description;
            object[] tags = description?.Tags;
            if (!ReferenceEquals(description, attributeDescription) || !ReferenceEquals(tags, attributeTags)) return true;
            int count = tags?.Length ?? 0;
            if (count != attributeSources.Length) return true;
            for (int index = 0; index < count; index++)
                if (!ReferenceEquals(tags[index], attributeSources[index])) return true;
            return false;
        }

        internal override bool RefreshDynamicAttributes()
        {
            if (HaveAttributeSourcesChanged())
            {
                CacheAttributeSources();
                attributeValues.Clear();
                HasDynamicAttributes = false;
                // Only live flags are rebound; translated names, descriptions and
                // custom drawers still follow the existing full-collection lifecycle.
                ReadAttributeTags(attributeSources, dynamicOnly: true);
            }
            else
            {
                if (!HasDynamicAttributes) return false;
                foreach (DynamicAttributeValue value in attributeValues) value.Refresh();
            }
            return ApplyAttributeValues();
        }

        private bool ApplyAttributeValues()
        {
            bool? browsable = null;
            bool? readOnly = null;
            foreach (DynamicAttributeValue value in attributeValues)
            {
                if (!value.Value.HasValue) continue;
                if (value.IsReadOnly) readOnly = value.Value;
                else browsable = value.Value;
            }
            return ApplyDynamicAttributes(browsable, readOnly);
        }

        private sealed class DynamicAttributeValue
        {
            private readonly object source;
            private readonly MemberInfo member;
            private bool failureLogged;
            internal bool IsReadOnly { get; }
            internal bool? Value { get; private set; }

            internal DynamicAttributeValue(bool isReadOnly, object source, MemberInfo member,
                bool? initialValue, bool readFailed)
            {
                IsReadOnly = isReadOnly;
                this.source = source;
                this.member = member;
                // An initially failing lock getter has no known permissive value.
                Value = readFailed && isReadOnly ? true : initialValue;
                if (readFailed) LogFailure();
            }

            internal void Refresh()
            {
                if (member == null) return;
                try
                {
                    object value = member is PropertyInfo property
                        ? property.GetValue(source, null)
                        : ((FieldInfo)member).GetValue(source);
                    // Null means this tag does not override an earlier tag/default.
                    Value = value is bool boolean ? (bool?)boolean : null;
                }
                catch (Exception)
                {
                    // Retain the last successful source value, including a lock.
                    LogFailure();
                }
            }

            private void LogFailure()
            {
                if (failureLogged) return;
                failureLogged = true;
                ConfigurationManager.LogWarning("Could not refresh " + member.Name + " from " +
                    source.GetType().FullName + "; retaining its previous state.");
            }
        }

        private void GetAcceptableValues(AcceptableValueBase values)
        {
            var t = values.GetType();
            var listProp = t.GetProperty(nameof(AcceptableValueList<bool>.AcceptableValues), BindingFlags.Instance | BindingFlags.Public);
            if (listProp != null)
            {
                AcceptableValues = ((IEnumerable)listProp.GetValue(values, null)).Cast<object>().ToArray();
            }
            else
            {
                var minProp = t.GetProperty(nameof(AcceptableValueRange<bool>.MinValue), BindingFlags.Instance | BindingFlags.Public);
                var maxProp = t.GetProperty(nameof(AcceptableValueRange<bool>.MaxValue), BindingFlags.Instance | BindingFlags.Public);
                if (minProp != null && maxProp != null)
                    AcceptableValueRange = new KeyValuePair<object, object>(minProp.GetValue(values, null), maxProp.GetValue(values, null));
            }
        }

        public override Type SettingType => Entry.SettingType;

        public override object Get()
        {
            return PathOfValheimanCompatibility.TryGetValue(this, out object value) ? value : Entry.BoxedValue;
        }

        protected override void SetValue(object newVal)
        {
            if (PathOfValheimanCompatibility.ShouldBlockSet(this)) return;
            Entry.BoxedValue = newVal;
        }

        internal bool ShouldBeHidden()
        {
            return ConfigurationManager.IsSettingHidden($"{PluginInfo.GUID}={Entry.Definition.Section}={Entry.Definition.Key}");
        }
    }
}
