import dayjs, { type Dayjs } from 'dayjs';
import timezone from 'dayjs/plugin/timezone';
import utc from 'dayjs/plugin/utc';

dayjs.extend(utc);
dayjs.extend(timezone);

export function parseUtcOffsetMinutes(utcOffset: string): number | null {
  const match = /^([+-])(\d{2}):(\d{2})$/.exec(utcOffset.trim());
  if (!match) return null;
  const hours = Number(match[2]);
  const minutes = Number(match[3]);
  if (hours > 14 || minutes > 59) return null;
  const sign = match[1] === '-' ? -1 : 1;
  return sign * (hours * 60 + minutes);
}

export function formatCompactUtcOffset(offsetMinutes: number): string {
  const sign = offsetMinutes < 0 ? '-' : '+';
  const absolute = Math.abs(offsetMinutes);
  const hours = Math.floor(absolute / 60);
  const minutes = absolute % 60;
  const remainder = minutes ? `:${String(minutes).padStart(2, '0')}` : '';
  return `UTC ${sign}${hours}${remainder}`;
}

export function formatServerWallClock(
  epochMs: number,
  utcOffset: string,
): string | null {
  const minutes = parseUtcOffsetMinutes(utcOffset);
  if (minutes == null || !Number.isFinite(epochMs)) return null;
  const shifted = new Date(epochMs + minutes * 60_000);
  const pad = (value: number) => String(value).padStart(2, '0');
  return `${shifted.getUTCFullYear()}-${pad(shifted.getUTCMonth() + 1)}-${pad(shifted.getUTCDate())} ${pad(shifted.getUTCHours())}:${pad(shifted.getUTCMinutes())}:${pad(shifted.getUTCSeconds())}`;
}

export function formatBrowserWallClock(
  epochMs: number,
  timeZone = userTimeZone(),
): string | null {
  if (!Number.isFinite(epochMs)) return null;
  const zone = timeZone.trim();
  if (!zone) return null;
  const local = dayjs(epochMs).tz(zone);
  if (!local.isValid()) return null;
  const offset = formatCompactUtcOffset(local.utcOffset());
  return `${local.format('YYYY-MM-DD HH:mm:ss')}（${offset}）`;
}

function userTimeZone(): string {
  return Intl.DateTimeFormat().resolvedOptions().timeZone || dayjs.tz.guess();
}

export function parseApiDate(iso?: string | null): Dayjs | null {
  if (!iso) return null;
  const s = String(iso).trim();
  if (!s) return null;
  const hasZone = /([zZ]|[+-]\d{2}:?\d{2})$/.test(s);
  const d = hasZone ? dayjs(s) : dayjs.utc(s);
  return d.isValid() ? d : null;
}

export function formatForDisplay(
  iso?: string | null,
  fmt = 'YYYY-MM-DD HH:mm:ss',
): string {
  const d = parseApiDate(iso);
  if (!d) return '-';
  return d.tz(userTimeZone()).format(`${fmt} [UTC]Z`);
}

export function rangeToUtcBounds(
  startLocalDay: Dayjs | string,
  endLocalDay: Dayjs | string,
): { startUtc: string; endUtc: string } {
  const tz = userTimeZone();
  const s = dayjs
    .tz(dayjs(startLocalDay).format('YYYY-MM-DD'), tz)
    .startOf('day');
  const e = dayjs
    .tz(dayjs(endLocalDay).format('YYYY-MM-DD'), tz)
    .add(1, 'day')
    .startOf('day');
  return { startUtc: s.utc().toISOString(), endUtc: e.utc().toISOString() };
}
