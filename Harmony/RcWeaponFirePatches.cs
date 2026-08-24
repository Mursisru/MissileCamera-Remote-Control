using HarmonyLib;
using MissileCameraRemoteControl.Control;

namespace MissileCameraRemoteControl.HarmonyPatches
{
    /// <summary>
    /// Enqueue RC identity on Fire. Do not bind original argument names:
    /// Gun.Fire uses <c>firingUnit</c>, MountedMissile/MissileLauncher still use <c>owner</c>.
    /// A name mismatch aborts Harmony PatchAll and drops launch stamps — TAKE then no-ops
    /// (NOXMFD and FS both look at IsRcControllable).
    /// </summary>
    internal static class RcWeaponFireCapture
    {
        internal static Unit? TryOwner(Weapon? weapon)
        {
            if (weapon == null)
                return null;
            try { return weapon.attachedUnit; }
            catch { return null; }
        }

        internal static void Enqueue(Weapon? weapon)
        {
            try
            {
                if (weapon == null || !Network.RcServerCompat.FeaturesAllowed)
                    return;
                LaunchRcCapture.EnqueueFromWeapon(weapon, TryOwner(weapon));
            }
            catch
            {
                // ignore
            }
        }

        internal static bool EnqueueAndPush(Weapon? weapon)
        {
            try
            {
                if (weapon == null || !Network.RcServerCompat.FeaturesAllowed)
                    return false;
                if (!LaunchRcCapture.EnqueueFromWeapon(weapon, TryOwner(weapon)))
                    return false;
                LaunchRcCapture.PushLaunchingWeapon(weapon);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    [HarmonyPatch(typeof(MountedMissile), nameof(MountedMissile.Fire))]
    internal static class MountedMissileFireRcPatch
    {
        private static void Prefix(MountedMissile __instance) =>
            RcWeaponFireCapture.Enqueue(__instance);
    }

    [HarmonyPatch(typeof(Gun), nameof(Gun.Fire))]
    internal static class GunFireRcPatch
    {
        private static void Prefix(Gun __instance, out bool __state)
        {
            __state = RcWeaponFireCapture.EnqueueAndPush(__instance);
        }

        private static void Finalizer(bool __state)
        {
            if (__state)
                LaunchRcCapture.PopLaunchingWeapon();
        }
    }

    [HarmonyPatch(typeof(MissileLauncher), nameof(MissileLauncher.Fire))]
    internal static class MissileLauncherFireRcPatch
    {
        private static void Prefix(MissileLauncher __instance, out bool __state)
        {
            __state = RcWeaponFireCapture.EnqueueAndPush(__instance);
        }

        private static void Finalizer(bool __state)
        {
            if (__state)
                LaunchRcCapture.PopLaunchingWeapon();
        }
    }
}
