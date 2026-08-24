using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Logging;
using MissileCameraRemoteControl.Config;
using UnityEngine;

namespace MissileCameraRemoteControl.Cloning
{
    /// <summary>
    /// Registers unique [DL]/[SATCOM] MissileDefinition entries so they appear in Encyclopedia → Missiles.
    /// Reuses original unitPrefab (already Mirage-registered) — only metadata is cloned.
    /// </summary>
    internal static class MissileDefinitionCloner
    {
        private static readonly HashSet<string> _registeredKeys = new HashSet<string>(StringComparer.Ordinal);
        private static readonly Dictionary<string, MissileDefinition> _byMountKey =
            new Dictionary<string, MissileDefinition>(StringComparer.Ordinal);
        private static readonly FieldInfo? DisabledField =
            typeof(UnitDefinition).GetField("disabled", BindingFlags.Instance | BindingFlags.NonPublic);

        internal static void Clear()
        {
            _registeredKeys.Clear();
            _byMountKey.Clear();
        }

        internal static bool TryGet(string? sourceMountKey, RcGuidanceKind guidance, out MissileDefinition? def)
        {
            def = null;
            if (string.IsNullOrEmpty(sourceMountKey))
                return false;

            string sourceKey = sourceMountKey!;
            string mountKey = CloneProfile.MakeCloneKey(sourceKey, guidance);
            if (_byMountKey.TryGetValue(mountKey, out def) && def != null)
                return true;

            try
            {
                if (Encyclopedia.Lookup != null
                    && Encyclopedia.Lookup.TryGetValue(mountKey, out UnitDefinition found)
                    && found is MissileDefinition md)
                {
                    def = md;
                    _byMountKey[mountKey] = md;
                    return true;
                }
            }
            catch
            {
                // ignore
            }

            return false;
        }

        private static void Remember(string? originalMountKey, RcGuidanceKind guidance, MissileDefinition def)
        {
            if (def == null)
                return;
            if (!string.IsNullOrEmpty(originalMountKey))
                _byMountKey[CloneProfile.MakeCloneKey(originalMountKey!, guidance)] = def;
            if (!string.IsNullOrEmpty(def.jsonKey))
                _byMountKey[def.jsonKey] = def;
        }

        internal static void EnsureForMount(
            Encyclopedia enc,
            WeaponMount original,
            WeaponMount clone,
            RcGuidanceKind guidance,
            ManualLogSource? log)
        {
            if (enc == null || original?.info?.weaponPrefab == null || clone?.info == null)
                return;

            Missile? srcMissile = original.info.weaponPrefab.GetComponent<Missile>()
                ?? original.info.weaponPrefab.GetComponentInChildren<Missile>(true);
            if (srcMissile == null || srcMissile.definition == null)
                return;

            UnitDefinition srcDef = srcMissile.definition;
            if (!(srcDef is MissileDefinition srcMissileDef))
                return;

            string defKey = CloneProfile.MakeCloneKey(
                string.IsNullOrEmpty(srcDef.jsonKey) ? srcDef.unitName : srcDef.jsonKey,
                guidance);

            if (_registeredKeys.Contains(defKey)
                || (Encyclopedia.Lookup != null && Encyclopedia.Lookup.ContainsKey(defKey)))
            {
                _registeredKeys.Add(defKey);
                try
                {
                    if (Encyclopedia.Lookup != null
                        && Encyclopedia.Lookup.TryGetValue(defKey, out UnitDefinition existing)
                        && existing is MissileDefinition existingMd)
                    {
                        Remember(original.jsonKey, guidance, existingMd);
                    }
                }
                catch
                {
                    // ignore
                }

                return;
            }

            try
            {
                MissileDefinition defClone = UnityEngine.Object.Instantiate(srcMissileDef);
                defClone.name = srcMissileDef.name + (guidance == RcGuidanceKind.Satcom ? "_RC_SAT" : "_RC_DL");
                defClone.jsonKey = defKey;
                defClone.unitName = CloneProfile.MakeDisplayName(
                    srcDef.unitName, guidance, original.jsonKey, srcDef.bogeyName);
                if (!string.IsNullOrEmpty(srcDef.bogeyName))
                    defClone.bogeyName = CloneProfile.MakeDisplayName(
                        srcDef.bogeyName, guidance, original.jsonKey, srcDef.unitName);

                // Vanilla-tone original blurb (not a 1:1 stock paste).
                defClone.description = RcWeaponDescriptions.Resolve(srcDef.unitName, guidance);
                if (string.IsNullOrEmpty(defClone.description) && clone.info != null)
                    defClone.description = clone.info.description ?? string.Empty;

                // Same network prefab as vanilla — required for Mirage RegisterPrefab / encyclopedia spawn.
                defClone.unitPrefab = srcDef.unitPrefab;
                RcCostMarkup.EnsureDefinition(defClone, srcDef);

                // Ensure not disabled.
                try
                {
                    DisabledField?.SetValue(defClone, false);
                }
                catch
                {
                    // ignore
                }

                if (enc.missiles == null)
                    enc.missiles = new List<MissileDefinition>();
                if (!enc.missiles.Contains(defClone))
                    enc.missiles.Add(defClone);

                if (Encyclopedia.Lookup == null)
                    Encyclopedia.Lookup = new Dictionary<string, UnitDefinition>();
                Encyclopedia.Lookup[defKey] = defClone;

                Remember(original.jsonKey, guidance, defClone);

                if (enc.IndexLookup == null)
                    enc.IndexLookup = new List<INetworkDefinition>();
                if (!enc.IndexLookup.Contains(defClone))
                {
                    var lookupProp = typeof(INetworkDefinition).GetProperty("LookupIndex");
                    lookupProp?.SetValue(defClone, (int?)enc.IndexLookup.Count);
                    enc.IndexLookup.Add(defClone);
                }

                _registeredKeys.Add(defKey);
                log?.LogInfo($"Encyclopedia missile entry: {defClone.unitName} ({defKey})");
            }
            catch (Exception ex)
            {
                log?.LogWarning($"MissileDefinition clone failed for {defKey}: {ex.Message}");
            }
        }
    }
}
