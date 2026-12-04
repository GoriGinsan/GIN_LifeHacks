using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Timeline;
using Key = System.Collections.Generic.KeyValuePair<float, Timeline.Keyframe>;
using Native = Timeline.Timeline;

namespace GinTimelineHack
{
    public sealed partial class Plugin
    {
        MethodInfo nativeFindOccupant;
        Version nativeVersion;
        bool contractValidated;
        string contractProblem;

        // Timeline builds this helper was run against in the game. They only decide what the log says:
        // any build is accepted when every Timeline member the helper uses is there with the same
        // signature (CheckNativeContract), because an upstream update usually only adds members.
        static readonly Version[] TestedTimelineBuilds = new Version[]
        {
            new Version(1, 4, 2, 0),
            new Version(1, 5, 6, 0),
            new Version(1, 6, 0, 0),
        };

        // Timeline 1.5.6 is the first build that needs ShalltyUtils 1.3.1 or later (r2.25 release note).
        static readonly Version ShalltyFloorFromTimeline = new Version(1, 5, 6, 0);

        // The old binary remains the compilation baseline; no new public assembly reference is required.
        // When a member is missing, the helper stays off and Timeline's own window is left untouched.
        bool ValidateNativeContract()
        {
            if (contractValidated)
            {
                return true;
            }

            nativeVersion = typeof(Native).Assembly.GetName().Version;
            if (contractProblem != null)
            {
                // Already checked and reported; an assembly cannot change while Studio runs.
                Note(contractProblem);
                return false;
            }

            List<string> problems = new List<string>();
            CheckNativeContract(problems);
            if (problems.Count != 0)
            {
                contractProblem = "GIN Timeline life hack " + Version + " is off: Timeline " + nativeVersion +
                    " differs in " + problems.Count + " place(s) it relies on (" + String.Join("; ", problems.ToArray()) +
                    "). Timeline itself works as usual. Please report this together with your Timeline version.";
                Logger.LogWarning(contractProblem);
                Note("GIN Timeline life hack is off: Timeline " + nativeVersion + " changed (see the BepInEx log)");
                return false;
            }

            // Optional native helper (Timeline 1.5.6 and later): treats approximately equal times as one key.
            nativeFindOccupant = typeof(Native).GetMethod(
                "FindOccupant",
                StaticFlags,
                null,
                new Type[] { typeof(Interpolable), typeof(float), typeof(Timeline.Keyframe) },
                null);
            if (nativeFindOccupant != null && (!nativeFindOccupant.IsStatic || nativeFindOccupant.ReturnType != typeof(Timeline.Keyframe)))
            {
                nativeFindOccupant = null;
            }

            // The r2.25 publisher specifically requires updated ShalltyUtils. Keep old Shallty/Timeline
            // paired instead of claiming a mixed pair works merely because both assemblies loaded.
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (a.GetName().Name != "KK_ShalltyUtils")
                {
                    continue;
                }

                Version v = a.GetName().Version;
                if (nativeVersion >= ShalltyFloorFromTimeline && v < new Version(1, 3, 1, 0))
                {
                    throw new NotSupportedException("Incompatible ShalltyUtils " + v + " loaded from \"" + a.Location + "\". " +
                    "When using ShalltyUtils with Timeline " + nativeVersion + ", update ShalltyUtils to 1.3.1 or later. " +
                    "Close Studio and replace this DLL with the KK build from https://github.com/Lusiocc/ShalltyUtils/releases/latest . " +
                    "Updating HSPlugins does not update ShalltyUtils.");
                }
            }

            contractValidated = true;
            if (Array.IndexOf(TestedTimelineBuilds, nativeVersion) >= 0)
            {
                Logger.LogInfo("Validated Timeline " + nativeVersion + " UI, selection, native tree and key insertion contract");
            }
            else
            {
                Logger.LogWarning("Timeline " + nativeVersion + " has not been tested with GIN Timeline life hack " + Version +
                    " (tested: " + Join(TestedTimelineBuilds) + "). Every Timeline member the helper uses is present, so it is on. " +
                    "If something misbehaves, set F1 > GIN Timeline life hack > Enabled = false and report it.");
            }

            return true;
        }

        readonly HashSet<string> reportedIntegrations = new HashSet<string>();

        // Another plugin's internals changed: only the part of this helper that works with it is skipped.
        void OptionalIntegrationOff(Assembly other, string reason, string effect)
        {
            string text = other.GetName().Name + " " + other.GetName().Version + ": " + reason + ". The rest of GIN Timeline life hack works; " + effect + ".";
            if (reportedIntegrations.Add(text))
            {
                Logger.LogWarning(text);
            }
        }

        static string Join(Version[] versions)
        {
            List<string> text = new List<string>();
            foreach (Version v in versions)
            {
                text.Add(v.ToString(3));
            }

            return String.Join(", ", text.ToArray());
        }

