using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using MissileCameraRemoteControl.Control;
using UnityEngine;

namespace MissileCameraRemoteControl.HarmonyPatches
{
    /// <summary>
    /// RailLaunch is async (UniTask) — SpawnMissile runs many frames after Fire Prefix.
    /// Push the launching Weapon for that MoveNext slice so LaunchRcCapture stamps
    /// the matching RC pending instead of a vanilla spawn stealing the owner queue.
    /// Nested type name can change with game updates; TargetMethods searches by "RailLaunch".
    /// </summary>
    [HarmonyPatch]
    internal static class RcRailLaunchStampPatch
    {
        private static readonly Dictionary<Type, FieldInfo?> ThisFields = new Dictionary<Type, FieldInfo?>(4);

        private static IEnumerable<MethodBase> TargetMethods()
        {
            Type[] nested;
            try
            {
                nested = typeof(MountedMissile).GetNestedTypes(BindingFlags.NonPublic | BindingFlags.Public);
            }
            catch
            {
                yield break;
            }

            for (int i = 0; i < nested.Length; i++)
            {
                Type t = nested[i];
                if (t == null || t.Name.IndexOf("RailLaunch", StringComparison.Ordinal) < 0)
                    continue;
                MethodInfo? move = t.GetMethod(
                    "MoveNext",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (move != null)
                    yield return move;
            }
        }

        private static void Prefix(object __instance, out bool __state)
        {
            __state = false;
            try
            {
                Weapon? weapon = TryGetThis(__instance);
                if (weapon == null || !LaunchRcCapture.HasPendingForWeapon(weapon))
                    return;
                LaunchRcCapture.PushLaunchingWeapon(weapon);
                __state = true;
            }
            catch
            {
                __state = false;
            }
        }

        private static void Finalizer(bool __state)
        {
            if (!__state)
                return;
            LaunchRcCapture.PopLaunchingWeapon();
        }

        private static Weapon? TryGetThis(object state)
        {
            if (state == null)
                return null;

            Type t = state.GetType();
            if (!ThisFields.TryGetValue(t, out FieldInfo? field))
            {
                field = t.GetField("<>4__this", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                ThisFields[t] = field;
            }

            if (field == null)
                return null;
            return field.GetValue(state) as Weapon;
        }
    }
}
