using System;
using System.Collections.Generic;
using System.Reflection;
using MissileCameraRemoteControl.Access;
using MissileCameraRemoteControl.Cloning;
using MissileCameraRemoteControl.Config;
using UnityEngine;

namespace MissileCameraRemoteControl.Control
{
    /// <summary>
    /// RailLaunch uses vanilla Mirage-registered weaponPrefab.
    /// Stamp RC WeaponInfo/tag after spawn, and rename unitName BEFORE network Spawn
    /// so SyncVar(initialOnly) + PersistentUnit capture the remapped display name.
    /// Pending is keyed by the firing Weapon; RailLaunch MoveNext pushes that weapon
    /// so a vanilla spawn cannot steal an RC stamp.
    /// </summary>
    internal static class LaunchRcCapture
    {
        private struct Pending
        {
            internal WeaponInfo Info;
            internal RcGuidanceKind Guidance;
            internal RcEngineKind Engine;
            internal string SourceMountKey;
            internal string BackupSeeker;
            internal bool Controllable;
            internal bool OfficialClone;
            internal PersistentID OwnerId;
            internal float EnqueueTime;
            internal int WeaponId;
        }

        // Rail/bay salvo can spawn many seconds after Fire Prefix — 3s TTL dropped later missiles to vanilla.
        private const float PendingTtlSec = 45f;

        private static readonly Dictionary<int, Queue<Pending>> _pendingByOwner =
            new Dictionary<int, Queue<Pending>>(8);

        private static readonly Dictionary<int, Pending> _pendingByWeapon =
            new Dictionary<int, Pending>(16);

        private static readonly List<Weapon> _launchingWeapons = new List<Weapon>(4);

        private static readonly Queue<string> _forcedNames = new Queue<string>(4);