        // Runs one check; a contract difference is recorded instead of stopping at the first one,
        // so a single log line names everything an upstream update changed.
        static void Check(List<string> problems, Action check)
        {
            try
            {
                check();
            }
            catch (NotSupportedException e)
            {
                problems.Add(e.Message);
            }
        }

        // Every Timeline member that Attach and the always-installed hooks use. Members of optional
        // features (Auto Key's Interpolate, FindOccupant, ShalltyUtils) are looked up where they are used.
        static void CheckNativeContract(List<string> problems)
        {
            Type nativeType = typeof(Native);
            Version version = nativeType.Assembly.GetName().Version;
            if (version < TestedTimelineBuilds[0])
            {
                // Builds older than any tested one may behave differently even with the same members.
                problems.Add("Timeline " + version + " is older than " + TestedTimelineBuilds[0].ToString(3) + ", the oldest build tested; update Timeline (HSPlugins)");
                return;
            }

            Check(problems, delegate { RequireField(nativeType, "_self", nativeType, true); });
            foreach (KeyValuePair<string, Type> f in new KeyValuePair<string, Type>[]
            {
                new KeyValuePair<string, Type>("_ui", typeof(Canvas)),
                new KeyValuePair<string, Type>("_timelineWindow", typeof(RectTransform)),
                new KeyValuePair<string, Type>("_resizeHandle", typeof(RectTransform)),
                new KeyValuePair<string, Type>("_keyframesContainer", typeof(RectTransform)),
                new KeyValuePair<string, Type>("_verticalScrollView", typeof(ScrollRect)),
                new KeyValuePair<string, Type>("_selectedOCI", typeof(Studio.ObjectCtrlInfo)),
                new KeyValuePair<string, Type>("_selectedInterpolables", typeof(List<Interpolable>)),
                new KeyValuePair<string, Type>("_gridHeights", typeof(List<float>)),
                new KeyValuePair<string, Type>("_interpolableModelsList", typeof(List<InterpolableModel>)),
                new KeyValuePair<string, Type>("_zoomLevel", typeof(float)),
                new KeyValuePair<string, Type>("_blockLength", typeof(float)),
                new KeyValuePair<string, Type>("_divisions", typeof(int)),
                new KeyValuePair<string, Type>("_keyframeWindow", typeof(GameObject)),
                new KeyValuePair<string, Type>("_areaSelectFirstPoint", typeof(Vector2)),
                new KeyValuePair<string, Type>("_isAreaSelecting", typeof(bool)),
                new KeyValuePair<string, Type>("_selectionArea", typeof(RectTransform)),
            })
            {
                KeyValuePair<string, Type> field = f;
                Check(problems, delegate { RequireField(nativeType, field.Key, field.Value, false); });
            }

            Check(problems, CheckNativeTree);
            Check(problems, CheckNativeDisplays);
            foreach (string m in new string[] { "UpdateInterpolablesView", "UpdateGrid", "UpdateInterpolableSelection", "ClearSelectedInterpolables", "UseCurrentValue", "UpdateKeyframeSelection" })
            {
                string name = m;
                Check(problems, delegate { RequireMethod(nativeType, name, typeof(void), false); });
            }

            foreach (string m in new string[] { "OnKeyframeContainerMouseDown", "PotentiallyBeginAreaSelect", "BeginAreaSelect", "UpdateAreaSelect", "EndAreaSelect" })
            {
                string name = m;
                Check(problems, delegate { RequireMethod(nativeType, name, typeof(void), false, typeof(PointerEventData)); });
            }

            Check(problems, delegate { RequireMethod(nativeType, "AddInterpolable", typeof(Interpolable), false, typeof(InterpolableModel)); });
            Check(problems, delegate { RequireMethod(nativeType, "AddKeyframe", typeof(void), false, typeof(Interpolable), typeof(float)); });
            Check(problems, delegate { RequireMethod(nativeType, "RemoveInterpolable", typeof(void), false, typeof(Interpolable)); });
            Check(problems, delegate { RequireMethod(nativeType, "SeekPlaybackTime", typeof(void), false, typeof(float)); });
            Check(problems, delegate { RequireField(nativeType, "_interpolables", typeof(Dictionary<int, Interpolable>), false); });
            Check(problems, delegate { RequireMethod(nativeType, "SelectKeyframes", typeof(void), false, typeof(IEnumerable<Key>)); });
            Check(problems, delegate { RequireMethod(nativeType, "SelectInterpolable", typeof(void), false, typeof(Interpolable[])); });
            Check(problems, delegate { RequireMethod(nativeType, "GetSelectedKeyframes", typeof(IEnumerable<Key>), true); });
            Check(problems, delegate { RequireMethod(nativeType, "GetAllInterpolables", typeof(IEnumerable<Interpolable>), true, typeof(bool)); });
            Check(problems, delegate { RequireProperty(nativeType, "InterfaceVisible", typeof(bool), true); });
            Check(problems, delegate { RequireProperty(nativeType, "playbackTime", typeof(float), true); });
            Check(problems, delegate { RequireField(typeof(Interpolable), "keyframes", typeof(SortedList<float, Timeline.Keyframe>), false); });
            Check(problems, delegate { RequireField(typeof(Timeline.Keyframe), "parent", typeof(Interpolable), false); });
            Check(problems, delegate { RequireField(typeof(Timeline.Keyframe), "value", typeof(object), false); });
            Check(problems, delegate { RequireField(typeof(Timeline.Keyframe), "curve", typeof(AnimationCurve), false); });
        }

