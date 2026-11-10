# Dynamic setting visibility and editing

Mod authors can update `Browsable` and `ReadOnly` on the standard
`ConfigurationManagerAttributes` tag attached to a setting's `ConfigDescription`.
Public instance fields and readable, non-indexed properties of type `bool` or
`bool?` are supported. Updating the attached tag is sufficient. If a mod replaces
the `ConfigDescription`, its tag array, or an object inside that array,
ConfigManager reconnects these two flags to the current tags. Update the tags
currently attached to the entry; a detached tag no longer controls its state.

For example, inside an existing BepInEx plugin (using `BepInEx.Configuration`):

```csharp
private sealed class ConfigurationManagerAttributes
{
    public bool? Browsable;
    public bool? ReadOnly;
}

private void Awake()
{
    var enabled = Config.Bind("General", "Enabled", true, "Enable this feature.");
    var radiusAttributes = new ConfigurationManagerAttributes
    {
        Browsable = enabled.Value
    };
    Config.Bind("General", "Radius", 10f,
        new ConfigDescription("Feature radius.", null, radiusAttributes));

    enabled.SettingChanged += (sender, args) => radiusAttributes.Browsable = enabled.Value;
}
```

To keep the dependent setting visible but disabled, use
`ReadOnly = !enabled.Value` instead of `Browsable = enabled.Value`, both initially
and in the event handler. When a setting becomes hidden or read-only, pending
ConfigManager editor drafts are discarded. Hidden settings remain collected and
can reappear without reopening F1. These flags govern ConfigManager's editing
controls; they do not prevent the owning mod from writing its own configuration.

Refresh runs automatically while F1 is open. Visible settings are checked with a
per-frame cache, and up to 64 collected BepInEx settings are checked in rotation
each frame, including hidden settings. A change is therefore not guaranteed to
appear in the same frame for every setting. A nullable value of `null` removes
that tag's override, preserving the original tag precedence. Removed tags no
longer contribute overrides. Source replacement is also checked before writing,
even if the setting has already been displayed in that frame.

Other attributes, including translated names/descriptions and custom drawers,
are not dynamically refreshed; reopening F1 recollects them. ConfigManager does
not infer dependencies between settings. Stable tag sources reuse their cached
members; reflection discovery is repeated only when the sources change.

The assembly name remains `ConfigManager`. Automatic tag refresh works
independently of legacy reflection code that searches for an assembly named
`ConfigurationManager`; it does not make that exact-name lookup succeed.
