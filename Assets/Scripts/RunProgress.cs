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
        public int ClearedFleets { get; private set; }
        public const int FleetsPerLevel = 4;
        // Tutorials keep their authored sequences. The first numbered level gets the longer target.
        public int FleetsToClear => Level < FirstRegularLevel
            ? LevelCatalog?.FleetCountForLevel(Level) ?? FleetsPerLevel
            : Level == Math.Max(StartingLevel, FirstRegularLevel)
                ? (int)Math.Min(int.MaxValue, FleetsPerLevel * (NumberedLevel + 1))
                : FleetsPerLevel;

        private bool shotActive;
        private readonly HashSet<EnemyColor> shotColors = new HashSet<EnemyColor>();
        public int ScoringComboMultiplier => shotActive ? ActiveComboMultiplier : 1;
        public float ActiveLevelProgressFraction => IsEndlessLevel ? 0 :
            ClearedFleets / (float)FleetsToClear;
        public const int StandardRowWidth = 5;
        public const int WideRowWidth = 6;
        public const int WideRowsStartLevel = 7;
        public static int ClampMenuStartLevel(int level) => Math.Max(MinLevel, Math.Min(MaxMenuStartLevel, level));

        public void Reset(int level = MinLevel)
        {
            LevelEntrySeconds = 0;
            LevelEntryScore = 0;
            StartingLevel = Level = level <= SpecialLoopLevel ? SpecialLoopLevel : Math.Max(MinLevel, level);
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
            if (fleetCleared)
            {
                if (TotalFleetsCleared < int.MaxValue) TotalFleetsCleared++;
                if (!IsEndlessLevel && Level < int.MaxValue)
                {
                    ClearedFleets++;
                    AdvanceLevelIfEarned(roundSeconds);
                }
            }
            return earned;
        }

        private void AdvanceLevelIfEarned(double roundSeconds)
        {
            if (ClearedFleets < FleetsToClear) return;
            Level++;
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
    }
}