        private static readonly FieldInfo? UnitNameField =
            typeof(Unit).GetField("unitName", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        private static readonly FieldInfo? MissileInfoField =
            typeof(Missile).GetField("info", BindingFlags.Instance | BindingFlags.NonPublic);

        internal static bool EnqueueFromWeapon(Weapon? weapon, Unit? owner = null)
        {
            if (weapon == null || weapon.info == null)
                return false;

            WeaponInfo info = weapon.info;
            string? name = info.weaponName;
            if (string.IsNullOrEmpty(name))
                return false;

            RcMountMeta? meta = null;
            try
            {
                meta = weapon.GetComponentInParent<RcMountMeta>()
                    ?? weapon.GetComponent<RcMountMeta>();
            }
            catch
            {
                meta = null;
            }

            // Official mounts only — never stamp third-party weapons that only share a [DL] prefix.
            if (meta == null && !CloneProfile.IsRcDisplayName(name))
                return false;

            RcGuidanceKind guidance = RcGuidanceKind.DataLink;
            CloneProfile.TryGetGuidanceFromRcName(name, out guidance);
            RcEngineKind engine = RcEngineKind.Jet;
            string sourceKey = string.Empty;
            string backup = string.Empty;
            bool controllable = !CloneProfile.IsPassiveShellDisplayName(name);
            bool official = true;

            try
            {
                if (meta != null)
                {
                    guidance = meta.Guidance;
                    engine = meta.Engine;
                    sourceKey = meta.SourceMountKey ?? string.Empty;
                    backup = meta.BackupSeekerHint ?? string.Empty;
                    controllable = meta.Controllable;
                    official = true;
                }
                else
                {
                    CloneProfile.TryResolveEngineFromWeaponName(CloneProfile.StripLegacyPrefix(name!), out engine);
                    official = CloneProfile.IsRcDisplayName(name);
                }
            }
            catch
            {
                // ignore
            }

            PersistentID ownerId = PersistentID.None;
            try
            {
                if (owner != null)
                    ownerId = owner.persistentID;
            }
            catch
            {
                // ignore
            }

            int weaponId = 0;
            try { weaponId = weapon.GetInstanceID(); }
            catch { weaponId = 0; }

            Pending pending = new Pending
            {
                Info = info,
                Guidance = guidance,
                Engine = engine,
                SourceMountKey = sourceKey,
                BackupSeeker = backup,
                Controllable = controllable,
                OfficialClone = official,
                OwnerId = ownerId,
                EnqueueTime = Time.unscaledTime,
                WeaponId = weaponId
            };

            int key = OwnerKey(ownerId);
            if (!_pendingByOwner.TryGetValue(key, out Queue<Pending>? q) || q == null)
            {
                q = new Queue<Pending>(4);
                _pendingByOwner[key] = q;
            }

            q.Enqueue(pending);
            if (weaponId != 0)
                _pendingByWeapon[weaponId] = pending;
            PruneStale();
            return true;
        }

        internal static void PushLaunchingWeapon(Weapon? weapon)
        {
            if (weapon == null)
                return;
            _launchingWeapons.Add(weapon);
        }

        internal static void PopLaunchingWeapon()
        {
            if (_launchingWeapons.Count > 0)
                _launchingWeapons.RemoveAt(_launchingWeapons.Count - 1);
        }

        internal static bool HasPendingForWeapon(Weapon? weapon)
        {
            if (weapon == null)
                return false;
            try
            {
                PruneStale();
                return _pendingByWeapon.ContainsKey(weapon.GetInstanceID());
            }
            catch
            {
                return false;
            }
        }

        private static Weapon? TryPeekLaunchingWeapon()
        {
            if (_launchingWeapons.Count == 0)
                return null;
            return _launchingWeapons[_launchingWeapons.Count - 1];
        }

        /// <summary>Encyclopedia / definition spawn: push remapped MissileDefinition.unitName.</summary>
        internal static void PushForcedDisplayName(string? displayName)
        {
            if (string.IsNullOrEmpty(displayName))
                return;
            if (!CloneProfile.IsRcDisplayName(displayName))
                return;
            _forcedNames.Enqueue(displayName!);
        }

        /// <summary>Called immediately before Mirage network Spawn — overrides stock definition.unitName.</summary>
        internal static void TryRenameBeforeNetworkSpawn(GameObject? instance)
        {
            if (instance == null)
                return;

            Missile? missile = instance.GetComponent<Missile>();
            if (missile == null)
                return;

            string? name = null;
            Weapon? launcher = TryPeekLaunchingWeapon();
            if (launcher != null
                && TryGetPendingForWeapon(launcher, out Pending peek)
                && peek.Info != null
                && !string.IsNullOrEmpty(peek.Info.weaponName))
            {
                name = peek.Info.weaponName;
            }

            if (string.IsNullOrEmpty(name) && _forcedNames.Count > 0)
                name = _forcedNames.Peek();

            if (string.IsNullOrEmpty(name))
                return;

            ApplyDisplayName(missile, name!);
        }

        internal static void TryApplyToSpawned(Missile? missile)
        {
            if (missile == null)
                return;

            PruneStale();

            if (!TryTakePendingForSpawn(missile, out Pending pending))
            {
                if (_forcedNames.Count > 0)
                {
                    string forced = _forcedNames.Dequeue();
                    ApplyDisplayName(missile, forced);
                }

                TryStampFromExistingInfo(missile);
                return;
            }

            if (_forcedNames.Count > 0)
                _forcedNames.Dequeue();

            ApplyPending(missile, pending);
        }

        /// <summary>Backup path when Fire→queue missed — rename from WeaponInfo / RC display rules.</summary>
        internal static void TryApplyNameFromMissileInfo(Missile missile)
        {
            if (missile == null)
                return;
            try
            {
                WeaponInfo? info = MissileAccess.GetMissileInfo(missile);
                string? name = info != null ? info.weaponName : null;
                if (string.IsNullOrEmpty(name) || !CloneProfile.IsRcDisplayName(name))
                    return;
                ApplyDisplayName(missile, name!);
            }
            catch
            {
                // ignore
            }
        }

        internal static void ApplyDisplayName(Missile missile, string displayName)
        {
            if (missile == null || string.IsNullOrEmpty(displayName))
                return;

            try
            {
                missile.NetworkunitName = displayName;
            }
            catch
            {
                // ignore
            }

            try
            {
                UnitNameField?.SetValue(missile, displayName);
            }
            catch
            {
                // ignore
            }

            try
            {
                if (UnitRegistry.TryGetPersistentUnit(missile.persistentID, out PersistentUnit pu) && pu != null)
                    pu.unitName = displayName;
            }
            catch
            {
                // ignore
            }
        }

        internal static void Clear()
        {
            _pendingByOwner.Clear();
            _pendingByWeapon.Clear();
            _launchingWeapons.Clear();
            _forcedNames.Clear();
        }

        private static void ApplyPending(Missile missile, Pending pending)
        {
            try
            {
                MissileInfoField?.SetValue(missile, pending.Info);

                RcMissileTag tag = missile.GetComponent<RcMissileTag>()
                    ?? missile.gameObject.AddComponent<RcMissileTag>();
                tag.Guidance = pending.Guidance;
                tag.GuidanceLabel = GuidanceLabels.For(pending.Guidance);
                tag.Engine = pending.Engine;
                tag.SourceMountKey = pending.SourceMountKey ?? string.Empty;
                tag.BackupSeekerType = pending.BackupSeeker ?? string.Empty;
                tag.Controllable = pending.Controllable;
                tag.OfficialClone = pending.OfficialClone
                    || CloneProfile.IsRcCloneKey(tag.SourceMountKey)
                    || CloneProfile.IsOfficialRcIdentity(pending.Info?.weaponName, tag.SourceMountKey);

                if (string.IsNullOrEmpty(tag.BackupSeekerType))
                {
                    MissileSeeker? seeker = MissileAccess.GetSeeker(missile) ?? missile.GetComponent<MissileSeeker>();
                    if (seeker != null)
                    {
                        tag.BackupSeekerType = seeker.GetSeekerType();
                        if (string.IsNullOrEmpty(tag.BackupSeekerType))
                            tag.BackupSeekerType = seeker.GetType().Name;
                    }
                }

                if (pending.Info != null && !string.IsNullOrEmpty(pending.Info.weaponName))
                    ApplyDisplayName(missile, pending.Info.weaponName);

                TryBindClonedDefinition(missile, pending);

                MissileAccess.InvalidateRcMissileCache(missile);
                if (pending.Controllable)
                    RcLivingRcRegistry.Notify(missile);

                RcPlugin.ModLogger?.LogInfo(
                    $"RC launch stamped: {pending.Info?.weaponName} ({pending.Guidance}/{pending.Engine}, ctrl={pending.Controllable})");
            }
            catch (Exception ex)
            {
                RcPlugin.ModLogger?.LogWarning($"RC launch stamp failed: {ex.Message}");
            }
        }

        private static void TryStampFromExistingInfo(Missile missile)
        {
            if (missile.GetComponent<RcMissileTag>() != null)
                return;

            try
            {
                WeaponInfo? info = MissileAccess.GetMissileInfo(missile);
                string? name = info != null ? info.weaponName : null;
                // Whitelist display names only — bare [DL]/[SATCOM] prefixes do not count.
                if (string.IsNullOrEmpty(name) || !CloneProfile.IsRcDisplayName(name))
                    return;

                CloneProfile.TryGetGuidanceFromRcName(name, out RcGuidanceKind guidance);
                CloneProfile.TryResolveEngineFromWeaponName(CloneProfile.StripLegacyPrefix(name!), out RcEngineKind engine);

                RcMissileTag tag = missile.gameObject.AddComponent<RcMissileTag>();
                tag.Guidance = guidance;
                tag.GuidanceLabel = GuidanceLabels.For(guidance);
                tag.Engine = engine;
                tag.Controllable = !CloneProfile.IsPassiveShellDisplayName(name);
                tag.OfficialClone = true;
                ApplyDisplayName(missile, name!);
                MissileAccess.InvalidateRcMissileCache(missile);
                if (tag.Controllable)
                    RcLivingRcRegistry.Notify(missile);
            }
            catch
            {
                // ignore
            }
        }

        private static bool TryGetPendingForWeapon(Weapon weapon, out Pending pending)
        {
            pending = default;
            if (weapon == null)
                return false;
            try
            {
                return _pendingByWeapon.TryGetValue(weapon.GetInstanceID(), out pending);
            }
            catch
            {
                return false;
            }
        }

        private static bool TryTakePendingForWeapon(Weapon weapon, out Pending pending)
        {
            pending = default;
            if (!TryGetPendingForWeapon(weapon, out pending))
                return false;
            try { _pendingByWeapon.Remove(weapon.GetInstanceID()); }
            catch { /* ignore */ }
            RemoveOwnerCopy(pending);
            return true;
        }

        private static bool TryTakePendingForSpawn(Missile missile, out Pending pending)
        {
            pending = default;
            Weapon? launcher = TryPeekLaunchingWeapon();
            if (launcher != null)
                return TryTakePendingForWeapon(launcher, out pending);

            // RailLaunch patch missed (game update): only stamp if this owner has exactly one RC pending.
            return TryTakeSolePendingForOwner(TryOwnerId(missile), out pending);
        }

        private static bool TryTakeSolePendingForOwner(PersistentID ownerId, out Pending pending)
        {
            pending = default;
            int matchKey = 0;
            int matches = 0;
            foreach (KeyValuePair<int, Pending> kv in _pendingByWeapon)
            {
                if (!SameOwner(kv.Value.OwnerId, ownerId))
                    continue;
                matches++;
                matchKey = kv.Key;
                pending = kv.Value;
            }

            if (matches != 1)
            {
                pending = default;
                return false;
            }

            _pendingByWeapon.Remove(matchKey);
            RemoveOwnerCopy(pending);
            return true;
        }

        private static bool SameOwner(PersistentID a, PersistentID b)
        {
            try { return OwnerKey(a) == OwnerKey(b); }
            catch { return false; }
        }

        private static void RemoveOwnerCopy(Pending taken)
        {
            int key = OwnerKey(taken.OwnerId);
            if (!_pendingByOwner.TryGetValue(key, out Queue<Pending>? q) || q == null || q.Count == 0)
                return;

            if (q.Count == 1)
            {
                q.Dequeue();
                _pendingByOwner.Remove(key);
                return;
            }

            var keep = new Queue<Pending>(q.Count);
            bool skipped = false;
            while (q.Count > 0)
            {
                Pending p = q.Dequeue();
                if (!skipped && p.WeaponId == taken.WeaponId && p.EnqueueTime == taken.EnqueueTime)
                {
                    skipped = true;
                    continue;
                }
                keep.Enqueue(p);
            }
            _pendingByOwner[key] = keep;
        }

        private static void TryBindClonedDefinition(Missile missile, Pending pending)
        {
            if (missile == null)
                return;
            if (!MissileDefinitionCloner.TryGet(pending.SourceMountKey, pending.Guidance, out MissileDefinition? def)
                || def == null)
                return;

            try { missile.definition = def; }
            catch { /* ignore */ }

            try
            {
                if (UnitRegistry.TryGetPersistentUnit(missile.persistentID, out PersistentUnit pu) && pu != null)
                    pu.definition = def;
            }
            catch
            {
                // ignore
            }
        }

        private static PersistentID TryOwnerId(Missile missile)
        {
            try
            {
                return missile.NetworkownerID;
            }
            catch
            {
                return PersistentID.None;
            }
        }

        private static int OwnerKey(PersistentID id)
        {
            try
            {
                if (id.IsValid)
                    return id.GetHashCode();
            }
            catch
            {
                // ignore
            }

            return 0;
        }

        private static void PruneStale()
        {
            float now = Time.unscaledTime;
            List<int>? removeKeys = null;

            foreach (KeyValuePair<int, Queue<Pending>> kv in _pendingByOwner)
            {
                Queue<Pending>? q = kv.Value;
                if (q == null)
                {
                    removeKeys ??= new List<int>(4);
                    removeKeys.Add(kv.Key);
                    continue;
                }

                while (q.Count > 0 && now - q.Peek().EnqueueTime > PendingTtlSec)
                    q.Dequeue();

                if (q.Count == 0)
                {
                    removeKeys ??= new List<int>(4);
                    removeKeys.Add(kv.Key);
                }
            }

            if (removeKeys != null)
            {
                for (int i = 0; i < removeKeys.Count; i++)
                    _pendingByOwner.Remove(removeKeys[i]);
            }

            List<int>? removeWeapons = null;
            foreach (KeyValuePair<int, Pending> kv in _pendingByWeapon)
            {
                if (now - kv.Value.EnqueueTime <= PendingTtlSec)
                    continue;
                removeWeapons ??= new List<int>(4);
                removeWeapons.Add(kv.Key);
            }

            if (removeWeapons == null)
                return;
            for (int i = 0; i < removeWeapons.Count; i++)
                _pendingByWeapon.Remove(removeWeapons[i]);
        }
    }
}
