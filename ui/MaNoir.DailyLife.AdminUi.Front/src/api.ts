import { getPublicBasePath } from './runtimeConfig';

export type DayPart = 'night' | 'morning' | 'afternoon' | 'evening';

/** Mirrors MaNoir.DailyLife.Contracts.Models.TodaySummary. */
export interface TodaySummary {
  date: string;
  localTime: string;
  dayPart: DayPart;
}

// The DailyLife API is mounted on the same host as the Admin UI, under /v1.0/dailylife.
const apiBaseUrl = (
  import.meta.env.VITE_DAILYLIFE_API_URL
  ?? (import.meta.env.DEV ? '' : getPublicBasePath())
).replace(/\/$/, '');

export async function getTodaySummary(signal?: AbortSignal): Promise<TodaySummary> {
  const response = await fetch(`${apiBaseUrl}/v1.0/dailylife/today`, {
    headers: { Accept: 'application/json' },
    signal,
  });

  if (!response.ok) {
    throw new Error(`API ${response.status}`);
  }

  return response.json() as Promise<TodaySummary>;
}
