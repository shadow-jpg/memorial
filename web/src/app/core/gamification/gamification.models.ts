export interface GamificationSettingsDto {
  achievementsEnabled: boolean;
  showPublic: boolean;
}

export interface GamificationTotalsDto {
  activeHours: number;
  completedWorks: number;
  distinctPurchasedWorks: number;
  distinctSupportedAuthors: number;
  readAuthors: number;
}

export interface AchievementDto {
  code: string;
  name: string;
  description: string;
  category: string;
  milestone: number;
  progress: number;
  unitLabel: string;
  earned: boolean;
  earnedAt: string | null;
  ruleVersion: number;
}

export interface ReadingMapItemDto {
  label: string;
  count: number;
}

export interface GamificationMeDto {
  settings: GamificationSettingsDto;
  totals: GamificationTotalsDto;
  achievements: AchievementDto[];
  readingMap: ReadingMapItemDto[];
}

export interface PublicAchievementsDto {
  visible: boolean;
  userDisplayName: string | null;
  earnedCount: number;
  achievements: Array<{
    code: string;
    name: string;
    description: string;
    category: string;
    earnedAt: string;
  }>;
}

export interface GamificationSettingsPatch {
  achievementsEnabled?: boolean | null;
  showPublic?: boolean | null;
}
