using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace GinAdvanceHack
{
    // Everything of KKPE (HSPE) that the Advanced mode helper patches or reads. It is checked before
    // anything is patched, instead of a list of accepted KKPE versions: an upstream update usually only
    // adds members, and then the helper keeps working. When something it uses is missing, the helper
    // stays off, KKPE's own window is left as it is, and one log line names every difference.
    internal static class KkpeContract
    {
        // KKPE builds the helper was run against in the game; only the log wording depends on it.
        internal static readonly Version[] TestedBuilds = new Version[]
        {
            new Version(2, 18, 1, 0),
            new Version(2, 21, 5, 0),
            new Version(2, 22, 0, 0),
        };

        // "Type: member, member()" - a member with () is a method, the others are fields or properties.
        // Base classes count (KKPE's editors share AdvancedModeModule).
        static readonly string[] Members = new string[]
        {
            "HSPE.MainWindow: _self, _poseTarget, _advancedModeRect, OnGUI()",
            "HSPE.PoseController: _drawAdvancedMode, _bonesEditor, _blendShapesEditor, AdvancedModeWindow(), EnableModule()",
            "HSPE.AMModules.AdvancedModeModule: _parent, GUILogic()",
            "HSPE.AMModules.BonesEditor: _target, _boneTarget, _twinBoneTarget, _currentAlias, _search, GUILogic(), ChangeBoneTarget()",
            "HSPE.AMModules.BlendShapesEditor: _target, _blendRenderers, _blendShapeAliases, _faceRenderer, _femaleSeparators, _maleSeparators, _skinnedMeshTarget, _search, GUILogic()",
            "HSPE.AMModules.BlendShapesEditor+BlendRenderer: _renderer, _fullPath, _blendIndics",
            "HSPE.AMModules.GenericOCITarget: oci, isFemale",
        };

        internal static Version LoadedVersion
        {
            get
            {
                Type main = ReflectionAccess.Type("HSPE.MainWindow");
                return main == null ? null : main.Assembly.GetName().Version;
            }
        }

        internal static bool Tested(Version version)
        {
            return Array.IndexOf(TestedBuilds, version) >= 0;
        }

        internal static string TestedText()
        {
            List<string> text = new List<string>();
            foreach (Version v in TestedBuilds)
            {
                text.Add(v.ToString(3));
            }

            return String.Join(", ", text.ToArray());
        }

        // The differences between the loaded KKPE and what the helper uses; empty when it fits.
        internal static List<string> Check()
        {
            List<string> problems = new List<string>();
            Type main = ReflectionAccess.Type("HSPE.MainWindow");
            if (main == null)
            {
                problems.Add("KKPE (HSPE.MainWindow) is not loaded");
                return problems;
            }

            Version version = main.Assembly.GetName().Version;
            if (version < TestedBuilds[0])
            {
                // Builds older than any tested one may behave differently even with the same members.
                problems.Add("KKPE " + version + " is older than " + TestedBuilds[0].ToString(3) + ", the oldest build tested; update KKPE (HSPlugins)");
                return problems;
            }

            foreach (string line in Members)
            {
                int colon = line.IndexOf(':');
                string typeName = line.Substring(0, colon);
                Type type = main.Assembly.GetType(typeName, false);
                if (type == null)
                {
                    problems.Add("type " + typeName);
                    continue;
                }

                foreach (string raw in line.Substring(colon + 1).Split(','))
                {
                    string name = raw.Trim();
                    bool method = name.EndsWith("()");
                    if (method)
                    {
                        name = name.Substring(0, name.Length - 2);
                    }

                    bool found = method
                        ? AccessTools.Method(type, name, null, null) != null
                        : AccessTools.Field(type, name) != null || AccessTools.Property(type, name) != null;
                    if (!found)
                    {
                        problems.Add(type.Name + "." + name + (method ? "()" : ""));
                    }
                }
            }

            // The two editors whose exact overloads are patched (scrub buttons on vectors and rotations).
            Type module = main.Assembly.GetType("HSPE.AMModules.AdvancedModeModule", false);
            if (module != null)
            {
                if (Vector3Editor(module) == null)
                {
                    problems.Add("AdvancedModeModule.Vector3Editor(Vector3, Color, Color, Color, float, string, string, string, Action, bool)");
                }

                if (QuaternionEditor(module) == null)
                {
                    problems.Add("AdvancedModeModule.QuaternionEditor(Quaternion, Color, Color, Color, float, string, string, string, Action)");
                }
            }

            return problems;
        }

        internal static System.Reflection.MethodInfo Vector3Editor(Type module)
        {
            return AccessTools.Method(
                module,
                "Vector3Editor",
                new Type[] { typeof(Vector3), typeof(Color), typeof(Color), typeof(Color), typeof(float), typeof(string), typeof(string), typeof(string), typeof(Action), typeof(bool) },
                null);
        }

        internal static System.Reflection.MethodInfo QuaternionEditor(Type module)
        {
            return AccessTools.Method(
                module,
                "QuaternionEditor",
                new Type[] { typeof(Quaternion), typeof(Color), typeof(Color), typeof(Color), typeof(float), typeof(string), typeof(string), typeof(string), typeof(Action) },
                null);
        }
    }
}
