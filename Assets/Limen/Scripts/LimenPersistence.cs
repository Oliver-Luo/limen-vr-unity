using System;
using System.IO;
using UnityEngine;

namespace Limen
{
    public enum LimenKeepsakeId
    {
        None = 0,
        TowerLamp = 1,
        MirrorShard = 2,
        MagentaCube = 3
    }

    public enum LimenVignetteId
    {
        None = 0,
        CityWithMirrorShard = 1,
        CityWithMagentaCube = 2,
        SeaWithTowerLamp = 3,
        SeaWithMagentaCube = 4,
        BacksideWithTowerLamp = 5,
        BacksideWithMirrorShard = 6
    }

    [Serializable]
    public class LimenSaveState
    {
        public const int CurrentSchemaVersion = 2;

        public int schemaVersion = CurrentSchemaVersion;
        public int runCount = 1;
        public bool keepsakeTowerLamp;
        public bool keepsakeMirrorShard;
        public bool keepsakeMagentaCube;
        public bool finaleCompleted;
        public bool hasVisitorKeepsake;
        public int completedVignettesMask;
        public float totalStillSeaSeconds;
        public int towersRaisedCount;
        public int bugsFixedCount;
        public int equippedKeepsake;
        public string savedUtc = "";

        public bool HasKeepsake(LimenKeepsakeId id)
        {
            switch (id)
            {
                case LimenKeepsakeId.TowerLamp: return keepsakeTowerLamp;
                case LimenKeepsakeId.MirrorShard: return keepsakeMirrorShard;
                case LimenKeepsakeId.MagentaCube: return keepsakeMagentaCube;
                default: return false;
            }
        }

        public void GrantKeepsake(LimenKeepsakeId id)
        {
            switch (id)
            {
                case LimenKeepsakeId.TowerLamp: keepsakeTowerLamp = true; break;
                case LimenKeepsakeId.MirrorShard: keepsakeMirrorShard = true; break;
                case LimenKeepsakeId.MagentaCube: keepsakeMagentaCube = true; break;
            }
        }

        public int GetKeepsakeCount()
        {
            return (keepsakeTowerLamp ? 1 : 0) + (keepsakeMirrorShard ? 1 : 0) + (keepsakeMagentaCube ? 1 : 0);
        }

        public bool IsVignetteCompleted(LimenVignetteId vignette)
        {
            int idx = (int)vignette - 1;
            if (idx < 0 || idx >= 6) return false;
            return (completedVignettesMask & (1 << idx)) != 0;
        }

        public bool MarkVignetteCompleted(LimenVignetteId vignette)
        {
            int idx = (int)vignette - 1;
            if (idx < 0 || idx >= 6) return false;
            int bit = 1 << idx;
            bool newlyCompleted = (completedVignettesMask & bit) == 0;
            completedVignettesMask |= bit;
            return newlyCompleted;
        }

        public int GetCompletedVignetteCount()
        {
            int count = 0;
            int mask = completedVignettesMask & 0x3F;
            for (int i = 0; i < 6; i++)
            {
                if ((mask & (1 << i)) != 0) count++;
            }
            return count;
        }

        public static LimenVignetteId ResolveCrossVignette(LimenWorldId world, LimenKeepsakeId keepsake)
        {
            if (keepsake == LimenKeepsakeId.None) return LimenVignetteId.None;

            switch (world)
            {
                case LimenWorldId.ColossusCity:
                    if (keepsake == LimenKeepsakeId.MirrorShard) return LimenVignetteId.CityWithMirrorShard;
                    if (keepsake == LimenKeepsakeId.MagentaCube) return LimenVignetteId.CityWithMagentaCube;
                    return LimenVignetteId.None;
                case LimenWorldId.StillSea:
                    if (keepsake == LimenKeepsakeId.TowerLamp) return LimenVignetteId.SeaWithTowerLamp;
                    if (keepsake == LimenKeepsakeId.MagentaCube) return LimenVignetteId.SeaWithMagentaCube;
                    return LimenVignetteId.None;
                case LimenWorldId.Backside:
                    if (keepsake == LimenKeepsakeId.TowerLamp) return LimenVignetteId.BacksideWithTowerLamp;
                    if (keepsake == LimenKeepsakeId.MirrorShard) return LimenVignetteId.BacksideWithMirrorShard;
                    return LimenVignetteId.None;
                default:
                    return LimenVignetteId.None;
            }
        }
    }

