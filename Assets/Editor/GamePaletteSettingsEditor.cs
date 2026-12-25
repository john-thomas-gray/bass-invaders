using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace CandyCruisers.Editor
{
    [InitializeOnLoad]
    internal static class PaletteTestEditor
    {
        internal static GamePaletteSettings Settings => GamePalette.EditorSettings;

        static PaletteTestEditor()
        {
            EditorSceneManager.sceneOpened += (scene, mode) =>
            {
                if (scene.path == PaletteTestScene.ScenePath) ScheduleSelection();
            };
            // Play mode restores the previous selection and then loads Gameplay additively.
            SceneManager.activeSceneChanged += (previous, current) =>
            {
                if (previous.path == PaletteTestScene.ScenePath) ScheduleSelection();
            };
        }

        private static void ScheduleSelection()
        {
            EditorApplication.delayCall -= SelectAfterLoad;
            EditorApplication.delayCall += SelectAfterLoad;
        }

        private static void SelectAfterLoad()
        {
            if (SceneManager.GetSceneByPath(PaletteTestScene.ScenePath).isLoaded) SelectSettings();
        }

        [MenuItem("Candy Cruisers/Palette Test")]
        internal static void Open()
        {
            if (EditorApplication.isPlaying) SelectSettings();
            else if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                EditorSceneManager.OpenScene(PaletteTestScene.ScenePath);
        }

        [MenuItem("Candy Cruisers/Palette Settings")]
        private static void SelectSettings()
        {
            var settings = Settings;
            Selection.activeObject = settings;
            if (!Application.isBatchMode) EditorGUIUtility.PingObject(settings);
        }
    }

    [CustomEditor(typeof(GamePaletteSettings))]
    internal sealed class GamePaletteSettingsEditor : UnityEditor.Editor
    {
        private static event Action ChannelsChanged;
        private static int requestedChannel;
        private static bool requestedPlayerShot;
        private static Foldout playerShotSection;

        internal static void SelectPlayerShot()
        {
            requestedPlayerShot = true;
            Selection.activeObject = PaletteTestEditor.Settings;
            // Selecting the same asset again doesn't rebuild its Inspector.
            if (playerShotSection != null) OpenPlayerShot(playerShotSection);
        }

        private static void OpenPlayerShot(Foldout section)
        {
            requestedPlayerShot = false;
            section.value = true;
            var tongue = section.Q("tongue");
            section.schedule.Execute(() => section.GetFirstAncestorOfType<ScrollView>()?.ScrollTo(tongue));
        }

        public override VisualElement CreateInspectorGUI()
        {
            var root = new VisualElement();
            var channels = ChannelSection();
            root.Add(Section("Global Palette", null, channels));
            root.Add(channels);
            var groups = serializedObject.FindProperty("categories");
            void AddCategory(PaletteCategory category) =>
                root.Add(Section(ObjectNames.NicifyVariableName(category.ToString()), groups.GetArrayElementAtIndex((int)category),
                    channels, category: category));
            // Show related sections together without reordering their serialized indices.
            foreach (var category in GamePalette.Categories)
            {
                if (category == PaletteCategory.SpecialShields || category == PaletteCategory.Warp) continue;
                AddCategory(category);
                if (category == PaletteCategory.RegularShields) AddCategory(PaletteCategory.SpecialShields);
                if (category == PaletteCategory.Abilities) AddCategory(PaletteCategory.Warp);
            }
            var shot = root.Q<Foldout>("Player Shot");
            root.RegisterCallback<AttachToPanelEvent>(_ =>
            {
                if (target != PaletteTestEditor.Settings) return;
                playerShotSection = shot;
                if (requestedPlayerShot) OpenPlayerShot(shot);
            });
            root.RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                if (playerShotSection == shot) playerShotSection = null;
            });
            root.TrackSerializedObjectValue(serializedObject, RefreshPausedShot);
            if (requestedChannel > 0 && target == PaletteTestEditor.Settings)
            {
                OpenChannel(channels, requestedChannel);
                requestedChannel = 0;
            }
            return root;
        }

        // Editor pause stops Update and LateUpdate. Refresh only the current pose.
        internal static void RefreshPausedShot(SerializedObject _)
        {
            if (EditorApplication.isPlaying && EditorApplication.isPaused && AnimationPreviewStage.Instance != null)
                AnimationPreviewStage.Instance.RefreshPlayerShot();
        }

        internal static VisualElement TongueControls(SerializedObject settings, string heading)
        {
            var tongue = new VisualElement { name = "tongue" };
            tongue.style.marginBottom = 8;
            tongue.Add(new Label(heading) { style = { unityFontStyleAndWeight = FontStyle.Bold } });
            AddSlider(tongue, settings.FindProperty("tongueBaseWidth"), "Base Width",
                "Width at the player's mouth in world units. The collision radius stays fixed.");
            AddSlider(tongue, settings.FindProperty("tongueEndWidth"), "End Width",
                "Width at the far end in world units. The tip bulb scales with this width.");
            AddSlider(tongue, settings.FindProperty("tongueMaxLength"), "Max Length",
                "Maximum distance the tongue can travel from the mouth in world units.");
            return tongue;
        }

        // Palette and component Inspectors can both be open. Only listen while a view is attached.
        private static void WatchChannels(VisualElement view, Action refresh)
        {
            void AfterUndo() => view.schedule.Execute(refresh);
            view.RegisterCallback<AttachToPanelEvent>(_ =>
            {
                ChannelsChanged += refresh;
                Undo.undoRedoPerformed += AfterUndo;
                refresh();
            });
            view.RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                ChannelsChanged -= refresh;
                Undo.undoRedoPerformed -= AfterUndo;
            });
        }

        private Foldout ChannelSection()
        {
            var settings = (GamePaletteSettings)target;
            var section = new Foldout { text = "Effect Channels", name = "Effect Channels", value = false };
            section.style.marginBottom = 4;
            var list = new VisualElement();
            void Refresh()
            {
                serializedObject.UpdateIfRequiredOrScript();
                var groups = serializedObject.FindProperty("channels");
                // Subscription indices are stable. Only add or remove the tail on creation and Undo.
                while (list.childCount > groups.arraySize)
                {
                    var last = list[list.childCount - 1];
                    last.Unbind();
                    last.RemoveFromHierarchy();
                }
                for (int i = 1; i <= groups.arraySize; i++)
                {
                    string title = settings.ChannelName(i);
                    if (i > list.childCount)
                    {
                        var added = Section(title, groups.GetArrayElementAtIndex(i - 1), channel: i);
                        list.Add(added);
                        if (list.panel != null) added.Bind(serializedObject);
                    }
                    var foldout = (Foldout)list[i - 1];
                    foldout.text = title;
                    foldout.Q<TextField>("channelName").SetValueWithoutNotify(title);
                }
            }
            var add = new Button(() =>
            {
                serializedObject.ApplyModifiedProperties();
                Undo.RecordObject(settings, "Add Effect Channel");
                int index = settings.AddChannel();
                EditorUtility.SetDirty(settings);
                serializedObject.Update();
                ChannelsChanged?.Invoke();
                OpenChannel(section, index);
            }) { text = "Add Channel", name = "addChannel" };
            add.style.alignSelf = Align.FlexStart;
            section.Add(add);
            section.Add(list);
            Refresh();
            WatchChannels(list, Refresh);
            return section;
        }

        private static void OpenChannel(Foldout section, int index, bool advanced = false)
        {
            var channel = section.Q<Foldout>("channel" + index);
            if (channel == null) return;
            section.value = channel.value = true;
            var target = advanced ? channel.Q<Foldout>("advancedColor") : channel;
            if (advanced) target.value = true;
            target.schedule.Execute(() => target.GetFirstAncestorOfType<ScrollView>()?.ScrollTo(target));
        }

        private void AddNameField(Foldout section, int channel)
        {
            var settings = (GamePaletteSettings)target;
            section.Add(new Label("Channel Name"));
            var name = new TextField { name = "channelName", isDelayed = true,
                tooltip = "Press Enter or leave the field to rename this channel everywhere." };
            section.Add(name);
            var warning = new HelpBox("Use a unique, non-empty name. Independent is reserved.", HelpBoxMessageType.Warning);
            warning.style.display = DisplayStyle.None;
            section.Add(warning);
            name.RegisterValueChangedCallback(change =>
            {
                serializedObject.ApplyModifiedProperties();
                Undo.RecordObject(settings, "Rename Effect Channel");
                bool accepted = settings.RenameChannel(channel, change.newValue);
                warning.style.display = accepted ? DisplayStyle.None : DisplayStyle.Flex;
                name.SetValueWithoutNotify(settings.ChannelName(channel));
                if (!accepted) return;
                EditorUtility.SetDirty(settings);
                serializedObject.Update();
                ChannelsChanged?.Invoke();
            });
        }

        private Foldout Section(string title, SerializedProperty group, Foldout channels = null, int channel = 0,
            PaletteCategory category = PaletteCategory.Original)
        {
            var section = new Foldout { text = title, name = channel > 0 ? "channel" + channel : title, value = group == null };
            section.style.marginBottom = 4;
            if (channel > 0) AddNameField(section, channel);
            SerializedProperty Field(string field) => group == null ? serializedObject.FindProperty(field) :
                group.FindPropertyRelative(field);
            SerializedProperty CategoryChannel(string field) => channel == 0 ? group?.FindPropertyRelative(field) : null;
            var colorChannel = CategoryChannel("colorChannel");
            var flickerChannel = CategoryChannel("flickerChannel");
            var squashChannel = CategoryChannel("squashChannel");
            var shakeChannel = CategoryChannel("shakeChannel");
            bool playerShot = category == PaletteCategory.PlayerShot;
            var wiggleChannel = playerShot ? serializedObject.FindProperty("wiggleChannel") : null;
            if (playerShot) section.Add(TongueControls(serializedObject, "Tongue"));
            var colors = new VisualElement { name = "localColor" };
            if (colorChannel != null) AddChannelPicker(section, colorChannel, colors, channels);
            section.Add(colors);
            var link = group == null ? null : Field("linkHueToGlobal");
            if (link != null)
            {
                var toggle = new Toggle("Link Hue to Global") { bindingPath = link.propertyPath,
                    tooltip = "Uncheck to use this category's hue instead of the global hue." };
                toggle.labelElement.style.minWidth = 0;
                colors.Add(toggle);
            }
            var hue = Field("hueShift");
            var saturation = Field("saturationMultiplier");
            var value = Field("valueMultiplier");
            var hueSlider = AddSlider(colors, hue);
            if (link != null)
            {
                hueSlider.SetEnabled(!link.boolValue);
                hueSlider.TrackPropertyValue(link, p => hueSlider.SetEnabled(!p.boolValue));
            }
            AddSlider(colors, saturation);
            AddSlider(colors, value);
            var advanced = Field("advancedColor");
            var advancedChannel = channel == 0 ? Field("advancedColorChannel") : null;
            void ResetAdvanced()
            {
                if (advancedChannel != null) advancedChannel.intValue = 0;
                ResetAdvancedFields(advanced);
            }
            section.Add(AdvancedColorControls(advanced, advancedChannel, channels, ResetAdvanced));
            var flicker = group?.FindPropertyRelative("flicker");
            var squash = group?.FindPropertyRelative("squash");
            var shake = group?.FindPropertyRelative("shake");
            var wiggle = channel > 0 ? Field("wiggle") : wiggleChannel != null ? serializedObject.FindProperty("wiggle") : null;
            if (group != null)
            {
                section.Add(EffectControls(flicker, flickerChannel, channels));
                section.Add(EffectControls(squash, squashChannel, channels));
                section.Add(EffectControls(shake, shakeChannel, channels));
                if (wiggle != null) section.Add(EffectControls(wiggle, wiggleChannel, channels));
            }
            var reset = new Button(() =>
            {
                serializedObject.Update();
                ResetAdvanced();
                if (colorChannel != null)
                    colorChannel.intValue = flickerChannel.intValue = squashChannel.intValue = shakeChannel.intValue = 0;
                if (playerShot)
                {
                    wiggleChannel.intValue = 0;
                    serializedObject.FindProperty("tongueBaseWidth").floatValue = GamePaletteSettings.DefaultTongueBaseWidth;
                    serializedObject.FindProperty("tongueEndWidth").floatValue = GamePaletteSettings.DefaultTongueEndWidth;
                    serializedObject.FindProperty("tongueMaxLength").floatValue = GamePaletteSettings.DefaultTongueMaxLength;
                }
                if (link != null) link.boolValue = true;
                hue.floatValue = 0;
                saturation.floatValue = value.floatValue = 1;
                if (group != null)
                {
                    ResetTiming(flicker, channel > 0);
                    ResetTiming(squash, channel > 0);
                    ResetTiming(shake, channel > 0, ShakeSettings.DefaultMilliseconds);
                    shake.FindPropertyRelative("xRange").floatValue = ShakeSettings.DefaultXRange;
                    shake.FindPropertyRelative("yRange").floatValue = ShakeSettings.DefaultYRange;
                    shake.FindPropertyRelative("curve").animationCurveValue = ShakeSettings.DefaultCurve;
                    flicker.FindPropertyRelative("peakSaturation").floatValue = FlickerSettings.DefaultPeakSaturation;
                    flicker.FindPropertyRelative("peakValue").floatValue = FlickerSettings.DefaultPeakValue;
                    squash.FindPropertyRelative("squashAmount").floatValue = SquashStretchSettings.DefaultSquash;
                    squash.FindPropertyRelative("stretchAmount").floatValue = SquashStretchSettings.DefaultStretch;
                }
                if (wiggle != null)
                {
                    ResetTiming(wiggle, true, WiggleSettings.DefaultMilliseconds);
                    wiggle.FindPropertyRelative("amplitude").floatValue = WiggleSettings.DefaultAmplitude;
                    wiggle.FindPropertyRelative("frequency").floatValue = WiggleSettings.DefaultFrequency;
                    wiggle.FindPropertyRelative("direction").intValue = (int)WiggleDirection.Outward;
                    wiggle.FindPropertyRelative("pinTip").boolValue = true;
                    wiggle.FindPropertyRelative("straightenAt").floatValue = WiggleSettings.DefaultStraightenAt;
                    wiggle.FindPropertyRelative("verticalStretch").floatValue = WiggleSettings.DefaultVerticalStretch;
                    wiggle.FindPropertyRelative("wiggleOnRetract").boolValue = false;
                    wiggle.FindPropertyRelative("damping").floatValue = WiggleSettings.DefaultDamping;
                }
                serializedObject.ApplyModifiedProperties();
            }) { name = "reset", text = "Reset", tooltip = channel > 0 ? "Reset this channel's effects and keep its name." :
                "Unlink all channels and reset only " + title };
            reset.style.marginTop = 6;
            reset.style.alignSelf = Align.FlexEnd;
            section.Add(reset);
            return section;
        }

        private static Foldout AdvancedColorControls(SerializedProperty settings, SerializedProperty subscription,
            Foldout channels, Action reset)
        {
            var section = new Foldout { text = "Advanced Color", name = "advancedColor", value = false };
            section.style.marginTop = 8;
            var local = new VisualElement { name = "localAdvancedColor" };
            if (subscription != null) AddChannelPicker(section, subscription, local, channels);
            section.Add(local);
            // Bind the extra sliders and swatches only for sections the artist opens.
            section.RegisterValueChangedCallback(change =>
            {
                if (!change.newValue || local.childCount != 0) return;
                AddAdvancedFields(local, settings);
                local.Bind(settings.serializedObject);
            });
            var button = new Button(() =>
            {
                var owner = settings.serializedObject;
                owner.Update();
                reset();
                owner.ApplyModifiedProperties();
            }) { name = "resetAdvancedColor", text = "Reset Advanced Color",
                tooltip = subscription == null ? "Reset only this channel's advanced colors." :
                    "Unlink Advanced Color and restore its local defaults. Keep the other settings." };
            button.style.alignSelf = Align.FlexEnd;
            section.Add(button);
            return section;
        }

        private static void AddAdvancedFields(VisualElement local, SerializedProperty settings)
        {
            SerializedProperty Field(string name) => settings.FindPropertyRelative(name);
            void AddToggle(VisualElement parent, SerializedProperty property, string caption = null)
            {
                var toggle = new Toggle(caption ?? property.displayName) { name = property.name,
                    bindingPath = property.propertyPath, tooltip = property.tooltip };
                toggle.labelElement.style.minWidth = 0;
                parent.Add(toggle);
            }
            ColorField Swatch(VisualElement parent, SerializedProperty property)
            {
                parent.Add(new Label(property.displayName) { tooltip = property.tooltip, style = { marginTop = 6 } });
                var color = new ColorField { name = property.name, showAlpha = false,
                    bindingPath = property.propertyPath, tooltip = property.tooltip };
                parent.Add(color);
                return color;
            }
            foreach (var name in new[] { "contrast", "vibrance", "gamma", "temperature", "tint", "blackLevel",
                "whiteLevel", "opacity", "emission", "bloom" })
                AddSlider(local, Field(name));
            Swatch(local, Field("shadowTint"));
            AddSlider(local, Field("shadowStrength"));
            Swatch(local, Field("highlightTint"));
            AddSlider(local, Field("highlightStrength"));
            AddSlider(local, Field("quantization"), "Quantization Levels");
            AddToggle(local, Field("preserveWhites"));
            AddToggle(local, Field("preserveBlacks"));

            local.Add(new Label("Individual Colors") { style = { marginTop = 8, unityFontStyleAndWeight = FontStyle.Bold },
                tooltip = "Adjust colors by their closest original hue, before any hue shifts." });
            var colors = Field("colors");
            foreach (var key in GamePalette.Colors)
            {
                var color = colors.GetArrayElementAtIndex((int)key);
                var group = new Foldout { name = key.ToString(), text = key.ToString(), value = false };
                var replace = color.FindPropertyRelative("replace");
                AddToggle(group, replace, "Replace Color");
                var replacement = Swatch(group, color.FindPropertyRelative("replacement"));
                replacement.SetEnabled(replace.boolValue);
                replacement.TrackPropertyValue(replace, p => replacement.SetEnabled(p.boolValue));
                AddSlider(group, color.FindPropertyRelative("hueShift"));
                AddSlider(group, color.FindPropertyRelative("saturationMultiplier"), "Saturation");
                AddSlider(group, color.FindPropertyRelative("valueMultiplier"), "Value");
                local.Add(group);
            }
        }

        private static void ResetAdvancedFields(SerializedProperty settings)
        {
            // Write each leaf so Unity refreshes existing bindings, including nested swatches.
            SerializedProperty Field(string name) => settings.FindPropertyRelative(name);
            foreach (var name in new[] { "contrast", "gamma", "whiteLevel", "opacity" })
                Field(name).floatValue = 1;
            foreach (var name in new[] { "vibrance", "temperature", "tint", "blackLevel", "emission", "bloom",
                "shadowStrength", "highlightStrength" })
                Field(name).floatValue = 0;
            Field("highlightTint").colorValue = Field("shadowTint").colorValue = Color.white;
            Field("preserveWhites").boolValue = Field("preserveBlacks").boolValue = false;
            Field("quantization").intValue = 0;
            var colors = Field("colors");
            foreach (var key in GamePalette.Colors)
            {
                var color = colors.GetArrayElementAtIndex((int)key);
                color.FindPropertyRelative("hueShift").floatValue = 0;
                color.FindPropertyRelative("saturationMultiplier").floatValue = 1;
                color.FindPropertyRelative("valueMultiplier").floatValue = 1;
                color.FindPropertyRelative("replace").boolValue = false;
                color.FindPropertyRelative("replacement").colorValue = GamePalette.Get(key, PaletteCategory.Original);
            }
        }

        private static void ResetTiming(SerializedProperty effect, bool enabled,
            float milliseconds = TimedEffectSettings.DefaultMilliseconds)
        {
            effect.FindPropertyRelative("enabled").boolValue = enabled;
            effect.FindPropertyRelative("timing").intValue = (int)FlickerTiming.Milliseconds;
            effect.FindPropertyRelative("milliseconds").floatValue = milliseconds;
            effect.FindPropertyRelative("beatLength").intValue = (int)FlickerBeatLength.One;
        }

        private static void AddChannelPicker(VisualElement parent, SerializedProperty subscription,
            VisualElement local, Foldout channels = null)
        {
            var owner = subscription.serializedObject;
            var palette = owner.targetObject as GamePaletteSettings ?? PaletteTestEditor.Settings;
            string caption = subscription.name == "squashChannel" ? "Squash & Stretch Channel" :
                ObjectNames.NicifyVariableName(subscription.name);
            var label = new Label(caption)
            {
                tooltip = "Use shared settings or choose Independent to return to the saved local settings."
            };
            label.style.marginTop = 6;
            parent.Add(label);
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            parent.Add(row);
            var field = new DropdownField { name = subscription.name };
            field.style.flexGrow = 1;
            field.style.flexBasis = 0;
            field.style.minWidth = 0;
            row.Add(field);
            var edit = new Button(() =>
            {
                if (channels != null) OpenChannel(channels, field.index, subscription.name == "advancedColorChannel");
                else
                {
                    requestedChannel = field.index;
                    Selection.activeObject = palette;
                }
            }) { text = "Edit", name = "edit" + char.ToUpperInvariant(subscription.name[0]) + subscription.name.Substring(1) };
            edit.style.flexShrink = 0;
            row.Add(edit);

            void ShowSource(SerializedProperty selected)
            {
                int index = selected.intValue;
                if (index < 0 || index >= field.choices.Count) index = 0;
                field.SetValueWithoutNotify(field.choices[index]);
                field.showMixedValue = selected.hasMultipleDifferentValues;
                field.tooltip = index > 0 ? "Shared settings from " + field.value : label.tooltip;
                bool shared = index > 0 && !field.showMixedValue;
                edit.style.display = shared ? DisplayStyle.Flex : DisplayStyle.None;
                local.style.display = shared ? DisplayStyle.None : DisplayStyle.Flex;
            }
            void Refresh()
            {
                var names = new List<string> { "Independent" };
                if (palette != null)
                    for (int i = 1; i <= palette.ChannelCount; i++) names.Add(palette.ChannelName(i));
                field.choices = names;
                ShowSource(subscription);
            }
            Refresh();
            WatchChannels(row, Refresh);
            row.TrackPropertyValue(subscription, ShowSource);
            field.RegisterValueChangedCallback(change =>
            {
                int index = field.choices.IndexOf(change.newValue);
                if (index < 0) return;
                owner.UpdateIfRequiredOrScript();
                subscription.intValue = index;
                owner.ApplyModifiedProperties();
                ShowSource(subscription);
            });
        }

        // Separate labels keep the full slider track usable in narrow Inspectors.
        private static PropertyField AddSlider(VisualElement parent, SerializedProperty property,
            string caption = null, string tooltip = null)
        {
            var label = new Label(caption ?? property.displayName) { tooltip = tooltip ?? property.tooltip };
            label.style.marginTop = 6;
            parent.Add(label);
            var slider = new PropertyField(property, string.Empty) { name = property.name, tooltip = label.tooltip };
            parent.Add(slider);
            return slider;
        }

        private static void AddDropdown(VisualElement parent, SerializedProperty property,
            System.Enum initial, string caption, string tooltip)
        {
            var label = new Label(caption) { tooltip = tooltip };
            label.style.marginTop = 6;
            parent.Add(label);
            var field = new EnumField(initial) { name = property.name, bindingPath = property.propertyPath, tooltip = tooltip };
            parent.Add(field);
        }

        internal static VisualElement EffectControls(SerializedProperty effect, SerializedProperty subscription,
            Foldout channels = null)
        {
            bool squash = effect.name == "squash", wiggle = effect.name == "wiggle", shake = effect.name == "shake";
            string caption = squash ? "Squash & Stretch" : effect.displayName;
            var root = new VisualElement();
            var section = new VisualElement { name = "local" + effect.displayName };
            if (subscription != null) AddChannelPicker(root, subscription, section, channels);
            root.Add(section);
            var enabled = effect.FindPropertyRelative("enabled");
            var toggle = new Toggle(caption) { name = effect.name, bindingPath = enabled.propertyPath,
                tooltip = squash ? "Compress and stretch the artwork without changing the hit area." :
                    wiggle ? "Ripple the tongue during extension. Enemy contact immediately pulls it straight for the return." :
                    shake ? "Shake the artwork within the horizontal and vertical limits without moving its hit area." :
                    "Pulse saturation and brightness while preserving each color's hue, even when gameplay is frozen." };
            toggle.style.marginTop = 8;
            toggle.labelElement.style.minWidth = 0;
            section.Add(toggle);
            var controls = new VisualElement();
            section.Add(controls);
            var timing = effect.FindPropertyRelative("timing");
            AddDropdown(controls, timing, FlickerTiming.Milliseconds, caption + " Timing",
                "Use a fixed cycle in milliseconds or follow the music tempo in beats per minute (BPM).");
            var milliseconds = new VisualElement { name = "millisecondsControl" };
            controls.Add(milliseconds);
            AddSlider(milliseconds, effect.FindPropertyRelative("milliseconds"), shake ? "Milliseconds per Step" : "Milliseconds per Cycle",
                shake ? "Time to move to the next random offset. Smaller values shake faster. Zero stops the effect." :
                wiggle ? "Wave speed. 250 milliseconds means four cycles per second. Zero stops the effect." :
                    "Time for one complete cycle. Zero stops the effect.");
            var beats = new VisualElement { name = "beatLengthControl" };
            controls.Add(beats);
            AddDropdown(beats, effect.FindPropertyRelative("beatLength"), FlickerBeatLength.One, shake ? "Beats per Step" : "Beats per Cycle",
                shake ? "Time between offsets in beats. A quarter beat moves to four offsets per beat." :
                wiggle ? "Set the wave speed in beats. One beat moves the wave through one cycle per beat." :
                    "Align the peak with the music. A 1/16 beat cycle gives 16 pulses per beat. Very short cycles can look uneven at lower frame rates.");
            void ShowUnit(SerializedProperty mode)
            {
                bool synced = mode.intValue == (int)FlickerTiming.BPM;
                milliseconds.style.display = synced ? DisplayStyle.None : DisplayStyle.Flex;
                beats.style.display = synced ? DisplayStyle.Flex : DisplayStyle.None;
            }
            ShowUnit(timing);
            section.TrackPropertyValue(timing, ShowUnit);
            if (wiggle) AddWiggleControls(controls, effect);
            else if (shake)
            {
                AddSlider(controls, effect.FindPropertyRelative("xRange"), "X Range",
                    "Maximum distance left or right in world units. Zero disables horizontal motion.");
                AddSlider(controls, effect.FindPropertyRelative("yRange"), "Y Range",
                    "Maximum distance up or down in world units. Zero disables vertical motion.");
                const string hint = "Horizontal is time through each step. Vertical is progress from the previous offset (0) to the next (1).";
                var label = new Label("Motion Curve") { tooltip = hint };
                label.style.marginTop = 6;
                controls.Add(label);
                var curve = new CurveField
                {
                    name = "curve", bindingPath = effect.FindPropertyRelative("curve").propertyPath,
                    ranges = new Rect(0, 0, 1, 1), tooltip = hint
                };
                curve.style.height = 36;
                controls.Add(curve);
            }
            else if (squash)
            {
                AddSlider(controls, effect.FindPropertyRelative("squashAmount"), "Squash Amount",
                    "At the peak, 0.2 reduces height by 20% and widens the artwork. In beat mode the peak lands on the beat.");
                AddSlider(controls, effect.FindPropertyRelative("stretchAmount"), "Stretch Amount",
                    "Half a cycle after the squash, 0.2 increases height by 20% and narrows the artwork.");
            }
            else
            {
                AddSlider(controls, effect.FindPropertyRelative("peakSaturation"), "Peak Saturation",
                    "At the peak, 0 removes saturation, 1 keeps each color's saturation, and 2 doubles it up to full saturation.");
                AddSlider(controls, effect.FindPropertyRelative("peakValue"), "Peak Value",
                    "At the peak, 0 gives black, 1 keeps each color's brightness, and 2 doubles it up to full brightness.");
            }
            controls.SetEnabled(enabled.boolValue);
            controls.TrackPropertyValue(enabled, p => controls.SetEnabled(p.boolValue));
            return root;
        }

        private static void AddWiggleControls(VisualElement controls, SerializedProperty effect)
        {
            SerializedProperty Field(string name) => effect.FindPropertyRelative(name);
            void AddToggle(string name, string label, string tooltip)
            {
                var toggle = new Toggle(label) { name = name, bindingPath = Field(name).propertyPath, tooltip = tooltip };
                toggle.labelElement.style.minWidth = 0;
                controls.Add(toggle);
            }
            AddSlider(controls, Field("amplitude"), "Amplitude",
                "Maximum sideways movement in world units. The wave fades as the tongue extends.");
            AddSlider(controls, Field("frequency"), "Frequency",
                "Number of waves along the tongue. Use the timing controls to change how fast they move.");
            AddDropdown(controls, Field("direction"), WiggleDirection.Outward, "Direction",
                "Send waves toward the tip, toward the mouth, or let the tongue sway in place.");
            AddToggle("pinTip", "Pin Tip", "Keep the visible tip centered on the straight shot path.");
            AddSlider(controls, Field("straightenAt"), "Straighten At",
                "Fraction of full extension where the wave disappears. At 0.9 the last 10% is straight.");
            AddSlider(controls, Field("verticalStretch"), "Vertical Stretch",
                "Stretch the artwork during the final extension and after a hit. The shot's reach stays the same.");
            AddToggle("wiggleOnRetract", "Wiggle on Retract",
                "Allow the wave to return after a miss. Enemy contact always pulls the tongue taut.");
            AddSlider(controls, Field("damping"), "Damping (seconds)",
                "How long the stretch and any returning wave take to fade after a miss.");
        }
    }

    [CustomPropertyDrawer(typeof(TimedEffectSettings), true)]
    internal sealed class EffectSettingsDrawer : PropertyDrawer
    {
        public override VisualElement CreatePropertyGUI(SerializedProperty property) =>
            GamePaletteSettingsEditor.EffectControls(property, property.serializedObject.FindProperty(property.name + "Channel"));
    }

    [CustomEditor(typeof(TongueShot))]
    internal sealed class TongueShotEditor : UnityEditor.Editor
    {
        private SerializedObject palette;

        public override VisualElement CreateInspectorGUI()
        {
            var root = new VisualElement();
            InspectorElement.FillDefaultInspector(root, serializedObject, this);
            var settings = PaletteTestEditor.Settings;
            if (settings == null) return root;
            palette ??= new SerializedObject(settings);
            var controls = GamePaletteSettingsEditor.TongueControls(palette, "Player Shot");
            root.Add(controls);
            root.Add(new HelpBox("These sliders edit the shared palette and persist after Play mode.", HelpBoxMessageType.Info));
            root.Add(new Button(GamePaletteSettingsEditor.SelectPlayerShot) { text = "Open Player Shot in Palette Settings" });
            // Unity binds the default fields to the scene component first.
            controls.schedule.Execute(() =>
            {
                controls.Bind(palette);
                controls.TrackSerializedObjectValue(palette, GamePaletteSettingsEditor.RefreshPausedShot);
            });
            return root;
        }

        private void OnDisable() => palette?.Dispose();
    }

    [CustomEditor(typeof(PaletteTestScene))]
    internal sealed class PaletteTestSceneEditor : UnityEditor.Editor
    {
        public override VisualElement CreateInspectorGUI() => new InspectorElement(PaletteTestEditor.Settings);
    }
}
