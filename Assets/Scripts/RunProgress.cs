using System;
using System.Collections.Generic;

namespace CandyCruisers
{
    public sealed class RunProgress
    {
        public const int SpecialLoopLevel = 0;
        public bool IsEndlessLevel => IsSpecialLoopLevel;
        public const int MinLevel = 1;
        // Keep map keys and saved levels stable across the tutorial rename.
        public const int TutorialCount = 4;
        public const int FirstRegularLevel = TutorialCount + 1;
        public static string LevelLabel(int level) => level == SpecialLoopLevel ? "S" :
            level <= TutorialCount ? "T" + level : (level - TutorialCount).ToString();

        public static int MenuLevelFromNumber(int number) =>
            number == 0 ? SpecialLoopLevel : TutorialCount + number;

        public static int DefaultStartLevel(int highestReached) =>
            highestReached >= FirstRegularLevel ? FirstRegularLevel : MinLevel;

        public bool IsSpecialLoopLevel => Level == SpecialLoopLevel;
        public bool IsTutorialLevel => Level >= MinLevel && Level <= TutorialCount;
        public const int MaxMenuStartLevel = 99;
        public int Level { get; private set; } = 1;
        public int StartingLevel { get; private set; } = MinLevel;
        public double LevelEntrySeconds { get; private set; }
        public long LevelEntryScore { get; private set; }
        public const int FirstSpecialLevel = FirstRegularLevel;
        public int RelativeSpecialLevel => Math.Max(0, Level - Math.Max(FirstSpecialLevel, StartingLevel) + 1);
        // Tutorials and S keep their own map entries. Numbered runs always begin at the first regular pool.
        public int SoundtrackLevel => Level < FirstRegularLevel ? Level :
            FirstRegularLevel + (Level - Math.Max(FirstRegularLevel, StartingLevel));
        public int BackgroundLevel => Level - StartingLevel + 1;
        public int Defeated { get; private set; }
        public long Score { get; private set; }
        // Tutorial stages use the NES level-zero fleet award and base enemy points.
        private long NumberedLevel => Math.Max(0, Level - TutorialCount);
        public long EnemyPoints => 10 * Math.Max(1, NumberedLevel);
        public long FleetBonus => IsSpecialLoopLevel ? 0 : 1200 * (NumberedLevel + 1);
        public long FleetClearBonus(bool allBarsFilled) => FleetBonus * (allBarsFilled ? 2 : 1);
        public int EnemiesCleared { get; private set; }
        public int TotalFleetsCleared { get; private set; }
        public int ComboStreak { get; private set; }
        public int ComboMultiplier => Math.Max(1, ComboStreak + 1);
        public int ActiveComboMultiplier { get; private set; } = 1;
        public LevelCatalog LevelCatalog { get; set; }
        public bool UsesScriptedProgression => LevelCatalog?.ForLevel(Level) != null;
        public int ClearedFleets { get; private set; }
        public const int FleetsPerLevel = 4;
        // Tutorials keep their authored sequences. The first numbered level gets the longer target.
        public int FleetsToClear => Level < FirstRegularLevel || !UsesScriptedProgression
            ? LevelCatalog?.FleetCountForLevel(Level) ?? 1
            : Level == Math.Max(StartingLevel, FirstRegularLevel)
                ? (int)Math.Min(int.MaxValue, FleetsPerLevel * (NumberedLevel + 1))
                : FleetsPerLevel;

        private bool shotActive;
        private readonly HashSet<EnemyColor> shotColors = new HashSet<EnemyColor>();
        public int ScoringComboMultiplier => shotActive ? ActiveComboMultiplier : 1;
        // Defeat thresholds remain for procedural development fixtures without a level map.
        public int NextThreshold => NextThresholdForLevel(Level);
        public int PreviousThreshold => PreviousThresholdForLevel(Level);
        public int EarnedLevel => IsEndlessLevel ? Level : UsesScriptedProgression ?
            (ClearedFleets >= FleetsToClear && Level < int.MaxValue ? Level + 1 : Level) : LevelForDefeated(Defeated);
        public bool LevelUpPending => EarnedLevel > Level;
        public int EarnedPreviousThreshold => PreviousThresholdForLevel(EarnedLevel);
        public int EarnedNextThreshold => NextThresholdForLevel(EarnedLevel);
        public float ActiveLevelProgressFraction => IsEndlessLevel ? 0 :
            UsesScriptedProgression ?
            ClearedFleets / (float)FleetsToClear : FractionBetween(Defeated, PreviousThreshold, NextThreshold);
        public float BankedLevelProgressFraction => !UsesScriptedProgression && LevelUpPending ?
            FractionBetween(Defeated, EarnedPreviousThreshold, EarnedNextThreshold) : 0;
        public const int StandardRowWidth = 5;
        public const int WideRowWidth = 6;
        public const int WideRowsStartLevel = 7;
        public int RowWidth => RowWidthForLevel(Level);
        public int BatchRows => Level >= 5 ? Level == 5 || Level == 7 ? 5 : 6 :
            Level <= 2 ? 2 : Level == 3 ? 3 : 5;
        public int BatchEnemies => BatchRows * RowWidth;
        public static int RowWidthForLevel(int level) => level >= WideRowsStartLevel ? WideRowWidth : StandardRowWidth;
        public static int PreviousThresholdForLevel(int level) =>
            level <= MinLevel ? 0 : NextThresholdForLevel(level - 1);