    /// <summary>
    /// Fault-tolerant JSON persistence store for LIMEN v2.0.
    /// Any missing, empty, truncated, corrupted, or out-of-range save cleanly falls back
    /// to a fresh state without throwing exceptions.
    /// </summary>
    public static class LimenSaveStore
    {
        public const string DefaultFileName = "limen_v2_state.json";

        public static string DefaultPath => Path.Combine(Application.persistentDataPath, DefaultFileName);

        public static LimenSaveState CreateFresh()
        {
            return new LimenSaveState
            {
                schemaVersion = LimenSaveState.CurrentSchemaVersion,
                runCount = 1,
                savedUtc = DateTime.UtcNow.ToString("o")
            };
        }

        public static LimenSaveState LoadFromString(string rawJson, out bool fellBackToFresh)
        {
            fellBackToFresh = false;
            if (string.IsNullOrWhiteSpace(rawJson))
            {
                fellBackToFresh = true;
                return CreateFresh();
            }

            string trimmed = rawJson.Trim();
            if (!trimmed.StartsWith("{", StringComparison.Ordinal) || !trimmed.EndsWith("}", StringComparison.Ordinal))
            {
                fellBackToFresh = true;
                return CreateFresh();
            }

            try
            {
                var parsed = JsonUtility.FromJson<LimenSaveState>(trimmed);
                if (!IsValid(parsed))
                {
                    fellBackToFresh = true;
                    return CreateFresh();
                }

                // Ensure equipped keepsake is actually unlocked
                var eq = (LimenKeepsakeId)parsed.equippedKeepsake;
                if (eq != LimenKeepsakeId.None && !parsed.HasKeepsake(eq))
                {
                    parsed.equippedKeepsake = 0;
                }
                parsed.completedVignettesMask &= 0x3F;
                return parsed;
            }
            catch
            {
                fellBackToFresh = true;
                return CreateFresh();
            }
        }

        public static LimenSaveState LoadFromPath(string path, out bool fellBackToFresh)
        {
            fellBackToFresh = false;
            if (string.IsNullOrEmpty(path))
            {
                fellBackToFresh = true;
                return CreateFresh();
            }

            try
            {
                if (!File.Exists(path))
                {
                    fellBackToFresh = true;
                    return CreateFresh();
                }
                string raw = File.ReadAllText(path);
                return LoadFromString(raw, out fellBackToFresh);
            }
            catch
            {
                fellBackToFresh = true;
                return CreateFresh();
            }
        }

        public static bool SaveToPath(string path, LimenSaveState state)
        {
            if (string.IsNullOrEmpty(path) || state == null) return false;
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                state.schemaVersion = LimenSaveState.CurrentSchemaVersion;
                state.runCount = Mathf.Max(1, state.runCount);
                state.completedVignettesMask &= 0x3F;
                state.totalStillSeaSeconds = Mathf.Max(0f, state.totalStillSeaSeconds);
                state.towersRaisedCount = Mathf.Max(0, state.towersRaisedCount);
                state.bugsFixedCount = Mathf.Max(0, state.bugsFixedCount);
                state.savedUtc = DateTime.UtcNow.ToString("o");

                File.WriteAllText(path, JsonUtility.ToJson(state, true));
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool IsValid(LimenSaveState s)
        {
            if (s == null) return false;
            if (s.schemaVersion != LimenSaveState.CurrentSchemaVersion) return false;
            if (s.runCount < 1 || s.runCount > 100000) return false;
            if (float.IsNaN(s.totalStillSeaSeconds) || float.IsInfinity(s.totalStillSeaSeconds) || s.totalStillSeaSeconds < 0f || s.totalStillSeaSeconds > 1e8f)
                return false;
            if (s.towersRaisedCount < 0 || s.towersRaisedCount > 100000) return false;
            if (s.bugsFixedCount < 0 || s.bugsFixedCount > 100000) return false;
            if (s.completedVignettesMask < 0 || s.completedVignettesMask > 63) return false;
            if (s.equippedKeepsake < 0 || s.equippedKeepsake > 3) return false;
            return true;
        }
    }
}
