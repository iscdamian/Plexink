import { browserTimeZone } from './datetime';

export const US_MX_TIME_ZONES = [
  'America/New_York',
  'America/Chicago',
  'America/Denver',
  'America/Phoenix',
  'America/Los_Angeles',
  'America/Anchorage',
  'Pacific/Honolulu',
  'America/Puerto_Rico',
  'America/Mexico_City',
  'America/Monterrey',
  'America/Merida',
  'America/Cancun',
  'America/Chihuahua',
  'America/Hermosillo',
  'America/Mazatlan',
  'America/Tijuana',
];

/** Common US/MX zones plus the browser's and any current value, de-duplicated. */
export function timeZoneOptions(current?: string): string[] {
  const set = new Set(US_MX_TIME_ZONES);
  const extra = [browserTimeZone(), current].filter((z): z is string => !!z && !set.has(z));
  return [...new Set([...extra, ...US_MX_TIME_ZONES])];
}
