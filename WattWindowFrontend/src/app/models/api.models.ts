// Mirrors the backend DTOs in WattWindowBackend/Web/Dtos.
// DateTime/DateTimeOffset/DateOnly arrive as ISO strings, TimeOnly as "HH:mm:ss", decimal and long as number.

export type IsoDateTime = string;
export type IsoDate = string;
export type TimeOfDay = string;

export type ScheduledRunStatus = 'Pending' | 'Scheduled' | 'Running' | 'Completed' | 'Failed' | 'Cancelled';
export type SwitchAction = 'On' | 'Off';
export type SwitchCommandStatus = 'Pending' | 'Published' | 'Acknowledged' | 'RetryPending' | 'Failed' | 'Cancelled';

// Auth
export interface UserDto {
  id: number;
  username: string;
  createdAtUtc: IsoDateTime;
}

export interface LoginDto {
  username: string;
  password: string;
}

export interface AuthOptionsDto {
  /** False on the public demo: only the demo account can be used. */
  registrationOpen: boolean;
  /** The shared demo login, or null outside the public demo. */
  demo: LoginDto | null;
}

export interface RegisterDto {
  username: string;
  password: string;
}

export interface CsrfTokenDto {
  token: string;
}

// Appliances
export interface ApplianceDto {
  id: number;
  userId: number;
  smartPlugId: number | null;
  name: string;
  runtimeMinutes: number;
  powerWatts: number;
  earliestStartLocal: TimeOfDay;
  latestEndLocal: TimeOfDay;
  baselineStartLocal: TimeOfDay;
  isEnabled: boolean;
}

export interface CreateApplianceDto {
  name: string;
  smartPlugId: number | null;
  runtimeMinutes: number;
  powerWatts: number;
  earliestStartLocal: TimeOfDay;
  latestEndLocal: TimeOfDay;
  baselineStartLocal: TimeOfDay;
  isEnabled: boolean;
}

export type UpdateApplianceDto = CreateApplianceDto;

// Smart plugs
export interface SmartPlugDto {
  id: number;
  userId: number;
  name: string;
  commandTopic: string;
  stateTopic: string;
  isSimulated: boolean;
  isEnabled: boolean;
  isOn: boolean | null;
  lastStateUpdateUtc: IsoDateTime | null;
}

export interface CreateSmartPlugDto {
  name: string;
  deviceNumber: number;
}

export interface UpdateSmartPlugDto {
  name: string;
  isEnabled: boolean;
}

// Prices and recommendations
export interface PriceSlotDto {
  id: number;
  market: string;
  startUtc: IsoDateTime;
  endUtc: IsoDateTime;
  priceEurPerMWh: number;
  priceEurPerKWh: number;
  fetchedAtUtc: IsoDateTime;
}

export interface RecommendationRequestDto {
  runtimeMinutes: number;
  powerWatts: number;
  earliestStartUtc: IsoDateTime;
  latestEndUtc: IsoDateTime;
}

export interface RecommendationResponseDto {
  startUtc: IsoDateTime;
  endUtc: IsoDateTime;
  estimatedCostEur: number;
  energyKWh: number;
  runtimeMinutes: number;
}

// Scheduled runs
export interface CreateScheduledRunDto {
  applianceId: number;
  date: IsoDate;
}

export interface SwitchCommandDto {
  id: number;
  scheduledRunId: number;
  action: SwitchAction;
  dueAtUtc: IsoDateTime;
  status: SwitchCommandStatus;
  attemptCount: number;
  nextAttemptAtUtc: IsoDateTime | null;
  lastAttemptAtUtc: IsoDateTime | null;
  acknowledgedAtUtc: IsoDateTime | null;
  lastError: string | null;
}

export interface ScheduledRunDto {
  id: number;
  applianceId: number;
  smartPlugId: number | null;
  startUtc: IsoDateTime;
  endUtc: IsoDateTime;
  status: ScheduledRunStatus;
  runtimeMinutes: number;
  powerWatts: number;
  estimatedCostEur: number;
  baselineCostEur: number;
  estimatedSavingsEur: number;
  baselineStartUtc: IsoDateTime;
  actualStartUtc: IsoDateTime | null;
  actualEndUtc: IsoDateTime | null;
  createdAtUtc: IsoDateTime;
  switchCommands: SwitchCommandDto[];
}

// Savings and statistics
export interface RunSavingsDto {
  runId: number;
  applianceId: number;
  applianceName: string;
  startUtc: IsoDateTime;
  runtimeMinutes: number;
  powerWatts: number;
  estimatedEnergyKwh: number;
  baselineCostEur: number;
  estimatedCostEur: number;
  estimatedSavingsEur: number;
}

export interface SavingsDto {
  year: number;
  month: number;
  completedRuns: number;
  totalEstimatedEnergyKwh: number;
  totalBaselineCostEur: number;
  totalEstimatedCostEur: number;
  totalEstimatedSavingsEur: number;
  runs: RunSavingsDto[];
}

export interface ApplianceStatisticsDto {
  applianceId: number;
  applianceName: string;
  completedRuns: number;
  estimatedEnergyKwh: number;
  baselineCostEur: number;
  estimatedCostEur: number;
  estimatedSavingsEur: number;
}

export interface StatisticsDto {
  year: number;
  month: number;
  totalRuns: number;
  completedRuns: number;
  failedRuns: number;
  cancelledRuns: number;
  pendingRuns: number;
  scheduledRuns: number;
  runningRuns: number;
  estimatedEnergyKwh: number;
  baselineCostEur: number;
  estimatedCostEur: number;
  estimatedSavingsEur: number;
  appliances: ApplianceStatisticsDto[];
}

// Achievements
export interface AchievementDto {
  code: string;
  name: string;
  description: string;
  unit: string;
  currentValue: number;
  requiredValue: number;
  progressPercentage: number;
  isUnlocked: boolean;
  awardedAtUtc: IsoDateTime | null;
}

export interface AchievementSummaryDto {
  totalAchievements: number;
  unlockedAchievements: number;
  completionPercentage: number;
  achievements: AchievementDto[];
}
