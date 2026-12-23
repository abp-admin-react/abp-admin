import { request } from '@umijs/max';

const SettingUiPropertyKeys = {
  Group1: 'Group1',
  Group2: 'Group2',
  Type: 'Type',
  Options: 'Options',
} as const;

export const SettingUiComponentTypes = {
  Text: 'text',
  Number: 'number',
  Checkbox: 'checkbox',
  Select: 'select',
  Date: 'date',
  DateTime: 'dateTime',
  Password: 'password',
} as const;

export type SettingUiComponentType =
  (typeof SettingUiComponentTypes)[keyof typeof SettingUiComponentTypes];

export function getSettingType(info: API.SettingInfo): SettingUiComponentType {
  const t = info.properties?.[SettingUiPropertyKeys.Type];
  if (
    t === SettingUiComponentTypes.Number ||
    t === SettingUiComponentTypes.Checkbox ||
    t === SettingUiComponentTypes.Select ||
    t === SettingUiComponentTypes.Date ||
    t === SettingUiComponentTypes.DateTime ||
    t === SettingUiComponentTypes.Password
  ) {
    return t;
  }
  return SettingUiComponentTypes.Text;
}

export function getSettingGroup2(info: API.SettingInfo): string {
  return (info.properties?.[SettingUiPropertyKeys.Group2] as string) || '';
}

export function getSettingOptions(
  info: API.SettingInfo,
): { label: string; value: string }[] {
  const raw = info.properties?.[SettingUiPropertyKeys.Options] as string;
  if (!raw) return [];
  return raw
    .split('|')
    .map((s) => s.trim())
    .filter(Boolean)
    .map((s) => ({ label: s, value: s }));
}

export async function getSettingGroups(): Promise<API.SettingGroup[]> {
  return request<API.SettingGroup[]>('/api/setting-ui');
}

export async function setSettingValues(
  values: Record<string, string>,
): Promise<void> {
  const payload: Record<string, string> = {};
  for (const [name, value] of Object.entries(values)) {
    const key = `Setting_${name.replace(/\./g, '_')}`;
    payload[key] = value;
  }
  await request<void>('/api/setting-ui/set-setting-values', {
    method: 'PUT',
    data: payload,
  });
}

export async function resetSettingValues(
  settingNames: string[],
): Promise<void> {
  await request<void>('/api/setting-ui/reset-setting-values', {
    method: 'PUT',
    data: settingNames,
  });
}

export function toSettingString(value: unknown): string {
  if (typeof value === 'boolean') return value ? 'true' : 'false';
  if (value === null || value === undefined) return '';
  return String(value);
}

export function fromSettingString(
  value: string | undefined,
  type: SettingUiComponentType,
): string | number | boolean | undefined {
  if (value === undefined || value === null) return undefined;
  switch (type) {
    case SettingUiComponentTypes.Checkbox:
      return value.toLowerCase() === 'true';
    case SettingUiComponentTypes.Number: {
      if (value.trim() === '') return undefined;
      const n = Number(value);
      return Number.isNaN(n) ? undefined : n;
    }
    default:
      return value;
  }
}