        static void CheckNativeTree()
        {
            Type nativeType = typeof(Native);
            Type group = NativeGroupType();
            RequireField(group, "name", typeof(string), false);
            RequireField(group, "expanded", typeof(bool), false);
            Type groupNode = typeof(GroupNode<>).MakeGenericType(group);
            RequireField(groupNode, "obj", group, false);
            Type treeType = typeof(Tree<,>).MakeGenericType(typeof(Interpolable), group);
            RequireField(nativeType, "_interpolablesTree", treeType, false);
            RequireMethod(treeType, "MoveUp", typeof(void), false, typeof(IEnumerable<INode>));
            RequireMethod(treeType, "MoveDown", typeof(void), false, typeof(IEnumerable<INode>));
            RequireMethod(treeType, "GetLeafNode", typeof(LeafNode<Interpolable>), false, typeof(Interpolable));
            RequireMethod(treeType, "GroupTogether", groupNode, false, typeof(IEnumerable<Interpolable>), group);
            RequireMethod(treeType, "Remove", typeof(void), false, typeof(INode));
            RequireMethod(treeType, "ParentTo", typeof(void), false, typeof(INode), groupNode);
        }

        static void CheckNativeDisplays()
        {
            Type groupNode = typeof(GroupNode<>).MakeGenericType(NativeGroupType());
            Type header = RequireDisplay("HeaderDisplay", "_displayedOwnerHeader");
            RequireField(header, "container", typeof(RectTransform), false);
            RequireField(header, "group", groupNode, false);
            Type row = RequireDisplay("InterpolableDisplay", "_displayedInterpolables");
            RequireField(row, "interpolable", typeof(LeafNode<Interpolable>), false);
            Type model = RequireDisplay("InterpolableModelDisplay", "_displayedInterpolableModels");
            RequireField(model, "model", typeof(InterpolableModel), false);
            Type key = RequireDisplay("KeyframeDisplay", "_displayedKeyframes");
            RequireField(key, "keyframe", typeof(Timeline.Keyframe), false);
        }

        static Type NativeGroupType()
        {
            Type group = typeof(Native).GetNestedType("InterpolableGroup", BindingFlags.Public | BindingFlags.NonPublic);
            if (group == null)
            {
                throw new NotSupportedException("Timeline native group type differs");
            }

            return group;
        }

        static Type RequireDisplay(string name, string listField)
        {
            Type type = typeof(Native).GetNestedType(name, BindingFlags.Public | BindingFlags.NonPublic);
            if (type == null)
            {
                throw new NotSupportedException("Timeline display type differs: " + name);
            }

            RequireField(typeof(Native), listField, typeof(List<>).MakeGenericType(type), false);
            RequireField(type, "gameObject", typeof(GameObject), false);
            return type;
        }

        static FieldInfo RequireField(Type type, string name, Type expected, bool isStatic)
        {
            FieldInfo field = type.GetField(name, isStatic ? StaticFlags : Flags);
            if (field == null || field.IsStatic != isStatic || field.FieldType != expected)
            {
                throw new NotSupportedException("Timeline field contract differs: " + type.Name + "." + name);
            }

            return field;
        }

        static MethodInfo RequireMethod(Type type, string name, Type expectedReturn, bool isStatic, params Type[] arguments)
        {
            MethodInfo method = type.GetMethod(name, isStatic ? StaticFlags : Flags, null, arguments, null);
            if (method == null || method.IsStatic != isStatic || method.ReturnType != expectedReturn)
            {
                throw new NotSupportedException("Timeline method contract differs: " + type.Name + "." + name);
            }

            return method;
        }

        static PropertyInfo RequireProperty(Type type, string name, Type expected, bool isStatic)
        {
            PropertyInfo p = type.GetProperty(name, isStatic ? StaticFlags : Flags);
            if (p == null || !p.CanRead || p.PropertyType != expected)
            {
                throw new NotSupportedException("Timeline property contract differs: " + name);
            }

            return p;
        }

        // The key occupying this time. Timeline 1.5.6 treats approximately equal times as the
        // same key (pixel coordinates do not round-trip exactly); use its own rule when present.
        internal Timeline.Keyframe KeyAt(Interpolable track, float time)
        {
            if (nativeFindOccupant != null)
            {
                return (Timeline.Keyframe)nativeFindOccupant.Invoke(null, new object[] { track, time, null });
            }

            Timeline.Keyframe key;
            track.keyframes.TryGetValue(time, out key);
            return key;
        }

        internal bool OccupiedAt(Interpolable track, float time)
        {
            return KeyAt(track, time) != null;
        }
    }
}
