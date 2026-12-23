import { request } from '@umijs/max';
import { formatCompactUtcOffset, parseUtcOffsetMinutes } from '@/utils/time';

export type RuntimeInfoDto = {
  apiVersion: string;
  serverTime: string;
  serverUnixTimeMilliseconds: number;
  timeZoneId: string;
  ianaTimeZoneId: string | null;
  timeZoneDisplayName: string;
  utcOffset: string;
};

export async function getRuntimeInfo() {
  return request<RuntimeInfoDto>('/api/app/runtime-info', {
    method: 'GET',
    skipErrorHandler: true,
  });
}

export function formatWebVersion(
  version: string | undefined,
  commit: string | undefined,
): string {
  const base = version?.trim() ? version.trim() : 'unknown';
  const short = commit?.trim().slice(0, 7);
  return short ? `${base}（${short}）` : base;
}

export function readWebVersion(): string {
  let version: string | undefined;
  try {
    version = typeof __APP_VERSION__ === 'string' ? __APP_VERSION__ : undefined;
  } catch {
    version = undefined;
  }
  let commit: string | undefined;
  try {
    commit =
      typeof process.env.COMMIT_HASH === 'string'
        ? process.env.COMMIT_HASH
        : undefined;
  } catch {
    commit = undefined;
  }
  return formatWebVersion(version, commit);
}

export function formatServerZoneLabel(
  info: Pick<
    RuntimeInfoDto,
    'timeZoneId' | 'ianaTimeZoneId' | 'timeZoneDisplayName' | 'utcOffset'
  >,
): { text: string; title: string } | null {
  const minutes = parseUtcOffsetMinutes(info.utcOffset);
  if (minutes == null) return null;
  const sign = minutes < 0 ? '-' : '+';
  const abs = Math.abs(minutes);
  const offset = `UTC${sign}${String(Math.floor(abs / 60)).padStart(2, '0')}:${String(abs % 60).padStart(2, '0')}`;
  const id = info.timeZoneId.trim();
  const iana = (info.ianaTimeZoneId ?? '').trim();
  const primary = iana || id;
  if (!primary) return null;
  const title = info.timeZoneDisplayName.trim() || `${primary}，${offset}`;
  return { text: formatCompactUtcOffset(minutes), title };
}