        public static int NextThresholdForLevel(int level)
        {
            level = Math.Max(MinLevel, level);
            long factor = 10L * level;
            return factor > int.MaxValue / (level + 1L) ? int.MaxValue : (int)(factor * (level + 1L));
        }

        public static int LevelForDefeated(int defeated)
        {
            int level = MinLevel;
            while (defeated >= 10L * level * (level + 1L)) level++;
            return level;
        }
        public static int UnlockLevel(EnemyColor color) =>
            color == EnemyColor.Green ? 2 : color == EnemyColor.Yellow ? 4 : color == EnemyColor.Purple ? 6 : color == EnemyColor.Orange ? 9 : 1;
        public static bool IsUnlocked(EnemyColor color, int level) => level >= UnlockLevel(color);
        public static int ClampMenuStartLevel(int level) => Math.Max(MinLevel, Math.Min(MaxMenuStartLevel, level));

        public void Reset(int level = MinLevel)
        {
            LevelEntrySeconds = 0;
            LevelEntryScore = 0;
            StartingLevel = Level = level <= SpecialLoopLevel ? SpecialLoopLevel : Math.Max(MinLevel, level);
            Defeated = UsesScriptedProgression ? 0 : PreviousThreshold;
            ClearedFleets = 0;
            EnemiesCleared = TotalFleetsCleared = 0;
            Score = 0;
            ResetCombo();
        }

        public long RegisterClear(int count, bool fleetCleared, int? scoreWeight = null, bool applyCombo = true, double roundSeconds = 0, bool allBarsFilled = false)
        {
            if (count <= 0) return 0;
            long earned = EnemyPoints * (scoreWeight ?? count) * (applyCombo ? ScoringComboMultiplier : 1);
            if (fleetCleared) earned += FleetClearBonus(allBarsFilled);
            Score += earned;
            EnemiesCleared = (int)Math.Min(int.MaxValue, (long)EnemiesCleared + count);
            Defeated = (int)Math.Min(int.MaxValue, (long)Defeated + count);
            if (fleetCleared)
            {
                if (TotalFleetsCleared < int.MaxValue) TotalFleetsCleared++;
                if (UsesScriptedProgression && !IsEndlessLevel) ClearedFleets++;
                AdvanceLevelIfEarned(roundSeconds);
            }
            return earned;
        }

        private void AdvanceLevelIfEarned(double roundSeconds)
        {
            int earned = EarnedLevel;
            if (earned <= Level) return;
            Level = earned;
            LevelEntrySeconds = roundSeconds;
            LevelEntryScore = Score;
            ClearedFleets = 0;
        }

        public void BeginShot()
        {
            shotColors.Clear();
            ActiveComboMultiplier = ComboMultiplier;
            shotActive = true;
        }

        public bool RegisterShotColor(EnemyColor color)
        {
            if (!shotActive || !shotColors.Add(color)) return false;
            ComboStreak++;
            ActiveComboMultiplier = ComboMultiplier;
            return true;
        }

        public void FinishShot(bool hit)
        {
            if (!hit) ResetCombo();
            shotActive = false;
            shotColors.Clear();
            ActiveComboMultiplier = ComboMultiplier;
        }

        public void ResetCombo()
        {
            ComboStreak = 0;
            ActiveComboMultiplier = 1;
            shotActive = false;
            shotColors.Clear();
        }

        private static float FractionBetween(int value, int start, int end)
        {
            return Math.Max(0, Math.Min(1, (value - start) / (float)Math.Max(1, end - start)));
        }
    }
}
